using System.Runtime.InteropServices;

namespace ProjectForge.Gameplay;

/// <summary>Publish a complete sibling staging file without ever replacing the destination.</summary>
public static class AtomicFilePublication
{
    private const int AtCurrentDirectory = -100;
    private const uint RenameNoReplace = 1;

    /// <summary>Move a distinct, already validated and closed staging file to a new name in
    /// the same directory. The caller retains responsibility for path validation and failed
    /// staging cleanup. A platform or filesystem without atomic no-replace fails closed.</summary>
    public static void MoveNoReplace(string source, string destination)
    {
        source = Path.GetFullPath(source);
        destination = Path.GetFullPath(destination);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (source.Equals(destination, comparison) ||
            !string.Equals(Path.GetDirectoryName(source), Path.GetDirectoryName(destination), comparison))
            throw new IOException("Atomic publication requires distinct sibling paths.");
        if (OperatingSystem.IsWindows())
        {
            // .NET's Windows implementation invokes MoveFileExW without REPLACE_EXISTING
            // when overwrite is false, preserving its long-path support and error mapping.
            File.Move(source, destination, overwrite: false);
            return;
        }
        if (!OperatingSystem.IsLinux())
            throw new IOException("Atomic no-replace publication is unavailable on this platform.");
        try
        {
            // .NET 10's Unix File.Move(false) can check an absent destination and then
            // call ordinary rename, allowing two writers to succeed. Ask the filesystem
            // for the indivisible no-replace operation instead. Never fall back to rename.
            if (RenameAt2(AtCurrentDirectory, source, AtCurrentDirectory, destination, RenameNoReplace) == 0)
                return;
            int error = Marshal.GetLastPInvokeError();
            throw new IOException($"Atomic no-replace publication failed (errno {error}).");
        }
        catch (Exception error) when (error is EntryPointNotFoundException or DllNotFoundException)
        {
            throw new IOException("Atomic no-replace publication is unavailable on this system.", error);
        }
    }

    /// <summary>Linux same-filesystem rename with explicit destination-exclusion semantics.</summary>
    [DllImport("libc", EntryPoint = "renameat2", SetLastError = true)]
    private static extern int RenameAt2(int oldDirectory,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string oldPath, int newDirectory,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string newPath, uint flags);
}
