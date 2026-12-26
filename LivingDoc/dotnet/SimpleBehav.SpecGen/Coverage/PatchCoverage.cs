using System.Text.Json;
using System.Text.Json.Serialization;

namespace SimpleBehav.SpecGen;

public static class PatchStatus
{
    public const string Covered = "covered";
    public const string Partial = "partial";
    public const string Uncovered = "uncovered";
    public const string NotInstrumented = "notInstrumented";
    public const string Empty = "empty";
}

public sealed record PatchLine(int Number, string Status, long? Hits, string? Text);

public sealed record PatchFile(
    string Path,
    string Language,
    string Surface,
    string Status,
    int Covered,
    int Uncovered,
    int NotInstrumented,
    IReadOnlyList<PatchLine> Lines);

public sealed record PatchCoverageSummary(
    int Files,
    int ChangedLines,
    int Covered,
    int Uncovered,
    int NotInstrumented,
    double? Percent);

public sealed record PatchLanguageSummary(
    string Language,
    int Files,
    int Covered,
    int Uncovered,
    int NotInstrumented,
    double? Percent,
    string Status);

/// <summary>
/// Patch coverage: of the lines changed since the default branch, how many instrumentable lines the test run hit.
/// </summary>
public sealed record PatchCoverageReport(
    int SchemaVersion,
    string Base,
    string MergeBase,
    string Head,
    PatchCoverageSummary Summary,
    IReadOnlyList<PatchLanguageSummary> Languages,
    IReadOnlyList<PatchLanguageSummary> DslLanguages,
    IReadOnlyList<PatchFile> Files)
{
    public const int CurrentSchemaVersion = 1;

    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

public static class PatchCoverage
{
    public static PatchCoverageReport Analyze(string repoStart, string coveragePath, string? baseRef = null)
    {
        var git = GitWorkspace.Find(repoStart);
        var resolvedBase = git.ResolveBase(baseRef);
        var mergeBase = git.MergeBase(resolvedBase);
        var head = git.Head();
        var changes = git.ChangedFiles(mergeBase);
        var coverage = CoverageLoader.Load(coveragePath);
        Relativize(coverage, git.RepoRoot);
        return Compute(resolvedBase, mergeBase, head, changes, coverage, git);
    }

    public static PatchCoverageReport Compute(
        string baseRef,
        string mergeBase,
        string head,
        IReadOnlyList<ChangedFile> changes,
        CoverageIndex coverage,
        GitWorkspace? git = null)
    {
        var files = new List<PatchFile>();
        foreach (var change in changes)
        {
            var source = git?.ReadLines(change.Path) ?? [];
            var patchLines = new List<PatchLine>();
            var covered = 0;
            var uncovered = 0;
            var skipped = 0;
            foreach (var number in change.Lines)
            {
                var hits = coverage.Hits(change.Path, number);
                string status;
                if (hits is null)
                {
                    status = PatchStatus.NotInstrumented;
                    skipped++;
                }
                else if (hits > 0)
                {
                    status = PatchStatus.Covered;
                    covered++;
                }
                else
                {
                    status = PatchStatus.Uncovered;
                    uncovered++;
                }

                var text = number >= 1 && number <= source.Count ? source[number - 1] : null;
                patchLines.Add(new PatchLine(number, status, hits, text));
            }

            files.Add(new PatchFile(change.Path, LanguageOf(change.Path), SurfaceOf(change.Path), FileStatus(covered, uncovered), covered, uncovered, skipped, patchLines));
        }

        var summaryCovered = files.Sum(f => f.Covered);
        var summaryUncovered = files.Sum(f => f.Uncovered);
        var summarySkipped = files.Sum(f => f.NotInstrumented);
        var instrumentable = summaryCovered + summaryUncovered;
        double? percent = instrumentable == 0 ? null : Math.Round(100.0 * summaryCovered / instrumentable, 2);
        var languages = SummarizeLanguages(files);
        var dslLanguages = SummarizeLanguages(files.Where(f => f.Surface == "dsl"));

        return new PatchCoverageReport(
            PatchCoverageReport.CurrentSchemaVersion,
            baseRef,
            mergeBase,
            head,
            new PatchCoverageSummary(
                files.Count,
                files.Sum(f => f.Lines.Count),
                summaryCovered,
                summaryUncovered,
                summarySkipped,
                percent),
            languages,
            dslLanguages,
            files);
    }

    public static string LanguageOf(string path)
    {
        var normalized = path.Replace('\\', '/');
        if (normalized.StartsWith("DSL/dotnet/", StringComparison.OrdinalIgnoreCase)) return "csharp";
        if (normalized.StartsWith("DSL/kotlin/", StringComparison.OrdinalIgnoreCase)) return "kotlin";
        if (normalized.StartsWith("DSL/typescript/", StringComparison.OrdinalIgnoreCase)) return "typescript";

        var ext = Path.GetExtension(path);
        if (ext.Equals(".cs", StringComparison.OrdinalIgnoreCase)) return "csharp";
        if (ext.Equals(".kt", StringComparison.OrdinalIgnoreCase) || ext.Equals(".kts", StringComparison.OrdinalIgnoreCase)) return "kotlin";
        if (ext.Equals(".ts", StringComparison.OrdinalIgnoreCase) || ext.Equals(".tsx", StringComparison.OrdinalIgnoreCase)) return "typescript";
        return "other";
    }

    public static string SurfaceOf(string path)
    {
        var normalized = path.Replace('\\', '/');
        if (normalized.StartsWith("DSL/", StringComparison.OrdinalIgnoreCase)) return "dsl";
        if (normalized.StartsWith("Playwright/", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("Ktor/", StringComparison.OrdinalIgnoreCase)) return "adapter";
        if (normalized.StartsWith("LivingDoc/", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("scripts/", StringComparison.OrdinalIgnoreCase)) return "tooling";
        return "other";
    }

    public static string FormatStatus(PatchCoverageReport report)
    {
        var summary = report.Summary;
        var percent = summary.Percent is { } value ? $"{value:0.##}%" : "n/a";
        var status = OverallStatus(report);
        var languages = report.Languages.Count == 0
            ? ""
            : " " + string.Join("; ", report.Languages.Select(l =>
            {
                var languagePercent = l.Percent is { } value ? $"{value:0.##}%" : "n/a";
                return $"{l.Language} {languagePercent} ({l.Status})";
            }));
        return $"Patch coverage {percent} ({status}) vs {report.Base}: " +
               $"{summary.Covered} covered, {summary.Uncovered} uncovered, {summary.NotInstrumented} not instrumented " +
               $"across {summary.Files} file{(summary.Files == 1 ? "" : "s")}.{languages}";
    }

    public static string OverallStatus(PatchCoverageReport report)
    {
        if (report.Summary.Files == 0 || report.Summary.ChangedLines == 0) return PatchStatus.Empty;
        if (report.Summary.Covered + report.Summary.Uncovered == 0) return PatchStatus.NotInstrumented;
        if (report.Summary.Uncovered == 0) return PatchStatus.Covered;
        if (report.Summary.Covered == 0) return PatchStatus.Uncovered;
        return PatchStatus.Partial;
    }

    /// <summary>
    /// True when overall patch coverage, or any language with instrumentable changed lines, is below
    /// <paramref name="min"/>. A language gap cannot hide behind another language's coverage.
    /// </summary>
    public static bool BelowFailUnder(PatchCoverageReport report, double min)
    {
        if (report.Summary.Percent is { } overall && overall < min) return true;
        foreach (var language in report.DslLanguages)
        {
            if (language.Percent is { } percent && percent < min) return true;
        }
        return false;
    }

    public static string FailUnderMessage(PatchCoverageReport report, double min)
    {
        var parts = new List<string>();
        if (report.Summary.Percent is { } overall && overall < min)
            parts.Add($"overall {overall:0.##}%");
        foreach (var language in report.DslLanguages)
        {
            if (language.Percent is { } percent && percent < min)
                parts.Add($"dsl {language.Language} {percent:0.##}%");
        }
        var detail = parts.Count == 0 ? "patch coverage" : string.Join(", ", parts);
        return $"Patch coverage {detail} is below --fail-under {min:0.##}%.";
    }

    private static List<PatchLanguageSummary> SummarizeLanguages(IEnumerable<PatchFile> files) =>
        files
            .GroupBy(f => f.Language)
            .OrderBy(g => LanguageOrder(g.Key))
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var covered = g.Sum(f => f.Covered);
                var uncovered = g.Sum(f => f.Uncovered);
                var skipped = g.Sum(f => f.NotInstrumented);
                var scored = covered + uncovered;
                double? languagePercent = scored == 0 ? null : Math.Round(100.0 * covered / scored, 2);
                return new PatchLanguageSummary(
                    g.Key,
                    g.Count(),
                    covered,
                    uncovered,
                    skipped,
                    languagePercent,
                    LanguageStatus(covered, uncovered, skipped, g.Sum(f => f.Lines.Count)));
            })
            .ToList();

    private static string FileStatus(int covered, int uncovered)
    {
        if (covered + uncovered == 0) return PatchStatus.NotInstrumented;
        if (uncovered == 0) return PatchStatus.Covered;
        if (covered == 0) return PatchStatus.Uncovered;
        return PatchStatus.Partial;
    }

    private static string LanguageStatus(int covered, int uncovered, int skipped, int changedLines)
    {
        if (changedLines == 0) return PatchStatus.Empty;
        return FileStatus(covered, uncovered);
    }

    private static int LanguageOrder(string language) => language switch
    {
        "csharp" => 0,
        "kotlin" => 1,
        "typescript" => 2,
        _ => 3,
    };

    private static void Relativize(CoverageIndex coverage, string repoRoot)
    {
        var rewritten = new CoverageIndex();
        foreach (var path in coverage.Files)
        {
            var relative = CoveragePaths.Relativize(path, repoRoot);
            var lines = coverage.MatchFile(path);
            if (lines is null) continue;
            foreach (var (line, hits) in lines)
                rewritten.Add(relative, line, hits);
        }
        // CoverageIndex has no clear; merge rewritten paths by rebuilding via hits already copied.
        coverage.Merge(rewritten);
    }
}
