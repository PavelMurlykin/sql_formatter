using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

internal static class CommentFormatting
{
    internal static bool MayApply(string source, FormattingOptions options) =>
        CommentGroups.MayApply(source, options) || CommentDecorations.MayApply(source, options);

    internal static IReadOnlyList<TextEdit> Plan(SqlParseResult parsed, FormattingOptions options, ISqlParser parser,
        CancellationToken cancellationToken, SqlTextSpan? selection = null, List<FormatterDiagnostic>? notices = null)
    {
        var groups = CommentGroups.Plan(parsed, options, parser, cancellationToken, selection, notices);
        if (!parsed.ParseSucceeded || !CommentDecorations.MayApply(parsed.Source, options)) return groups;
        // A group rewrite owns every token it covers. Individual decoration
        // edits can change only the remaining, disjoint comment tokens.
        return groups.Concat(CommentDecorations.Plan(parsed, options, parser, cancellationToken, selection, notices)
            .Where(edit => !groups.Any(group => Overlaps(group.Span, edit.Span))))
            .OrderBy(edit => edit.Span.StartOffset).ToArray();
    }

    internal static string Apply(string source, FormattingOptions options, ISqlParser parser,
        SqlDialectVersion dialect, CancellationToken cancellationToken, SqlTextSpan? selection = null)
    {
        if (!MayApply(source, options)) return source;
        var parsed = parser.Parse(source, dialect, cancellationToken);
        var edits = Plan(parsed, options, parser, cancellationToken, selection);
        if (edits.Count == 0) return source;
        var output = KeywordCasing.Apply(source, edits, cancellationToken);
        var after = parser.Parse(output, dialect, cancellationToken);
        return SqlTokenSafety.PreservesCommentEdits(parsed, after, options, parser, cancellationToken, selection)
            ? output : source;
    }

    internal static bool Overlaps(SqlTextSpan left, SqlTextSpan right) =>
        left.StartOffset < right.EndOffset && right.StartOffset < left.EndOffset;
}
