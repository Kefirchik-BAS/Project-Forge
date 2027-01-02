using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Project-local reusable events use the existing bounded function file format.</summary>
internal static class GraphEventCatalog
{
    internal sealed record Entry(string Name,string Section,GraphFunctionPackage? Package=null,GraphFunction? Local=null,string? Recipe=null,string? Revision=null,Guid? Signal=null,bool NewSignal=false)
    {
        public override string ToString()=>Name+"   ·   "+Section+(Revision is null?"":" · "+Revision);
    }

    /// <summary>Scan regular files only and limit memory for untrusted projects. Bad files never hide good ones.</summary>
    internal static async Task<(List<Entry> Rows,int Skipped)> ReadAsync(ForgeProjectManifest project)
    {
        var rows=new List<Entry>();int skipped=0;
        var folder=ProjectObjectScriptLibrary.Folder(project,false,true);
        if(folder is null)return (rows,0);
        long remaining=16*1024*1024;
        foreach(var file in new DirectoryInfo(folder).EnumerateFiles("*"+GraphFunctionPackageFile.Extension)
            .Take(513).OrderByDescending(f=>f.LastWriteTimeUtc))
        {
            if(rows.Count>=128){skipped++;continue;}
            try
            {
                if((file.Attributes&FileAttributes.ReparsePoint)!=0||file.Length>remaining){skipped++;continue;}
                remaining-=file.Length;
                var package=await GraphFunctionPackageFile.ReadAsync(file.FullName);
                rows.Add(new(package.Root.Name,EditorLocalization.Get("EventSaved"),package,Revision:file.LastWriteTime.ToString("g")));
            }
            catch(Exception e) when(e is not OutOfMemoryException){skipped++;}
        }
        return (rows,skipped);
    }

    /// <summary>Write a new snapshot without overwriting older revisions.</summary>
    internal static async Task<string> SaveAsync(ForgeProjectManifest project,GraphFunctionPackage package)
    {
        var folder=ProjectObjectScriptLibrary.Folder(project,true,true)!;
        var path=Path.Combine(folder,Guid.NewGuid().ToString("N")+GraphFunctionPackageFile.Extension);
        await GraphFunctionPackageFile.SaveNewAsync(path,package);
        return path;
    }

    /// <summary>Build ordinary editable, parameterized branches in a detached draft before importing them.</summary>
    internal static GraphFunctionPackage Build(GraphDocument source,string name,string recipe,string key)
    {
        if(!GraphSessionState.IsValidKey(key))throw new InvalidOperationException(EditorLocalization.Get("GraphSessionDirectInvalid"));
        var draft=new SceneGraphDraft(source with{Nodes=[],Variables=[],Connections=[],Functions=[],Events=[]},[]);
        var entry=draft.AddFunction(name,0,0,1600);
        var function=draft.LocalFunctions().Single();
        var exit=draft.Document.Connections.Single().ToNodeId;
        var input=draft.AddFunctionParameter(function.Id,false,EditorLocalization.Get("EventAmount"),1);
        var result=draft.AddFunctionParameter(function.Id,true,EditorLocalization.Get("EventSuccess"),0);
        var positive=draft.AddNode(GraphNodeTypes.BranchIntGt,300,0);
        var write=draft.AddNode(GraphNodeTypes.CommandSessionInt,930,0);
        var success=draft.AddNode(GraphNodeTypes.SetInt,1260,0);
        var reject=draft.AddNode(GraphNodeTypes.SetInt,930,340);
        draft.Connect(entry,"out",positive);
        draft.Connect(positive,"false",reject);
        if(recipe=="subtract")
        {
            var enough=draft.AddNode(GraphNodeTypes.BranchSessionInt,610,0);
            draft.Connect(positive,"true",enough);
            draft.Connect(enough,"false",reject);draft.Connect(enough,"true",write);
            draft.SetProperties(enough,key,null,0,operandVariable:input,sessionOperation:"ge");
        }
        else draft.Connect(positive,"true",write);
        draft.Connect(write,"out",success);draft.Connect(success,"out",exit);draft.Connect(reject,"out",exit);
        draft.SetProperties(positive,"",input,0);
        draft.SetProperties(write,key,null,0,operandVariable:input,sessionOperation:recipe);
        draft.SetProperties(success,"",result,1);draft.SetProperties(reject,"",result,0);
        return GraphFunctionPackage.Capture(draft.Document,function.Id);
    }
}
