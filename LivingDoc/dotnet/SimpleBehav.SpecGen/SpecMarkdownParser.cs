namespace SimpleBehav.SpecGen;

/// <summary>Parses structured spec markdown into the shared scenario outline.</summary>
public static class SpecMarkdownParser
{
    /// <summary>
    /// Parse structured spec markdown → scenarios.
    /// Expects ## Scenario: headers with Given/When/Then/And bullet lines.
    /// </summary>
    public static IReadOnlyList<Scenario> Parse(string markdown)
    {
        var scenarios = new List<Scenario>();
        var lines = markdown.Split('\n', StringSplitOptions.TrimEntries);

        string? scenarioTitle = null;
        bool isProvesBug = false;
        var steps = new List<ScenarioStep>();

        foreach (var line in lines)
        {
            if (line.StartsWith("## Scenario:"))
            {
                if (scenarioTitle != null)
                    scenarios.Add(new Scenario(ToMethodName(scenarioTitle), isProvesBug, steps.ToList()));

                scenarioTitle = line["## Scenario:".Length..].Trim();
                isProvesBug = scenarioTitle.Contains("[ProvesBug]", StringComparison.OrdinalIgnoreCase);
                scenarioTitle = scenarioTitle.Replace("[ProvesBug]", "", StringComparison.OrdinalIgnoreCase).Trim();
                steps = [];
                continue;
            }

            if (scenarioTitle == null) continue;

            foreach (var keyword in new[] { "- Given:", "- When:", "- Then:", "- And:" })
            {
                if (!line.StartsWith(keyword, StringComparison.OrdinalIgnoreCase)) continue;
                var type = keyword.TrimStart('-').TrimEnd(':').Trim();
                var label = line[keyword.Length..].Trim();
                steps.Add(new ScenarioStep(type, label));
                break;
            }
        }

        if (scenarioTitle != null)
            scenarios.Add(new Scenario(ToMethodName(scenarioTitle), isProvesBug, steps.ToList()));

        return scenarios;
    }

    private static string ToMethodName(string title)
    {
        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join("_", words.Select(w =>
            string.Concat(w.Where(char.IsLetterOrDigit))));
    }
}
