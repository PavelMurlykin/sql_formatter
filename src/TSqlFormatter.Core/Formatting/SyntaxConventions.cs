using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

/// <summary>Optional syntax spellings. Only parsed roles authorize edits.</summary>
internal sealed partial class SyntaxConventions
{
    private static readonly string[] Keys =
    {
        "syntax.explicitAliases",
        "syntax.expressionAliases",
        "syntax.keywordSpelling",
        "syntax.standardComparisons",
        "syntax.twoWordJoins",
        "syntax.explicitTransactions",
        "syntax.parenthesizeTop",
        "syntax.explicitTableHints",
        "syntax.simplifyGrouping",
        "syntax.canonicalTypes",
        "syntax.omitDeclarationAs",
        "syntax.omitParameterParentheses",
        "syntax.collapseEmptyBatches",
        "syntax.explicitSortDirections",
        "syntax.wrapModuleBodies",
        "syntax.wrapIfBranches",
        "syntax.wrapWhileBodies",
        "syntax.flattenElseIf",
        "syntax.separateThrow",
    };

    internal static bool Enabled(FormattingOptions options) =>
        Keys.Any(key => NativeRules.Get(options, key).Boolean);

    internal static FormattingOptions Disable(FormattingOptions options)
    {
        var rules = options.Rules;
        foreach (var key in Keys)
            if (NativeRules.Get(options, key).Boolean)
                rules = rules.With(key, RuleValue.FromBoolean(false));
        return options.With(rules: rules);
    }

    private readonly SqlParseResult parsed;
    private readonly IReadOnlyList<TSqlParserToken> tokens;
    private readonly IReadOnlyList<SqlTextSpan> protectedSpans;
    private readonly SqlTextSpan? selection;
    private readonly HashSet<string> rules;
    private readonly List<TextEdit> edits = new();
    private readonly bool lower;
    private readonly bool singleSpaceAs;

    private SyntaxConventions(SqlParseResult parsed, FormattingOptions options, SqlTextSpan? selection)
    {
        this.parsed = parsed;
        tokens = parsed.Tokens;
        this.selection = selection;
        protectedSpans = SqlSyntaxPolicy.ProtectedSpans(parsed, options);
        rules = new HashSet<string>(Keys.Where(k => NativeRules.Get(options, k).Boolean));
        singleSpaceAs = !options.Alignment.SelectAliases
            && NativeRules.Get(options, "layout.parenthesesStyle").Choice == "expandedToStatement";
        var casing = NativeRules.Get(options, "textCase.keyword").Choice;
        lower = casing == "lower" || casing == "inherit" && options.Keywords.Case == KeywordCase.Lower;
    }

    internal static string Apply(SqlParseResult parsed, FormattingOptions options, ISqlParser parser,
        CancellationToken cancellationToken, SqlTextSpan? selection)
    {
        if (!parsed.ParseSucceeded) return parsed.Source;
        var pass = new SyntaxConventions(parsed, options, selection);
        var nodes = new SqlFragmentWalker().Walk(parsed.Root!, cancellationToken);
        pass.CollectBlocks(nodes, options, cancellationToken);
        if (pass.edits.Count > 0)
        {
            var changed = pass.Validate(options, parser, cancellationToken);
            if (selection is { } span)
                selection = new SqlTextSpan(span.StartOffset, span.Length + changed.Source.Length - parsed.Source.Length);
            if (changed != parsed)
                nodes = new SqlFragmentWalker().Walk(changed.Root!, cancellationToken);
            pass = new SyntaxConventions(changed, options, selection);
        }
        pass.Collect(nodes, cancellationToken);
        return pass.Validate(options, parser, cancellationToken).Source;
    }

    private SqlParseResult Validate(FormattingOptions options, ISqlParser parser, CancellationToken cancellationToken)
    {
        if (edits.Count == 0) return parsed;
        var ordered = edits.OrderBy(e => e.Span.StartOffset).ThenBy(e => e.Span.Length).ToArray();
        for (int i = 1; i < ordered.Length; i++)
            if (ordered[i].Span.StartOffset < ordered[i - 1].Span.EndOffset) return parsed;
        var output = KeywordCasing.Apply(parsed.Source, ordered, cancellationToken);
        var after = parser.Parse(output, parsed.RequestedDialect, cancellationToken);
        return SqlTokenSafety.EquivalentSyntax(parsed, after, options, cancellationToken) ? after : parsed;
    }

