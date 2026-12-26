using System.Globalization;
using System.Xml.Linq;

namespace SimpleBehav.SpecGen;

/// <summary>
/// Reads JaCoCo-compatible XML line coverage, the format Kover writes for Kotlin/JVM tests.
/// Line hits are normalized to the same index used for Cobertura and LCOV.
/// </summary>
public static class JacocoParser
{
    public static CoverageIndex Parse(string xml) => Parse(XDocument.Parse(xml));

    public static CoverageIndex Parse(XDocument document)
    {
        var index = new CoverageIndex();
        var root = document.Root ?? throw new InvalidDataException("JaCoCo report has no root element.");
        if (!string.Equals(root.Name.LocalName, "report", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("JaCoCo report root must be <report>.");

        foreach (var package in root.Elements("package"))
        {
            var packagePath = ((string?)package.Attribute("name") ?? "").Replace('.', '/').Trim('/');
            foreach (var source in package.Elements("sourcefile"))
            {
                var filename = (string?)source.Attribute("name");
                if (string.IsNullOrWhiteSpace(filename)) continue;
                var path = packagePath.Length == 0 ? filename : packagePath + "/" + filename;
                foreach (var line in source.Elements("line"))
                {
                    if (!int.TryParse((string?)line.Attribute("nr"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                        continue;
                    var missed = 0;
                    var covered = 0;
                    int.TryParse((string?)line.Attribute("mi"), NumberStyles.Integer, CultureInfo.InvariantCulture, out missed);
                    int.TryParse((string?)line.Attribute("ci"), NumberStyles.Integer, CultureInfo.InvariantCulture, out covered);
                    if (missed + covered == 0) continue;
                    index.Add(path, number, covered);
                }
            }
        }

        return index;
    }

    public static CoverageIndex ParseFile(string path) => Parse(File.ReadAllText(path));
}
