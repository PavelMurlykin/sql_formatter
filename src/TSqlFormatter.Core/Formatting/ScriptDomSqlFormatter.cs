using System.Text;
using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Layout;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

/// <summary>Formats supported T-SQL constructs using ScriptDom tokens and syntax trees.</summary>
public sealed class ScriptDomSqlFormatter : ISqlFormatter
{
    private readonly ISqlParser _parser;

    public ScriptDomSqlFormatter(ISqlParser? parser = null)
    {
        _parser = parser ?? new ScriptDomSqlParser();
    }

    public FormatResult FormatPreview(string sample, FormattingOptions options, CancellationToken cancellationToken = default)
    {
        var request = FormatRequest.ForFile("preview.sql");
        var result = Format(sample, options, request, cancellationToken);
        if (!result.ParseSucceeded || !MergeConditionComments.MayApply(result.Text, options)
            && !CommentFormatting.MayApply(result.Text, options) && !NestedReplaceLayout.MayApply(result.Text, options)) return result;
        var notices = result.Diagnostics.ToList();
        var parsed = _parser.Parse(result.Text, request.Dialect, cancellationToken);
        MergeConditionComments.GetEdits(parsed, options, cancellationToken, joinGaps: false, notices: notices);
        CommentFormatting.Plan(parsed, options, _parser, cancellationToken, notices: notices);
        if (parsed.ParseSucceeded && parsed.Root is { } root)
            foreach (var chain in NestedReplaceLayout.Find(parsed, new SqlFragmentWalker().Walk(root, cancellationToken), options, cancellationToken))
                if (chain.NeedsLayout(result.Text, options) && chain.Render(result.Text, options) is null)
                    notices.Add(new FormatterDiagnostic("TSF3133", "The chain cannot fit the configured line width, even with one space per level.",
                        FormatterDiagnosticSeverity.Info, chain.Span));
        return new FormatResult(result.Text, result.Changed, true, result.Edits, notices);
    }

    public FormatResult Format(
        string source,
        FormattingOptions options,
        FormatRequest request,
        CancellationToken cancellationToken = default) =>
        Format(source, options, request, cancellationToken, rewriteComments: true);

    // Keep the profile during layout, but delay rewrites that can change the
    // comment token count until the original document and edit span are known.
    internal FormatResult FormatLayout(string source, FormattingOptions options, FormatRequest request,
        CancellationToken cancellationToken) => Format(source, options, request, cancellationToken, rewriteComments: false);

    private FormatResult Format(string source, FormattingOptions options, FormatRequest request,
        CancellationToken cancellationToken, bool rewriteComments)
    {
        var result = FormatSql(source, options, request, cancellationToken);
        if (!result.ParseSucceeded || result.Diagnostics.Count != 0) return result;
        if (rewriteComments && request.Scope == FormatScope.Document)
        {
            var decorated = CommentFormatting.Apply(result.Text, options, _parser, request.Dialect, cancellationToken);
            if (decorated != result.Text) result = decorated == source ? Unchanged(source, true)
                : new FormatResult(decorated, true, true, new[] { new TextEdit(new SqlTextSpan(0, source.Length), decorated) });
        }
        var finish = request.IsScriptFile && NativeRules.Get(options, "syntax.addFinalGo").Boolean;
        var trim = options.General.TrimTrailingWhitespace && request.Scope == FormatScope.Document
            && Regex.IsMatch(result.Text, @"[ \t](?=[\r\n]|\z)");
        if (!finish && !trim) return result;

        // Finish only after the SQL itself has stabilized. A GO must never enter
        // statement, selection, clipboard or query formatting via a nested call.
        var parsed = _parser.Parse(result.Text, request.Dialect, cancellationToken);
        var script = finish ? SqlSyntaxPolicy.FinishScript(parsed, options) : result.Text;
        if (trim)
        {
            var document = script == result.Text ? parsed : _parser.Parse(script, request.Dialect, cancellationToken);
            script = SqlWhitespace.TrimLineEnds(document, options, cancellationToken);
        }
        if (script == result.Text) return result;
        if (!SqlTokenSafety.PreservesScriptEnding(parsed, _parser.Parse(script, request.Dialect, cancellationToken)))
            return Unchanged(source, true, new FormatterDiagnostic("TSF3007",
                "The script terminator failed token validation. SQL was left unchanged.", FormatterDiagnosticSeverity.Warning));
        return script == source ? Unchanged(source, true) : new FormatResult(script, true, true,
            new[] { new TextEdit(new SqlTextSpan(0, source.Length), script) });
    }