    private void Collect(IReadOnlyList<TSqlFragment> nodes, CancellationToken ct)
    {
        var tops = new HashSet<ScalarExpression>(nodes.OfType<TopRowFilter>().Select(t => t.Expression));
        foreach (var node in nodes)
        {
            ct.ThrowIfCancellationRequested();
            switch (node)
            {
                case SelectScalarExpression { ColumnName.Identifier: { } alias } column:
                    if (alias.FirstTokenIndex < column.Expression.FirstTokenIndex)
                        MoveAlias(column, alias);
                    else
                        AddAs(alias);
                    break;
                case TableReferenceWithAlias { Alias: { } name }:
                    AddAs(name);
                    break;
            }
            switch (node)
            {
                case BooleanComparisonExpression comparison when On("standardComparisons"):
                    Comparison(comparison);
                    break;
                case OrderByClause order when On("explicitSortDirections")
                    && order.OrderByElements.Any(item => item.SortOrder == SortOrder.Descending):
                    foreach (var item in order.OrderByElements)
                        if (item.SortOrder == SortOrder.NotSpecified && Allowed(item))
                            edits.Add(new TextEdit(new SqlTextSpan(End(item.LastTokenIndex), 0), " " + Word("ASC")));
                    break;
                case QualifiedJoin join:
                    Join(join);
                    break;
                case NamedTableReference table when On("explicitTableHints") && table.TableHints.Count > 0:
                    Hints(table);
                    break;
                case TopRowFilter { Expression: IntegerLiteral number } when On("parenthesizeTop"):
                    Replace(number.FirstTokenIndex, "(" + number.Value + ")");
                    break;
                case TransactionStatement transaction:
                    Transaction(transaction);
                    break;
                case ExecuteStatement execute when On("keywordSpelling"):
                    if (Is(execute.FirstTokenIndex, "EXECUTE")) Replace(execute.FirstTokenIndex, Word("EXEC"));
                    break;
                case ExecuteParameter { IsOutput: true } parameter:
                    Output(parameter);
                    break;
                case DeclareVariableElement variable:
                    if (variable is ProcedureParameter { Modifier: ParameterModifier.Output }) Output(variable);
                    if (On("omitDeclarationAs") && variable.DataType != null)
                    {
                        var i = Prev(variable.DataType.FirstTokenIndex);
                        if (i > variable.VariableName.LastTokenIndex && Is(i, "AS")) RemoveWord(i);
                    }
                    break;
                case ProcedureStatementBody procedure:
                    Procedure(procedure);
                    break;
                case DropProcedureStatement drop when On("keywordSpelling"):
                    int proc = Next(drop.FirstTokenIndex);
                    if (Is(proc, "PROC")) Replace(proc, Word("PROCEDURE"));
                    break;
                case FunctionCall call when On("keywordSpelling"):
                    if (DatePart(call) is { } part)
                        Replace(call.Parameters[0].FirstTokenIndex, Word(part));
                    break;
                case SqlDataTypeReference type when On("canonicalTypes"):
                    if (CanonicalType(type) is { } canonical) Replace(type.FirstTokenIndex, Word(canonical));
                    break;
                case ParenthesisExpression pair when On("simplifyGrouping") && !tops.Contains(pair):
                    if (pair.Collation == null && (pair.Expression is ParenthesisExpression || Simple(pair.Expression)))
                        Unwrap(pair);
                    break;
            }
        }
        if (On("collapseEmptyBatches")) CollapseBatches();
    }

    private void AddAs(Identifier alias)
    {
        if (!On("explicitAliases")) return;
        int previous = Prev(alias.FirstTokenIndex);
        if (previous < 0 || !Allowed(alias)) return;
        bool existing = Is(previous, "AS");
        if (existing && !singleSpaceAs) return;
        int left = existing ? Prev(previous) : previous;
        if (left < 0 || !Allowed(End(left), alias.StartOffset + alias.FragmentLength)) return;
        // A trailing line comment must never swallow the new keyword or its alias.
        for (int i = left + 1; i < alias.FirstTokenIndex; i++)
            if (Comment(i)) return;
        int start = End(left);
        var gap = parsed.Source.Substring(start, alias.StartOffset - start);
        string replacement = " " + (existing ? tokens[previous].Text : Word("AS")) + " ";
        if (gap != replacement)
            edits.Add(new TextEdit(new SqlTextSpan(start, gap.Length), replacement));
    }

    private void MoveAlias(SelectScalarExpression column, Identifier alias)
    {
        if (!On("expressionAliases") || !Allowed(column) || HasComment(column)) return;
        int equals = Next(alias.LastTokenIndex);
        if (!Is(equals, "=") || Next(equals) != column.Expression.FirstTokenIndex) return;
        int start = alias.StartOffset, end = column.Expression.StartOffset;
        var name = parsed.Source.Substring(start, alias.FragmentLength);
        edits.Add(new TextEdit(new SqlTextSpan(start, end - start), ""));
        edits.Add(new TextEdit(new SqlTextSpan(end + column.Expression.FragmentLength, 0), " " + Word("AS") + " " + name));
    }

