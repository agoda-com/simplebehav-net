namespace SimpleBehav.SpecGen;

/// <summary>Loads Cobertura XML, LCOV, and JaCoCo reports from a file or a directory tree.</summary>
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
        if (LooksLikeJacoco(path, text)) return JacocoParser.Parse(text);
        if (LooksLikeLcov(path, text)) return LcovParser.Parse(text);
        throw new InvalidDataException($"Unrecognised coverage format: {path}. Use Cobertura XML, LCOV, or JaCoCo XML.");
    }

    public static CoverageIndex LoadDirectory(string directory)
    {
        var files = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(IsCoverageReport)
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();
        if (files.Count == 0)
            throw new FileNotFoundException($"No Cobertura, LCOV, or JaCoCo reports under {directory}.");

        var index = new CoverageIndex();
        foreach (var file in files)
            index.Merge(LoadFile(file));
        return index;
    }

    public static bool IsCoverageReport(string path)
    {
        var name = Path.GetFileName(path);
        if (name.EndsWith("lcov.info", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.EndsWith(".lcov", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.EndsWith(".cobertura.xml", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Equals("cobertura.xml", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Equals("coverage.xml", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Equals("jacoco.xml", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Equals("report.xml", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.EndsWith(".jacoco.xml", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static bool LooksLikeCobertura(string path, string text) =>
        text.Contains("<coverage", StringComparison.OrdinalIgnoreCase)
        && !text.Contains("<sourcefile", StringComparison.OrdinalIgnoreCase);

    private static bool LooksLikeJacoco(string path, string text) =>
        text.Contains("<report", StringComparison.OrdinalIgnoreCase)
        && text.Contains("<sourcefile", StringComparison.OrdinalIgnoreCase);

    private static bool LooksLikeLcov(string path, string text) =>
        path.EndsWith(".info", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".lcov", StringComparison.OrdinalIgnoreCase)
        || text.Contains("\nSF:", StringComparison.Ordinal)
        || text.StartsWith("SF:", StringComparison.Ordinal)
        || text.Contains("\nDA:", StringComparison.Ordinal);
}