    private FormatResult FormatSql(string source, FormattingOptions options, FormatRequest request, CancellationToken cancellationToken)
    {
        var first = FormatOnce(source, options, request, cancellationToken);
        // Enclosing layout changes anchors; syntax edits can also change width thresholds.
        // Normalize these interacting passes to a bounded fixed point.
        if (!first.Changed || !first.ParseSucceeded || request.Scope != FormatScope.Document
            || !SqlSyntaxPolicy.Enabled(options) && !MergeConditionComments.MayApply(source, options)
                && !options.Rules.Overrides.Values.Any(value => value.Kind == RuleValueKind.Indent
                && value.Indent.Style is "relativeSpaces" or "absoluteSpaces")) return first;
        var original = _parser.Parse(source, request.Dialect, cancellationToken);
        var current = first;
        var seen = new HashSet<string>(StringComparer.Ordinal) { source };
        const int maximumPasses = 8;
        for (var pass = 1; pass < maximumPasses; pass++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!seen.Add(current.Text)) break;
            var next = FormatOnce(current.Text, options, request, cancellationToken);
            if (next.Diagnostics.Any(d => d.Severity == FormatterDiagnosticSeverity.Error)) break;
            if (next.Text != current.Text) { current = next; continue; }
            if (!SqlTokenSafety.PreservesTokens(original,
                _parser.Parse(current.Text, request.Dialect, cancellationToken), options, cancellationToken))
                return Unchanged(source, true, new FormatterDiagnostic("TSF3007",
                    "Formatted tokens differ from the profile's permitted casing and syntax edits; SQL was left unchanged.",
                    FormatterDiagnosticSeverity.Warning));
            return new FormatResult(current.Text, current.Text != source, true,
                current.Text == source ? Array.Empty<TextEdit>() : new[] { new TextEdit(new SqlTextSpan(0, source.Length), current.Text) },
                first.Diagnostics);
        }
        return Unchanged(source, true, new FormatterDiagnostic("TSF3006",
            "Layout did not stabilize within eight passes; SQL was left unchanged.",
            FormatterDiagnosticSeverity.Warning));
    }

    private FormatResult FormatOnce(
        string source,
        FormattingOptions options,
        FormatRequest request,
        CancellationToken cancellationToken = default)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (options is null) throw new ArgumentNullException(nameof(options));
        if (request is null) throw new ArgumentNullException(nameof(request));
        cancellationToken.ThrowIfCancellationRequested();

        if (request.Scope == FormatScope.Statement && request.Selection is null)
        {
            return Unchanged(source, false, new FormatterDiagnostic(
                "TSF3000", "Statement formatting requires a caret position.",
                FormatterDiagnosticSeverity.Warning));
        }

        if (request.ParseFailureBehavior == ParseFailureBehavior.TokenFallback)
        {
            return Unchanged(source, false, new FormatterDiagnostic(
                "TSF3002", "Token fallback formatting is not currently supported.",
                FormatterDiagnosticSeverity.Error));
        }

        var parsed = _parser.Parse(source, request.Dialect, cancellationToken);
        if (!parsed.ParseSucceeded)
        {
            var diagnostics = parsed.Diagnostics.Count == 0
                ? new[] { new FormatterDiagnostic("TSF1000", "Parser did not produce a syntax tree.",
                    FormatterDiagnosticSeverity.Error) }
                : parsed.Diagnostics.Select(error => new FormatterDiagnostic(
                    "TSF1000", error.Message, FormatterDiagnosticSeverity.Error,
                    new SqlTextSpan(error.Offset, 0))).ToArray();
            if (parsed.Tokens.Any(token => string.Equals(token.Text, "COMPUTE", StringComparison.OrdinalIgnoreCase))
                && request.Dialect is not (SqlDialectVersion.Sql2008 or SqlDialectVersion.Auto))
                diagnostics = diagnostics.Concat(new[] { new FormatterDiagnostic("TSF3005",
                    "COMPUTE requires the SQL Server 2008 dialect; choose Sql2008 or Auto for legacy fallback.",
                    FormatterDiagnosticSeverity.Error) }).ToArray();
            return request.ParseFailureBehavior == ParseFailureBehavior.Safe
                ? FormatSafeFragments(source, options, request, parsed, diagnostics, cancellationToken)
                : new FormatResult(source, false, false, diagnostics: diagnostics);
        }

        // Structural docs can reindent newlines inside a token. Native document
        // layout edits gaps and verifies the literal text again in SqlTokenSafety.
        var tokenLayout = NativeRules.Get(options, "layout.listFirstItem").Choice != "inherit";
        var canFormatAroundLiterals = tokenLayout && request.Scope == FormatScope.Document && SqlSyntaxPolicy.Enabled(options);
        if (parsed.Tokens.Any(token => token.TokenType is not
                (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile
                    or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment)
                && !(canFormatAroundLiterals && token.TokenType is (TSqlTokenType.AsciiStringLiteral or TSqlTokenType.UnicodeStringLiteral))
                && token.Text.IndexOfAny(new[] { '\r', '\n' }) >= 0))
            return Unchanged(source, true);

        if (request.Scope == FormatScope.Selection)
        {
            return FormatSelection(source, options, request, parsed, cancellationToken);
        }

        if (request.Scope == FormatScope.Statement)
        {
            return FormatStatement(source, options, request, parsed, cancellationToken);
        }

        var builder = new BasicSelectDocBuilder(options);
        var insertBuilder = new InsertDocBuilder(options);
        var updateBuilder = new UpdateDocBuilder(options);
        var deleteBuilder = new DeleteDocBuilder(options);
        var mergeBuilder = new MergeDocBuilder(options);
        var storedCodeBuilder = new StoredCodeDocBuilder(options);
        // Shared profile layout works directly on parser token gaps at every nesting level.
        // Avoid re-embedding opaque multiline text in structural docs on successive passes.
        // Literal space offsets use token gaps because Doc indentation is measured in levels.
        var document = tokenLayout
            || options.Rules.Overrides.Values.Any(v => v.Kind == RuleValueKind.Indent
                && v.Indent.Style is "relativeSpaces" or "absoluteSpaces") ? new TextDoc(source)
            : new SqlDocBuilder(new ISqlFragmentDocBuilder[]
            { builder, insertBuilder, updateBuilder, deleteBuilder, mergeBuilder, storedCodeBuilder })
            .BuildDocument(parsed, cancellationToken);
        if (builder.Applied || insertBuilder.Applied || updateBuilder.Applied
            || deleteBuilder.Applied || mergeBuilder.Applied || storedCodeBuilder.Applied)
        {
            var rendered = new DocRenderer().Render(document, new DocRenderOptions(
                options.General.MaxLineWidth, options.Indent.Size, options.General.LineEnding,
                options.General.FinalNewline, options.Indent.UseTabs), cancellationToken);
            var reparsed = _parser.Parse(rendered, request.Dialect, cancellationToken);
            if (!reparsed.ParseSucceeded)
            {
                return Unchanged(source, true, new FormatterDiagnostic(
                    "TSF3001", "Formatted SQL failed validation and was left unchanged.",
                    FormatterDiagnosticSeverity.Error));
            }

            rendered = KeywordCasing.Apply(rendered,
                SqlWhitespace.TokenEdits(reparsed, options, cancellationToken, joinGaps: true),
                cancellationToken);
            rendered = SqlSpacing.ApplySafe(rendered, options, _parser, request.Dialect, cancellationToken);
            rendered = SqlStackedListsAndBatches.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = SelectListLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = SelectFromLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = SelectClauseLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = SelectTailLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = SubqueryLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = SubqueryCteLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = CaseAndSetLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = SelectCompactness.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = InsertLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = UpdateDeleteLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = MergeHeaderLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = MergeBranchLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = MergeTailLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = DeclareLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = CodeLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = ModuleLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = CreateTableLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = TriggerLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = ExecuteLabelLayout.ApplySafe(rendered, options, _parser,
                request.Dialect, cancellationToken);
            rendered = ProfileLayout.ApplySafe(rendered, options, _parser, request.Dialect, cancellationToken, source);
            rendered = SqlSyntaxPolicy.ApplySafe(rendered, options, _parser, request.Dialect, cancellationToken);
            if (string.Equals(rendered, source, StringComparison.Ordinal))
            {
                return Unchanged(source, true);
            }

            return new FormatResult(rendered, true, true,
                new[] { new TextEdit(new SqlTextSpan(0, source.Length), rendered) });
        }

        var edits = SqlWhitespace.TokenEdits(parsed, options, cancellationToken, joinGaps: true);
        var cased = KeywordCasing.Apply(source, edits, cancellationToken);
        var output = SqlSpacing.ApplySafe(cased, options, _parser, request.Dialect, cancellationToken);
        output = SqlStackedListsAndBatches.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = SelectListLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = SelectFromLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = SelectClauseLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = SelectTailLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = SubqueryLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = SubqueryCteLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = CaseAndSetLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = SelectCompactness.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = InsertLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = UpdateDeleteLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = MergeHeaderLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = MergeBranchLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = MergeTailLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = DeclareLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = CodeLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = ModuleLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = CreateTableLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = TriggerLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = ExecuteLabelLayout.ApplySafe(output, options, _parser,
            request.Dialect, cancellationToken);
        output = ProfileLayout.ApplySafe(output, options, _parser, request.Dialect, cancellationToken, source);
        output = SqlSyntaxPolicy.ApplySafe(output, options, _parser, request.Dialect, cancellationToken);
        if (string.Equals(output, source, StringComparison.Ordinal))
        {
            return Unchanged(source, true);
        }
        return new FormatResult(output, true, true,
            new[] { new TextEdit(new SqlTextSpan(0, source.Length), output) });
    }

    private FormatResult FormatSelection(string source, FormattingOptions options,
        FormatRequest request, SqlParseResult parsed, CancellationToken cancellationToken)
    {
        var selection = request.Selection!.Value;
        if (selection.Length == 0 || selection.EndOffset > source.Length ||
            BoundaryCutsToken(parsed, selection.StartOffset) || BoundaryCutsToken(parsed, selection.EndOffset))
        {
            return Unchanged(source, true, new FormatterDiagnostic(
                "TSF3003", "Selection is empty, outside the document, or cuts through a token.",
                FormatterDiagnosticSeverity.Warning, selection));
        }
        if (SqlSyntaxPolicy.ProtectedSpans(parsed, options).Any(p => CommentFormatting.Overlaps(p, selection)))
            return Unchanged(source, true);
        if (CommentFormatting.Plan(parsed, options, _parser, cancellationToken, selection).Count > 0)
            return new EditorSqlFormatter().Format(source, options, selection, request.Dialect, cancellationToken);

        int start = selection.StartOffset;
        int end = selection.EndOffset;
        while (start < end && char.IsWhiteSpace(source[start])) start++;
        while (end > start && char.IsWhiteSpace(source[end - 1])) end--;
        if (start == end || parsed.Root is not TSqlScript script)
        {
            return Unchanged(source, true, new FormatterDiagnostic(
                "TSF3003", "Selection does not contain a formatable statement.",
                FormatterDiagnosticSeverity.Warning, selection));
        }

        var statement = script.Batches.SelectMany(batch => batch.Statements)
            .Where(candidate => candidate.StartOffset <= start &&
                candidate.StartOffset + candidate.FragmentLength >= end)
            .OrderBy(candidate => candidate.FragmentLength)
            .FirstOrDefault();
        if (statement is null || statement.FragmentLength <= 0 ||
            statement.StartOffset < 0 || statement.FragmentLength > source.Length - statement.StartOffset)
        {
            return Unchanged(source, true, new FormatterDiagnostic(
                "TSF3003", "Selection must be within one complete SQL statement.",
                FormatterDiagnosticSeverity.Warning, selection));
        }

        if ((start > statement.StartOffset || end < statement.StartOffset + statement.FragmentLength)
            && ProfileLayout.MayHaveSingleLineCalls(options, source, statement.StartOffset, statement.FragmentLength))
        {
            // Classify calls in their original CATCH. Other statements in the
            // same procedure must stay independently formattable.
            var nodes = new SqlFragmentWalker().Walk(statement, cancellationToken);
            var calls = ProfileLayout.SingleLineCalls(nodes, options).ToArray();
            if (calls.Length == 0)
                return FormatStatementFragment(parsed, options, request, statement, selection, cancellationToken);
            statement = nodes.OfType<TSqlStatement>()
                .Where(s => s.StartOffset <= start && s.StartOffset + s.FragmentLength >= end)
                .OrderBy(s => s.FragmentLength).First();
            var targets = calls.Where(f => statement.StartOffset <= f.StartOffset &&
                f.StartOffset + f.FragmentLength <= statement.StartOffset + statement.FragmentLength).ToArray();
            if (targets.Length > 0)
            {
                var edits = ProfileLayout.SingleLineEdits(parsed, targets, options, cancellationToken, selection);
                if (edits.Count == 0) return Unchanged(source, true);
                var changed = KeywordCasing.Apply(source, edits, cancellationToken);
                var validated = _parser.Parse(changed, request.Dialect, cancellationToken);
                return validated.ParseSucceeded && SqlSpacing.SameTokens(parsed, validated)
                    ? new FormatResult(changed, true, true, edits) : Unchanged(source, true);
            }
        }
        return FormatStatementFragment(parsed, options, request, statement, selection, cancellationToken);
    }

    private FormatResult FormatStatement(string source, FormattingOptions options,
        FormatRequest request, SqlParseResult parsed, CancellationToken cancellationToken)
    {
        var caret = request.Selection!.Value;
        if (caret.StartOffset > source.Length || parsed.Root is not TSqlScript script)
        {
            return Unchanged(source, true, new FormatterDiagnostic(
                "TSF3004", "Caret is outside a formatable SQL script.",
                FormatterDiagnosticSeverity.Warning, caret));
        }

        var statement = script.Batches.SelectMany(batch => batch.Statements)
            .Where(candidate => candidate.FragmentLength > 0 && candidate.StartOffset >= 0 &&
                candidate.FragmentLength <= source.Length - candidate.StartOffset)
            .OrderBy(candidate => DistanceToStatement(caret.StartOffset, candidate))
            .ThenBy(candidate => candidate.StartOffset)
            .FirstOrDefault();
        if (statement is null)
        {
            return Unchanged(source, true, new FormatterDiagnostic(
                "TSF3004", "No SQL statement was found near the caret.",
                FormatterDiagnosticSeverity.Warning, caret));
        }

        return FormatStatementFragment(parsed, options, request, statement, caret, cancellationToken);
    }

    private static int DistanceToStatement(int position, TSqlStatement statement)
    {
        int start = statement.StartOffset;
        int end = start + statement.FragmentLength;
        if (position < start) return start - position;
        if (position > end) return position - end;
        return 0;
    }

    private FormatResult FormatStatementFragment(SqlParseResult parsed, FormattingOptions options,
        FormatRequest request, TSqlStatement statement, SqlTextSpan requestSpan,
        CancellationToken cancellationToken)
    {
        string source = parsed.Source;
        int statementStart = statement.StartOffset;
        int statementLength = statement.FragmentLength;
        string fragment = source.Substring(statementStart, statementLength);
        if (SqlSyntaxPolicy.ProtectedSpans(parsed, options)
            .Any(p => p.StartOffset <= statementStart && statementStart < p.EndOffset))
            return Unchanged(source, true);
        if (MergeConditionComments.MayApply(fragment, options))
        {
            if (SqlSyntaxPolicy.ProtectedSpans(parsed, options, force: true)
                .Any(p => p.StartOffset <= statementStart && statementStart < p.EndOffset))
                return Unchanged(source, true);
            // Extracting the full enclosing statement would also authorize
            // changes to headers outside an expression selection.
            if (request.Scope == FormatScope.Selection &&
                (requestSpan.StartOffset > statementStart || requestSpan.EndOffset < statementStart + statementLength))
                return new EditorSqlFormatter().Format(source, options, requestSpan, cancellationToken);
        }
        // A directive outside the statement would be invisible after extracting the fragment.
        if (ProfileLayout.MayHaveSingleLineCalls(options, source, statementStart, statementLength)
            && SqlSyntaxPolicy.ProtectedSpans(parsed, options).Any(p => p.StartOffset <= statementStart && statementStart < p.EndOffset))
            return Unchanged(source, true);
        var scopedOptions = options.With(general: new GeneralOptions(
            options.General.MaxLineWidth, options.General.LineEnding, finalNewline: false));
        var formatted = FormatLayout(fragment, scopedOptions,
            new FormatRequest(dialect: request.Dialect), cancellationToken);
        if (!formatted.ParseSucceeded || formatted.Diagnostics.Any(d => d.Severity == FormatterDiagnosticSeverity.Error))
        {
            return Unchanged(source, true, new FormatterDiagnostic(
                request.Scope == FormatScope.Statement ? "TSF3004" : "TSF3003",
                "SQL statement cannot be formatted independently.",
                FormatterDiagnosticSeverity.Warning, requestSpan));
        }

        string output = source.Substring(0, statementStart) + formatted.Text +
            source.Substring(statementStart + statementLength);
        if (request.Scope == FormatScope.Statement)
            output = CommentFormatting.Apply(output, options, _parser, request.Dialect, cancellationToken,
                new SqlTextSpan(statementStart, formatted.Text.Length));
        if (output == source) return Unchanged(source, true);
        if (!_parser.Parse(output, request.Dialect, cancellationToken).ParseSucceeded)
        {
            return Unchanged(source, true, new FormatterDiagnostic(
                "TSF3001", "Formatted SQL failed validation and was left unchanged.",
                FormatterDiagnosticSeverity.Error));
        }

        return new FormatResult(output, true, true,
            new[] { new TextEdit(new SqlTextSpan(statementStart, statementLength),
                output.Substring(statementStart, output.Length - (source.Length - statementLength))) });
    }

    private static bool BoundaryCutsToken(SqlParseResult parsed, int offset)
    {
        return parsed.Tokens.Any(token => token.TokenType != TSqlTokenType.WhiteSpace &&
            token.Offset < offset && offset < token.Offset + token.Text.Length);
    }

    private FormatResult FormatSafeFragments(string source, FormattingOptions options,
        FormatRequest request, SqlParseResult parsed, IReadOnlyList<FormatterDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        if (parsed.Root is not TSqlScript script)
            return new FormatResult(source, false, false, diagnostics: diagnostics);

        var edits = new List<TextEdit>();
        var safeOptions = options.With(general: new GeneralOptions(
            options.General.MaxLineWidth, options.General.LineEnding, finalNewline: false));
        var nextAvailableOffset = 0;
        foreach (var statement in script.Batches.SelectMany(batch => batch.Statements)
                     .OrderBy(statement => statement.StartOffset))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var start = statement.StartOffset;
            var length = statement.FragmentLength;
            if (length <= 0 || start < nextAvailableOffset || start < 0 ||
                length > source.Length - start)
                continue;

            var end = start + length;
            nextAvailableOffset = end;
            if (parsed.Diagnostics.Any(error => error.Offset >= start && error.Offset <= end))
                continue;

            var fragment = source.Substring(start, length);
            var isolated = _parser.Parse(fragment, request.Dialect, cancellationToken);
            if (!isolated.ParseSucceeded) continue;

            var formatted = Format(fragment, safeOptions,
                new FormatRequest(dialect: request.Dialect,
                    parseFailureBehavior: ParseFailureBehavior.Strict), cancellationToken);
            if (!formatted.ParseSucceeded || formatted.Diagnostics.Any(diagnostic =>
                    diagnostic.Severity == FormatterDiagnosticSeverity.Error) || !formatted.Changed)
                continue;

            edits.Add(new TextEdit(new SqlTextSpan(start, length), formatted.Text));
        }

        if (edits.Count == 0)
            return new FormatResult(source, false, false, diagnostics: diagnostics);

        var output = new StringBuilder(source.Length);
        var position = 0;
        foreach (var edit in edits)
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.Append(source, position, edit.Span.StartOffset - position);
            output.Append(edit.NewText);
            position = edit.Span.EndOffset;
        }
        output.Append(source, position, source.Length - position);
        return new FormatResult(output.ToString(), true, false, edits, diagnostics);
    }

    private static FormatResult Unchanged(string source, bool parseSucceeded, FormatterDiagnostic? diagnostic = null)
    {
        return new FormatResult(source, false, parseSucceeded,
            diagnostics: diagnostic is null ? null : new[] { diagnostic });
    }
}

