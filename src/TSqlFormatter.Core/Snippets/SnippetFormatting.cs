using System.Text;
using System.Text.RegularExpressions;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Snippets;

public static class SnippetFormatting
{
    // Mark fields before formatting, then expand the original names after layout.
    // The selection is never parsed as a template or rewritten by a formatting rule.
    private static readonly Regex Field = new(@"\$([^\s$]+)\$", RegexOptions.CultureInvariant);

    public static ExpandedSnippet Prepare(string body, FormattingOptions options, string selected = "",
        string indentation = "", string? newline = null, bool format = true)
    {
        newline ??= options.General.Newline;
        var normalized = body.Replace("\r\n", "\n").Replace('\r', '\n');
        string unit = options.Indent.UseTabs ? "\t" : new string(' ', options.Indent.Size);
        var lines = normalized.Split('\n');
        for (int i = 1; i < lines.Length; i++)
        {
            int depth = (lines[i].Length - lines[i].TrimStart(' ').Length) / 4;
            if (depth > 0) lines[i] = string.Concat(Enumerable.Repeat(unit, depth)) + lines[i].Substring(depth * 4);
        }

        string template = string.Join("\n", lines);
        if (format && template.Length <= 16384 && template.IndexOf("__qsf", StringComparison.OrdinalIgnoreCase) < 0)
            template = FormatTemplate(template, options);

        template = template.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", newline + indentation);
        if (template.EndsWith(newline + indentation, StringComparison.Ordinal) && indentation.Length > 0)
            template = template.Substring(0, template.Length - indentation.Length);
        return SnippetExpander.Expand(template, selected);
    }

    private static string FormatTemplate(string template, FormattingOptions options)
    {
        var markers = new List<string>();
        var masked = Field.Replace(template, match =>
        {
            markers.Add(match.Value);
            return "__qsf" + markers.Count + "__";
        });
        if (masked.Length == 0) return template;
        var formatter = new ScriptDomSqlFormatter();
        var result = formatter.FormatLayout(masked, options, new FormatRequest(), CancellationToken.None);
        string rendered;
        if (result.ParseSucceeded && !template.Contains("$cursor$") && !template.Contains("$selected$"))
        {
            rendered = result.Text.TrimEnd() + masked.Substring(masked.TrimEnd().Length);
        }
        else
        {
            // Incomplete clauses (FROM, JOIN, etc.) still support profile casing.
            var parsed = new ScriptDomSqlParser().Parse(masked, SqlDialectVersion.Auto);
            var buffer = new StringBuilder(masked);
            foreach (var edit in KeywordCasing.GetEdits(parsed, options, CancellationToken.None)
                         .OrderByDescending(e => e.Span.StartOffset))
                buffer.Remove(edit.Span.StartOffset, edit.Span.Length).Insert(edit.Span.StartOffset, edit.NewText);
            rendered = buffer.ToString();
        }

        int index = 0;
        var restored = Regex.Replace(rendered, @"__qsf[0-9]+__", m =>
        {
            index++;
            if (index > markers.Count || !m.Value.Equals("__qsf" + index + "__", StringComparison.OrdinalIgnoreCase))
                return m.Value;
            return markers[index - 1];
        }, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return index == markers.Count && restored.IndexOf("__qsf", StringComparison.OrdinalIgnoreCase) < 0
            ? restored : template;
    }
}
