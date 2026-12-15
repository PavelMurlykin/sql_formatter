using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

internal static partial class ProfileLayout
{
    internal static bool MayHaveSingleLineCalls(FormattingOptions options, string source, int start, int length) =>
        NativeRules.Get(options, "layout.concatSingleLine").Choice != "inherit"
            && source.IndexOf("CONCAT", start, length, StringComparison.OrdinalIgnoreCase) >= 0
        || NativeRules.Get(options, "layout.windowFunctionSingleLine").Boolean
            && source.IndexOf("OVER", start, length, StringComparison.OrdinalIgnoreCase) >= 0;

    internal static IEnumerable<FunctionCall> SingleLineCalls(IReadOnlyList<TSqlFragment> nodes, FormattingOptions options)
    {
        var mode = NativeRules.Get(options, "layout.concatSingleLine").Choice;
        var windows = NativeRules.Get(options, "layout.windowFunctionSingleLine").Boolean;
        var handlers = mode == "errorLogging"
            ? nodes.OfType<TryCatchStatement>().Select(t => t.CatchStatements).ToArray()
            : Array.Empty<StatementList>();
        var messages = handlers.Length > 0
            ? nodes.OfType<FunctionCall>().Where(f => BuiltIn(f, "ERROR_MESSAGE") && f.Parameters.Count == 0).ToArray()
            : Array.Empty<FunctionCall>();
        return nodes.OfType<FunctionCall>().Where(Matches);

        bool Matches(FunctionCall call)
        {
            // The enclosing FunctionCall includes the complete frame through the
            // closing parenthesis. A SELECT alias or a list comma is outside it.
            if (call.OverClause is { } over)
                return windows && End(over) == End(call)
                    && over.ScriptTokenStream[over.LastTokenIndex].TokenType == TSqlTokenType.RightParenthesis;
            if (mode == "inherit" || !BuiltIn(call, "CONCAT")) return false;
            return mode == "always" || handlers.Any(handler => Contains(handler, call))
                && messages.Any(message => Contains(call, message));
        }

        static bool BuiltIn(FunctionCall f, string name) =>
            f.CallTarget is null && f.OverClause is null && f.WithinGroupClause is null
            && f.FunctionName.QuoteType == QuoteType.NotQuoted
            && f.FunctionName.Value.Equals(name, StringComparison.OrdinalIgnoreCase);
        static bool Contains(TSqlFragment parent, TSqlFragment child) =>
            parent.StartOffset <= child.StartOffset && End(child) <= End(parent);
    }

    internal static IReadOnlyList<TextEdit> SingleLineEdits(SqlParseResult parsed, IEnumerable<FunctionCall> calls,
        FormattingOptions options, CancellationToken cancellationToken, SqlTextSpan? selection = null)
    {
        var windows = NativeRules.Get(options, "layout.windowFunctionSingleLine").Boolean;
        var protectedSpans = SqlSyntaxPolicy.ProtectedSpans(parsed, options);
        var edits = new List<TextEdit>();
        int lastEnd = -1;
        // An outer call absorbs its nested calls. Siblings remain independent.
        foreach (var call in calls.OrderBy(f => f.StartOffset))
        {
            cancellationToken.ThrowIfCancellationRequested();
            int start = call.StartOffset, end = End(call);
            if (start < lastEnd || selection is { } span && (start < span.StartOffset || end > span.EndOffset)) continue;
            if (protectedSpans.Any(p => start < p.EndOffset && end > p.StartOffset)
                || HasComment(parsed, start, end)) continue;
            var flat = Flat(parsed, start, end, spaceAroundOver: windows);
            if (ContainsNewline(flat)) continue;
            lastEnd = end;
            if (flat != parsed.Source.Substring(start, call.FragmentLength))
                edits.Add(new TextEdit(new SqlTextSpan(start, call.FragmentLength), flat));
        }
        return edits;
    }
}
