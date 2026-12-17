using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

/// <summary>Opt-in whitespace rules confined to syntactically identified token gaps.</summary>
internal static class SqlSpacing
{
    private static readonly string[] Keys =
    {
        "spacing.arithmeticOperators", "spacing.beforeComma", "spacing.afterComma",
        "spacing.beforeDot", "spacing.afterDot", "spacing.beforeScopeResolution",
        "spacing.afterScopeResolution", "spacing.beforeFunctionArguments",
        "spacing.withinEmptyFunctionArguments", "spacing.withinFunctionArguments",
        "spacing.comparisonOperators", "spacing.beforeTypeParameters", "spacing.beforeSemicolon"
    };

    public static string ApplySafe(string source, FormattingOptions options, ISqlParser parser,
        SqlDialectVersion dialect, CancellationToken cancellationToken)
    {
        if (Keys.All(key => Get(options, key) == "inherit")) return source;
        var parsed = parser.Parse(source, dialect, cancellationToken);
        if (!parsed.ParseSucceeded) return source;
        var edits = GetEdits(parsed, options, cancellationToken);
        if (edits.Count == 0) return source;
        var changed = KeywordCasing.Apply(source, edits, cancellationToken);
        var validated = parser.Parse(changed, dialect, cancellationToken);
        return validated.ParseSucceeded && SameTokens(parsed, validated) ? changed : source;
    }

