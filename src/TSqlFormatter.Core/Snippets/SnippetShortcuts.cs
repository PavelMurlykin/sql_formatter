using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace TSqlFormatter.Core.Snippets;

/// <summary>Lookup is local. Only a matching shortcut needs SQL tokenization.</summary>
public sealed class SnippetShortcuts
{
    internal static readonly SnippetShortcuts Default = new(SnippetStore.BuiltIn);
    private readonly Dictionary<string, SqlSnippet> templates;
    private readonly bool ignoreCase;

    public SnippetShortcuts(IEnumerable<SqlSnippet> snippets, bool ignoreCase = true)
    {
        this.ignoreCase = ignoreCase;
        templates = new Dictionary<string, SqlSnippet>(ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var snippet in snippets)
            foreach (var trigger in snippet.Triggers) templates[trigger] = snippet;
    }

    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';
    private static bool IsPart(char c) => IsWord(c) || c is '$' or '#' or '@';

    internal bool TryFind(string text, int caret, out int start, out string? body)
    {
        start = caret;
        body = null;
        if (caret == 0 || caret < text.Length && IsPart(text[caret])) return false;
        while (start > 0 && IsWord(text[start - 1])) start--;
        if (start == caret || char.IsDigit(text[start]) ||
            start > 0 && (IsPart(text[start - 1]) || text[start - 1] == '.')) return false;

        var key = text.Substring(start, caret - start);
        if (templates.TryGetValue(key, out var snippet))
        {
            body = snippet.Body;
            return !string.IsNullOrWhiteSpace(body);
        }
        if (!IsTop(key, out long count)) return false;
        body = "SELECT TOP (" + count.ToString(CultureInfo.InvariantCulture) + ") * FROM ";
        return true;
    }

    public bool TryClipboard(string text, int caret, out int start, out string? key)
    {
        key = null;
        start = caret;
        if (caret < 1 || caret > text.Length || caret < text.Length && IsPart(text[caret])) return false;
        while (start > 0 && IsWord(text[start - 1])) start--;
        if (caret - start is < 4 or > 5 || start > 0 && (IsPart(text[start - 1]) || text[start - 1] == '.')) return false;
        var word = text.Substring(start, caret - start);
        if (ignoreCase) word = word.ToUpperInvariant();
        if (word is not ("INCL" or "NINCL" or "INSCL" or "VALCL" or "TTCL") || templates.ContainsKey(word)) return false;
        key = word;
        return true;
    }

    private bool IsTop(string key, out long count)
    {
        count = 0;
        return key.Length > 2 && key.StartsWith("st", ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) &&
            long.TryParse(key.Substring(2), NumberStyles.None, CultureInfo.InvariantCulture, out count);
    }

    internal bool IsCode(string sql, int start, int caret)
    {
        // Tokenize through the trigger only. Text after the caret can still be incomplete.
        using var reader = new StringReader(sql.Substring(0, caret));
        var tokens = new TSql180Parser(true).GetTokenStream(reader, out var errors);
        if (errors.Count != 0) return false;
        TSqlParserToken? previous = null;
        foreach (var token in tokens)
        {
            if (token.Offset > start) break;
            if (token.Offset == start)
            {
                if (token.Text?.Length != caret - start || previous?.TokenType == TSqlTokenType.Dot)
                    return false;
                if (previous == null || previous.TokenType is TSqlTokenType.Semicolon or TSqlTokenType.Go or TSqlTokenType.Begin)
                    return true;

                if (TryClipboard(sql, caret, out _, out var key))
                {
                    if (key == "VALCL") return previous.TokenType == TSqlTokenType.LeftParenthesis;
                    if (key is not ("INCL" or "NINCL")) return false;
                    return previous.TokenType is TSqlTokenType.Identifier or TSqlTokenType.QuotedIdentifier or
                        TSqlTokenType.Variable or TSqlTokenType.RightParenthesis or TSqlTokenType.Integer or
                        TSqlTokenType.AsciiStringLiteral or TSqlTokenType.UnicodeStringLiteral or TSqlTokenType.End;
                }
                // Only expressions belong immediately after SELECT. Never consume a qualified name.
                if (!templates.TryGetValue(token.Text, out var snippet)) return false;
                string prior = previous.Text.ToUpperInvariant();
                if (snippet.Context == "expression")
                    return prior is "SELECT" or "DISTINCT" or "," or "(" or "=" or "+" or "-" or "*" or "/" or
                        "WHEN" or "THEN" or "ELSE" or "AND" or "OR" or "BY" or "RETURN" or "WHERE" or "ON";
                if (snippet.Context == "clause")
                    return prior is not ("SELECT" or "AS" or "FROM" or "JOIN" or "INTO" or "UPDATE" or "," or "(" or "=");
                return !Default.templates.ContainsKey(token.Text) && !IsTop(token.Text, out _);
            }
            if (token.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment))
                previous = token;
        }
        return false;
    }
}
