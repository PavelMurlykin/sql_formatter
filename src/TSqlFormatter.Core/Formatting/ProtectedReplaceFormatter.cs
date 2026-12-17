using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

/// <summary>Prepares a preview edit for one explicitly selected SQL Prompt region.</summary>
public static class ProtectedReplaceFormatter
{
    public static FormatResult Preview(string source, SqlTextSpan selection, FormattingOptions options,
        SqlDialectVersion dialect = SqlDialectVersion.Auto, CancellationToken cancellationToken = default)
    {
        if (selection.Length == 0 || selection.EndOffset > source.Length)
            return Skip("TSF3130", "Select both directive lines of one complete protected region.");
        if (!NestedReplaceLayout.Enabled(options))
            return Skip("TSF3131", "Enable the nested REPLACE width setting in the active profile.");

        var parser = new ScriptDomSqlParser();
        var parsed = parser.Parse(source, dialect, cancellationToken);
        if (!parsed.ParseSucceeded) return Skip("TSF3132", "The whole document must parse before the region can be formatted.", false);
        var markers = parsed.Tokens.Select(t => (Token: t, Enabled: SqlSyntaxPolicy.DirectiveEnabled(t)))
            .Where(m => m.Enabled.HasValue).ToArray();
        int start = selection.StartOffset, end = selection.EndOffset;
        while (start < end && char.IsWhiteSpace(source[start])) start++;
        while (end > start && char.IsWhiteSpace(source[end - 1])) end--;
        var pair = markers.Where(m => m.Token.Offset >= start && m.Token.Offset < end).ToArray();
        if (pair.Length != 2 || pair[0].Enabled != false || pair[1].Enabled != true
            || pair[0].Token.Offset != start || pair[1].Token.Offset + pair[1].Token.Text.TrimEnd().Length != end
            || pair.Any(m => !OwnLine(m.Token.Offset)))
            return Skip("TSF3130", "Select both directive lines of one complete, non-nested protected region.");
        int depth = 0;
        foreach (var marker in markers.TakeWhile(m => m.Token.Offset < start))
            depth = marker.Enabled == false ? depth + 1 : Math.Max(0, depth - 1);
        if (depth != 0) return Skip("TSF3130", "The selected directives are nested inside another protected region.");

        int bodyStart = pair[0].Token.Offset + pair[0].Token.Text.Length;
        int bodyEnd = pair[1].Token.Offset;
        var body = parsed.Tokens.Where(t => t.Offset >= bodyStart && t.Offset < bodyEnd
            && t.TokenType != TSqlTokenType.WhiteSpace).ToArray();
        if (body.Length == 0) return Skip("TSF3132", "Select a protected nested REPLACE expression in RETURN.");
        var returns = new SqlFragmentWalker().Walk(parsed.Root!, cancellationToken).OfType<ReturnStatement>();
        var statement = returns.FirstOrDefault(r => r.Expression is { } e && e.StartOffset >= bodyStart
            && e.StartOffset + e.FragmentLength <= bodyEnd && (body[0].Offset == e.StartOffset || body[0].Offset == r.StartOffset));
        if (statement is null || NestedReplaceLayout.Read(parsed, statement.Expression) is not { } chain)
            return Skip("TSF3132", "The selected region must contain a supported nested REPLACE chain in RETURN.");

        var tail = body.Where(t => t.Offset >= chain.Span.EndOffset).ToArray();
        if (tail.Length > 1 || tail.Length == 1 && tail[0].TokenType != TSqlTokenType.Semicolon
            || body[0].Offset == statement.StartOffset && body[1].Offset != chain.Span.StartOffset)
            return Skip("TSF3132", "The region must contain only the selected RETURN expression and its optional terminator.");

        int replaceEnd = tail.Length == 1 ? tail[0].Offset + tail[0].Text.Length : chain.Span.EndOffset;
        var span = new SqlTextSpan(chain.Span.StartOffset, replaceEnd - chain.Span.StartOffset);
        bool addTerminator = tail.Length == 0 && NativeRules.Get(options, "syntax.addSemicolons").Boolean;
        if (addTerminator && !SqlSyntaxPolicy.CanTerminateProtectedReturn(parsed, statement, bodyEnd, cancellationToken))
            return Skip("TSF3132", "The formatter could not verify the RETURN terminator.");
        var replacement = chain.Render(source, options, tail.Length == 1 || addTerminator ? ";" : "", includeLineTail: false);
        if (replacement is null) return Skip("TSF3133", "The chain cannot fit the configured line width, even with one space per level.");
        var edit = new TextEdit(span, replacement);
        var output = KeywordCasing.Apply(source, new[] { edit }, cancellationToken);
        if (output == source) return new FormatResult(source, false, true);
        var expected = addTerminator ? source.Insert(chain.Span.EndOffset, ";") : source;
        var expectedParse = addTerminator ? parser.Parse(expected, dialect, cancellationToken) : parsed;
        var after = parser.Parse(output, dialect, cancellationToken);
        if (!expectedParse.ParseSucceeded || !after.ParseSucceeded || !SqlSpacing.SameTokens(expectedParse, after))
            return Skip("TSF3134", "Token validation failed. The protected region was left unchanged.");
        return new FormatResult(output, true, true, new[] { edit });

        bool OwnLine(int offset)
        {
            for (int i = offset - 1; i >= 0 && source[i] is not ('\r' or '\n'); i--)
                if (!char.IsWhiteSpace(source[i])) return false;
            return true;
        }

        FormatResult Skip(string code, string message, bool parseSucceeded = true) => new(source, false, parseSucceeded,
            diagnostics: new[] { new FormatterDiagnostic(code, message, FormatterDiagnosticSeverity.Warning, selection) });
    }
}
