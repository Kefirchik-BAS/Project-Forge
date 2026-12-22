namespace Forge.BuildProbe;

/// <summary>
/// Provides a dependency-free check that the pinned .NET SDK can compile and execute managed code.
/// This tool is build infrastructure only; it is not part of the engine runtime.
/// </summary>
internal static class Program
{
    /// <summary>
    /// Runs the managed build probe or its self-test mode.
    /// </summary>
    /// <param name="args">Command-line arguments; <c>--self-test</c> enables the CI assertion.</param>
    /// <returns>Zero on success, or a stable non-zero code when the runtime is too old.</returns>
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--self-test")
        {
            return RunSelfTest();
        }

        if (args.Length == 1 && args[0] == "--interop-self-test")
        {
            return NativeInteropSmoke.Run();
        }

        Console.WriteLine($"Project Forge managed build probe (.NET {Environment.Version})");
        return 0;
    }

    /// <summary>
    /// Confirms that the managed process is running on the .NET 10 target line.
    /// </summary>
    /// <returns>Zero when the runtime major version is 10 or newer; otherwise 10.</returns>
    private static int RunSelfTest()
    {
        if (Environment.Version.Major < 10)
        {
            Console.Error.WriteLine(
                $"Expected .NET 10 or newer, found {Environment.Version}.");
            return 10;
        }

        Console.WriteLine("Project Forge managed build smoke test: PASS");
        return 0;
    }
}
