using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

/// <summary>Opt-in syntax edits derived from parsed identifiers and complete statement boundaries.</summary>
internal static class SqlSyntaxPolicy
{
    public static bool Enabled(FormattingOptions options) =>
        NativeRules.Get(options, "syntax.removeOptionalBrackets").Boolean || NativeRules.Get(options, "syntax.addSemicolons").Boolean
        || NativeRules.Get(options, "syntax.removeRedundantParentheses").Boolean || SyntaxConventions.Enabled(options);

    internal static string FinishScript(SqlParseResult parsed, FormattingOptions options)
    {
        if (parsed.Root is not TSqlScript script || !script.Batches.Any(b => b.Statements.Count > 0)) return parsed.Source;
        var last = parsed.Tokens.Last(t => t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile));
        var code = parsed.Tokens.LastOrDefault(t => t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile
            or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment or TSqlTokenType.Semicolon));
        if (code is null || ProtectedSpans(parsed, options).Any(span => span.EndOffset == parsed.Source.Length
            || code.Offset >= span.StartOffset && code.Offset < span.EndOffset)) return parsed.Source;
        // A trailing comment is part of the last batch. It cannot hide an existing GO.
        var text = parsed.Source.Substring(0, last.Offset + last.Text.Length);
        // The break before GO is part of the layout. Only the file terminator
        // after GO is fixed to CRLF.
        return text + (code.TokenType == TSqlTokenType.Go ? "\r\n" : options.General.Newline + "GO\r\n");
    }

    public static string ApplySafe(string source, FormattingOptions options, ISqlParser parser,
        SqlDialectVersion dialect, CancellationToken cancellationToken, SqlTextSpan? allowedSpan = null)
    {
        if (!Enabled(options)) return source;
        var parsed = parser.Parse(source, dialect, cancellationToken);
        if (!parsed.ParseSucceeded) return source;
        var edits = GetEdits(parsed, options, cancellationToken, allowedSpan);
        if (edits.Count > 0)
        {
            parsed = parser.Parse(KeywordCasing.Apply(source, edits, cancellationToken), dialect, cancellationToken);
            if (!parsed.ParseSucceeded) return source;
            if (allowedSpan is { } span)
                allowedSpan = new SqlTextSpan(span.StartOffset, span.Length + parsed.Source.Length - source.Length);
        }
        if (NativeRules.Get(options, "syntax.removeRedundantParentheses").Boolean)
        {
            var simplified = ScalarParentheses.RemoveSafe(parsed, options, parser, cancellationToken, allowedSpan);
            if (simplified != parsed.Source)
            {
                if (allowedSpan is { } current)
                    allowedSpan = new SqlTextSpan(current.StartOffset, current.Length + simplified.Length - parsed.Source.Length);
                parsed = parser.Parse(simplified, dialect, cancellationToken);
            }
        }
        return SyntaxConventions.Enabled(options)
            ? SyntaxConventions.Apply(parsed, options, parser, cancellationToken, allowedSpan) : parsed.Source;
    }

    public static IReadOnlyList<TextEdit> GetEdits(SqlParseResult parsed, FormattingOptions options,
        CancellationToken cancellationToken, SqlTextSpan? allowedSpan = null)
    {
        if (!Enabled(options) || parsed.Root is null) return Array.Empty<TextEdit>();
        var edits = new Dictionary<int, TextEdit>();
        var protectedSpans = ProtectedSpans(parsed, options);
        var nodes = new SqlFragmentWalker().Walk(parsed.Root, cancellationToken);
        if (NativeRules.Get(options, "syntax.removeOptionalBrackets").Boolean)
        {
            var lexer = SqlParserVersionMap.CreateParser(parsed.ParserVersion, true);
            var valid = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var identifier in nodes.OfType<Identifier>().Where(i => i.QuoteType == QuoteType.SquareBracket))
            {
                cancellationToken.ThrowIfCancellationRequested();
                int start = identifier.StartOffset, length = identifier.FragmentLength;
                var span = new SqlTextSpan(start, length);
                if (!Allowed(span) || identifier.Value is not { Length: > 0 } value) continue;
                if (!valid.TryGetValue(value, out bool removable))
                {
                    using var reader = new System.IO.StringReader(value);
                    var tokens = lexer.GetTokenStream(reader, out var errors).Where(t => t.TokenType != TSqlTokenType.EndOfFile).ToArray();
                    removable = errors.Count == 0 && tokens.Length == 1 && tokens[0].TokenType == TSqlTokenType.Identifier
                        && tokens[0].Text == value && !AmbiguousName(value);
                    valid[value] = removable;
                }
                if (!removable) continue;
                // Brackets can also separate words and aliases: USE[Db], SELECT[Id]FROM[T], [Id][Alias].
                string replacement = (start > 0 && (WordCharacter(parsed.Source[start - 1]) || parsed.Source[start - 1] == ']') ? " " : "") + value
                    + (span.EndOffset < parsed.Source.Length && WordCharacter(parsed.Source[span.EndOffset]) ? " " : "");
                edits[start] = new TextEdit(span, replacement);
            }
        }
        if (NativeRules.Get(options, "syntax.addSemicolons").Boolean)
        {
            // SelectStatement can also represent a view/inline-function query or INSERT EXEC
            // source. Only executable statements owned by batches, bodies or branches terminate.
            var statements = ExecutableStatements(nodes).ToArray();
            NormalizeTerminators(parsed, statements, protectedSpans, edits, allowedSpan);
            foreach (var statement in statements.Where(s => s is not LabelStatement))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (statement.FirstTokenIndex < 0 || statement.LastTokenIndex < 0) continue;
                var last = parsed.Tokens.Skip(statement.FirstTokenIndex).Take(statement.LastTokenIndex - statement.FirstTokenIndex + 1)
                    .LastOrDefault(t => t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile
                        or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment));
                if (last is null || last.Text == ";") continue;
                int end = last.Offset + last.Text.Length;
                // Some ScriptDom bodies (notably a function's BEGIN/END) exclude their
                // existing terminator from FragmentLength. Do not append it again.
                var following = parsed.Tokens.Skip(statement.LastTokenIndex + 1).FirstOrDefault(t =>
                    t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile
                        or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment));
                if (following?.Text == ";") continue;
                var span = new SqlTextSpan(end, 0);
                if (Allowed(span) && (allowedSpan is null || statement.StartOffset >= allowedSpan.Value.StartOffset))
                    edits[end] = new TextEdit(span, ";");
            }
        }
        return edits.Values.OrderBy(e => e.Span.StartOffset).ToArray();

        bool Allowed(SqlTextSpan span) => (allowedSpan is null || span.StartOffset >= allowedSpan.Value.StartOffset && span.EndOffset <= allowedSpan.Value.EndOffset)
            && !protectedSpans.Any(p => span.StartOffset >= p.StartOffset && span.StartOffset < p.EndOffset);
    }

    // Removing delimiters must not make an identifier look like a contextual
    // keyword or disguise a spelling change between Latin and Cyrillic.
    private static bool AmbiguousName(string name) =>
        name.Equals("catch", StringComparison.OrdinalIgnoreCase) || name.Equals("try", StringComparison.OrdinalIgnoreCase)
        || name.Equals("throw", StringComparison.OrdinalIgnoreCase)
        || name.Any(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z') && name.Any(c => c is >= '\u0400' and <= '\u04ff');

    private static void NormalizeTerminators(SqlParseResult parsed, TSqlStatement[] statements,
        IReadOnlyList<SqlTextSpan> protectedSpans, Dictionary<int, TextEdit> edits, SqlTextSpan? allowedSpan)
    {
        var tokens = parsed.Tokens;
        var starts = new HashSet<int>(statements.Select(s => s.FirstTokenIndex));
        var throws = new HashSet<int>(statements.OfType<ThrowStatement>().Select(s => s.FirstTokenIndex));
        var ends = new HashSet<int>(statements.Where(s => s is not LabelStatement).Select(s => s.LastTokenIndex));
        var previous = -1;
        for (int i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (Trivia(token)) continue;
            var left = previous;
            previous = i;
            if (token.TokenType != TSqlTokenType.Semicolon) continue;
            if (allowedSpan is { } span && (token.Offset < span.StartOffset || token.Offset >= span.EndOffset)) continue;
            int start = left < 0 ? 0 : tokens[left].Offset + tokens[left].Text.Length;
            if (protectedSpans.Any(p => start < p.EndOffset && token.Offset >= p.StartOffset)) continue;
            int after = i + 1;
            while (after < tokens.Count && tokens[after].TokenType == TSqlTokenType.WhiteSpace) after++;
            var last = i - 1;
            while (last > left && tokens[last].TokenType == TSqlTokenType.WhiteSpace) last--;
            // Moving or deleting this separator would join independent comment
            // groups (CV0245), even when they are on different lines.
            if (last > left && after < tokens.Count && Trivia(tokens[after])) continue;
            bool attachToBegin = false;
            if (left < 0 || tokens[left].TokenType is TSqlTokenType.Go or TSqlTokenType.Label
                or TSqlTokenType.Begin or TSqlTokenType.Semicolon)
            {
                var next = i + 1;
                while (next < tokens.Count && (Trivia(tokens[next]) || tokens[next].TokenType == TSqlTokenType.Semicolon)) next++;
                // FA0256 requires the separator even when THROW is the first
                // statement. Keep it at batch start, or attach it to BEGIN.
                if (throws.Contains(next) && (left < 0 || tokens[left].TokenType is TSqlTokenType.Go or TSqlTokenType.Label))
                    continue;
                attachToBegin = left >= 0 && tokens[left].TokenType == TSqlTokenType.Begin && throws.Contains(next);
                if (!attachToBegin)
                {
                    if (starts.Contains(next))
                        edits[token.Offset] = new TextEdit(new SqlTextSpan(token.Offset, 1), "");
                    continue;
                }
            }
            if ((!attachToBegin && !ends.Contains(i)) || start == token.Offset) continue;
            if (allowedSpan is { } boundary && start < boundary.StartOffset) continue;
            // ScriptDom assigns the separator in "statement\n;WITH" to the
            // preceding statement. Keep any intervening comments after it.
            bool lineEnds = after == tokens.Count || tokens[after].TokenType == TSqlTokenType.EndOfFile
                || tokens[after].Line > token.Line;
            var keepUntil = lineEnds || last == left ? tokens[last].Offset + tokens[last].Text.Length : token.Offset;
            var replacement = ";" + parsed.Source.Substring(start, keepUntil - start);
            edits[start] = new TextEdit(new SqlTextSpan(start, token.Offset + 1 - start), replacement);
        }

        static bool Trivia(TSqlParserToken t) => t.TokenType is TSqlTokenType.WhiteSpace
            or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment;
    }

    internal static IEnumerable<TSqlStatement> ExecutableStatements(IEnumerable<TSqlFragment> nodes) =>
        nodes.SelectMany(node => node switch
        {
            TSqlBatch batch => batch.Statements.AsEnumerable(),
            StatementList list => list.Statements.AsEnumerable(),
            IfStatement conditional => new[] { conditional.ThenStatement, conditional.ElseStatement }.OfType<TSqlStatement>(),
            WhileStatement loop => new[] { loop.Statement }.OfType<TSqlStatement>(),
            _ => Enumerable.Empty<TSqlStatement>()
        }).Distinct();

    internal static IReadOnlyList<SqlTextSpan> ProtectedSpans(SqlParseResult parsed, FormattingOptions options, bool force = false)
    {
        if (!force && !NativeRules.Get(options, "layout.respectFormattingDirectives").Boolean) return Array.Empty<SqlTextSpan>();
        var spans = new List<SqlTextSpan>();
        int? start = null;
        foreach (var token in parsed.Tokens.Where(t => t.TokenType == TSqlTokenType.SingleLineComment))
        {
            var enabled = DirectiveEnabled(token);
            if (enabled is null) continue;
            if (enabled == false) start ??= token.Offset;
            else if (start is { } offset) { spans.Add(new SqlTextSpan(offset, token.Offset - offset)); start = null; }
        }
        if (start is { } remaining) spans.Add(new SqlTextSpan(remaining, parsed.Source.Length - remaining));
        return spans;
    }

    internal static bool? DirectiveEnabled(TSqlParserToken token)
    {
        if (token.TokenType != TSqlTokenType.SingleLineComment) return null;
        var marker = Regex.Match(token.Text, @"^--\s*SQL Prompt formatting (off|on)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return marker.Success ? marker.Groups[1].Value.Equals("on", StringComparison.OrdinalIgnoreCase) : (bool?)null;
    }

    internal static bool CanTerminateProtectedReturn(SqlParseResult parsed, ReturnStatement statement,
        int regionEnd, CancellationToken cancellationToken)
    {
        var options = FormattingOptions.Default;
        options = options.With(rules: options.Rules.With("syntax.addSemicolons", RuleValue.FromBoolean(true))
            .With("layout.respectFormattingDirectives", RuleValue.FromBoolean(false)));
        var span = new SqlTextSpan(statement.StartOffset, regionEnd - statement.StartOffset);
        int end = statement.Expression.StartOffset + statement.Expression.FragmentLength;
        return GetEdits(parsed, options, cancellationToken, span)
            .Any(e => e.Span.StartOffset == end && e.Span.Length == 0 && e.NewText == ";");
    }
    private static bool WordCharacter(char value) => char.IsLetterOrDigit(value) || value is '_' or '@' or '#' or '$';
}
