using System.Text;

namespace SimpleBehav.SpecGen;

/// <summary>Added or modified lines on the current side of a unified diff.</summary>
public sealed record ChangedFile(string Path, IReadOnlyList<int> Lines);

/// <summary>Parses <c>git diff --unified=0</c> output into the lines a patch coverage check should score.</summary>
public static class UnifiedDiff
{
    public static IReadOnlyList<ChangedFile> Parse(string diff)
    {
        var files = new List<ChangedFile>();
        string? current = null;
        var lines = new SortedSet<int>();
        var nextNewLine = 0;
        var inHunk = false;

        void Flush()
        {
            if (current is null) return;
            files.Add(new ChangedFile(current, lines.ToList()));
            current = null;
            lines = [];
            inHunk = false;
        }

        using var reader = new StringReader(diff);
        while (reader.ReadLine() is { } raw)
        {
            if (raw.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                Flush();
                continue;
            }

            // A file header appears only before the first hunk. Inside a hunk, an added
            // line such as "++ counter" is written as "+++ counter".
            if (!inHunk && raw.StartsWith("+++ ", StringComparison.Ordinal))
            {
                Flush();
                current = ParsePlusPath(raw[4..]);
                continue;
            }

            if (current is null) continue;

            if (raw.StartsWith("@@", StringComparison.Ordinal))
            {
                nextNewLine = ParseNewStart(raw);
                inHunk = true;
                continue;
            }

            if (!inHunk) continue;
            if (raw.StartsWith("\\", StringComparison.Ordinal)) continue;
            if (raw.StartsWith('+'))
            {
                lines.Add(nextNewLine);
                nextNewLine++;
                continue;
            }
            if (raw.StartsWith('-')) continue;
            nextNewLine++;
        }

        Flush();
        return files.Where(f => f.Path.Length > 0).ToList();
    }

    internal static string? ParsePlusPath(string value)
    {
        var path = Unquote(value.Trim());
        if (path is "/dev/null") return null;
        if (path.StartsWith("b/", StringComparison.Ordinal)) path = path[2..];
        return CoveragePaths.Normalize(path);
    }

    internal static int ParseNewStart(string hunk)
    {
        // @@ -old[,count] +new[,count] @@
        var plus = hunk.IndexOf('+');
        if (plus < 0) return 1;
        var rest = hunk[(plus + 1)..];
        var end = rest.IndexOfAny([' ', ',']);
        var number = end < 0 ? rest : rest[..end];
        return int.TryParse(number, out var start) ? start : 1;
    }

    internal static string Unquote(string value)
    {
        if (value.Length < 2 || value[0] != '"' || value[^1] != '"') return value;
        var sb = new StringBuilder(value.Length);
        for (var i = 1; i < value.Length - 1; i++)
        {
            if (value[i] != '\\' || i + 1 >= value.Length - 1)
            {
                sb.Append(value[i]);
                continue;
            }
            var next = value[++i];
            sb.Append(next switch
            {
                'n' => '\n',
                't' => '\t',
                'r' => '\r',
                '"' => '"',
                '\\' => '\\',
                _ => next,
            });
        }
        return sb.ToString();
    }
}
