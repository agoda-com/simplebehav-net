using System.Net;
using System.Text;
using System.Text.Json;

namespace SimpleBehav.SpecGen;

/// <summary>Writes patch-coverage.json and an HTML patch status page.</summary>
public static class PatchCoverageEmitter
{
    public static async Task EmitAsync(PatchCoverageReport report, string outDir)
    {
        Directory.CreateDirectory(outDir);
        await File.WriteAllTextAsync(
            Path.Combine(outDir, "patch-coverage.json"),
            JsonSerializer.Serialize(report, PatchCoverageReport.Json));
        await File.WriteAllTextAsync(Path.Combine(outDir, "index.html"), Html(report));
    }

    internal static string Html(PatchCoverageReport report)
    {
        var summary = report.Summary;
        var status = PatchCoverage.OverallStatus(report);
        var percent = summary.Percent is { } value ? $"{value:0.##}%" : "n/a";
        var sb = new StringBuilder();
        sb.AppendLine($"<p class=\"subtitle\">vs <code>{Esc(report.Base)}</code> &middot; merge-base <code>{Esc(Short(report.MergeBase))}</code> &middot; HEAD <code>{Esc(Short(report.Head))}</code></p>");
        sb.AppendLine("<div class=\"summary\">");
        sb.AppendLine($"<p class=\"percent\">{Esc(percent)} {Pill(status)}</p>");
        sb.AppendLine($"<p>{summary.Covered} covered &middot; {summary.Uncovered} uncovered &middot; {summary.NotInstrumented} not instrumented &middot; {summary.ChangedLines} changed line{(summary.ChangedLines == 1 ? "" : "s")} in {summary.Files} file{(summary.Files == 1 ? "" : "s")}</p>");
        sb.AppendLine("</div>");

        if (report.Languages.Count > 0)
        {
            sb.AppendLine("<h2>Languages</h2>");
            sb.AppendLine("<table class=\"files\"><thead><tr><th>Language</th><th>Status</th><th>Covered</th><th>Uncovered</th><th>Patch</th></tr></thead><tbody>");
            foreach (var language in report.Languages)
            {
                var languagePercent = language.Percent is { } languageValue ? $"{languageValue:0.##}%" : "n/a";
                sb.AppendLine($"<tr><td>{Esc(language.Language)}</td><td>{Pill(language.Status)}</td><td>{language.Covered}</td><td>{language.Uncovered}</td><td>{Esc(languagePercent)}</td></tr>");
            }
            sb.AppendLine("</tbody></table>");
        }

        if (report.Files.Count == 0)
        {
            sb.AppendLine("<p class=\"empty\">No changed lines against the default branch.</p>");
        }
        else
        {
            sb.AppendLine("<h2>Files</h2>");
            sb.AppendLine("<table class=\"files\"><thead><tr><th>File</th><th>Language</th><th>Status</th><th>Covered</th><th>Uncovered</th><th>Patch</th></tr></thead><tbody>");
            foreach (var file in report.Files)
            {
                var instrumentable = file.Covered + file.Uncovered;
                var filePercent = instrumentable == 0 ? "n/a" : $"{Math.Round(100.0 * file.Covered / instrumentable, 2):0.##}%";
                sb.AppendLine($"<tr><td><a href=\"#{Esc(Anchor(file.Path))}\"><code>{Esc(file.Path)}</code></a></td><td>{Esc(file.Language)}</td><td>{Pill(file.Status)}</td><td>{file.Covered}</td><td>{file.Uncovered}</td><td>{Esc(filePercent)}</td></tr>");
            }
            sb.AppendLine("</tbody></table>");

            foreach (var file in report.Files)
            {
                sb.AppendLine($"<section class=\"file\" id=\"{Esc(Anchor(file.Path))}\">");
                sb.AppendLine($"<h2><code>{Esc(file.Path)}</code> {Pill(file.Status)}</h2>");
                sb.AppendLine("<table class=\"lines\"><tbody>");
                foreach (var line in file.Lines)
                {
                    var hits = line.Hits is { } h ? h.ToString() : "";
                    sb.AppendLine($"<tr class=\"{Esc(line.Status)}\"><td class=\"num\">{line.Number}</td><td class=\"hits\">{Esc(hits)}</td><td class=\"st\">{Pill(line.Status)}</td><td class=\"src\"><pre>{Esc(line.Text ?? "")}</pre></td></tr>");
                }
                sb.AppendLine("</tbody></table></section>");
            }
        }

        return Page("Patch coverage", sb.ToString());
    }

