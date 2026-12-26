using System.Globalization;
using System.Runtime.InteropServices;

namespace ProjectForge.Editor;

/// <summary>Read-only operating-system CPU and physical memory counters; no external process or driver is started.</summary>
internal static partial class SystemResourceSampler
{
    internal readonly record struct CpuTime(ulong Total, ulong Idle);
    internal readonly record struct PhysicalMemory(ulong TotalBytes, ulong AvailableBytes)
    {
        internal int? UsedPercent => TotalBytes > 0 && AvailableBytes <= TotalBytes
            ? (int)Math.Clamp(Math.Round((TotalBytes - AvailableBytes) * 100.0 / TotalBytes), 0, 100) : null;
        internal int? UsedMiB => TotalBytes > 0 && AvailableBytes <= TotalBytes
            ? (int)Math.Min(int.MaxValue, (TotalBytes - AvailableBytes) / 1048576) : null;
    }
    internal readonly record struct Sample(CpuTime? Cpu, PhysicalMemory? Memory);

    /// <summary>Returns only available local metrics. Missing or unsupported counters remain unknown.</summary>
    internal static Sample Read()
    {
        CpuTime? cpu = null;
        PhysicalMemory? memory = null;
        if (OperatingSystem.IsWindows())
        {
            // GetSystemTimes sums across the calling processor group, not all groups on >64-CPU hosts.
            if (GetActiveProcessorCount(ushort.MaxValue) is > 0 and <= 64 &&
                GetSystemTimes(out var idle, out var kernel, out var user) != 0 &&
                kernel.Ticks <= ulong.MaxValue - user.Ticks && idle.Ticks <= kernel.Ticks)
                cpu = new(kernel.Ticks + user.Ticks, idle.Ticks);
            var info = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            if (GlobalMemoryStatusEx(ref info) != 0 && info.TotalPhysical > 0 && info.AvailablePhysical <= info.TotalPhysical)
                memory = new(info.TotalPhysical, info.AvailablePhysical);
        }
        else if (OperatingSystem.IsLinux())
        {
            try { cpu = ParseLinuxCpu(File.ReadLines("/proc/stat").FirstOrDefault()); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            try { memory = ParseLinuxMemory(File.ReadLines("/proc/meminfo")); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return new(cpu, memory);
    }

    /// <summary>Aggregate busy fraction from monotonic counters; reject resets or inconsistent samples.</summary>
    internal static int? CpuPercent(CpuTime previous, CpuTime current)
    {
        if (previous.Idle > previous.Total || current.Idle > current.Total ||
            current.Total <= previous.Total || current.Idle < previous.Idle) return null;
        ulong total = current.Total - previous.Total, idle = current.Idle - previous.Idle;
        return idle <= total ? (int)Math.Clamp(Math.Round((total - idle) * 100.0 / total), 0, 100) : null;
    }

    /// <summary>Linux aggregate cpu row, excluding duplicated guest columns. I/O wait is treated as idle.</summary>
    internal static CpuTime? ParseLinuxCpu(string? line)
    {
        if (line is null) return null;
        var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 9 || fields[0] != "cpu") return null;
        var values = new ulong[8];
        for (int i = 0; i < values.Length; i++)
            if (!ulong.TryParse(fields[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out values[i])) return null;
        try
        {
            ulong total = 0;
            foreach (ulong value in values) total = checked(total + value);
            return new(total, checked(values[3] + values[4]));
        }
        catch (OverflowException) { return null; }
    }

    /// <summary>MemAvailable accounts for reclaimable cache; do not substitute MemFree when unavailable.</summary>
    internal static PhysicalMemory? ParseLinuxMemory(IEnumerable<string> lines)
    {
        ulong? total = null, available = null;
        foreach (string line in lines)
        {
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 3 || fields[2] != "kB" || !ulong.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out ulong kib) ||
                kib > ulong.MaxValue / 1024) continue;
            if (fields[0] == "MemTotal:") total = kib * 1024;
            if (fields[0] == "MemAvailable:") available = kib * 1024;
            if (total.HasValue && available.HasValue) break;
        }
        return total is > 0 && available.HasValue && available.Value <= total.Value ? new(total.Value, available.Value) : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        internal uint Low, High;
        internal readonly ulong Ticks => ((ulong)High << 32) | Low;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        internal uint Length, MemoryLoad;
        internal ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [LibraryImport("kernel32.dll")]
    private static partial int GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);
    [LibraryImport("kernel32.dll")]
    private static partial uint GetActiveProcessorCount(ushort group);
    [LibraryImport("kernel32.dll")]
    private static partial int GlobalMemoryStatusEx(ref MemoryStatus status);
}
