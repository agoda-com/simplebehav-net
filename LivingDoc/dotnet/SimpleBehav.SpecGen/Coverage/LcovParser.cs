using System.Globalization;

namespace SimpleBehav.SpecGen;

/// <summary>Reads LCOV line coverage (<c>lcov.info</c> and compatible reports).</summary>
public static class LcovParser
{
    public static CoverageIndex Parse(string text)
    {
        var index = new CoverageIndex();
        string? file = null;
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } raw)
        {
            var line = raw.Trim();
            if (line.StartsWith("SF:", StringComparison.Ordinal))
            {
                file = line[3..].Trim();
                continue;
            }
            if (line.Equals("end_of_record", StringComparison.Ordinal))
            {
                file = null;
                continue;
            }
            if (file is null || !line.StartsWith("DA:", StringComparison.Ordinal)) continue;

            var payload = line[3..];
            var comma = payload.IndexOf(',');
            if (comma <= 0) continue;
            if (!int.TryParse(payload[..comma], NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                continue;
            var hitsText = payload[(comma + 1)..];
            var extra = hitsText.IndexOf(',');
            if (extra >= 0) hitsText = hitsText[..extra];
            if (!long.TryParse(hitsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hits))
                continue;
            index.Add(file, number, hits);
        }
        return index;
    }

    public static CoverageIndex ParseFile(string path) => Parse(File.ReadAllText(path));
}
