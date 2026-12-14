using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

internal static partial class ProfileLayout
{
    // Null means the enclosing statement has no matching calls. An empty list
    // means the rule applies, but no complete, safe expression needs an edit.
    internal static IReadOnlyList<TextEdit>? SingleLineEdits(SqlParseResult parsed, IReadOnlyList<TSqlFragment> nodes,
        FormattingOptions options, CancellationToken cancellationToken, TSqlStatement? statement = null, SqlTextSpan? selection = null)
    {
        var mode = NativeRules.Get(options, "layout.concatSingleLine").Choice;
        if (mode == "inherit") return null;
        var calls = nodes.OfType<FunctionCall>().Where(f => BuiltIn(f, "CONCAT"));
        if (statement is not null) calls = calls.Where(call => Contains(statement, call));
        if (mode == "errorLogging")
        {
            var handlers = nodes.OfType<TryCatchStatement>().Select(t => t.CatchStatements).ToArray();
            if (handlers.Length == 0) return null;
            var messages = nodes.OfType<FunctionCall>()
                .Where(f => BuiltIn(f, "ERROR_MESSAGE") && f.Parameters.Count == 0).ToArray();
            calls = calls.Where(call => handlers.Any(handler => Contains(handler, call))
                && messages.Any(message => Contains(call, message)));
        }

        var protectedSpans = SqlSyntaxPolicy.ProtectedSpans(parsed, options);
        List<TextEdit>? edits = null;
        int lastEnd = -1;
        // An outer call absorbs its nested calls. Siblings remain independent.
        foreach (var call in calls.OrderBy(f => f.StartOffset))
        {
            cancellationToken.ThrowIfCancellationRequested();
            edits ??= new List<TextEdit>();
            int start = call.StartOffset, end = End(call);
            if (start < lastEnd || selection is { } span && (start < span.StartOffset || end > span.EndOffset)) continue;
            if (protectedSpans.Any(p => start < p.EndOffset && end > p.StartOffset)
                || HasComment(parsed, start, end)) continue;
            var flat = Flat(parsed, call);
            if (ContainsNewline(flat)) continue;
            lastEnd = end;
            if (flat != parsed.Source.Substring(start, call.FragmentLength))
                edits.Add(new TextEdit(new SqlTextSpan(start, call.FragmentLength), flat));
        }
        return edits;

        static bool BuiltIn(FunctionCall f, string name) =>
            f.CallTarget is null && f.OverClause is null && f.WithinGroupClause is null
            && f.FunctionName.QuoteType == QuoteType.NotQuoted
            && f.FunctionName.Value.Equals(name, StringComparison.OrdinalIgnoreCase);
        static bool Contains(TSqlFragment parent, TSqlFragment child) =>
            parent.StartOffset <= child.StartOffset && End(child) <= End(parent);
    }
}
