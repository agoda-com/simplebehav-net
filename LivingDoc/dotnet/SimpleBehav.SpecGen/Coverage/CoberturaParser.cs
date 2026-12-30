using System.Globalization;
using System.Xml.Linq;

namespace SimpleBehav.SpecGen;

/// <summary>Reads Cobertura XML line coverage (<c>coverage.cobertura.xml</c> and compatible reports).</summary>
public static class CoberturaParser
{
    public static CoverageIndex Parse(string xml) => Parse(XDocument.Parse(xml));

    public static CoverageIndex Parse(XDocument document)
    {
        var index = new CoverageIndex();
        var root = document.Root ?? throw new InvalidDataException("Cobertura report has no root element.");
        if (!string.Equals(root.Name.LocalName, "coverage", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Cobertura report root must be <coverage>.");

        var sources = root.Element("sources")?.Elements("source")
            .Select(e => e.Value.Trim())
            .Where(s => s.Length > 0)
            .ToList() ?? [];

        foreach (var cls in root.Descendants("class"))
        {
            var filename = (string?)cls.Attribute("filename");
            if (string.IsNullOrWhiteSpace(filename)) continue;
            var path = Resolve(filename, sources);
            foreach (var line in cls.Elements("lines").Elements("line"))
            {
                if (!int.TryParse((string?)line.Attribute("number"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                    continue;
                var hits = 0L;
                long.TryParse((string?)line.Attribute("hits"), NumberStyles.Integer, CultureInfo.InvariantCulture, out hits);
                index.Add(path, number, hits);
            }
        }

        return index;
    }

    public static CoverageIndex ParseFile(string path) => Parse(File.ReadAllText(path));

    private static string Resolve(string filename, IReadOnlyList<string> sources)
    {
        if (Path.IsPathRooted(filename) || sources.Count == 0) return filename;
        foreach (var source in sources)
        {
            var combined = Path.Combine(source, filename);
            if (File.Exists(combined)) return combined;
        }
        return Path.Combine(sources[0], filename);
    }
}
