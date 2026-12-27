using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Read only regular, bounded, top-level saved sources in the current project. No execution or disk writes.</summary>
    internal static CSharpSourceSnapshot[] ReadSavedCSharpSources(ForgeProjectManifest project)
    {
        string root = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        string directory = Path.Combine(root, "Scripts");
        if (!Directory.Exists(directory)) return [];
        if ((File.GetAttributes(root) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory ||
            (File.GetAttributes(directory) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new InvalidDataException("Scripts directory is redirected.");
        string[] paths = Directory.EnumerateFiles(directory, "*.cs").Take(CSharpSourceCheck.MaxSources + 1).ToArray();
        if (paths.Length > CSharpSourceCheck.MaxSources) throw new InvalidDataException("Too many C# sources.");
        int total = 0;
        var sources = new List<CSharpSourceSnapshot>();
        var utf8 = new UTF8Encoding(false, true);
        foreach (string path in paths)
        {
            RequireRegularRevisionFile(root, path);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > CSharpSourceCheck.MaxSourceBytes || (total += checked((int)stream.Length)) > CSharpSourceCheck.MaxTotalBytes)
                throw new InvalidDataException("C# source size limit exceeded.");
            byte[] bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw new IOException("C# source changed while reading.");
            RequireRegularRevisionFile(root, path);
            sources.Add(new(Path.GetFileName(path), utf8.GetString(bytes).TrimStart('\uFEFF')));
        }
        var result = sources.OrderBy(source => source.Name, StringComparer.Ordinal).ToArray();
        if (result.Length != 0 && !CSharpSourceCheck.ValidSources(result)) throw new InvalidDataException("Invalid saved C# sources.");
        return result;
    }

    /// <summary>Versioned, order-independent SHA-256 of exact compiler filename/text pairs; length prefixes prevent ambiguity.</summary>
    internal static string CSharpSourceDigest(IReadOnlyList<CSharpSourceSnapshot> sources)
    {
        if (!CSharpSourceCheck.ValidSources(sources)) throw new InvalidDataException("Invalid C# source snapshot.");
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        digest.AppendData("ProjectForge.CSharpSources.v1\0"u8);
        var utf8 = new UTF8Encoding(false, true);
        void Append(string text)
        {
            var bytes = utf8.GetBytes(text);
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
            digest.AppendData(length); digest.AppendData(bytes);
        }
        foreach (var source in sources.OrderBy(source => source.Name, StringComparer.Ordinal)) { Append(source.Name); Append(source.Text); }
        return Convert.ToHexString(digest.GetHashAndReset());
    }
}
