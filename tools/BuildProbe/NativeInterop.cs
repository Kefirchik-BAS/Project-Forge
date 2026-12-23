using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Forge.BuildProbe;

/// <summary>
/// Runs an end-to-end managed-to-native smoke test against the shared Forge ABI library.
/// </summary>
internal static class NativeInteropSmoke
{
    /// <summary>
    /// Loads the native ABI library, verifies its version, initializes one Engine session and shuts it down.
    /// </summary>
    /// <returns>Zero when the native session lifecycle succeeds; otherwise a stable non-zero result.</returns>
    internal static int Run()
    {
        if (Environment.Version.Major < 10)
        {
            Console.Error.WriteLine($"Expected .NET 10 or newer, found {Environment.Version}.");
            return 10;
        }

        try
        {
            NativeLibrary.SetDllImportResolver(typeof(ForgeNative).Assembly, ResolveNativeLibrary);
            var version = new ForgeApiVersion
            {
                StructSize = (uint)Marshal.SizeOf<ForgeApiVersion>()
            };
            var versionResult = ForgeNative.GetApiVersion(ref version);
            if (versionResult != 0 || version.AbiMajor != 1)
            {
                throw new InvalidOperationException($"Forge_GetApiVersion failed or returned an unsupported ABI major: {versionResult}/{version.AbiMajor}.");
            }

            var projectRoot = Path.Combine(Path.GetTempPath(), "forge-managed-interop-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(projectRoot);
            var rootBytes = Encoding.UTF8.GetBytes(projectRoot);
            var rootPointer = Marshal.AllocHGlobal(rootBytes.Length);
            ulong engine = 0;
            try
            {
                Marshal.Copy(rootBytes, 0, rootPointer, rootBytes.Length);
                var config = new ForgeHostConfig
                {
                    StructSize = (uint)Marshal.SizeOf<ForgeHostConfig>(),
                    Flags = 0,
                    ProjectRootUtf8 = rootPointer,
                    ProjectRootLength = (uint)rootBytes.Length,
                    DiagnosticsPathUtf8 = IntPtr.Zero,
                    DiagnosticsPathLength = 0
                };

                var initializeResult = ForgeNative.Initialize(ref config, out engine);
                if (initializeResult != 0 || engine == 0)
                {
                    throw new InvalidOperationException(
                        $"Forge_Initialize failed ({initializeResult}): {ReadLastError()}");
                }

                var stateResult = ForgeNative.GetEngineState(engine, out var state);
                if (stateResult != 0 || state != 2)
                {
                    throw new InvalidOperationException($"Engine did not reach READY state: result={stateResult}, state={state}.");
                }

                var staleEngine = engine;
                var shutdownResult = ForgeNative.Shutdown(staleEngine);
                if (shutdownResult != 0)
                {
                    throw new InvalidOperationException($"Forge_Shutdown failed ({shutdownResult}): {ReadLastError()}");
                }
                engine = 0;

                var repeatedShutdownResult = ForgeNative.Shutdown(staleEngine);
                if (repeatedShutdownResult != 0)
                {
                    throw new InvalidOperationException($"Repeated Forge_Shutdown was not idempotent: {repeatedShutdownResult}.");
                }

                var staleStateResult = ForgeNative.GetEngineState(staleEngine, out _);
                if (staleStateResult != 4)
                {
                    throw new InvalidOperationException($"A stale Engine handle was not rejected: {staleStateResult}.");
                }
                if (!ReadLastError().Contains("Forge_GetEngineState", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("The ABI did not preserve the thread-local diagnostic for the stale-handle failure.");
                }

                Console.WriteLine($"Project Forge managed/native ABI smoke test: PASS (ABI {version.AbiMajor}.{version.AbiMinor}, Engine {version.EngineMajor}.{version.EngineMinor}.{version.EnginePatch}).");
                return 0;
            }
            finally
            {
                if (engine != 0)
                {
                    _ = ForgeNative.Shutdown(engine);
                }
                Marshal.FreeHGlobal(rootPointer);
                Directory.Delete(projectRoot, recursive: true);
            }
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Project Forge managed/native ABI smoke test: FAIL: {exception.Message}");
            return 20;
        }
    }

    /// <summary>
    /// Resolves the Forge ABI import to the exact shared-library path supplied by the build pipeline.
    /// </summary>
    private static IntPtr ResolveNativeLibrary(
        string libraryName,
        Assembly assembly,
        DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, "forge_abi", StringComparison.Ordinal))
        {
            return IntPtr.Zero;
        }

        var path = Environment.GetEnvironmentVariable("FORGE_ABI_LIBRARY_PATH");
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new DllNotFoundException("FORGE_ABI_LIBRARY_PATH must identify the freshly built Forge ABI shared library.");
        }
        return NativeLibrary.Load(path);
    }

    /// <summary>
    /// Retrieves the calling thread's last ABI error text for a failed native call.
    /// </summary>
    private static string ReadLastError()
    {
        var query = ForgeNative.GetLastError(IntPtr.Zero, 0, out var requiredBytes);
        if (query != 6 || requiredBytes == 0 || requiredBytes > 64 * 1024)
        {
            return "No bounded native error text is available.";
        }

        var buffer = Marshal.AllocHGlobal(checked((int)requiredBytes));
        try
        {
            var result = ForgeNative.GetLastError(buffer, requiredBytes, out _);
            return result == 0 ? Marshal.PtrToStringUTF8(buffer) ?? "Native error text is empty." : "Native error text could not be copied.";
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}

/// <summary>
/// Mirrors the fixed-width public ABI version structure.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeApiVersion
{
    internal uint StructSize;
    internal uint AbiMajor;
    internal uint AbiMinor;
    internal uint EngineMajor;
    internal uint EngineMinor;
    internal uint EnginePatch;
}

/// <summary>
/// Mirrors the borrowed UTF-8 host configuration structure.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeHostConfig
{
    internal uint StructSize;
    internal uint Flags;
    internal IntPtr ProjectRootUtf8;
    internal uint ProjectRootLength;
    internal IntPtr DiagnosticsPathUtf8;
    internal uint DiagnosticsPathLength;
}

/// <summary>
/// Declares source-generated Cdecl imports for the implemented native ABI functions.
/// </summary>
internal static partial class ForgeNative
{
    /// <summary>Queries the ABI and engine version.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetApiVersion")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetApiVersion(ref ForgeApiVersion version);

    /// <summary>Initializes an Engine session.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_Initialize")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint Initialize(ref ForgeHostConfig config, out ulong engine);

    /// <summary>Shuts down an Engine session.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_Shutdown")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint Shutdown(ulong engine);

    /// <summary>Queries an Engine session state.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetEngineState")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetEngineState(ulong engine, out uint state);

    /// <summary>Copies the calling thread's last native error.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetLastError")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetLastError(IntPtr buffer, ulong capacity, out ulong requiredBytes);
}