internal static class KeywordCasing
{
    private enum TokenCategory { Keyword, Builtin, DataType, Alias }

    private static readonly HashSet<string> Builtins = new(StringComparer.OrdinalIgnoreCase)
    {
        "ABS", "AVG", "CAST", "CEILING", "COALESCE", "CONCAT", "CONVERT", "COUNT",
        "CURRENT_TIMESTAMP", "DATEADD", "DATEDIFF", "DATENAME", "DATEPART", "DAY",
        "DENSE_RANK", "FLOOR", "GETDATE", "GETUTCDATE", "IIF", "ISNULL", "JSON_VALUE",
        "LAG", "LEAD", "LEFT", "LEN", "LOWER", "LTRIM", "MAX", "MIN", "MONTH",
        "NEWID", "NULLIF", "OBJECT_ID", "POWER", "RANK", "REPLACE", "RIGHT",
        "ROUND", "ROW_NUMBER", "RTRIM", "STRING_AGG", "SUBSTRING", "SUM", "TRIM",
        "TRY_CAST", "TRY_CONVERT", "UPPER", "YEAR",
        "ASCII", "CHAR", "CHARINDEX", "DB_ID", "ERROR_LINE", "ERROR_MESSAGE", "ERROR_NUMBER",
        "ERROR_PROCEDURE", "ERROR_SEVERITY", "ERROR_STATE", "FORMATMESSAGE", "HASHBYTES",
        "HOST_NAME", "OBJECT_NAME", "OBJECT_SCHEMA_NAME", "ORIGINAL_LOGIN", "QUOTENAME",
        "RAND", "REPLICATE", "SPACE", "SUSER_SNAME", "SYSDATETIME", "SYSUTCDATETIME"
    };