    private static IReadOnlyList<TextEdit> GetEdits(SqlParseResult parsed, FormattingOptions options,
        CancellationToken cancellationToken)
    {
        var arithmetic = new HashSet<int>();
        var signs = new HashSet<int>();
        var expanded = Get(options, "layout.parenthesesStyle") == "expandedToStatement";
        var spaceAssignment = expanded && !options.Alignment.SetAssignments
            && Get(options, "spacing.comparisonOperators") == "insert";
        var trimParentheses = expanded
            && Get(options, "spacing.withinFunctionArguments") == "remove";
        var comparison = new HashSet<int>();
        var assignment = new HashSet<int>();
        var booleanSpacing = expanded && Get(options, "spacing.comparisonOperators") == "insert";
        var typeOpens = new HashSet<int>();
        var functionOpens = new HashSet<int>();
        var functionCloses = new HashSet<int>();
        var emptyFunctionOpens = new HashSet<int>();
        var tokens = parsed.Tokens.Where(Meaningful).ToArray();
        if (parsed.Root is not null)
        {
            foreach (var fragment in new SqlFragmentWalker().Walk(parsed.Root, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var value = fragment switch
                {
                    SelectSetVariable select => select.Expression,
                    SetVariableStatement set => set.Expression,
                    _ => null
                };
                if (spaceAssignment && value is not null)
                {
                    for (int i = fragment.FirstTokenIndex + 1; i < value.FirstTokenIndex; i++)
                    {
                        var token = fragment.ScriptTokenStream[i];
                        if (token.TokenType == TSqlTokenType.EqualsSign) comparison.Add(token.Offset);
                    }
                }
                if (booleanSpacing && fragment is DeclareVariableElement { Value: { } initializer })
                {
                    for (int i = fragment.FirstTokenIndex; i < initializer.FirstTokenIndex; i++)
                    {
                        var token = fragment.ScriptTokenStream[i];
                        if (token.TokenType == TSqlTokenType.EqualsSign) assignment.Add(token.Offset);
                    }
                }
                if (fragment is BooleanComparisonExpression comparisonExpression)
                    foreach (var op in tokens.Where(t => t.Offset >= comparisonExpression.FirstExpression.StartOffset
                                 + comparisonExpression.FirstExpression.FragmentLength
                                 && t.Offset < comparisonExpression.SecondExpression.StartOffset)) comparison.Add(op.Offset);
                if (fragment is SqlDataTypeReference type && type.Parameters.Count > 0)
                {
                    var open = tokens.FirstOrDefault(t => t.Offset >= type.StartOffset
                        && t.Offset < type.Parameters[0].StartOffset && t.Text == "(");
                    if (open is not null) typeOpens.Add(open.Offset);
                }
                if (fragment is UnaryExpression { UnaryExpressionType: UnaryExpressionType.Negative or UnaryExpressionType.Positive }
                    && Get(options, "spacing.arithmeticOperators") == "insert")
                    signs.Add(fragment.StartOffset);
                if (fragment is BinaryExpression binary &&
                    Get(options, "spacing.arithmeticOperators") != "inherit")
                {
                    var firstEnd = binary.FirstExpression.StartOffset + binary.FirstExpression.FragmentLength;
                    var secondStart = binary.SecondExpression.StartOffset;
                    var op = tokens.FirstOrDefault(token => token.Offset >= firstEnd && token.Offset < secondStart
                        && IsArithmetic(token.Text));
                    if (op is not null) arithmetic.Add(op.Offset);
                }
                // ScriptDom represents CAST, TRY_CAST and IIF separately from FunctionCall.
                // Include their outer pair when an inner CASE or SELECT was compacted.
                if (fragment is FunctionCall { FunctionName: not null } or CastCall or TryCastCall or IIfCall)
                {
                    var nameEnd = fragment is FunctionCall call
                        ? call.FunctionName.StartOffset + call.FunctionName.FragmentLength : fragment.StartOffset;
                    var callEnd = fragment.StartOffset + fragment.FragmentLength;
                    var openIndex = Array.FindIndex(tokens, token => token.Offset >= nameEnd
                        && token.Offset < callEnd && token.Text == "(");
                    if (openIndex < 0) continue;
                    var depth = 0;
                    for (var index = openIndex; index < tokens.Length && tokens[index].Offset < callEnd; index++)
                    {
                        if (tokens[index].Text == "(") depth++;
                        if (tokens[index].Text == ")" && --depth == 0)
                        {
                            functionOpens.Add(tokens[openIndex].Offset);
                            functionCloses.Add(tokens[index].Offset);
                            if (index == openIndex + 1) emptyFunctionOpens.Add(tokens[openIndex].Offset);
                            break;
                        }
                    }
                }
            }
        }

        var edits = new List<TextEdit>();
        for (var index = 1; index < tokens.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var left = tokens[index - 1];
            var right = tokens[index];
            if (Comment(left) || Comment(right)) continue;
            var start = left.Offset + left.Text.Length;
            var length = right.Offset - start;
            if (length < 0) continue;
            var gap = parsed.Source.Substring(start, length);
            if (gap.Any(ch => !char.IsWhiteSpace(ch))) continue;
            if (gap.Any(ch => ch is '\r' or '\n'))
            {
                if (expanded && right.Column == 1 && arithmetic.Contains(right.Offset)
                    && Get(options, "spacing.arithmeticOperators") == "insert")
                {
                    // A leading binary operator belongs to the continued expression.
                    int line = parsed.Source.LastIndexOf('\n', left.Offset) + 1;
                    int width = 0;
                    while (line + width < left.Offset && parsed.Source[line + width] == ' ') width++;
                    edits.Add(new TextEdit(new SqlTextSpan(right.Offset, 0), new string(' ', Math.Max(options.Indent.Size, width))));
                }
                if (booleanSpacing && left.TokenType == TSqlTokenType.As && index >= 2
                    && tokens[index - 2].TokenType == TSqlTokenType.Execute
                    && (right.Text.Equals("CALLER", StringComparison.OrdinalIgnoreCase)
                        || right.Text.Equals("OWNER", StringComparison.OrdinalIgnoreCase)
                        || right.Text.Equals("SELF", StringComparison.OrdinalIgnoreCase)))
                    edits.Add(new TextEdit(new SqlTextSpan(start, length), " "));
                continue;
            }
            var rule = SelectRule(left, right, arithmetic, functionOpens, functionCloses,
                emptyFunctionOpens);
            if (comparison.Contains(left.Offset) || comparison.Contains(right.Offset)) rule = "spacing.comparisonOperators";
            if (typeOpens.Contains(right.Offset)) rule = "spacing.beforeTypeParameters";
            // Preserve alignment before a declaration's '='. Only normalize
            // the operand side, including defaults of procedure parameters.
            if (booleanSpacing && (assignment.Contains(left.Offset)
                || assignment.Contains(right.Offset) && length == 0
                || rule == null && (left.TokenType is TSqlTokenType.And or TSqlTokenType.Or or TSqlTokenType.Not
                    || left.TokenType != TSqlTokenType.LeftParenthesis
                        && right.TokenType is TSqlTokenType.And or TSqlTokenType.Or or TSqlTokenType.Not
                    || left.TokenType == TSqlTokenType.Create && right.TokenType == TSqlTokenType.Procedure
                    || left.TokenType == TSqlTokenType.Outer && right.Text.Equals("APPLY", StringComparison.OrdinalIgnoreCase))))
                rule = "spacing.comparisonOperators";
            // The sign binds to its operand. Preserve the separator for nested
            // signs (two minus tokens would start a comment) and grouped operands.
            if (signs.Contains(left.Offset) && right.Text is not ("-" or "+" or "("))
            {
                if (length > 0) edits.Add(new TextEdit(new SqlTextSpan(start, length), string.Empty));
                continue;
            }
            // Cover table-valued calls, type sizes, hints and other grouped
            // expressions. Never collapse a line break or cross a comment.
            if (trimParentheses && length > 0 && rule is null
                && (left.TokenType == TSqlTokenType.LeftParenthesis || right.TokenType == TSqlTokenType.RightParenthesis))
            {
                edits.Add(new TextEdit(new SqlTextSpan(start, length), string.Empty));
                continue;
            }
            if (rule is null) continue;
            var setting = Get(options, rule);
            if (setting == "inherit") continue;
            if (rule == "spacing.comparisonOperators" && comparison.Contains(left.Offset) && comparison.Contains(right.Offset)) setting = "remove";
            var replacement = setting == "insert" ? " " : string.Empty;
            if (gap != replacement) edits.Add(new TextEdit(new SqlTextSpan(start, length), replacement));
        }
        return edits;
    }

    private static string? SelectRule(TSqlParserToken left, TSqlParserToken right,
        HashSet<int> arithmetic, HashSet<int> functionOpens,
        HashSet<int> functionCloses, HashSet<int> emptyFunctionOpens)
    {
        if (right.Text == ";") return "spacing.beforeSemicolon";
        if (right.Text == ",") return "spacing.beforeComma";
        if (left.Text == ",") return "spacing.afterComma";
        if (right.Text == ".") return "spacing.beforeDot";
        if (left.Text == ".") return "spacing.afterDot";
        if (right.Text == "::") return "spacing.beforeScopeResolution";
        if (left.Text == "::") return "spacing.afterScopeResolution";
        if (right.Text == "(" && functionOpens.Contains(right.Offset))
            return "spacing.beforeFunctionArguments";
        if (left.Text == "(" && emptyFunctionOpens.Contains(left.Offset) && right.Text == ")")
            return "spacing.withinEmptyFunctionArguments";
        if ((left.Text == "(" && functionOpens.Contains(left.Offset))
            || (right.Text == ")" && functionCloses.Contains(right.Offset)))
            return "spacing.withinFunctionArguments";
        if (arithmetic.Contains(left.Offset) || arithmetic.Contains(right.Offset))
            return "spacing.arithmeticOperators";
        return null;
    }

    internal static bool RequiresSpaceBeforeComment(TSqlParserToken token, FormattingOptions options) =>
        (IsArithmetic(token.Text) && Get(options, "spacing.arithmeticOperators") == "insert")
        || (token.TokenType is TSqlTokenType.Not or TSqlTokenType.And or TSqlTokenType.Or
            or TSqlTokenType.EqualsSign or TSqlTokenType.LessThan or TSqlTokenType.GreaterThan
            && Get(options, "spacing.comparisonOperators") == "insert");

    private static bool IsArithmetic(string text) => text is "+" or "-" or "*" or "/" or "%"
        or "&" or "|" or "^";

    private static bool Comment(TSqlParserToken token) => token.TokenType is
        TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment;

    private static bool Meaningful(TSqlParserToken token) => token.TokenType is not
        (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile) && token.Text.Length > 0;

    private static string Get(FormattingOptions options, string key) =>
        options.Rules.Catalog.TryGet(key, out _) ? options.Rules.Get(key).Choice : "inherit";

    internal static bool SameTokens(SqlParseResult before, SqlParseResult after)
    {
        var a = before.Tokens.Where(Meaningful).ToArray();
        var b = after.Tokens.Where(Meaningful).ToArray();
        return a.Length == b.Length && a.Zip(b, (left, right) =>
            left.TokenType == right.TokenType && left.Text == right.Text).All(equal => equal);
    }
}
