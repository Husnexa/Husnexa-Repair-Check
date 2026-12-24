using System.Net;
using System.Text;

namespace RepairCheck.Core;

public sealed record ReportRow(string Kind, string Status, string Colour, IReadOnlyList<string> Lines);

/// <summary>A result as one web page that opens and prints anywhere. It holds no full serial numbers.</summary>
public static class Report
{
    public static string Html(string title, IEnumerable<string> intro, IEnumerable<ReportRow> rows, IEnumerable<string> end, string version)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        static string Lines(IEnumerable<string> lines) => string.Concat(lines.Where(l => l.Length > 0).Select(l => $"<p>{E(l)}</p>\n"));
        var html = new StringBuilder($$"""
            <!doctype html>
            <html lang="{{Text.Language}}" dir="{{(Text.IsRightToLeft ? "rtl" : "ltr")}}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>{{E(title)}}</title>
            <style>
            body{font:16px/1.45 "Segoe UI",system-ui,sans-serif;color:#17202c;max-width:50rem;margin:2rem auto;padding:0 1rem}
            p{margin:.15rem 0} table{border-collapse:collapse;width:100%;margin:1.5rem 0} td{border-top:1px solid #d9dee6;padding:.7rem 0;padding-inline-end:.8rem;vertical-align:top}
            td:first-child{font-weight:600} td:last-child{font-weight:600;white-space:nowrap;padding-inline-end:0} .Green{color:#17693f}.Red{color:#a8261c}.Amber{color:#7a4b00}.Grey{color:#4a5667}
            </style></head><body>
            <h1>{{E(title)}}</h1>
            {{Lines(intro)}}<table>

            """);
        foreach (var r in rows) html.Append($"<tr><td>{E(r.Kind)}</td><td>{Lines(r.Lines)}</td><td class=\"{r.Colour}\">{E(r.Status)}</td></tr>\n");
        return html.Append($"</table>\n{Lines(end)}<p class=\"Grey\">{E(Text.Get("report.foot", version))}</p>\n</body></html>\n").ToString();
    }
}