    public static IReadOnlyList<TextEdit> GetEdits(
        SqlParseResult parsed, FormattingOptions options, CancellationToken cancellationToken)
    {
        var keyword = Read(options, "textCase.keyword").Choice;
        if (keyword == "inherit") keyword = options.Keywords.Case switch
        {
            KeywordCase.Upper => "upper", KeywordCase.Lower => "lower", _ => "preserve"
        };
        var builtin = Read(options, "textCase.builtin").Choice;
        var dataType = Read(options, "textCase.dataType").Choice;
        var identifier = Read(options, "textCase.identifier").Choice;
        var variable = Read(options, "textCase.variable").Choice;
        var globalVariable = Read(options, "textCase.globalVariable").Choice;
        if (globalVariable == "inherit") globalVariable = variable;
        var alias = Read(options, "textCase.alias").Choice;
        var formatQuoted = Read(options, "textCase.formatQuotedIdentifier").Boolean;
        if (keyword == "preserve" && (builtin is "preserve" or "inherit")
            && (dataType is "preserve" or "inherit")
            && identifier == "preserve" && variable == "preserve" && globalVariable == "preserve" && alias == "preserve")
            return Array.Empty<TextEdit>();

        var categories = keyword != "preserve" || builtin != "inherit" || dataType != "inherit" || alias != "preserve"
            ? Classify(parsed, cancellationToken) : new Dictionary<int, TokenCategory>();

        var edits = new List<TextEdit>();
        foreach (var token in parsed.Tokens)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var isQuoted = token.TokenType == TSqlTokenType.QuotedIdentifier;
            var style = categories.TryGetValue(token.Offset, out var category) ? category switch
            {
                TokenCategory.Keyword => keyword,
                TokenCategory.Builtin => builtin,
                TokenCategory.DataType => dataType,
                TokenCategory.Alias => alias,
                _ => "preserve"
            } : token.TokenType == TSqlTokenType.Variable ? token.Text.StartsWith("@@", StringComparison.Ordinal) ? globalVariable : variable
                : token.TokenType == TSqlTokenType.Identifier || isQuoted ? identifier
                : token.IsKeyword() ? keyword : "preserve";
            if (style == "inherit") style = token.IsKeyword() && token.TokenType != TSqlTokenType.Identifier
                ? keyword : "preserve";
            if (style == "preserve" || (isQuoted && !formatQuoted)) continue;
            var replacement = isQuoted ? CaseQuoted(token.Text, style) : Case(token.Text, style);
            if (!string.Equals(token.Text, replacement, StringComparison.Ordinal))
            {
                edits.Add(new TextEdit(new SqlTextSpan(token.Offset, token.Text.Length), replacement));
            }
        }

