using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ProjectForge.Editor;

/// <summary>Optional local NVIDIA driver telemetry. Never launches a command or loads a DLL from the project.</summary>
internal static class NvidiaResourceSampler
{
    internal readonly record struct Sample(bool Available, int? GpuPercent, int? VramUsedMiB);
    internal readonly record struct Memory(ulong Total, ulong Free, ulong Used);

    /// <summary>Validate independent NVML results; unsupported readings are not interpreted as zero.</summary>
    internal static Sample Normalize(uint? gpu, Memory? memory)
    {
        int? utilization = gpu is <= 100 ? (int)gpu.Value : null;
        int? used = memory is { Total: > 0 } m && m.Used <= m.Total && m.Free <= m.Total
            ? (int)Math.Min(int.MaxValue, m.Used / 1048576) : null;
        return new(utilization.HasValue || used.HasValue, utilization, used);
    }

    /// <summary>Query NVIDIA device index 0 via driver-installed NVML; the renderer may use a different adapter.</summary>
    internal static Sample Read()
    {
        if (!OperatingSystem.IsWindows()) return default;
        IntPtr library = IntPtr.Zero;
        Shutdown? shutdown = null;
        bool initialized = false;
        try
        {
            // DCH drivers install to System32; standard drivers use Program Files/NVIDIA Corporation/NVSMI.
            string system = Path.Combine(Environment.SystemDirectory, "nvml.dll");
            string standard = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvml.dll");
            if (!(Path.IsPathFullyQualified(system) && NativeLibrary.TryLoad(system, out library)) &&
                !(Path.IsPathFullyQualified(standard) && NativeLibrary.TryLoad(standard, out library))) return default;
            if (!TryExport<Initialize>(library, "nvmlInit_v2", out var initialize) ||
                !TryExport<Shutdown>(library, "nvmlShutdown", out shutdown) ||
                !TryExport<DeviceCount>(library, "nvmlDeviceGetCount_v2", out var count) ||
                !TryExport<DeviceByIndex>(library, "nvmlDeviceGetHandleByIndex_v2", out var device)) return default;
            if (initialize!() != 0) return default;
            initialized = true;
            if (count!(out uint devices) != 0 || devices == 0 || device!(0, out var gpu) != 0 || gpu == IntPtr.Zero) return default;
            uint? usage = null;
            Memory? memory = null;
            if (TryExport<UtilizationQuery>(library, "nvmlDeviceGetUtilizationRates", out var usageQuery) && usageQuery!(gpu, out var rates) == 0)
                usage = rates.Gpu;
            if (TryExport<MemoryQuery>(library, "nvmlDeviceGetMemoryInfo", out var memoryQuery) && memoryQuery!(gpu, out var info) == 0)
                memory = new(info.Total, info.Free, info.Used);
            return Normalize(usage, memory) with { Available = true };
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or UnauthorizedAccessException or ArgumentException)
        {
            return default;
        }
        finally
        {
            if (initialized) shutdown!();
            if (library != IntPtr.Zero) NativeLibrary.Free(library);
        }
    }

    /// <summary>Resolve only the explicit NVML API exports from the selected driver library.</summary>
    private static bool TryExport<T>(IntPtr library, string name, out T? function) where T : Delegate
    {
        function = NativeLibrary.TryGetExport(library, name, out var address) ? Marshal.GetDelegateForFunctionPointer<T>(address) : null;
        return function is not null;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Utilization { internal uint Gpu, Memory; }
    [StructLayout(LayoutKind.Sequential)] private struct MemoryInfo { internal ulong Total, Free, Used; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Initialize();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Shutdown();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DeviceCount(out uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DeviceByIndex(uint index, out IntPtr device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int UtilizationQuery(IntPtr device, out Utilization utilization);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int MemoryQuery(IntPtr device, out MemoryInfo memory);
}

/// <summary>Nonblocking preview-side polling: at most one NVML request, at most once per second, no stale samples after pause.</summary>
internal sealed class AsyncGpuResourceSampler(Func<NvidiaResourceSampler.Sample>? reader = null)
{
    private readonly Func<NvidiaResourceSampler.Sample> _reader = reader ?? NvidiaResourceSampler.Read;
    private Task<(long Generation, NvidiaResourceSampler.Sample Sample)>? _pending;
    private NvidiaResourceSampler.Sample _latest;
    private long _generation, _pendingGeneration, _lastStarted, _lastCompleted;
    private bool _unavailable;

    /// <summary>Consume finished work and queue an independent native read without waiting on the UI thread.</summary>
    internal NvidiaResourceSampler.Sample Poll()
    {
        if (_pending is { IsCompleted: true } completed)
        {
            _pending = null;
            if (completed.IsCompletedSuccessfully && completed.Result.Generation == _generation)
            {
                _latest = completed.Result.Sample;
                _lastCompleted = Stopwatch.GetTimestamp();
                _unavailable = !_latest.Available;
            }
            else if (completed.IsFaulted)
            {
                _ = completed.Exception; // Observe failure without retaining a faulted task or stale value.
                if (_pendingGeneration == _generation)
                {
                    _latest = default;
                    _unavailable = true;
                }
            }
        }
        long now = Stopwatch.GetTimestamp();
        if (_lastCompleted != 0 && Stopwatch.GetElapsedTime(_lastCompleted, now).TotalSeconds > 3)
            _latest = default; // Do not display an old reading when the driver has stopped responding.
        if (!_unavailable && _pending is null && (_lastStarted == 0 || Stopwatch.GetElapsedTime(_lastStarted, now).TotalSeconds >= 1))
        {
            long generation = _generation;
            _pendingGeneration = generation;
            _lastStarted = now;
            _pending = Task.Run(() => (generation, _reader()));
        }
        return _latest;
    }

    /// <summary>Forget samples immediately. In-flight native work owns its resources, so never block or unload it from the UI.</summary>
    internal void Reset()
    {
        _generation++;
        _latest = default;
        _unavailable = false;
        _lastStarted = _lastCompleted = 0;
    }
}
