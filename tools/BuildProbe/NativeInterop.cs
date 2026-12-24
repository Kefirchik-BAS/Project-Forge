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

        string? projectRoot = null;
        IntPtr rootPointer = IntPtr.Zero;
        IntPtr entityUuidPointer = IntPtr.Zero;
        IntPtr outputUuidPointer = IntPtr.Zero;
        IntPtr spritePathPointer = IntPtr.Zero;
        IntPtr spritePathOutputPointer = IntPtr.Zero;
        IntPtr invalidSpritePathPointer = IntPtr.Zero;
        ulong engine = 0;
        ulong world = 0;
        ulong entity = 0;

        try
        {
            NativeLibrary.SetDllImportResolver(typeof(ForgeNative).Assembly, ResolveNativeLibrary);
            var version = new ForgeApiVersion
            {
                StructSize = (uint)Marshal.SizeOf<ForgeApiVersion>()
            };
            var versionResult = ForgeNative.GetApiVersion(ref version);
            if (versionResult != 0 || version.AbiMajor != 1 || version.AbiMinor < 4)
            {
                throw new InvalidOperationException($"Forge_GetApiVersion failed or returned an unsupported ABI version: {versionResult}/{version.AbiMajor}.{version.AbiMinor}.");
            }

            projectRoot = Path.Combine(Path.GetTempPath(), "forge-managed-interop-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(projectRoot);
            var rootBytes = Encoding.UTF8.GetBytes(projectRoot);
            rootPointer = Marshal.AllocHGlobal(rootBytes.Length);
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

            // Default editor builds intentionally omit bgfx; verify every renderer export
            // exists and returns the stable unsupported result rather than an entry-point error.
            var rendererSurface = new ForgeRenderSurface
            {
                StructSize = (uint)Marshal.SizeOf<ForgeRenderSurface>(),
                Flags = 1,
                NativeDisplayHandle = IntPtr.Zero,
                NativeWindowHandle = new IntPtr(1),
                Width = 320,
                Height = 200,
                ClearColorRgba = 0x151E28FF
            };
            if (Marshal.SizeOf<ForgeRenderSurface>() != 40)
            {
                throw new InvalidOperationException("ForgeRenderSurface managed layout is not 40 bytes.");
            }
            CheckUnsupported(ForgeNative.CreateRenderer(engine, ref rendererSurface), "Forge_CreateRenderer");
            CheckUnsupported(ForgeNative.ResizeRenderer(engine, 320, 200), "Forge_ResizeRenderer");
            CheckUnsupported(ForgeNative.GetRendererBackend(engine, IntPtr.Zero, 0, out _), "Forge_GetRendererBackend");
            CheckUnsupported(ForgeNative.BeginFrame(engine), "Forge_BeginFrame");
            CheckUnsupported(ForgeNative.EndFrame(engine), "Forge_EndFrame");
            CheckUnsupported(ForgeNative.DestroyRenderer(engine), "Forge_DestroyRenderer");

            var stateResult = ForgeNative.GetEngineState(engine, out var state);
            if (stateResult != 0 || state != 2)
            {
                throw new InvalidOperationException($"Engine did not reach READY state: result={stateResult}, state={state}.");
            }

            var worldConfig = new ForgeWorldConfig
            {
                StructSize = (uint)Marshal.SizeOf<ForgeWorldConfig>(),
                WorldKind = 1,
                FixedDeltaSeconds = 1.0 / 60.0,
                MaxSubsteps = 4,
                TimeScale = 1.0,
                Flags = 0
            };
            CheckResult(ForgeNative.CreateWorld(engine, ref worldConfig, out world), "Forge_CreateWorld");
            if (world == 0)
            {
                throw new InvalidOperationException("Forge_CreateWorld returned a null World handle.");
            }
            CheckUnsupported(ForgeNative.RenderFrame(engine, world), "Forge_RenderFrame");

            var expectedEntityId = Guid.NewGuid();
            var entityUuidBytes = Convert.FromHexString(expectedEntityId.ToString("N"));
            entityUuidPointer = Marshal.AllocHGlobal(16);
            Marshal.Copy(entityUuidBytes, 0, entityUuidPointer, 16);
            CheckResult(ForgeNative.CreateEntity(engine, world, entityUuidPointer, out entity), "Forge_CreateEntity");

            var transform = new ForgeAbiTransform2D
            {
                StructSize = (uint)Marshal.SizeOf<ForgeAbiTransform2D>(),
                PositionX = 12.5,
                PositionY = -4.25,
                RotationDegrees = 90.0,
                ScaleX = 1.5,
                ScaleY = 0.75
            };
            CheckResult(ForgeNative.SetEntityTransform2D(engine, world, entity, ref transform), "Forge_SetEntityTransform2D");
            var readTransform = new ForgeAbiTransform2D
            {
                StructSize = (uint)Marshal.SizeOf<ForgeAbiTransform2D>()
            };
            CheckResult(ForgeNative.GetEntityTransform2D(engine, world, entity, ref readTransform), "Forge_GetEntityTransform2D");
            if (Math.Abs(readTransform.PositionX - transform.PositionX) > 0.000001 ||
                Math.Abs(readTransform.PositionY - transform.PositionY) > 0.000001 ||
                Math.Abs(readTransform.RotationDegrees - transform.RotationDegrees) > 0.000001 ||
                Math.Abs(readTransform.ScaleX - transform.ScaleX) > 0.000001 ||
                Math.Abs(readTransform.ScaleY - transform.ScaleY) > 0.000001)
            {
                throw new InvalidOperationException("Transform2D component round-trip did not preserve its values.");
            }

            var spritePathBytes = Encoding.UTF8.GetBytes("Assets/Sprites/interop-smoke.png");
            spritePathPointer = Marshal.AllocHGlobal(spritePathBytes.Length);
            Marshal.Copy(spritePathBytes, 0, spritePathPointer, spritePathBytes.Length);
            CheckResult(
                ForgeNative.SetEntitySprite2D(engine, world, entity, spritePathPointer, (uint)spritePathBytes.Length),
                "Forge_SetEntitySprite2D");

            spritePathOutputPointer = Marshal.AllocHGlobal(512);
            CheckResult(
                ForgeNative.GetEntitySprite2D(engine, world, entity, spritePathOutputPointer, 512, out var spritePathRequired),
                "Forge_GetEntitySprite2D");
            var spritePathOutput = new byte[checked((int)spritePathRequired)];
            Marshal.Copy(spritePathOutputPointer, spritePathOutput, 0, spritePathOutput.Length);
            if (Encoding.UTF8.GetString(spritePathOutput) != "Assets/Sprites/interop-smoke.png")
            {
                throw new InvalidOperationException("Sprite2D asset path round-trip did not preserve its value.");
            }

            var invalidSpritePathBytes = Encoding.UTF8.GetBytes("Assets/Sprites/../outside.png");
            invalidSpritePathPointer = Marshal.AllocHGlobal(invalidSpritePathBytes.Length);
            Marshal.Copy(invalidSpritePathBytes, 0, invalidSpritePathPointer, invalidSpritePathBytes.Length);
            var invalidSpriteResult = ForgeNative.SetEntitySprite2D(
                engine, world, entity, invalidSpritePathPointer, (uint)invalidSpritePathBytes.Length);
            if (invalidSpriteResult != 1)
            {
                throw new InvalidOperationException($"Sprite path traversal was not rejected: {invalidSpriteResult}.");
            }

            outputUuidPointer = Marshal.AllocHGlobal(16);
            CheckResult(ForgeNative.GetEntityUuid(engine, world, entity, outputUuidPointer), "Forge_GetEntityUuid");
            var actualUuidBytes = new byte[16];
            Marshal.Copy(outputUuidPointer, actualUuidBytes, 0, actualUuidBytes.Length);
            var actualEntityId = Guid.ParseExact(Convert.ToHexString(actualUuidBytes), "N");
            if (actualEntityId != expectedEntityId)
            {
                throw new InvalidOperationException($"Entity UUID round-trip mismatch. Expected {expectedEntityId}, got {actualEntityId}.");
            }

            var binding = new ForgeDigitalBinding { ActionId = 7, Device = 1, Control = 4 };
            CheckResult(ForgeNative.ConfigureDigitalInput(engine, world, ref binding, 1), "Forge_ConfigureDigitalInput");
            CheckResult(ForgeNative.QueueInputFocus(engine, world, 1), "Forge_QueueInputFocus");
            CheckResult(ForgeNative.QueueInputButton(engine, world, 1, 4, 1), "Forge_QueueInputButton");

            var update = new ForgeUpdateResult
            {
                StructSize = (uint)Marshal.SizeOf<ForgeUpdateResult>()
            };
            CheckResult(ForgeNative.UpdateWorld(engine, world, 0.1, ref update), "Forge_UpdateWorld");
            if (update.StepsExecuted == 0 || update.StepsExecuted > worldConfig.MaxSubsteps)
            {
                throw new InvalidOperationException($"Forge_UpdateWorld returned an invalid fixed-step count: {update.StepsExecuted}.");
            }

            CheckResult(ForgeNative.GetDigitalAction(engine, world, 7, out var inputFlags), "Forge_GetDigitalAction");
            if (inputFlags != 3)
                throw new InvalidOperationException("Input action must be held and pressed after the update.");
            CheckResult(ForgeNative.QueueInputFocus(engine, world, 0), "Forge_QueueInputFocus");

            CheckResult(ForgeNative.SetWorldPaused(engine, world, 1), "Forge_SetWorldPaused(true)");
            CheckResult(ForgeNative.StepWorld(engine, world), "Forge_StepWorld");
            CheckResult(ForgeNative.GetDigitalAction(engine, world, 7, out inputFlags), "Forge_GetDigitalAction");
            if (inputFlags != 4)
                throw new InvalidOperationException("Input focus loss must release the held action.");

            CheckResult(ForgeNative.SetWorldPaused(engine, world, 0), "Forge_SetWorldPaused(false)");
            CheckResult(ForgeNative.DestroyEntity(engine, world, entity), "Forge_DestroyEntity");
            entity = 0;

            var staleEntityResult = ForgeNative.GetEntityUuid(engine, world, 1, outputUuidPointer);
            if (staleEntityResult != 4)
            {
                throw new InvalidOperationException($"Destroyed entity handle was not rejected: {staleEntityResult}.");
            }

            CheckResult(ForgeNative.DestroyWorld(engine, world), "Forge_DestroyWorld");
            world = 0;

            update.StructSize = (uint)Marshal.SizeOf<ForgeUpdateResult>();
            var staleWorldResult = ForgeNative.UpdateWorld(engine, 1, 0.016, ref update);
            if (staleWorldResult != 4)
            {
                throw new InvalidOperationException($"Destroyed World handle was not rejected: {staleWorldResult}.");
            }

            var staleEngine = engine;
            CheckResult(ForgeNative.Shutdown(staleEngine), "Forge_Shutdown");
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

            Console.WriteLine($"Project Forge managed/native ABI smoke test: PASS (ABI {version.AbiMajor}.{version.AbiMinor}, Engine {version.EngineMajor}.{version.EngineMinor}.{version.EnginePatch}, ECS World/entity and digital input lifecycle).");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Project Forge managed/native ABI smoke test: FAIL: {exception.Message}");
            return 20;
        }
        finally
        {
            if (entity != 0 && world != 0 && engine != 0)
            {
                _ = ForgeNative.DestroyEntity(engine, world, entity);
            }
            if (world != 0 && engine != 0)
            {
                _ = ForgeNative.DestroyWorld(engine, world);
            }
            if (engine != 0)
            {
                _ = ForgeNative.Shutdown(engine);
            }
            if (invalidSpritePathPointer != IntPtr.Zero) Marshal.FreeHGlobal(invalidSpritePathPointer);
            if (spritePathOutputPointer != IntPtr.Zero) Marshal.FreeHGlobal(spritePathOutputPointer);
            if (spritePathPointer != IntPtr.Zero) Marshal.FreeHGlobal(spritePathPointer);
            if (outputUuidPointer != IntPtr.Zero) Marshal.FreeHGlobal(outputUuidPointer);
            if (entityUuidPointer != IntPtr.Zero) Marshal.FreeHGlobal(entityUuidPointer);
            if (rootPointer != IntPtr.Zero) Marshal.FreeHGlobal(rootPointer);
            if (projectRoot is not null && Directory.Exists(projectRoot))
            {
                Directory.Delete(projectRoot, recursive: true);
            }
        }
    }

    /// <summary>
    /// Confirms that a default build without the optional graphics backend reports FORGE_UNSUPPORTED.
    /// </summary>
    private static void CheckUnsupported(uint result, string operation)
    {
        if (result != 16)
        {
            throw new InvalidOperationException($"{operation} should return FORGE_UNSUPPORTED (16), got {result}: {ReadLastError()}");
        }
    }

    /// <summary>
    /// Throws a diagnostic exception when a native ABI operation does not return FORGE_OK.
    /// </summary>
    private static void CheckResult(uint result, string operation)
    {
        if (result != 0)
        {
            throw new InvalidOperationException($"{operation} failed ({result}): {ReadLastError()}");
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
/// Mirrors the native renderer surface structure without exposing backend-specific types.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeRenderSurface
{
    internal uint StructSize;
    internal uint Flags;
    internal IntPtr NativeDisplayHandle;
    internal IntPtr NativeWindowHandle;
    internal uint Width;
    internal uint Height;
    internal uint ClearColorRgba;
}

/// <summary>
/// Mirrors the fixed-width native World creation configuration.
/// </summary>
/// <summary>
/// Mirrors the fixed-width native forge.transform2d component structure.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiTransform2D
{
    internal uint StructSize;
    internal double PositionX;
    internal double PositionY;
    internal double RotationDegrees;
    internal double ScaleX;
    internal double ScaleY;
}

/// <summary>Fixed-width ABI 1.4 binding: action, normalized device, control.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeDigitalBinding
{
    internal uint ActionId;
    internal ushort Device;
    internal ushort Control;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ForgeWorldConfig
{
    internal uint StructSize;
    internal uint WorldKind;
    internal double FixedDeltaSeconds;
    internal uint MaxSubsteps;
    internal double TimeScale;
    internal uint Flags;
}

/// <summary>
/// Mirrors the fixed-width result returned by one native World update.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeUpdateResult
{
    internal uint StructSize;
    internal uint StepsExecuted;
    internal byte BacklogClamped;
    internal byte Reserved0;
    internal byte Reserved1;
    internal byte Reserved2;
    internal double InterpolationAlpha;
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

    /// <summary>Creates a renderer for a caller-owned native window surface.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_CreateRenderer")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint CreateRenderer(ulong engine, ref ForgeRenderSurface surface);

    /// <summary>Releases the renderer while retaining the Engine session.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_DestroyRenderer")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint DestroyRenderer(ulong engine);

    /// <summary>Resizes the native renderer surface.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_ResizeRenderer")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint ResizeRenderer(ulong engine, uint width, uint height);

    /// <summary>Queries the selected native renderer backend name.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetRendererBackend")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetRendererBackend(ulong engine, IntPtr buffer, uint capacityBytes, out uint requiredBytes);

    /// <summary>Begins a native render frame.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_BeginFrame")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint BeginFrame(ulong engine);

    /// <summary>Submits the selected World's native diagnostic frame.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_RenderFrame")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint RenderFrame(ulong engine, ulong world);

    /// <summary>Ends and presents the active native render frame.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_EndFrame")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint EndFrame(ulong engine);

    /// <summary>Creates a fixed-step ECS World.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_CreateWorld")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint CreateWorld(ulong engine, ref ForgeWorldConfig config, out ulong world);

    /// <summary>Destroys an ECS World.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_DestroyWorld")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint DestroyWorld(ulong engine, ulong world);

    /// <summary>Advances a World using its bounded fixed-step runner.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_UpdateWorld")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint UpdateWorld(ulong engine, ulong world, double frameDeltaSeconds, ref ForgeUpdateResult result);

    /// <summary>Replaces an entity's Transform2D component.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_SetEntityTransform2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint SetEntityTransform2D(ulong engine, ulong world, ulong entity, ref ForgeAbiTransform2D transform);

    /// <summary>Reads an entity's Transform2D component.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetEntityTransform2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetEntityTransform2D(ulong engine, ulong world, ulong entity, ref ForgeAbiTransform2D transform);

    /// <summary>Adds or replaces an entity's project-relative Sprite2D asset path.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_SetEntitySprite2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint SetEntitySprite2D(ulong engine, ulong world, ulong entity, IntPtr assetPathUtf8, uint assetPathLength);

    /// <summary>Copies an entity's Sprite2D asset path into a caller-provided buffer.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetEntitySprite2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetEntitySprite2D(ulong engine, ulong world, ulong entity, IntPtr buffer, uint capacity, out uint requiredBytes);

    /// <summary>Configures a single digital binding for the smoke probe.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_ConfigureDigitalInput")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint ConfigureDigitalInput(ulong engine, ulong world, ref ForgeDigitalBinding binding, uint count);

    /// <summary>Queues a game-window focus transition.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_QueueInputFocus")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint QueueInputFocus(ulong engine, ulong world, byte focused);

    /// <summary>Queues a normalized digital button transition.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_QueueInputButton")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint QueueInputButton(ulong engine, ulong world, ushort device, ushort control, byte down);

    /// <summary>Reads the published held/pressed/released action flags.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetDigitalAction")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetDigitalAction(ulong engine, ulong world, uint action, out uint flags);

    /// <summary>Pauses or resumes a World.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_SetWorldPaused")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint SetWorldPaused(ulong engine, ulong world, byte paused);

    /// <summary>Executes one fixed step while the World is paused.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_StepWorld")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint StepWorld(ulong engine, ulong world);

    /// <summary>Creates an ECS entity with a supplied UUID.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_CreateEntity")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint CreateEntity(ulong engine, ulong world, IntPtr entityUuidOrNull, out ulong entity);

    /// <summary>Destroys one ECS entity.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_DestroyEntity")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint DestroyEntity(ulong engine, ulong world, ulong entity);

    /// <summary>Retrieves an entity's stable UUID.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetEntityUuid")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetEntityUuid(ulong engine, ulong world, ulong entity, IntPtr outEntityUuid);
}
