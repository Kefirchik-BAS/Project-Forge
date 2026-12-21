using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Forge.NativeAbiProbe;

/// <summary>
/// Mirrors the stable ABI version structure using blittable fields only.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeApiVersion
{
    public uint StructSize;
    public uint AbiMajor;
    public uint AbiMinor;
    public uint EngineMajor;
    public uint EngineMinor;
    public uint EnginePatch;
}

/// <summary>
/// Mirrors the host startup structure without transferring ownership of its pointers.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeHostConfig
{
    public uint StructSize;
    public uint Flags;
    public IntPtr ProjectRootUtf8;
    public uint ProjectRootLength;
    public IntPtr DiagnosticsPathUtf8;
    public uint DiagnosticsPathLength;
}

/// <summary>
/// Contains source-generated Cdecl imports for the first implemented Native ABI functions.
/// </summary>
internal static partial class NativeApi
{
    /// <summary>
    /// Retrieves the ABI and engine version without requiring an initialized engine session.
    /// </summary>
    [LibraryImport("Forge.Native", EntryPoint = "Forge_GetApiVersion")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetApiVersion(ref ForgeApiVersion outVersion);

    /// <summary>
    /// Creates the process's Engine Core session from a caller-owned host configuration.
    /// </summary>
    [LibraryImport("Forge.Native", EntryPoint = "Forge_Initialize")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint Initialize(ref ForgeHostConfig config, out ulong outEngine);

    /// <summary>
    /// Queries the active Engine session state.
    /// </summary>
    [LibraryImport("Forge.Native", EntryPoint = "Forge_GetEngineState")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetEngineState(ulong engine, out uint outState);

    /// <summary>
    /// Shuts down the Engine session; repeating the call for the same handle is idempotent.
    /// </summary>
    [LibraryImport("Forge.Native", EntryPoint = "Forge_Shutdown")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint Shutdown(ulong engine);
}

/// <summary>
/// Runs a real managed-to-native P/Invoke smoke test against the built Forge.Native library.
/// </summary>
internal static class Program
{
    private const uint ForgeOk = 0;
    private const uint ForgeInvalidState = 2;
    private const uint ForgeReadyState = 2;

    /// <summary>
    /// Resolves the native library from the explicit build-artifact path supplied by the build script.
    /// </summary>
    /// <param name="libraryName">Logical native library name requested by the generated import.</param>
    /// <param name="assembly">Managed assembly containing the import.</param>
    /// <param name="searchPath">Runtime-provided native search hints.</param>
    /// <returns>Loaded library handle, or zero to use normal runtime resolution.</returns>
    private static IntPtr ResolveNativeLibrary(
        string libraryName,
        Assembly assembly,
        DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, "Forge.Native", StringComparison.Ordinal))
        {
            return IntPtr.Zero;
        }

        string? nativePath = Environment.GetEnvironmentVariable("FORGE_NATIVE_LIBRARY");
        if (string.IsNullOrWhiteSpace(nativePath))
        {
            throw new DllNotFoundException("FORGE_NATIVE_LIBRARY must point to the built Forge.Native library.");
        }

        return NativeLibrary.Load(nativePath);
    }

    /// <summary>
    /// Verifies version negotiation, initialization, state query and idempotent shutdown through C ABI.
    /// </summary>
    /// <returns>Zero when all managed/native contract assertions pass.</returns>
    private static int Main()
    {
        NativeLibrary.SetDllImportResolver(typeof(Program).Assembly, ResolveNativeLibrary);

        var version = new ForgeApiVersion
        {
            StructSize = (uint)Marshal.SizeOf<ForgeApiVersion>()
        };
        if (NativeApi.GetApiVersion(ref version) != ForgeOk
            || version.AbiMajor != 1
            || version.AbiMinor != 0)
        {
            Console.Error.WriteLine("Managed ABI probe: version negotiation failed.");
            return 1;
        }

        IntPtr projectRoot = Marshal.StringToCoTaskMemUTF8("managed-probe-project");
        try
        {
            var config = new ForgeHostConfig
            {
                StructSize = (uint)Marshal.SizeOf<ForgeHostConfig>(),
                ProjectRootUtf8 = projectRoot,
                ProjectRootLength = (uint)System.Text.Encoding.UTF8.GetByteCount("managed-probe-project")
            };

            if (NativeApi.Initialize(ref config, out ulong engine) != ForgeOk || engine == 0)
            {
                Console.Error.WriteLine("Managed ABI probe: initialization failed.");
                return 2;
            }

            if (NativeApi.GetEngineState(engine, out uint state) != ForgeOk || state != ForgeReadyState)
            {
                Console.Error.WriteLine("Managed ABI probe: READY state query failed.");
                return 3;
            }

            if (NativeApi.Shutdown(engine) != ForgeOk || NativeApi.Shutdown(engine) != ForgeOk)
            {
                Console.Error.WriteLine("Managed ABI probe: shutdown/idempotency failed.");
                return 4;
            }

            if (NativeApi.GetEngineState(engine, out _) != ForgeInvalidState)
            {
                Console.Error.WriteLine("Managed ABI probe: post-shutdown state guard failed.");
                return 5;
            }

            Console.WriteLine("Managed-to-native ABI smoke test: PASS");
            return 0;
        }
        finally
        {
            Marshal.FreeCoTaskMem(projectRoot);
        }
    }
}
