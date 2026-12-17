using System.Text;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

internal static class NestedReplaceLayout
{
    internal const string Key = "layout.nestedReplace";

    internal static bool Enabled(FormattingOptions options) => NativeRules.Get(options, Key).Choice == "fitWidth";
    internal static bool MayApply(string source, FormattingOptions options) =>
        Enabled(options) && source.IndexOf("REPLACE", StringComparison.OrdinalIgnoreCase) >= 0;

    internal static IEnumerable<Chain> Find(SqlParseResult parsed, IEnumerable<TSqlFragment> nodes,
        FormattingOptions options, CancellationToken cancellationToken)
    {
        if (!MayApply(parsed.Source, options)) yield break;
        var candidates = nodes.OfType<FunctionCall>().Where(IsReplace).ToArray();
        var children = new HashSet<int>(candidates.Select(c => c.Parameters[0]).OfType<FunctionCall>()
            .Select(c => c.StartOffset));
        var protectedSpans = SqlSyntaxPolicy.ProtectedSpans(parsed, options, force: true);
        foreach (var call in candidates.Where(c => !children.Contains(c.StartOffset)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var span = new SqlTextSpan(call.StartOffset, call.FragmentLength);
            if (protectedSpans.Any(p => CommentFormatting.Overlaps(p, span))) continue;
            if (Read(parsed, call) is { } chain) yield return chain;
        }
    }

    internal static Chain? Read(SqlParseResult parsed, ScalarExpression? root)
    {
        if (root is not FunctionCall outer || !IsReplace(outer)) return null;
        var calls = new List<FunctionCall>();
        ScalarExpression expression = outer;
        while (expression is FunctionCall call && IsReplace(call))
        {
            if (call.Parameters[1] is not StringLiteral || call.Parameters[2] is not StringLiteral) return null;
            calls.Add(call);
            expression = call.Parameters[0];
        }
        if (calls.Count < 2 || expression is not (VariableReference or ColumnReferenceExpression or StringLiteral)) return null;
        var tokens = parsed.Tokens;
        // All generated text comes from the original parsed tokens. Refuse
        // comments and multiline literals before changing any whitespace.
        for (int i = outer.FirstTokenIndex; i <= outer.LastTokenIndex; i++)
        {
            var token = tokens[i];
            if (token.TokenType != TSqlTokenType.WhiteSpace && (token.TokenType is TSqlTokenType.SingleLineComment
                or TSqlTokenType.MultilineComment || token.Text.IndexOfAny(new[] { '\r', '\n' }) >= 0)) return null;
        }
        var openers = new string[calls.Count];
        var closers = new string[calls.Count];
        for (int i = 0; i < calls.Count; i++)
        {
            var call = calls[i];
            var child = call.Parameters[0];
            var head = Slice(call.FirstTokenIndex, child.FirstTokenIndex - 1);
            if (head.Length != 2 || head[1].TokenType != TSqlTokenType.LeftParenthesis) return null;
            openers[i] = head[0].Text + head[1].Text;

            var tail = Slice(CoreLast(child) + 1, CoreLast(call));
            int n = child is PrimaryExpression { Collation: not null } ? 2 : 0;
            if (tail.Length != n + 5 || n == 2 && tail[0].TokenType != TSqlTokenType.Collate
                || tail[n].TokenType != TSqlTokenType.Comma || tail[n + 2].TokenType != TSqlTokenType.Comma
                || tail[n + 4].TokenType != TSqlTokenType.RightParenthesis) return null;
            closers[i] = (n == 0 ? "" : tail[0].Text + " " + tail[1].Text)
                + tail[n].Text + " " + tail[n + 1].Text + tail[n + 2].Text + " " + tail[n + 3].Text + tail[n + 4].Text;
        }
        string LeafText() => string.Concat(Slice(expression.FirstTokenIndex, CoreLast(expression)).Select(t => t.Text));
        string OuterCollation() => string.Concat(Slice(CoreLast(outer) + 1, outer.LastTokenIndex).Select(t => " " + t.Text));
        return new Chain(new SqlTextSpan(outer.StartOffset, outer.FragmentLength),
            openers, LeafText(), closers, OuterCollation());

        int CoreLast(ScalarExpression e)
        {
            if (e is not PrimaryExpression { Collation: { } collation }) return e.LastTokenIndex;
            int i = collation.FirstTokenIndex - 1;
            while (tokens[i].TokenType == TSqlTokenType.WhiteSpace) i--;
            i--;
            while (tokens[i].TokenType == TSqlTokenType.WhiteSpace) i--;
            return i;
        }

        TSqlParserToken[] Slice(int first, int last) => tokens.Skip(first).Take(last - first + 1)
            .Where(t => t.TokenType != TSqlTokenType.WhiteSpace).ToArray();
    }

    private static bool IsReplace(FunctionCall call) => call.CallTarget is null && call.Parameters.Count == 3
        && call.FunctionName.QuoteType == QuoteType.NotQuoted
        && call.FunctionName.Value.Equals("REPLACE", StringComparison.OrdinalIgnoreCase);

    internal sealed class Chain
    {
        private readonly string[] openers;
        private readonly string leaf;
        private readonly string[] closers;
        private readonly string collation;

        internal Chain(SqlTextSpan span, string[] openers, string leaf, string[] closers, string collation)
        {
            Span = span;
            this.openers = openers;
            this.leaf = leaf;
            this.closers = closers;
            this.collation = collation;
        }

        internal SqlTextSpan Span { get; }

        internal bool NeedsLayout(string source, FormattingOptions options)
        {
            int column = Column(source, Span.StartOffset, options.Indent.Size);
            int flatWidth = openers.Sum(x => x.Length) + leaf.Length + closers.Sum(x => x.Length) + collation.Length;
            return column + Math.Max(flatWidth, Width(options.Indent.Size, 0)) + TailWidth(source) > options.General.MaxLineWidth;
        }

        internal string? Render(string source, FormattingOptions options, string terminal = "", bool includeLineTail = true)
        {
            int column = Column(source, Span.StartOffset, options.Indent.Size);
            int trailing = terminal.Length + (includeLineTail ? TailWidth(source) : 0);
            int step = options.Indent.Size;
            while (step > 0 && column + Width(step, trailing) > options.General.MaxLineWidth)
                step--;
            if (step < 1) return null;
            var result = new StringBuilder(openers[0]);
            for (int i = 1; i < openers.Length; i++) Line(i, openers[i]);
            Line(openers.Length, leaf);
            for (int i = closers.Length - 1; i >= 0; i--) Line(i, closers[i]);
            return result.Append(collation).Append(terminal).ToString();

            void Line(int depth, string text) => result.Append(options.General.Newline).Append(' ', column + depth * step).Append(text);
        }

        private int Width(int step, int trailing)
        {
            int max = openers.Length * step + leaf.Length;
            for (int i = 0; i < openers.Length; i++)
                max = Math.Max(max, i * step + Math.Max(openers[i].Length, closers[i].Length + (i == 0 ? collation.Length + trailing : 0)));
            return max;
        }

        private int TailWidth(string source)
        {
            int end = Span.EndOffset;
            while (end < source.Length && source[end] is not ('\r' or '\n')) end++;
            return end - Span.EndOffset;
        }

        private static int Column(string source, int offset, int indentSize)
        {
            int start = offset;
            while (start > 0 && source[start - 1] is not ('\r' or '\n')) start--;
            return SqlWhitespace.ExpandTabs(source.Substring(start, offset - start), 0, indentSize).Length;
        }
    }
}