    private void Comparison(BooleanComparisonExpression comparison)
    {
        var op = comparison.ComparisonType switch
        {
            BooleanComparisonType.NotEqualToExclamation => "<>",
            BooleanComparisonType.NotGreaterThan => "<=",
            BooleanComparisonType.NotLessThan => ">=",
            _ => null
        };
        if (op == null) return;
        int a = Next(comparison.FirstExpression.LastTokenIndex), b = Prev(comparison.SecondExpression.FirstTokenIndex);
        if (a > b || !Allowed(tokens[a].Offset, End(b))) return;
        var old = parsed.Source.Substring(tokens[a].Offset, End(b) - tokens[a].Offset);
        if (old is "!=" or "!>" or "!<")
            edits.Add(new TextEdit(new SqlTextSpan(tokens[a].Offset, old.Length), op));
    }

    private void Join(QualifiedJoin join)
    {
        if (On("simplifyGrouping") && join.SearchCondition is BooleanParenthesisExpression condition)
            Unwrap(condition);
        if (!On("twoWordJoins") || join.JoinHint != JoinHint.None) return;
        int first = Next(join.FirstTableReference.LastTokenIndex);
        if (join.QualifiedJoinType == QualifiedJoinType.Inner && Is(first, "JOIN"))
            Prefix(first, Word("INNER"));
        else if (Is(first, "LEFT") || Is(first, "RIGHT") || Is(first, "FULL"))
        {
            int outer = Next(first);
            if (Is(outer, "OUTER") && Is(Next(outer), "JOIN")) RemoveWord(outer);
        }
    }

    private void Hints(NamedTableReference table)
    {
        var hints = table.TableHints;
        int open = Prev(hints[0].FirstTokenIndex);
        int close = Next(hints[hints.Count - 1].LastTokenIndex);
        if (!Is(open, "(") || !Is(close, ")") || !Allowed(tokens[open].Offset, End(close))) return;
        if (!Is(Prev(open), "WITH")) Prefix(open, Word("WITH"));
        for (int i = 1; i < hints.Count; i++)
        {
            int last = hints[i - 1].LastTokenIndex;
            if (Next(last) == hints[i].FirstTokenIndex)
                edits.Add(new TextEdit(new SqlTextSpan(End(last), 0), ","));
        }
    }

    private void Transaction(TransactionStatement statement)
    {
        int verb = statement.FirstTokenIndex, second = Next(verb);
        if (On("keywordSpelling") && Is(second, "TRAN")) Replace(second, Word("TRANSACTION"));
        if (!On("explicitTransactions") || statement.Name != null
            || statement is not (CommitTransactionStatement or RollbackTransactionStatement)) return;
        if (second > statement.LastTokenIndex || Is(second, ";"))
            Replace(verb, tokens[verb].Text + " " + Word("TRANSACTION"));
    }

    private void Output(TSqlFragment node)
    {
        if (On("keywordSpelling") && Is(node.LastTokenIndex, "OUT")) Replace(node.LastTokenIndex, Word("OUTPUT"));
    }

    private void Procedure(ProcedureStatementBody procedure)
    {
        int keyword = Next(procedure.FirstTokenIndex);
        if (Is(keyword, "OR")) keyword = Next(Next(keyword));
        if (On("keywordSpelling") && Is(keyword, "PROC")) Replace(keyword, Word("PROCEDURE"));
        if (!On("omitParameterParentheses") || procedure.Parameters.Count == 0) return;
        int open = Prev(procedure.Parameters[0].FirstTokenIndex);
        int close = Next(procedure.Parameters[procedure.Parameters.Count - 1].LastTokenIndex);
        if (!Is(open, "(") || !Is(close, ")") || !Allowed(tokens[open].Offset, End(close))) return;
        RemovePair(open, close);
    }

    private static bool Simple(ScalarExpression expression)
    {
        if (expression is UnaryExpression unary) expression = unary.Expression;
        return expression is Literal or VariableReference or ColumnReferenceExpression or ConvertCall or CastCall
            or FunctionCall { CallTarget: null, OverClause: null, FunctionName.QuoteType: QuoteType.NotQuoted };
    }

    private void Unwrap(TSqlFragment pair)
    {
        int open = pair.FirstTokenIndex, close = pair.LastTokenIndex;
        if (!Is(open, "(") || !Is(close, ")") || !Allowed(pair) || HasComment(pair)) return;
        RemovePair(open, close);
    }

    private void RemovePair(int open, int close)
    {
        Replace(open, open > 0 && !Space(open - 1) && !Is(open - 1, "(") ? " " : "");
        Replace(close, close + 1 < tokens.Count && tokens[close + 1].TokenType == TSqlTokenType.Identifier ? " " : "");
    }

