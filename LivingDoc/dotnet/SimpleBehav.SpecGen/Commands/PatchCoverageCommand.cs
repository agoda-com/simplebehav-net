namespace SimpleBehav.SpecGen.Commands;

internal sealed class PatchCoverageCommand(
    string outDir,
    string? coverage,
    string? baseRef,
    string? repo,
    string? failUnder) : ICommand
{
    public async Task<int> ExecuteAsync()
    {
        var start = repo ?? Directory.GetCurrentDirectory();
        GitWorkspace git;
        try
        {
            git = GitWorkspace.Find(start);
        }
        catch (InvalidOperationException e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }

        var coveragePath = coverage ?? DefaultCoveragePath(git.RepoRoot);
        if (coveragePath is null)
        {
            Console.Error.WriteLine("Missing --coverage <file-or-dir>. Pass a Cobertura XML, LCOV file, or a directory of reports.");
            return 1;
        }
        if (!Path.IsPathRooted(coveragePath))
            coveragePath = Path.GetFullPath(coveragePath);

        double? threshold = null;
        if (failUnder is not null)
        {
            if (!double.TryParse(failUnder, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
                || parsed < 0 || parsed > 100)
            {
                Console.Error.WriteLine("--fail-under must be a percentage between 0 and 100.");
                return 1;
            }
            threshold = parsed;
        }

        PatchCoverageReport report;
        try
        {
            report = PatchCoverage.Analyze(git.RepoRoot, coveragePath, baseRef);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }

        await PatchCoverageEmitter.EmitAsync(report, outDir);
        Console.WriteLine(PatchCoverage.FormatStatus(report));
        Console.WriteLine($"Wrote {Path.Combine(outDir, "index.html")} and patch-coverage.json");

        foreach (var file in report.Files.Where(f => f.Uncovered > 0))
        {
            var missed = string.Join(", ", file.Lines.Where(l => l.Status == PatchStatus.Uncovered).Select(l => l.Number));
            Console.WriteLine($"  uncovered {file.Path}: {missed}");
        }

        if (threshold is { } min && report.Summary.Percent is { } percent && percent < min)
        {
            Console.Error.WriteLine($"Patch coverage {percent:0.##}% is below --fail-under {min:0.##}%.");
            return 4;
        }

        return 0;
    }

    private static string? DefaultCoveragePath(string repoRoot)
    {
        foreach (var candidate in new[] { "TestResults", "coverage", "artifacts" })
        {
            var path = Path.Combine(repoRoot, candidate);
            if (!Directory.Exists(path)) continue;
            try
            {
                CoverageLoader.LoadDirectory(path);
                return path;
            }
            catch (FileNotFoundException)
            {
                // Keep looking.
            }
        }
        return null;
    }
}
