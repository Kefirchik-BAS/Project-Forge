using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Only the user's chosen local provider and numeric port. Never store model identities, prompts or project context.</summary>
internal readonly record struct LocalAiEndpointPreferences(LocalAiProvider Provider,int Port)
{
    internal static LocalAiEndpointPreferences Default=>new(LocalAiProvider.LlamaCpp,8080);
    internal bool Valid=>(Provider is LocalAiProvider.LlamaCpp or LocalAiProvider.Ollama)&&Port is >=1 and <=65535;
}

/// <summary>Local editor UI preference storage; no project writes or automatic connection. Invalid/missing files recover safe defaults.</summary>
internal sealed class LocalAiEndpointPreferenceStore
{
    internal const int MaxBytes=512;
    private const string Schema="forge.local-ai.endpoint.v1";
    private readonly string _path;
    internal static LocalAiEndpointPreferenceStore Default=>new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"ProjectForge","local-ai-endpoint.json"));
    /// <summary>Production uses the fixed AppData path; tests inject an isolated local file.</summary>
    internal LocalAiEndpointPreferenceStore(string path)=>_path=path;

    /// <summary>Read at most 512 bytes, accept only the two known providers and a valid port, and reject extras or duplicates.</summary>
    internal LocalAiEndpointPreferences Load()
    {
        try
        {
            if(!File.Exists(_path)||(File.GetAttributes(_path)&FileAttributes.ReparsePoint)!=0)return LocalAiEndpointPreferences.Default;
            using var stream=new FileStream(_path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(stream.Length is <=0 or >MaxBytes)return LocalAiEndpointPreferences.Default;
            var bytes=new byte[MaxBytes+1];int count=0;
            while(count<bytes.Length)
            {
                int next=stream.Read(bytes,count,bytes.Length-count);if(next==0)break;count+=next;
            }
            if(count>MaxBytes)return LocalAiEndpointPreferences.Default;
            using var document=JsonDocument.Parse(bytes.AsMemory(0,count),new JsonDocumentOptions{MaxDepth=2});
            if(document.RootElement.ValueKind!=JsonValueKind.Object)return LocalAiEndpointPreferences.Default;
            var fields=new HashSet<string>(StringComparer.Ordinal);LocalAiProvider provider=default;int port=0;
            foreach(var field in document.RootElement.EnumerateObject())
            {
                if(!fields.Add(field.Name))return LocalAiEndpointPreferences.Default;
                switch(field.Name)
                {
                    case "schema" when field.Value.ValueKind==JsonValueKind.String&&field.Value.GetString()==Schema:break;
                    case "provider" when field.Value.ValueKind==JsonValueKind.String:
                        if(field.Value.GetString()=="llama.cpp")provider=LocalAiProvider.LlamaCpp;
                        else if(field.Value.GetString()=="ollama")provider=LocalAiProvider.Ollama;
                        else return LocalAiEndpointPreferences.Default;
                        break;
                    case "port" when field.Value.ValueKind==JsonValueKind.Number&&field.Value.TryGetInt32(out port):break;
                    default:return LocalAiEndpointPreferences.Default;
                }
            }
            var endpoint=new LocalAiEndpointPreferences(provider,port);
            return fields.Count==3&&fields.Contains("schema")&&fields.Contains("provider")&&fields.Contains("port")&&endpoint.Valid?endpoint:LocalAiEndpointPreferences.Default;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {return LocalAiEndpointPreferences.Default;}
    }

    /// <summary>Explicit UI action only. Replace the tiny local preference atomically; do not persist a failed/invalid endpoint.</summary>
    internal bool TrySave(LocalAiEndpointPreferences value)
    {
        if(!value.Valid)return false;
        string? temporary=null;
        try
        {
            string? parent=Path.GetDirectoryName(_path);if(string.IsNullOrEmpty(parent))return false;
            Directory.CreateDirectory(parent);
            if(File.Exists(_path)&&(File.GetAttributes(_path)&FileAttributes.ReparsePoint)!=0)return false;
            temporary=_path+"."+Guid.NewGuid().ToString("N")+".tmp";
            byte[] data=JsonSerializer.SerializeToUtf8Bytes(new{schema=Schema,provider=value.Provider==LocalAiProvider.Ollama?"ollama":"llama.cpp",port=value.Port});
            using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))stream.Write(data);
            File.Move(temporary,_path,true);temporary=null;return true;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException){return false;}
        finally{if(temporary is not null)try{File.Delete(temporary);}catch(Exception e) when(e is IOException or UnauthorizedAccessException){}}
    }
}
