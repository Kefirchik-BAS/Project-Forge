using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

/// <summary>Names are suggestions for a future explicit gameplay binding, never executable instances.</summary>
internal sealed record CSharpBehaviourCatalog(string[] Names, bool Complete, string[]? GraphReceivers = null)
{
    internal const int MaxNames = 128;
    private const int MaxTypes = 4096;
    private const int MaxMethods = 32768;
    private const int MaxDepth = 64;
    private const long MaxAssemblyBytes = 16 * 1024 * 1024;

    /// <summary>
    /// Inspect only metadata from the compiler's temporary output. Never load the assembly, resolve a
    /// user dependency, execute an initializer, or construct a behaviour. The trusted SDK identity is
    /// the editor's existing GameSdk reference. Unsupported signatures/oversized tables fail closed.
    /// </summary>
    internal static CSharpBehaviourCatalog Read(string path, CancellationToken token)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length is < 1 or > MaxAssemblyBytes) return new([], false);
            return ReadStream(stream, token);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or ArgumentException)
        { return new([], false); }
    }

    /// <summary>Read the already hashed trial artifact without reopening its filesystem path.</summary>
    internal static CSharpBehaviourCatalog Read(byte[] bytes, CancellationToken token)
    {
        if (bytes.Length < 1 || bytes.Length > MaxAssemblyBytes) return new([], false);
        using var stream = new MemoryStream(bytes, writable: false);
        return ReadStream(stream, token);
    }

    /// <summary>Inspect managed metadata only; the stream is owned by its caller.</summary>
    private static CSharpBehaviourCatalog ReadStream(Stream stream, CancellationToken token)
    {
        try
        {
            using var pe = new PEReader(stream, PEStreamOptions.PrefetchMetadata | PEStreamOptions.LeaveOpen);
            if (!pe.HasMetadata) return new([], false);
            var reader = pe.GetMetadataReader();
            if (!reader.IsAssembly || reader.TypeDefinitions.Count > MaxTypes || reader.MethodDefinitions.Count > MaxMethods)
                return new([], false);
            var sdk = typeof(GameBehaviour).Assembly.GetName();
            var names = new List<string>();
            var receivers = new List<string>();
            foreach (var handle in reader.TypeDefinitions)
            {
                token.ThrowIfCancellationRequested();
                var type = reader.GetTypeDefinition(handle);
                if ((type.Attributes & TypeAttributes.VisibilityMask) != TypeAttributes.Public ||
                    (type.Attributes & (TypeAttributes.Abstract | TypeAttributes.Interface)) != 0 ||
                    !type.GetDeclaringType().IsNil || type.GetGenericParameters().Count != 0 ||
                    !InheritsBehaviour(reader, handle, sdk) || !HasPublicDefaultConstructor(reader, type))
                    continue;
                string name = reader.GetString(type.Name);
                string ns = reader.GetString(type.Namespace);
                string qualified = ns.Length == 0 ? name : ns + "." + name;
                if (qualified.Length is < 1 or > 256 || qualified.Any(char.IsControl)) return new([], false);
                names.Add(qualified);
                if (ImplementsGraphReceiver(reader, handle, sdk)) receivers.Add(qualified);
            }
            names.Sort(StringComparer.Ordinal);
            return new(names.Take(MaxNames).ToArray(), names.Count <= MaxNames, receivers.Order(StringComparer.Ordinal).Take(MaxNames).ToArray());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or ArgumentException)
        { return new([], false); }
    }

    /// <summary>Exact SDK interface identity through bounded local base classes and local interface declarations.</summary>
    private static bool ImplementsGraphReceiver(MetadataReader reader, TypeDefinitionHandle derived, AssemblyName sdk)
    {
        var queued = new Queue<EntityHandle>();
        var seen = new HashSet<EntityHandle>();
        queued.Enqueue(derived);
        while (queued.TryDequeue(out var handle))
        {
            if (handle.IsNil || !seen.Add(handle)) continue;
            if (seen.Count > MaxDepth * 2) return false;
            if (handle.Kind == HandleKind.TypeDefinition)
            {
                var definition = reader.GetTypeDefinition((TypeDefinitionHandle)handle);
                queued.Enqueue(definition.BaseType);
                foreach (var item in definition.GetInterfaceImplementations())
                    queued.Enqueue(reader.GetInterfaceImplementation(item).Interface);
            }
            else if (handle.Kind == HandleKind.TypeReference)
            {
                var reference = reader.GetTypeReference((TypeReferenceHandle)handle);
                if (reader.GetString(reference.Name) != nameof(IGraphIntSignalReceiver) ||
                    reader.GetString(reference.Namespace) != typeof(IGraphIntSignalReceiver).Namespace ||
                    reference.ResolutionScope.Kind != HandleKind.AssemblyReference) continue;
                var assembly = reader.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope);
                if (reader.GetString(assembly.Name) == sdk.Name && assembly.Version == sdk.Version &&
                    string.Equals(reader.GetString(assembly.Culture), sdk.CultureName ?? "", StringComparison.OrdinalIgnoreCase) &&
                    (assembly.Flags & AssemblyFlags.PublicKey) == 0 &&
                    reader.GetBlobBytes(assembly.PublicKeyOrToken).AsSpan().SequenceEqual(sdk.GetPublicKeyToken() ?? [])) return true;
            }
        }
        return false;
    }

    internal bool SupportsGraphBridge(string name) => Complete && GraphReceivers?.Contains(name, StringComparer.Ordinal) == true;

    /// <summary>Follow only bounded non-generic local type definitions until the exact trusted SDK base is found.</summary>
    private static bool InheritsBehaviour(MetadataReader reader, TypeDefinitionHandle handle, AssemblyName sdk)
    {
        EntityHandle next = reader.GetTypeDefinition(handle).BaseType;
        var seen = new HashSet<TypeDefinitionHandle> { handle };
        for (int depth = 0; depth < MaxDepth && !next.IsNil; ++depth)
        {
            if (next.Kind == HandleKind.TypeDefinition)
            {
                var parent = (TypeDefinitionHandle)next;
                if (!seen.Add(parent)) return false;
                next = reader.GetTypeDefinition(parent).BaseType;
                continue;
            }
            if (next.Kind != HandleKind.TypeReference) return false;
            var reference = reader.GetTypeReference((TypeReferenceHandle)next);
            if (reader.GetString(reference.Name) != nameof(GameBehaviour) ||
                reader.GetString(reference.Namespace) != typeof(GameBehaviour).Namespace ||
                reference.ResolutionScope.Kind != HandleKind.AssemblyReference)
                return false;
            var assembly = reader.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope);
            return reader.GetString(assembly.Name) == sdk.Name && assembly.Version == sdk.Version &&
                string.Equals(reader.GetString(assembly.Culture), sdk.CultureName ?? "", StringComparison.OrdinalIgnoreCase) &&
                (assembly.Flags & AssemblyFlags.PublicKey) == 0 &&
                reader.GetBlobBytes(assembly.PublicKeyOrToken).AsSpan().SequenceEqual(sdk.GetPublicKeyToken() ?? []);
        }
        return false;
    }

    /// <summary>Accept only a real public parameterless instance constructor with a void signature.</summary>
    private static bool HasPublicDefaultConstructor(MetadataReader reader, TypeDefinition type)
    {
        foreach (var handle in type.GetMethods())
        {
            var method = reader.GetMethodDefinition(handle);
            if (reader.GetString(method.Name) != ".ctor" ||
                (method.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public ||
                (method.Attributes & MethodAttributes.Static) != 0 ||
                (method.Attributes & (MethodAttributes.SpecialName | MethodAttributes.RTSpecialName)) !=
                    (MethodAttributes.SpecialName | MethodAttributes.RTSpecialName))
                continue;
            var signature = reader.GetBlobReader(method.Signature);
            var header = signature.ReadSignatureHeader();
            if (header.Kind == SignatureKind.Method && header.IsInstance && !header.IsGeneric &&
                signature.ReadCompressedInteger() == 0 && signature.ReadSignatureTypeCode() == SignatureTypeCode.Void &&
                signature.RemainingBytes == 0)
                return true;
        }
        return false;
    }
}