    private void CollapseBatches()
    {
        int previous = -1;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (Space(i)) continue;
            if (tokens[i].TokenType == TSqlTokenType.Go && previous >= 0
                && tokens[previous].TokenType == TSqlTokenType.Go && tokens[i].Line > tokens[previous].Line
                && PlainEnd(i) && Allowed(tokens[previous].Offset, End(i)))
                edits.Add(new TextEdit(new SqlTextSpan(End(previous), End(i) - End(previous)), ""));
            previous = i;
        }
    }

    private bool PlainEnd(int index)
    {
        for (int j = index + 1; j < tokens.Count && tokens[j].Line == tokens[index].Line; j++)
            if (!Space(j) && tokens[j].TokenType != TSqlTokenType.EndOfFile) return false;
        return true;
    }

    internal static string? CanonicalType(SqlDataTypeReference type)
    {
        if (type.FirstTokenIndex != type.LastTokenIndex || type.Name?.BaseIdentifier.QuoteType != QuoteType.NotQuoted)
            return null;
        return type.Name.BaseIdentifier.Value.ToUpperInvariant() switch
        {
            "INTEGER" when type.SqlDataTypeOption == SqlDataTypeOption.Int => "INT",
            "TIMESTAMP" when type.SqlDataTypeOption == SqlDataTypeOption.Timestamp => "ROWVERSION",
            _ => null
        };
    }

    internal static string? DatePart(FunctionCall call)
    {
        if (call.CallTarget != null || call.FunctionName.QuoteType != QuoteType.NotQuoted
            || call.FunctionName.Value.ToUpperInvariant() is not ("DATEADD" or "DATEDIFF" or "DATEDIFF_BIG" or "DATENAME" or "DATEPART")
            || call.Parameters.Count == 0 || call.Parameters[0] is not IdentifierLiteral { QuoteType: QuoteType.NotQuoted } part)
            return null;
        return part.Value.ToUpperInvariant() switch
        {
            "YY" or "YYYY" => "YEAR",
            "QQ" or "Q" => "QUARTER",
            "MM" or "M" => "MONTH",
            "DY" or "Y" => "DAYOFYEAR",
            "DD" or "D" => "DAY",
            "WK" or "WW" => "WEEK",
            "DW" or "W" => "WEEKDAY",
            "HH" => "HOUR",
            "MI" or "N" => "MINUTE",
            "SS" or "S" => "SECOND",
            "MS" => "MILLISECOND",
            "MCS" => "MICROSECOND",
            "NS" => "NANOSECOND",
            "TZ" => "TZOFFSET",
            "ISOWK" or "ISOWW" => "ISO_WEEK",
            _ => null
        };
    }

    private bool On(string key) => rules.Contains("syntax." + key);
    private string Word(string value) => lower ? value.ToLowerInvariant() : value;
    private int End(int index) => tokens[index].Offset + tokens[index].Text.Length;
    private bool Is(int i, string text) => i >= 0 && i < tokens.Count && text.Equals(tokens[i].Text, StringComparison.OrdinalIgnoreCase);
    private bool Space(int i) => tokens[i].TokenType == TSqlTokenType.WhiteSpace;
    private bool Comment(int i) => tokens[i].TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment;
    private bool HasComment(TSqlFragment node)
    {
        for (int i = node.FirstTokenIndex; i <= node.LastTokenIndex; i++)
            if (Comment(i)) return true;
        return false;
    }

    private int Prev(int i)
    {
        while (--i >= 0 && (Space(i) || Comment(i))) { }
        return i;
    }

    private int Next(int i)
    {
        while (++i < tokens.Count && (Space(i) || Comment(i))) { }
        return i;
    }

    private bool Allowed(TSqlFragment node) => Allowed(node.StartOffset, node.StartOffset + node.FragmentLength);
    private bool Allowed(int start, int end) =>
        (selection == null || start >= selection.Value.StartOffset && end <= selection.Value.EndOffset)
        && !protectedSpans.Any(p => p.StartOffset < end && p.EndOffset > start);

    private void Replace(int i, string value)
    {
        if (Allowed(tokens[i].Offset, End(i)))
            edits.Add(new TextEdit(new SqlTextSpan(tokens[i].Offset, tokens[i].Text.Length), value));
    }

    private void Prefix(int i, string value) =>
        Replace(i, (i > 0 && !Space(i - 1) ? " " : "") + value + " " + tokens[i].Text);

    private void RemoveWord(int i)
    {
        int end = End(i);
        if (i + 1 < tokens.Count && Space(i + 1) && !tokens[i + 1].Text.Any(c => c is '\r' or '\n'))
            end = End(i + 1);
        if (Allowed(tokens[i].Offset, end))
            edits.Add(new TextEdit(new SqlTextSpan(tokens[i].Offset, end - tokens[i].Offset), ""));
    }
}
