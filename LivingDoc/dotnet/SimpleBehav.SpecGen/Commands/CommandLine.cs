namespace SimpleBehav.SpecGen.Commands;

internal static class CommandLine
{
    public static void PrintUsage()
    {
        Console.Error.WriteLine("Usage:");
        Console.Error.WriteLine("  simplebehav-gen <TestFile.cs|.kt|.ts> --out <dir>   # test source → markdown doc");
        Console.Error.WriteLine("  simplebehav-gen --from-spec <spec.md> --out <dir>   # structured spec md → stubs");
        Console.Error.WriteLine("  simplebehav-gen --livingdoc <testsDir> --out <dir> [--reports <relPath>]");
        Console.Error.WriteLine("                          [--results <artifactsDir>] [--baseline <suite.json>]");
        Console.Error.WriteLine("                          [--confluence [--confluence-dry-run] [--confluence-space <key>] [--confluence-name <name>]");
        Console.Error.WriteLine("                           [--confluence-scope main|mr-<iid>] [--confluence-parent-id <id>] [--confluence-prune]");
        Console.Error.WriteLine("                           [--reports-url <https://…>]]");
        Console.Error.WriteLine("                                                      # all tests → living doc site (HTML), optionally → Confluence");
        Console.Error.WriteLine("                          Confluence credentials: CONFLUENCE_BASE_URL, CONFLUENCE_USER, CONFLUENCE_TOKEN (environment only)");
        Console.Error.WriteLine("  simplebehav-gen --patch-coverage --out <dir> [--coverage <file-or-dir>]");
        Console.Error.WriteLine("                          [--base <ref>] [--repo <dir>] [--fail-under <percent>]");
        Console.Error.WriteLine("                                                      # Cobertura, LCOV, or JaCoCo vs git diff to the default branch");
    }

    /// <summary>Resolves a command from argv, or null with an error message when parsing fails.</summary>
    public static ICommand? TryParse(string[] args, out string? error)
    {
        error = null;

        if (args.Length == 0)
        {
            error = null; // caller prints usage
            return null;
        }

        var outDir = Option(args, "--out");
        if (outDir is null)
        {
            error = args[0] is "--livingdoc" or "--from-spec" or "--patch-coverage" || args.Length >= 2
                ? "Missing --out <dir>"
                : null;
            return null;
        }

        if (args[0] == "--patch-coverage")
        {
            return new PatchCoverageCommand(
                outDir: outDir,
                coverage: Option(args, "--coverage"),
                baseRef: Option(args, "--base"),
                repo: Option(args, "--repo"),
                failUnder: Option(args, "--fail-under"));
        }

        if (args.Length < 2)
        {
            error = null; // caller prints usage
            return null;
        }

        return args[0] switch
        {
            "--livingdoc" => new LivingDocCommand(
                testsDir: args[1],
                outDir: outDir,
                reports: Option(args, "--reports"),
                results: Option(args, "--results"),
                baseline: Option(args, "--baseline"),
                args: args),
            "--from-spec" => new FromSpecCommand(args[1], outDir),
            _ => new GenerateDocCommand(args[0], outDir),
        };
    }

    public static string? Option(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i < args.Length - 1 ? args[i + 1] : null;
    }
}
