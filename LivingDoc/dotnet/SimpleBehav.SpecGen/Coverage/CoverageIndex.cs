namespace SimpleBehav.SpecGen;

/// <summary>Line hits merged from one or more Cobertura, LCOV, or JaCoCo reports.</summary>
public sealed class CoverageIndex
{
    private readonly Dictionary<string, Dictionary<int, long>> _files = new(StringComparer.Ordinal);

    public IReadOnlyCollection<string> Files => _files.Keys;

    public void Add(string path, int line, long hits)
    {
        if (line <= 0) return;
        var key = CoveragePaths.Normalize(path);
        if (key.Length == 0) return;
        if (!_files.TryGetValue(key, out var lines))
        {
            lines = [];
            _files[key] = lines;
        }
        lines[line] = lines.TryGetValue(line, out var existing) ? Math.Max(existing, hits) : hits;
    }

    public void Merge(CoverageIndex other)
    {
        foreach (var (path, lines) in other._files)
        {
            foreach (var (line, hits) in lines)
                Add(path, line, hits);
        }
    }

    /// <summary>
    /// Hits for <paramref name="repoRelativePath"/> at <paramref name="line"/>, or null when the line
    /// is absent from every report (not instrumentable).
    /// </summary>
    public long? Hits(string repoRelativePath, int line)
    {
        var match = MatchFile(repoRelativePath);
        if (match is null) return null;
        return match.TryGetValue(line, out var hits) ? hits : null;
    }

    internal Dictionary<int, long>? MatchFile(string repoRelativePath)
    {
        var wanted = CoveragePaths.Normalize(repoRelativePath);
        Dictionary<int, long>? found = null;
        foreach (var (path, lines) in _files)
        {
            if (!CoveragePaths.SameFile(path, wanted)) continue;
            found = found is null ? new Dictionary<int, long>(lines) : MergeLines(found, lines);
        }
        return found;
    }

    private static Dictionary<int, long> MergeLines(Dictionary<int, long> a, Dictionary<int, long> b)
    {
        var merged = new Dictionary<int, long>(a);
        foreach (var (line, hits) in b)
            merged[line] = merged.TryGetValue(line, out var existing) ? Math.Max(existing, hits) : hits;
        return merged;
    }
}

internal static class CoveragePaths
{
    public static string Normalize(string path)
    {
        var trimmed = path.Trim().Replace('\\', '/');
        while (trimmed.StartsWith("./", StringComparison.Ordinal))
            trimmed = trimmed[2..];
        return trimmed.TrimEnd('/');
    }

    public static string Relativize(string path, string repoRoot)
    {
        var normalized = Normalize(path);
        var root = Normalize(Path.GetFullPath(repoRoot));
        if (normalized.StartsWith(root + "/", StringComparison.Ordinal))
            return normalized[(root.Length + 1)..];
        if (string.Equals(normalized, root, StringComparison.Ordinal))
            return "";
        try
        {
            if (Path.IsPathRooted(path))
            {
                var full = Normalize(Path.GetFullPath(path));
                if (full.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
                    return full[(root.Length + 1)..];
            }
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // Keep the original coverage path when it cannot be resolved on this machine.
        }
        return normalized;
    }

    public static bool SameFile(string coveragePath, string repoRelativePath)
    {
        if (string.Equals(coveragePath, repoRelativePath, StringComparison.Ordinal)) return true;
        return coveragePath.EndsWith("/" + repoRelativePath, StringComparison.Ordinal)
            || repoRelativePath.EndsWith("/" + coveragePath, StringComparison.Ordinal);
    }
}
