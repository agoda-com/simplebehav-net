namespace SimpleBehav.SpecGen;

/// <summary>Loads Cobertura XML and LCOV reports from a file or a directory tree.</summary>
public static class CoverageLoader
{
    public static CoverageIndex Load(string path)
    {
        if (File.Exists(path)) return LoadFile(path);
        if (Directory.Exists(path)) return LoadDirectory(path);
        throw new FileNotFoundException($"Coverage report not found: {path}", path);
    }

    public static CoverageIndex LoadFile(string path)
    {
        var text = File.ReadAllText(path);
        if (LooksLikeCobertura(path, text)) return CoberturaParser.Parse(text);
        if (LooksLikeLcov(path, text)) return LcovParser.Parse(text);
        throw new InvalidDataException($"Unrecognised coverage format: {path}. Use Cobertura XML or LCOV.");
    }

    public static CoverageIndex LoadDirectory(string directory)
    {
        var files = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(IsCoverageReport)
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();
        if (files.Count == 0)
            throw new FileNotFoundException($"No Cobertura or LCOV reports under {directory}.");

        var index = new CoverageIndex();
        foreach (var file in files)
            index.Merge(LoadFile(file));
        return index;
    }

    public static bool IsCoverageReport(string path)
    {
        var name = Path.GetFileName(path);
        if (name.Equals("lcov.info", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.EndsWith(".lcov", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.EndsWith(".cobertura.xml", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Equals("cobertura.xml", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Equals("coverage.xml", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static bool LooksLikeCobertura(string path, string text) =>
        path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
        || text.Contains("<coverage", StringComparison.OrdinalIgnoreCase);

    private static bool LooksLikeLcov(string path, string text) =>
        path.EndsWith(".info", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".lcov", StringComparison.OrdinalIgnoreCase)
        || text.Contains("\nSF:", StringComparison.Ordinal)
        || text.StartsWith("SF:", StringComparison.Ordinal)
        || text.Contains("\nDA:", StringComparison.Ordinal);
}