        return edits;
    }

    private static RuleValue Read(FormattingOptions options, string key) =>
        options.Rules.Catalog.TryGet(key, out _) ? options.Rules.Get(key)
            : RuleCatalog.Default.Definitions[key].DefaultValue;

    private static Dictionary<int, TokenCategory> Classify(SqlParseResult parsed,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<int, TokenCategory>();
        if (parsed.Root is null) return result;
        foreach (var fragment in new SqlFragmentWalker().Walk(parsed.Root, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (fragment)
            {
                case ThrowStatement:
                    result[fragment.StartOffset] = TokenCategory.Keyword;
                    break;
                case TryCatchStatement handler:
                    // TRY and CATCH are contextual identifiers. Visit the four
                    // delimiters only, never names in either statement list.
                    var tokens = handler.ScriptTokenStream;
                    for (int i = handler.FirstTokenIndex; i <= handler.LastTokenIndex; i++)
                    {
                        if (handler.TryStatements.Statements.Count > 0 && i == handler.TryStatements.FirstTokenIndex)
                        { i = handler.TryStatements.LastTokenIndex; continue; }
                        if (handler.CatchStatements.Statements.Count > 0 && i == handler.CatchStatements.FirstTokenIndex)
                        { i = handler.CatchStatements.LastTokenIndex; continue; }
                        if (tokens[i].Text.Equals("TRY", StringComparison.OrdinalIgnoreCase)
                            || tokens[i].Text.Equals("CATCH", StringComparison.OrdinalIgnoreCase))
                            result[tokens[i].Offset] = TokenCategory.Keyword;
                    }
                    break;
                case CastCall or TryCastCall or ConvertCall or TryConvertCall or IIfCall:
                    result[fragment.StartOffset] = TokenCategory.Builtin;
                    break;
                case FunctionCall call when call.CallTarget is null && call.FunctionName is not null
                    && Builtins.Contains(call.FunctionName.Value):
                    result[call.FunctionName.StartOffset] = TokenCategory.Builtin;
                    break;
                case SqlDataTypeReference dataType:
                    var token = parsed.Tokens.FirstOrDefault(candidate => candidate.Offset >= dataType.StartOffset
                        && candidate.Offset < dataType.StartOffset + dataType.FragmentLength
                        && candidate.TokenType is not TSqlTokenType.WhiteSpace);
                    if (token is not null) result[token.Offset] = TokenCategory.DataType;
                    break;
                case SelectScalarExpression scalar when scalar.ColumnName?.Identifier is { } columnAlias:
                    result[columnAlias.StartOffset] = TokenCategory.Alias;
                    break;
                case TableReferenceWithAlias table when table.Alias is not null:
                    result[table.Alias.StartOffset] = TokenCategory.Alias;
                    break;
            }
        }
        return result;
    }

    private static string Case(string text, string style) => style == "upper"
        ? text.ToUpperInvariant() : text.ToLowerInvariant();

    private static string CaseQuoted(string text, string style)
    {
        if (text.Length < 2) return text;
        var open = text[0];
        var close = text[text.Length - 1];
        if (!((open == '[' && close == ']') || (open == '"' && close == '"'))) return text;
        return open + Case(text.Substring(1, text.Length - 2), style) + close;
    }

    public static string Apply(string source, IReadOnlyList<TextEdit> edits,
        CancellationToken cancellationToken = default)
    {
        var result = new StringBuilder(source.Length);
        var cursor = 0;
        foreach (var edit in edits)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Append(source, cursor, edit.Span.StartOffset - cursor);
            result.Append(edit.NewText);
            cursor = edit.Span.EndOffset;
        }

        cancellationToken.ThrowIfCancellationRequested();
        result.Append(source, cursor, source.Length - cursor);
        return result.ToString();
    }
}
