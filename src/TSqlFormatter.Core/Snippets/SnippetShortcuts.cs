using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace TSqlFormatter.Core.Snippets;

/// <summary>Lookup is local. Only a matching shortcut needs SQL tokenization.</summary>
public sealed class SnippetShortcuts
{
    internal static readonly SnippetShortcuts Default = new(SnippetStore.BuiltIn);
    private readonly Dictionary<string, string> bodies = new(StringComparer.OrdinalIgnoreCase);

    public SnippetShortcuts(IEnumerable<SqlSnippet> snippets)
    {
        foreach (var snippet in snippets)
            if (snippet.Shortcut.Length > 0) bodies[snippet.Shortcut] = snippet.Body;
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
        if (bodies.TryGetValue(key, out body)) return !string.IsNullOrWhiteSpace(body);
        if (!IsTop(key, out long count)) return false;
        body = "SELECT TOP (" + count.ToString(CultureInfo.InvariantCulture) + ") * FROM ";
        return true;
    }

    private static bool IsTop(string key, out long count)
    {
        count = 0;
        return key.Length > 2 && key.StartsWith("st", StringComparison.OrdinalIgnoreCase) &&
            long.TryParse(key.Substring(2), NumberStyles.None, CultureInfo.InvariantCulture, out count);
    }

    internal static bool IsCode(string sql, int start, int caret)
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
                // Built-in statements should never replace a column or a table alias.
                return previous == null ||
                    previous.TokenType is TSqlTokenType.Semicolon or TSqlTokenType.Go or TSqlTokenType.Begin ||
                    (!Default.bodies.ContainsKey(token.Text) && !IsTop(token.Text, out _));
            }
            if (token.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment))
                previous = token;
        }
        return false;
    }
}
