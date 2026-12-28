using System.Diagnostics;
using System.Text;

namespace SimpleBehav.SpecGen;

/// <summary>Git queries used to compare the working tree with the default branch.</summary>
public sealed class GitWorkspace
{
    public GitWorkspace(string repoRoot) => RepoRoot = Path.GetFullPath(repoRoot);

    public string RepoRoot { get; }

    public static GitWorkspace Find(string start)
    {
        var dir = new DirectoryInfo(Path.GetFullPath(start));
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, ".git")) || File.Exists(Path.Combine(dir.FullName, ".git")))
                return new GitWorkspace(dir.FullName);
            dir = dir.Parent;
        }
        throw new InvalidOperationException($"No git repository found from {start}.");
    }

    public string Head() => Run("rev-parse", "HEAD").Trim();

    public string ResolveBase(string? requested)
    {
        if (!string.IsNullOrWhiteSpace(requested))
        {
            if (Exists(requested)) return requested;
            throw new InvalidOperationException($"Base ref not found: {requested}");
        }

        var originHead = TryRun("symbolic-ref", "--quiet", "refs/remotes/origin/HEAD");
        if (originHead is not null)
        {
            var trimmed = originHead.Trim();
            const string prefix = "refs/remotes/";
            if (trimmed.StartsWith(prefix, StringComparison.Ordinal))
                trimmed = trimmed[prefix.Length..];
            if (Exists(trimmed)) return trimmed;
        }

        foreach (var candidate in new[] { "origin/main", "origin/master", "main", "master" })
        {
            if (Exists(candidate)) return candidate;
        }

        throw new InvalidOperationException("Could not resolve the default branch. Pass --base <ref>.");
    }

    public string MergeBase(string baseRef)
    {
        var mergeBase = TryRun("merge-base", baseRef, "HEAD");
        return mergeBase?.Trim() ?? Run("rev-parse", baseRef).Trim();
    }

    /// <summary>
    /// Diff from <paramref name="mergeBase"/> to the working tree, plus untracked files as fully added.
    /// </summary>
    public IReadOnlyList<ChangedFile> ChangedFiles(string mergeBase)
    {
        var diff = Run(
            "-c", "core.quotepath=false",
            "diff", "--unified=0", "--no-color", "--no-ext-diff", "--find-renames",
            "--diff-filter=ACMR", mergeBase);
        var files = UnifiedDiff.Parse(diff).ToDictionary(f => f.Path, f => f, StringComparer.Ordinal);

        foreach (var untracked in UntrackedFiles())
        {
            if (files.ContainsKey(untracked)) continue;
            files[untracked] = new ChangedFile(untracked, AllLines(untracked));
        }

        return files.Values.OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
    }

    public IReadOnlyList<string> ReadLines(string repoRelativePath)
    {
        var full = Path.Combine(RepoRoot, repoRelativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full)) return [];
        return File.ReadAllLines(full);
    }

    private IEnumerable<string> UntrackedFiles()
    {
        var output = Run("ls-files", "--others", "--exclude-standard", "-z");
        if (output.Length == 0) yield break;
        foreach (var path in output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var normalized = CoveragePaths.Normalize(path);
            if (normalized.Length == 0 || IsGenerated(normalized) || IsBinary(normalized)) continue;
            yield return normalized;
        }
    }

    private IReadOnlyList<int> AllLines(string repoRelativePath)
    {
        var lines = ReadLines(repoRelativePath);
        return Enumerable.Range(1, lines.Count).ToList();
    }

    private bool IsBinary(string repoRelativePath)
    {
        var full = Path.Combine(RepoRoot, repoRelativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full)) return true;
        try
        {
            using var stream = File.OpenRead(full);
            Span<byte> buffer = stackalloc byte[8000];
            var read = stream.Read(buffer);
            return buffer[..read].Contains((byte)0);
        }
        catch (IOException)
        {
            return true;
        }
    }

    private static bool IsGenerated(string relative)
    {
        var parts = relative.Split('/');
        if (parts.Length > 1 && parts[0] == "build" && parts[1] == "out") return true;
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part is "bin" or "obj" or "node_modules" or "dist" or ".gradle" or ".kotlin" or "TestResults" or "coverage-report" or "coverage-in")
                return true;
            // Gradle writes a build/ directory beside each project. The repository build folder is source.
            if (part == "build" && i > 0) return true;
        }
        return false;
    }

    private bool Exists(string gitRef) => TryRun("rev-parse", "--verify", "--quiet", gitRef + "^{commit}") is not null;

    private string Run(params string[] args) =>
        TryRun(args) ?? throw new InvalidOperationException($"git {string.Join(' ', args)} failed.");

    private string? TryRun(params string[] args)
    {
        var start = new ProcessStartInfo
        {
            FileName = "git",
            WorkingDirectory = RepoRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Failed to start git.");
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) return null;
        return stdout.Length > 0 ? stdout : stderr.Length == 0 ? "" : stdout;
    }
}