    private static string Pill(string status) => status switch
    {
        PatchStatus.Covered => "<span class=\"pill ok\">covered</span>",
        PatchStatus.Partial => "<span class=\"pill warn\">partial</span>",
        PatchStatus.Uncovered => "<span class=\"pill bad\">uncovered</span>",
        PatchStatus.Empty => "<span class=\"pill muted\">no patch</span>",
        _ => "<span class=\"pill muted\">not instrumented</span>",
    };

    private static string Anchor(string path) => "f-" + path.Replace('/', '-').Replace('\\', '-');

    private static string Short(string sha) => sha.Length > 10 ? sha[..10] : sha;

    private static string Esc(string s) => WebUtility.HtmlEncode(s);

    private static string Page(string title, string body) => $$"""
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="UTF-8">
<meta name="viewport" content="width=device-width, initial-scale=1.0">
<title>{{Esc(title)}} &mdash; SimpleBehav</title>
<style>
  :root { --border:#d0d7de; --alt:#f6f8fa; --text:#1f2328; --muted:#59636e; --accent:#0969da;
          --ok:#1a7f37; --ok-bg:#dafbe1; --warn:#9a6700; --warn-bg:#fff8c5; }
  *,*::before,*::after { box-sizing:border-box; }
  body { font-family:-apple-system,BlinkMacSystemFont,"Segoe UI",Helvetica,Arial,sans-serif; font-size:14px;
         line-height:1.55; color:var(--text); margin:0; }
  main { margin:0 auto; padding:16px 20px 32px; max-width:1100px; }
  h1 { font-size:20px; margin:0 0 8px; }
  h2 { font-size:15px; margin:20px 0 8px; }
  .subtitle { color:var(--muted); font-size:13px; margin:0 0 12px; }
  a { color:inherit; }
  code { font-family:"SFMono-Regular",Consolas,monospace; font-size:12px; background:var(--alt); padding:1px 5px; border-radius:4px; }
  .pill { font-size:11px; font-weight:600; padding:1px 8px; border-radius:20px; white-space:nowrap; }
  .pill.ok { background:var(--ok-bg); color:var(--ok); }
  .pill.bad { background:#ffebe9; color:#cf222e; }
  .pill.warn { background:var(--warn-bg); color:var(--warn); }
  .pill.muted { background:var(--alt); color:var(--muted); }
  .summary { border:1px solid var(--border); border-radius:6px; padding:12px 16px; background:var(--alt); margin-bottom:16px; }
  table.files { margin-bottom:20px; }
  .percent { font-size:28px; font-weight:700; margin:0 0 4px; }
  table { width:100%; border-collapse:collapse; }
  th, td { text-align:left; padding:6px 8px; border-bottom:1px solid var(--border); vertical-align:top; }
  th { font-size:12px; color:var(--muted); font-weight:600; }
  .file { margin-top:8px; }
  .lines td { font-family:"SFMono-Regular",Consolas,monospace; font-size:12px; }
  .lines .num, .lines .hits { color:var(--muted); width:48px; }
  .lines .st { width:150px; white-space:nowrap; }
  .lines pre { margin:0; white-space:pre-wrap; }
  .lines tr.covered { background:#dafbe1; }
  .lines tr.uncovered { background:#ffebe9; }
  .empty { color:var(--muted); }
</style>
</head>
<body>
<main>
<h1>Patch coverage</h1>
{{body}}
</main>
</body>
</html>
""";
}
