using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

public static partial class SqlTokenSafety
{
    // Match property paths as well as node kinds. In particular a comparison
    // under JOIN ... ON must not migrate to WHERE, or to a different join.
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> SyntaxProperties = new();

    internal static bool EquivalentSyntax(SqlParseResult before, SqlParseResult after,
        FormattingOptions options, CancellationToken cancellationToken)
    {
        if (!before.ParseSucceeded || !after.ParseSucceeded || before.ParserVersion != after.ParserVersion) return false;
        if (!Comments(before).SequenceEqual(Comments(after))) return false;
        var simplify = NativeRules.Get(options, "syntax.simplifyGrouping").Boolean;
        var top = NativeRules.Get(options, "syntax.parenthesizeTop").Boolean;
        var comparison = NativeRules.Get(options, "syntax.standardComparisons").Boolean;
        var spelling = NativeRules.Get(options, "syntax.keywordSpelling").Boolean;
        var types = NativeRules.Get(options, "syntax.canonicalTypes").Boolean;
        var dates = new Dictionary<IdentifierLiteral, string>();
        var pending = new Stack<(object? Left, object? Right)>();
        pending.Push((before.Root, after.Root));
        while (pending.Count != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (left, right) = pending.Pop();
            if (ReferenceEquals(left, right)) continue;
            if (simplify)
            {
                while (left is ParenthesisExpression { Collation: null } pair) left = pair.Expression;
                while (left is BooleanParenthesisExpression condition) left = condition.Expression;
                while (right is ParenthesisExpression { Collation: null } pair) right = pair.Expression;
                while (right is BooleanParenthesisExpression condition) right = condition.Expression;
            }
            if (left == null || right == null || left.GetType() != right.GetType()) return false;
            if (left is IList a && right is IList b)
            {
                if (a.Count != b.Count) return false;
                for (int i = 0; i < a.Count; i++) pending.Push((a[i], b[i]));
                continue;
            }
            if (left is not TSqlFragment node)
            {
                if (!left.Equals(right)) return false;
                continue;
            }

            if (spelling && node is FunctionCall call && SyntaxConventions.DatePart(call) is { } part)
                dates[(IdentifierLiteral)call.Parameters[0]] = part;
            if (types && node is SqlDataTypeReference source && right is SqlDataTypeReference target
                && SyntaxConventions.CanonicalType(source) is { } type
                && target.FirstTokenIndex == target.LastTokenIndex
                && target.Name?.BaseIdentifier.QuoteType == QuoteType.NotQuoted
                && type.Equals(target.Name.BaseIdentifier.Value, StringComparison.OrdinalIgnoreCase)
                && target.SqlDataTypeOption == (type == "INT" ? SqlDataTypeOption.Int : SqlDataTypeOption.Rowversion))
                continue;

            foreach (var property in SyntaxProperties.GetOrAdd(node.GetType(), Properties))
            {
                object? x = property.GetValue(node), y = property.GetValue(right);
                NormalizeBlock(node, property.Name, options, ref x, ref y);
                if (node is TSqlScript && property.Name == nameof(TSqlScript.TrailingGoCount)
                    && x is int oldCount && y is int newCount && newCount > 0 && newCount < oldCount
                    && NativeRules.Get(options, "syntax.collapseEmptyBatches").Boolean) continue;
                if (top && node is TopRowFilter && property.Name == nameof(TopRowFilter.Expression)
                    && x is IntegerLiteral && y is ParenthesisExpression { Collation: null } wrapper)
                    y = wrapper.Expression;
                if (node is ExpressionWithSortOrder && x is SortOrder.NotSpecified && y is SortOrder.Ascending
                    && NativeRules.Get(options, "syntax.explicitSortDirections").Boolean) continue;
                if (comparison && x is BooleanComparisonType op && !x.Equals(y))
                    x = op switch
                    {
                        BooleanComparisonType.NotEqualToExclamation => BooleanComparisonType.NotEqualToBrackets,
                        BooleanComparisonType.NotGreaterThan => BooleanComparisonType.LessThanOrEqualTo,
                        BooleanComparisonType.NotLessThan => BooleanComparisonType.GreaterThanOrEqualTo,
                        _ => op
                    };
                if (node is IdentifierLiteral date && property.Name == nameof(Literal.Value)
                    && dates.TryGetValue(date, out var canonical) && y is string text
                    && canonical.Equals(text, StringComparison.OrdinalIgnoreCase)) continue;
                if (!Equals(x, y)) pending.Push((x, y));
            }
        }
        return true;
    }

    // Normalize only the authorized parent-child edge. Never flatten a
    // statement list globally: an ELSE, loop, handler or label may change owner.
    private static void NormalizeBlock(TSqlFragment owner, string property, FormattingOptions options,
        ref object? before, ref object? after)
    {
        if (owner is ProcedureStatementBody or TriggerStatementBody
            && property == nameof(ProcedureStatementBody.StatementList)
            && before is StatementList { Statements.Count: > 0 } source
            && source.Statements[0] is not BeginEndBlockStatement
            && after is StatementList { Statements.Count: 1 } target
            && target.Statements[0] is BeginEndBlockStatement body and not BeginEndAtomicBlockStatement
            && NativeRules.Get(options, "syntax.wrapModuleBodies").Boolean)
        {
            after = body.StatementList;
            return;
        }

        bool alternative = owner is IfStatement && property == nameof(IfStatement.ElseStatement);
        if (alternative && before is not BeginEndAtomicBlockStatement
            && before is BeginEndBlockStatement { StatementList.Statements.Count: 1 } wrapper
            && wrapper.StatementList.Statements[0] is IfStatement nested && after is IfStatement
            && NativeRules.Get(options, "syntax.flattenElseIf").Boolean)
        {
            before = nested;
            return;
        }
        if (before is not TSqlStatement || before is BeginEndBlockStatement or LabelStatement
            || after is BeginEndAtomicBlockStatement
            || after is not BeginEndBlockStatement { StatementList.Statements.Count: 1 } block) return;
        if ((owner is IfStatement && (property == nameof(IfStatement.ThenStatement)
                || alternative && before is not IfStatement) && NativeRules.Get(options, "syntax.wrapIfBranches").Boolean)
            || (owner is WhileStatement && property == nameof(WhileStatement.Statement)
                && NativeRules.Get(options, "syntax.wrapWhileBodies").Boolean))
            after = block.StatementList.Statements[0];
    }

    private static PropertyInfo[] Properties(Type type) => type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
        .Where(p => p.DeclaringType != typeof(TSqlFragment) && p.GetIndexParameters().Length == 0 && p.CanRead)
        .ToArray();

    private static IEnumerable<string> Comments(SqlParseResult parsed) => parsed.Tokens
        .Where(t => t.TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment)
        .Select(t => t.Text);
}
