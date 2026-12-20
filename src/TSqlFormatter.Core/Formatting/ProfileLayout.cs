using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

/// <summary>Optional shared layout policies for imported native profiles, including nested statements.</summary>
internal static partial class ProfileLayout
{
    public static string ApplySafe(string source, FormattingOptions options, ISqlParser parser,
        SqlDialectVersion dialect, CancellationToken cancellationToken, string? originalSource = null)
    {
        var singleLine = MayHaveSingleLineCalls(options, source, 0, source.Length);
        var nestedReplace = NestedReplaceLayout.MayApply(source, options);
        // Expression preferences alone must not trigger document-wide whitespace normalization.
        if (!options.Rules.Overrides.Keys.Any(k => k.StartsWith("layout.", StringComparison.Ordinal)
            && k is not ("layout.concatSingleLine" or "layout.windowFunctionSingleLine" or "layout.normalizeCommentWhitespace"
                or MergeConditionComments.Key or CommentGroups.CombineKey or CommentGroups.QuoteProjectionKey or CommentDecorations.Key
                or NestedReplaceLayout.Key)))
        {
            if (singleLine) source = Pass(source, SingleLine);
            return nestedReplace ? Pass(source, ReplaceChains) : source;
        }
        var expanded = Choice("parenthesesStyle") == "expandedToStatement";
        // Whitespace and offsets change between passes. Opening parentheses retain
        // their ordinal because Pass accepts only token-preserving edits.
        var expandedPairs = new HashSet<int>();
        source = Pass(source, Layout);
        source = SqlSpacing.ApplySafe(source, options, parser, dialect, cancellationToken);
        source = Pass(source, Compact);
        // Resolve lists and enclosing expressions first. Compact the entire call
        // before alignment so OVER and the function arguments stay together.
        if (singleLine) source = Pass(source, SingleLine);
        source = SqlSpacing.ApplySafe(source, options, parser, dialect, cancellationToken);
        source = Pass(source, p => Align(p, true));
        source = Pass(source, p => Align(p, false));
        source = Pass(source, Separate);
        source = Pass(source, Whitespace);
        if (nestedReplace) source = Pass(source, ReplaceChains);
        return Flag("respectFormattingDirectives") && originalSource is not null
            ? RestoreDirectives(originalSource, source, parser, dialect, cancellationToken) : source;

        string Pass(string text, Func<SqlParseResult, string> apply)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var before = parser.Parse(text, dialect, cancellationToken);
            if (!before.ParseSucceeded || before.Root is null) return text;
            var changed = apply(before);
            if (changed == text) return text;
            var after = parser.Parse(changed, dialect, cancellationToken);
            return after.ParseSucceeded && SqlSpacing.SameTokens(before, after) ? changed : text;
        }

        string SingleLine(SqlParseResult parsed)
        {
            var nodes = new SqlFragmentWalker().Walk(parsed.Root!, cancellationToken);
            var edits = SingleLineEdits(parsed, SingleLineCalls(nodes, options), options, cancellationToken);
            return edits.Count == 0 ? parsed.Source : KeywordCasing.Apply(parsed.Source, edits, cancellationToken);
        }

        NestedReplaceLayout.Chain[] ReplaceTargets(SqlParseResult parsed, IEnumerable<TSqlFragment> nodes) =>
            nestedReplace ? NestedReplaceLayout.Find(parsed, nodes, options, cancellationToken)
                .Where(chain => chain.NeedsLayout(parsed.Source, options)).ToArray() : Array.Empty<NestedReplaceLayout.Chain>();

        string ReplaceChains(SqlParseResult parsed)
        {
            var edits = ReplaceTargets(parsed, Fragments(parsed)).OrderBy(c => c.Span.StartOffset)
                .Select(c => (c.Span, Text: c.Render(parsed.Source, options))).Where(e => e.Text is not null)
                .Select(e => new TextEdit(e.Span, e.Text!)).ToArray();
            return edits.Length == 0 ? parsed.Source : KeywordCasing.Apply(parsed.Source, edits, cancellationToken);
        }

        string Layout(SqlParseResult parsed)
        {
            var editor = new SqlTokenGapEditor(parsed, options);
            var indent = NativeRules.Get(options, "layout.listIndent").Indent;
            var firstMode = Choice("listFirstItem");
            var fragments = Fragments(parsed).ToArray();
            var replaceTargets = ReplaceTargets(parsed, fragments);
            var protectedSpans = SqlSyntaxPolicy.ProtectedSpans(parsed, options);
            var stackedQueryItems = new HashSet<int>();
            var pairIndices = parsed.Tokens.Where(t => t.TokenType == TSqlTokenType.LeftParenthesis)
                .Select((t, i) => (t.Offset, Index: i)).ToDictionary(t => t.Offset, t => t.Index);
            foreach (var f in fragments)
            {
                cancellationToken.ThrowIfCancellationRequested();
                switch (f)
                {
                    case BeginEndBlockStatement block when firstMode != "inherit":
                        var blockAnchor = editor.GetLineIndent(block.StartOffset);
                        if (expanded && editor.GetColumn(block.StartOffset) != blockAnchor)
                            editor.BeforeAtColumn(block.StartOffset, blockAnchor);
                        foreach (var statement in block.StatementList.Statements)
                            editor.BeforeAtColumn(statement.StartOffset, blockAnchor + options.Indent.Size);
                        var endBlock = editor.FindLast(block.StartOffset, End(block), Is("END"));
                        if (endBlock is not null) editor.BeforeAtColumn(endBlock.Offset, blockAnchor);
                        break;
                    case TryCatchStatement handler when firstMode != "inherit":
                        var handlerColumn = editor.GetLineIndent(handler.StartOffset);
                        foreach (var list in new[] { handler.TryStatements, handler.CatchStatements })
                            foreach (var statement in list.Statements) editor.BeforeAtColumn(statement.StartOffset, handlerColumn + options.Indent.Size);
                        foreach (var word in new[] { "END", "BEGIN" })
                        {
                            var last = handler.TryStatements.Statements.LastOrDefault();
                            if (last is null) continue;
                            var boundary = editor.Find(End(last), handler.CatchStatements.StartOffset, Is(word));
                            if (boundary is not null) editor.BeforeAtColumn(boundary.Offset, handlerColumn);
                        }
                        var catchEnd = editor.FindLast(handler.StartOffset, End(handler), Is("END"));
                        if (catchEnd is not null) editor.BeforeAtColumn(catchEnd.Offset, handlerColumn);
                        break;
                    case IfStatement conditional when firstMode != "inherit":
                        var ifColumn = editor.GetLineIndent(conditional.StartOffset);
                        if (conditional.ThenStatement is { } then)
                            editor.BeforeAtColumn(then.StartOffset, ifColumn + (then is BeginEndBlockStatement ? 0 : options.Indent.Size));
                        if (conditional.ElseStatement is { } alternative)
                        {
                            var elseToken = editor.FindLast(conditional.StartOffset, alternative.StartOffset, Is("ELSE"));
                            if (elseToken is not null) editor.BeforeAtColumn(elseToken.Offset, ifColumn);
                            if (alternative is IfStatement)
                            {
                                string mode = NativeRules.Get(options, "code.if.breakAfterElseIf").Choice;
                                if (mode == "inherit") mode = NativeRules.Get(options, "code.if.breakAfterElse").Choice;
                                if (mode == "never") editor.Before(alternative.StartOffset, "never", spaceMode: "insert");
                                else editor.BeforeAtColumn(alternative.StartOffset, ifColumn);
                            }
                            else editor.BeforeAtColumn(alternative.StartOffset, ifColumn + (alternative is BeginEndBlockStatement ? 0 : options.Indent.Size));
                        }
                        break;
                    case WhileStatement loop when firstMode != "inherit":
                        editor.BeforeAtColumn(loop.Statement.StartOffset, editor.GetLineIndent(loop.StartOffset)
                            + (loop.Statement is BeginEndBlockStatement ? 0 : options.Indent.Size));
                        break;
                    case QuerySpecification q when firstMode != "inherit":
                        var cteOwner = fragments.OfType<SelectStatement>().FirstOrDefault(s => s.QueryExpression == q && s.WithCtesAndXmlNamespaces is not null);
                        if (cteOwner is not null) editor.BeforeAtColumn(q.StartOffset, editor.GetLineIndent(cteOwner.StartOffset));
                        List(q.SelectElements.Cast<TSqlFragment>().ToArray(), q.StartOffset, firstMode,
                            (q.TopRowFilter is not null || q.UniqueRowFilter != UniqueRowFilter.NotSpecified) && Flag("newLineAfterTop"),
                            queryList: true);
                        From(q.FromClause, q.StartOffset);
                        Clause(q.WhereClause, q.WhereClause?.SearchCondition, q.StartOffset, "never");
                        Clause(q.HavingClause, q.HavingClause?.SearchCondition, q.StartOffset, "never");
                        if (q.GroupByClause is { } group)
                        {
                            QueryBreak(group.StartOffset, q.StartOffset);
                            List(group.GroupingSpecifications.Cast<TSqlFragment>().ToArray(), q.StartOffset, firstMode, queryList: true);
                        }
                        if (q.OrderByClause is { } order)
                        {
                            QueryBreak(order.StartOffset, q.StartOffset);
                            List(order.OrderByElements.Cast<TSqlFragment>().ToArray(), q.StartOffset, firstMode, queryList: true);
                        }
                        if (q.WhereClause?.SearchCondition is { } where) Boolean(where, q.StartOffset);
                        if (q.HavingClause?.SearchCondition is { } having) Boolean(having, q.StartOffset);
                        break;
                    case DeclareVariableStatement d when firstMode != "inherit":
                        List(d.Declarations.Cast<TSqlFragment>().ToArray(), d.StartOffset, firstMode);
                        break;
                    case FunctionStatementBody function when Choice("functionParameters") != "inherit":
                        FunctionParameters(function);
                        break;
                    case ProcedureStatementBodyBase procedure when expanded && procedure.Parameters.Count > 0:
                        AlignParameterPair(procedure, procedure.Parameters[0]);
                        if (Flag("alignDeclarationValues") && NativeRules.Get(options, "stackedList.commaPlacement").Choice == "leading")
                        {
                            // A trailing comment after a leading comma occupies
                            // the name's column. Continue the name below it.
                            var parameters = procedure.Parameters;
                            int nameColumn = editor.GetLineIndent(parameters[0].StartOffset);
                            for (var i = 1; i < parameters.Count; i++)
                            {
                                var name = parameters[i].StartOffset;
                                var separator = editor.Find(End(parameters[i - 1]), name, Is(","));
                                if (i == 1 && separator?.Line == parameters[i].StartLine) nameColumn += 2;
                                if (separator is not null && separator.Line < parameters[i].StartLine
                                    && separator.Line > parameters[i - 1].StartLine && HasComment(parsed, separator.Offset, name))
                                    editor.BeforeAtColumn(name, nameColumn);
                            }
                        }
                        break;
                    case DeclareTableVariableBody variable when expanded && variable.Definition is { ColumnDefinitions.Count: > 0 }:
                        AlignParameterPair(variable, variable.Definition.ColumnDefinitions[0]);
                        break;
                    case ExecuteStatement execute when firstMode != "inherit" && execute.ExecuteSpecification?.ExecutableEntity is { Parameters.Count: > 0 } entity:
                        List(entity.Parameters.Cast<TSqlFragment>().ToArray(), execute.StartOffset, "always");
                        break;
                    case ExecuteAsClause clause when expanded:
                        if (editor.Find(clause.StartOffset, End(clause), Is("EXECUTE")) is { } executeAs)
                            editor.After(executeAs.Offset, "never", spaceMode: "insert");
                        break;
                    case UpdateSpecification u when firstMode != "inherit":
                        var set = editor.Find(u.StartOffset, u.SetClauses.FirstOrDefault()?.StartOffset ?? End(u), Is("SET"));
                        if (set is not null) QueryBreak(set.Offset, u.StartOffset);
                        List(u.SetClauses.Cast<TSqlFragment>().ToArray(), u.StartOffset, firstMode);
                        if (expanded) From(u.FromClause, u.StartOffset);
                        Clause(u.WhereClause, u.WhereClause?.SearchCondition, u.StartOffset, "never");
                        if (u.WhereClause?.SearchCondition is { } updateWhere) Boolean(updateWhere, u.StartOffset);
                        break;
                    case DeleteSpecification d when firstMode != "inherit":
                        if (expanded) From(d.FromClause, d.StartOffset);
                        Clause(d.WhereClause, d.WhereClause?.SearchCondition, d.StartOffset, "never");
                        if (d.WhereClause?.SearchCondition is { } deleteWhere) Boolean(deleteWhere, d.StartOffset);
                        break;
                    case MergeSpecification merge when expanded:
                        var usingToken = editor.Find(End(merge.Target), merge.TableReference.StartOffset, Is("USING"));
                        if (usingToken is not null) QueryBreak(usingToken.Offset, merge.StartOffset);
                        var searchStart = End(merge.SearchCondition);
                        foreach (var action in merge.ActionClauses)
                        {
                            // ScriptDom may start the action at DELETE / UPDATE, after WHEN.
                            var when = editor.Find(searchStart, action.Action.StartOffset, Is("WHEN"));
                            if (when is not null) QueryBreak(when.Offset, merge.StartOffset);
                            searchStart = End(action);
                        }
                        break;
                    case FunctionCall call when Choice("functionArguments") != "inherit" && call.Parameters.Count > 0
                        && !replaceTargets.Any(c => call.StartOffset >= c.Span.StartOffset && End(call) <= c.Span.EndOffset):
                        Arguments(call, call.FunctionName.StartOffset, call.Parameters.Cast<TSqlFragment>().ToArray());
                        break;
                    case IIfCall iif when expanded && Choice("functionArguments") != "inherit":
                        Arguments(iif, iif.StartOffset, new TSqlFragment[] { iif.Predicate, iif.ThenExpression, iif.ElseExpression });
                        break;
                    case InPredicate p when expanded && Choice("inValues") == "ifLong" && p.Values.Count > 0:
                        BracketList(p, p.Values.Cast<TSqlFragment>().ToArray(), p.StartOffset);
                        break;
                    case InPredicate p when Choice("inValues") != "inherit" && p.Values.Count > 0:
                        List(p.Values.Cast<TSqlFragment>().ToArray(), p.StartOffset, Choice("inValues"), inlineSubsequent: true);
                        break;
                    case InsertSpecification i when Choice("parenthesesStyle") != "inherit":
                        if (i.Columns.Count > 0) BracketList(i, i.Columns.Cast<TSqlFragment>().ToArray(), i.StartOffset);
                        if (i.InsertSource is { } insertSource && (expanded || insertSource is ValuesInsertSource))
                            QueryBreak(insertSource.StartOffset, i.StartOffset);
                        break;
                    case RowValue r when Choice("parenthesesStyle") != "inherit" && r.ColumnValues.Count > 0:
                        // MERGE can contain an INSERT of its own inside an INSERT ... SELECT.
                        var rowOwner = fragments.OfType<ValuesInsertSource>().FirstOrDefault(v => v.RowValues.Contains(r));
                        var table = expanded ? fragments.OfType<InlineDerivedTable>()
                            .FirstOrDefault(t => t.RowValues.Contains(r)) : null;
                        BracketList(r, r.ColumnValues.Cast<TSqlFragment>().ToArray(), rowOwner?.StartOffset ?? r.StartOffset, table);
                        break;
                    case InlineDerivedTable values when expanded && values.RowValues.Count > 0:
                        Parentheses(values, values.RowValues[0]);
                        break;
                    case CommonTableExpression c when Choice("parenthesesStyle") != "inherit":
                        if (c.Columns.Count > 0) BracketList(c, c.Columns.Cast<TSqlFragment>().ToArray(), c.StartOffset);
                        Parentheses(c, c.QueryExpression);
                        break;
                    case QueryDerivedTable d when Choice("parenthesesStyle") != "inherit":
                        Parentheses(d, d.QueryExpression);
                        break;
                    case OverClause over when Choice("parenthesesStyle") != "inherit":
                        var overIndent = editor.GetLineIndent(over.StartOffset) + options.Indent.Size;
                        if (expanded)
                        {
                            var overOpen = editor.Find(over.StartOffset, End(over), t => t.Text == "(");
                            if (overOpen is not null)
                            {
                                if (Flat(parsed, overOpen.Offset, End(over)) == "()")
                                {
                                    editor.Before(overOpen.Offset, "never");
                                    editor.After(overOpen.Offset, "never", spaceMode: "remove");
                                    break;
                                }
                                var limit = Threshold("parenthesesCompact");
                                var length = Flat(parsed, over).Length;
                                if (!limit.Enabled || length >= limit.Value || editor.GetColumn(over.StartOffset)
                                    + length > options.General.MaxLineWidth || HasComment(parsed, over.StartOffset, End(over)))
                                    expandedPairs.Add(pairIndices[overOpen.Offset]);
                                editor.BeforeAtColumn(overOpen.Offset, overIndent - options.Indent.Size);
                            }
                        }
                        if (over.Partitions.Count > 0)
                        {
                            var partition = editor.Find(over.StartOffset, over.Partitions[0].StartOffset, Is("PARTITION"));
                            if (partition is not null) editor.BeforeAtColumn(partition.Offset, overIndent);
                        }
                        if (over.OrderByClause is { } windowOrder)
                            editor.BeforeAtColumn(windowOrder.StartOffset, overIndent);
                        var overClose = editor.FindLast(over.StartOffset, End(over), t => t.Text == ")");
                        if (overClose is not null) editor.BeforeAtColumn(overClose.Offset, overIndent - options.Indent.Size);
                        break;
                    case CaseExpression expression when Threshold("caseCompact").Enabled:
                        Case(expression);
                        break;
                    case CreateTableStatement t when Choice("parenthesesStyle") != "inherit" && t.Definition is { } definition:
                        Table(t, definition);
                        break;
                    case CreateTypeTableStatement t when expanded && t.Definition is { } definition:
                        Table(t, definition);
                        break;
                    case DeclareTableVariableStatement t when expanded && t.Body?.Definition is { } definition:
                        Table(t, definition);
                        break;
                    case ParenthesisExpression p when Choice("parenthesesStyle") != "inherit":
                        Parentheses(p, p.Expression);
                        break;
                    case BooleanParenthesisExpression p when Choice("parenthesesStyle") != "inherit":
                        Parentheses(p, p.Expression);
                        if (expanded) Boolean(p.Expression, p.StartOffset);
                        break;
                    case ScalarSubquery p when Choice("parenthesesStyle") != "inherit":
                        Parentheses(p, p.QueryExpression);
                        break;
                    case SelectSetVariable assignment when expanded && assignment.Expression is { } expression:
                        // Keep an existing break after '=' relative to the SELECT item,
                        // even if the original continuation started at column one.
                        editor.Before(expression.StartOffset, "inherit", indent, anchorOffset: assignment.StartOffset);
                        break;
                    case SetVariableStatement s when Flag("setValueOnNewLineIfLong") && s.Expression is { } value:
                        editor.Before(value.StartOffset, Fits(s, s.StartOffset) ? "never" : "always", indent, anchorOffset: s.StartOffset);
                        break;
                    case RestoreStatement r:
                        foreach (var move in FragmentsIn(r).OfType<MoveRestoreOption>())
                        {
                            if (Flag("restoreMoveOnNewLine")) editor.Before(move.StartOffset, "always", indent, anchorOffset: r.StartOffset);
                            if (Flag("restoreToOnNewLine"))
                            {
                                var to = editor.Find(move.StartOffset, End(move), Is("TO"));
                                if (to is not null) editor.Before(to.Offset, "always", new IndentRule(true, 2), anchorOffset: r.StartOffset);
                            }
                        }
                        break;
                }
            }
            return editor.Apply(cancellationToken);

            // A SELECT can follow RETURN or an opening parenthesis on the same line.
            // Read its column after all pending edits to the enclosing statement.
            void QueryBreak(int offset, int anchor, int levels = 0)
            {
                if (expanded) editor.BeforeAtColumn(offset, editor.GetColumn(anchor) + levels * options.Indent.Size);
                else editor.Before(offset, "always", new IndentRule(true, levels), anchorOffset: anchor);
            }
            void From(FromClause? from, int anchor)
            {
                if (from is null) return;
                Clause(from, from.TableReferences.FirstOrDefault(), anchor, "never");
                foreach (var table in from.TableReferences) Join(table, from.StartOffset);
            }
            void Clause(TSqlFragment? clause, TSqlFragment? content, int anchor, string mode)
            {
                if (clause is null || content is null) return;
                QueryBreak(clause.StartOffset, anchor);
                editor.Before(content.StartOffset, mode);
            }
            void Join(TableReference table, int anchor)
            {
                // A derived table's joins belong to its own FROM.
                if (table is JoinParenthesisTableReference wrapped) Join(wrapped.Join, anchor);
                if (table is not JoinTableReference join) return;
                Join(join.FirstTableReference, anchor);
                Join(join.SecondTableReference, anchor);
                var keyword = editor.Find(End(join.FirstTableReference), join.SecondTableReference.StartOffset,
                    t => new[] { "INNER", "LEFT", "RIGHT", "FULL", "CROSS", "OUTER", "JOIN" }.Contains(t.Text.ToUpperInvariant()));
                if (keyword is not null) QueryBreak(keyword.Offset, anchor);
                if (join is not QualifiedJoin qualified) return;
                var on = editor.Find(End(join.SecondTableReference), qualified.SearchCondition.StartOffset, Is("ON"));
                if (on is not null) QueryBreak(on.Offset, anchor, 1);
                editor.Before(qualified.SearchCondition.StartOffset, "never");
                Boolean(qualified.SearchCondition, on?.Offset ?? anchor);
            }
            void Boolean(BooleanExpression expression, int anchor)
            {
                foreach (var b in FragmentsIn(expression).OfType<BooleanBinaryExpression>())
                {
                    var op = editor.Find(End(b.FirstExpression), b.SecondExpression.StartOffset,
                        t => Is("AND")(t) || Is("OR")(t));
                    if (op is null) continue;
                    QueryBreak(op.Offset, anchor, 1);
                    editor.Before(b.SecondExpression.StartOffset, "never");
                }
            }
            void List(TSqlFragment[] items, int anchor, string mode, bool force = false, bool inlineSubsequent = false,
                bool queryList = false)
            {
                if (items.Length == 0) return;
                var stacked = force || mode == "always" || mode == "multiple" && items.Length > 1
                    || mode == "ifLong" && !FitsRange(anchor, End(items[items.Length - 1]), anchor);
                if (expanded && stacked && queryList)
                    stackedQueryItems.UnionWith(items.Select(item => item.StartOffset));
                var previous = parsed.Tokens.LastOrDefault(t => t.Offset < items[0].StartOffset
                    && t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile));
                var leading = stacked && !inlineSubsequent && NativeRules.Get(options, "stackedList.commaPlacement").Choice == "leading";
                var alignToSelect = queryList && stacked && (expanded && indent.Enabled || force);
                var listColumn = alignToSelect ? indent.Column(editor.GetColumn(anchor), options.Indent.Size) : 0;
                if (alignToSelect && protectedSpans.Count > 0)
                {
                    // The directive pass will restore the original item. Align editable
                    // lines to its column, allowing for the leading comma and space.
                    var fixedIndex = Array.FindIndex(items, item => protectedSpans.Any(span =>
                        item.StartOffset >= span.StartOffset && item.StartOffset < span.EndOffset));
                    if (fixedIndex >= 0)
                        listColumn = Math.Max(0, items[fixedIndex].StartColumn - 1 - (leading && fixedIndex > 0 ? 2 : 0));
                }
                editor.Before(items[0].StartOffset, stacked ? "always" : "never", stacked ? indent : null,
                    spaceMode: !stacked && previous?.Text == "(" ? "remove" : "inherit", anchorOffset: anchor);
                if (alignToSelect) editor.BeforeAtColumn(items[0].StartOffset, listColumn);
                if (expanded && stacked && items[0] is DeclareVariableElement && previous is not null
                    && previous.TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment)
                    editor.BeforeAtColumn(items[0].StartOffset, indent.Column(editor.GetLineIndent(anchor), options.Indent.Size));
                for (var i = 1; i < items.Length; i++)
                {
                    var comma = editor.Find(End(items[i - 1]), items[i].StartOffset, t => t.Text == ",");
                    if (comma is null)
                    {
                        // SQL Server also accepts a table constraint without a separator.
                        if (expanded && stacked && items[i] is ConstraintDefinition)
                            editor.Before(items[i].StartOffset, "always", indent, anchorOffset: anchor);
                        continue;
                    }
                    var commentAfterComma = expanded && stacked && !inlineSubsequent &&
                        HasComment(parsed, comma.Offset, items[i].StartOffset);
                    // A comma cannot cross a comment. If the first separator is
                    // trailing, keep the same alignment for the remaining items.
                    if (i == 1 && commentAfterComma) leading = false;
                    var leadingHere = leading && !commentAfterComma;
                    editor.Before(comma.Offset, leadingHere ? "always" : "never", leadingHere ? indent : null, spaceMode: "remove", anchorOffset: anchor);
                    var breakAfter = stacked && !inlineSubsequent && !leadingHere;
                    editor.After(comma.Offset, breakAfter ? "always" : "never", breakAfter ? indent : null, "insert", anchor);
                    if (commentAfterComma)
                    {
                        var column = alignToSelect ? listColumn : indent.Column(editor.GetLineIndent(anchor), options.Indent.Size);
                        editor.BeforeAtColumn(items[i].StartOffset, column + (leading ? 2 : 0));
                    }
                    else if (alignToSelect) editor.BeforeAtColumn(leadingHere ? comma.Offset : items[i].StartOffset, listColumn);
                    else if (expanded && leadingHere && items[i] is ExecuteParameter or DeclareVariableElement
                        && HasComment(parsed, End(items[i - 1]), comma.Offset))
                        editor.BeforeAtColumn(comma.Offset, indent.Column(editor.GetLineIndent(anchor), options.Indent.Size));
                }
            }
            void Parentheses(TSqlFragment whole, TSqlFragment? content)
            {
                if (content is null) return;
                var open = editor.FindLast(whole.StartOffset, content.StartOffset, t => t.Text == "(");
                var close = Closing(open, End(whole));
                if (open is null || close is null) return;
                var subquery = whole is ScalarSubquery or QueryDerivedTable;
                var threshold = Threshold(expanded && subquery ? "subqueryCompact" : "parenthesesCompact");
                var previous = parsed.Tokens.LastOrDefault(t => t.Offset < open.Offset
                    && t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile));
                // A parenthesized projection inherits its boundary from the list,
                // including the very first item after SELECT or TOP.
                var startsItem = stackedQueryItems.Contains(open.Offset);
                if (expanded && !startsItem && previous is not null && (previous.Text != "(" || whole is ScalarSubquery))
                    editor.Before(open.Offset, "never", spaceMode: previous.Text == "(" ? "remove" : "insert");
                var flat = expanded && (subquery || whole is InlineDerivedTable) ? Flat(parsed, whole) : Flat(parsed, content);
                var compact = Choice("parenthesesStyle") == "compact" || threshold.Enabled && flat.Length < threshold.Value
                    && (!expanded || !ContainsNewline(flat) && !HasComment(parsed, open.Offset, close.Offset) && !TrailingComment(parsed, whole)
                        && editor.GetColumn(open.Offset) + flat.Length + (subquery || whole is InlineDerivedTable ? 0 : 2)
                            <= options.General.MaxLineWidth && !ContainsExpandedQuery(whole));
                if (compact)
                {
                    if (whole is CommonTableExpression) editor.Before(open.Offset, "never");
                    if (whole is QueryDerivedTable)
                    {
                        var owner = fragments.OfType<QuerySpecification>().Where(q => q.StartOffset < whole.StartOffset
                            && End(q) >= End(whole)).OrderBy(q => q.FragmentLength).FirstOrDefault();
                        if (previous is not null && Is("APPLY")(previous)) editor.BeforeAtColumn(open.Offset, editor.GetLineIndent(owner?.StartOffset ?? whole.StartOffset));
                    }
                    editor.After(open.Offset, "never", spaceMode: "remove");
                    editor.Before(close.Offset, "never", spaceMode: "remove");
                }
                else
                {
                    if (expanded) expandedPairs.Add(pairIndices[open.Offset]);
                    var owner = fragments.OfType<QuerySpecification>().Where(q => q.StartOffset < whole.StartOffset
                        && End(q) >= End(whole)).OrderBy(q => q.FragmentLength).FirstOrDefault();
                    var anchor = owner?.StartOffset ?? whole.StartOffset;
                    if (expanded && whole is CommonTableExpression cte &&
                        fragments.OfType<WithCtesAndXmlNamespaces>().FirstOrDefault(w => w.CommonTableExpressions.Contains(cte)) is { } with)
                    {
                        QueryBreak(open.Offset, with.StartOffset);
                    }
                    else if (expanded && previous?.Text == "(")
                        QueryBreak(open.Offset, previous.Offset, 1);
                    else if (expanded && whole is (QueryDerivedTable or InlineDerivedTable) && owner is not null)
                        QueryBreak(open.Offset, owner.StartOffset);
                    else if (!startsItem)
                        editor.Before(open.Offset, "always", Zero(), anchorOffset: expanded ? previous?.Offset ?? anchor : anchor);
                    // A leading NOT belongs to the opening delimiter even when the
                    // predicate itself spans several lines.
                    if (expanded && whole is BooleanParenthesisExpression
                        && content.ScriptTokenStream[content.FirstTokenIndex].TokenType == TSqlTokenType.Not)
                        editor.After(open.Offset, "never", spaceMode: "remove");
                    else editor.After(open.Offset, "always", indent, anchorOffset: open.Offset);
                    editor.Before(close.Offset, "always", Zero(), anchorOffset: open.Offset);
                }
            }
            bool ContainsExpandedQuery(TSqlFragment parent)
            {
                var limit = Threshold("subqueryCompact");
                return fragments.Any(child => child is ScalarSubquery or QueryDerivedTable &&
                    child.StartOffset > parent.StartOffset && End(child) <= End(parent)
                    && (!limit.Enabled || Flat(parsed, child).Length >= limit.Value));
            }
            void Case(CaseExpression expression)
            {
                var column = editor.GetColumn(expression.StartOffset);
                IEnumerable<WhenClause> clauses = expression switch
                {
                    SimpleCaseExpression simple => simple.WhenClauses,
                    SearchedCaseExpression searched => searched.WhenClauses,
                    _ => Array.Empty<WhenClause>()
                };
                foreach (var when in clauses)
                {
                    editor.BeforeAtColumn(when.StartOffset, column + options.Indent.Size);
                    if (when.ThenExpression is { } value) editor.BeforeAtColumn(value.StartOffset, column + options.Indent.Size * 2);
                    if (when is SearchedWhenClause searched)
                        foreach (var b in FragmentsIn(searched.WhenExpression).OfType<BooleanBinaryExpression>())
                        {
                            var op = editor.Find(End(b.FirstExpression), b.SecondExpression.StartOffset,
                                t => Is("AND")(t) || Is("OR")(t));
                            if (op is not null) editor.BeforeAtColumn(op.Offset, column + options.Indent.Size * 2);
                        }
                }
                if (expression.ElseExpression is { } otherwise)
                {
                    var elseToken = editor.FindLast(expression.StartOffset, otherwise.StartOffset, Is("ELSE"));
                    if (elseToken is not null) editor.BeforeAtColumn(elseToken.Offset, column + options.Indent.Size);
                    editor.BeforeAtColumn(otherwise.StartOffset, column + options.Indent.Size * 2);
                }
                var end = editor.FindLast(expression.StartOffset, End(expression), Is("END"));
                if (end is not null) editor.BeforeAtColumn(end.Offset, column);
            }
            void Table(TSqlStatement statement, TableDefinition definition)
            {
                var items = definition.ColumnDefinitions.Cast<TSqlFragment>().Concat(definition.TableConstraints)
                    .Concat(definition.Indexes).Concat(definition.SystemTimePeriod is { } period
                        ? new TSqlFragment[] { period } : Array.Empty<TSqlFragment>()).OrderBy(f => f.StartOffset).ToArray();
                BracketList(statement, items, statement.StartOffset, tableDefinition: true);
            }
            void BracketList(TSqlFragment whole, TSqlFragment[] items, int anchor, InlineDerivedTable? table = null,
                bool tableDefinition = false)
            {
                if (items.Length == 0) return;
                var open = editor.FindLast(whole.StartOffset, items[0].StartOffset, t => t.Text == "(");
                var close = Closing(open, End(whole));
                if (open is null || close is null) return;
                var threshold = Threshold("parenthesesCompact");
                var flat = Flat(parsed, items[0].StartOffset, End(items[items.Length - 1]));
                var width = flat.Length;
                var compact = Choice("parenthesesStyle") == "compact" || threshold.Enabled && width < threshold.Value
                    && (!expanded || !ContainsNewline(flat) && !HasComment(parsed, open.Offset, close.Offset));
                // Joining only the gaps between columns would leave a split
                // constraint or computed expression inside a half-compact table.
                if (expanded && compact && tableDefinition &&
                    items.Any(item => item.StartLine != item.ScriptTokenStream[item.LastTokenIndex].Line))
                    compact = false;
                if (whole is RowValue)
                {
                    var previous = parsed.Tokens.LastOrDefault(t => t.Offset < open.Offset
                        && t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile));
                    var rowColumn = table is null ? editor.GetLineIndent(anchor)
                        : editor.GetColumn(table.StartOffset) + 2 * options.Indent.Size;
                    if (previous is not null && Is("VALUES")(previous)) editor.BeforeAtColumn(open.Offset, rowColumn);
                    else if (previous?.Text == ",")
                    {
                        editor.BeforeAtColumn(previous.Offset, rowColumn);
                        editor.Before(open.Offset, "never");
                    }
                }
                else if (compact) editor.Before(open.Offset, "never", spaceMode: "insert");
                if (expanded && editor.GetColumn(open.Offset) + width + 2 > options.General.MaxLineWidth) compact = false;
                if (expanded && !compact) expandedPairs.Add(pairIndices[open.Offset]);
                if (!compact && whole is not RowValue) editor.Before(open.Offset, "always", Zero(), anchorOffset: anchor);
                List(items, anchor, compact ? "never" : "always");
                editor.After(open.Offset, compact ? "never" : "always", compact ? null : indent, "remove", anchor);
                editor.Before(close.Offset, compact ? "never" : "always", compact ? null : Zero(), "remove", anchor);
            }
            TSqlParserToken? Closing(TSqlParserToken? open, int end)
            {
                if (open is null) return null;
                var depth = 0;
                foreach (var token in parsed.Tokens.Where(t => t.Offset >= open.Offset && t.Offset < end))
                {
                    if (token.Text == "(") depth++;
                    else if (token.Text == ")" && --depth == 0) return token;
                }
                return null;
            }
            void AlignParameterPair(TSqlFragment declaration, TSqlFragment first)
            {
                var open = editor.FindLast(declaration.StartOffset, first.StartOffset, Is("("));
                var close = Closing(open, End(declaration));
                if (open is null || close is null || open.Line == close.Line) return;
                var column = editor.GetLineIndent(declaration.StartOffset);
                editor.BeforeAtColumn(open.Offset, column);
                editor.BeforeAtColumn(close.Offset, column);
            }
            void Arguments(TSqlFragment call, int name, TSqlFragment[] items)
            {
                var mode = Choice("functionArguments");
                var open = editor.FindLast(name, items[0].StartOffset, Is("("));
                var close = Closing(open, End(call));
                if (open is null || close is null) return;
                var stacked = mode == "always" || mode == "multiple" && items.Length > 1
                    || mode == "ifLong" && !FitsRange(name, close.Offset + 1, name);
                List(items, call.StartOffset, stacked ? "always" : "never");
                if (!stacked) return;
                var column = editor.GetColumn(open.Offset);
                editor.BeforeAtColumn(items[0].StartOffset, column + options.Indent.Size);
                for (var i = 1; i < items.Length; i++)
                {
                    var comma = editor.Find(End(items[i - 1]), items[i].StartOffset, Is(","));
                    if (comma is not null) editor.BeforeAtColumn(comma.Offset, column + options.Indent.Size);
                }
                editor.BeforeAtColumn(close.Offset, column);
            }
            void FunctionParameters(FunctionStatementBody function)
            {
                var items = function.Parameters.Cast<TSqlFragment>().ToArray();
                var open = editor.Find(End(function.Name), items.FirstOrDefault()?.StartOffset ?? function.ReturnType.StartOffset, t => t.Text == "(");
                var close = Closing(open, function.ReturnType.StartOffset);
                if (open is null || close is null) return;
                var mode = Choice("functionParameters");
                var stacked = mode == "always" || mode == "multiple" && items.Length > 1
                    || mode == "ifLong" && (HasComment(parsed, open.Offset, close.Offset)
                        || editor.GetLineIndent(function.StartOffset) + Flat(parsed, function.StartOffset, close.Offset + 1).Length > options.General.MaxLineWidth);
                editor.Before(open.Offset, stacked ? "always" : "never", stacked ? Zero() : null, "insert", function.StartOffset);
                List(items, function.StartOffset, stacked ? "always" : "never");
                editor.Before(close.Offset, stacked && items.Length > 0 ? "always" : "never", stacked ? Zero() : null, "remove", function.StartOffset);
            }
            bool Fits(TSqlFragment f, int anchor) => FitsRange(f.StartOffset, End(f), anchor);
            bool FitsRange(int start, int end, int anchor) => editor.GetColumn(anchor)
                + Flat(parsed, start, end).Length <= options.General.MaxLineWidth;
        }

        string Compact(SqlParseResult parsed)
        {
            var edits = new List<TextEdit>();
            var lastEnd = -1;
            var fragments = Fragments(parsed).ToArray();
            var replaceTargets = ReplaceTargets(parsed, fragments);
            var keepMultiline = parsed.Tokens.Where(t => t.TokenType == TSqlTokenType.LeftParenthesis)
                .Where((_, index) => expandedPairs.Contains(index)).Select(t => t.Offset).ToArray();
            foreach (var f in fragments.OrderBy(f => f.StartOffset).ThenByDescending(f => f.FragmentLength))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (f.StartOffset < lastEnd || f.FragmentLength <= 0 || replaceTargets.Any(c =>
                    c.Span.StartOffset < End(f) && c.Span.EndOffset > f.StartOffset)) continue;
                string? key = f switch
                {
                    SelectStatement { WithCtesAndXmlNamespaces: null } or InsertStatement or UpdateStatement or DeleteStatement => "dmlCompact",
                    CaseExpression => "caseCompact",
                    ScalarSubquery or QueryDerivedTable => "subqueryCompact",
                    InlineDerivedTable when expanded => "parenthesesCompact",
                    QuerySpecification q when fragments.Any(w => w is CommonTableExpression && w.StartOffset < q.StartOffset && End(w) >= End(q)) => "parenthesesCompact",
                    ParenthesisExpression or BooleanParenthesisExpression => "parenthesesCompact",
                    OverClause => "parenthesesCompact",
                    CreateTableStatement or DeclareVariableStatement => "ddlCompact",
                    _ => null
                };
                if (key is null && (f is FunctionCall || expanded && f is IIfCall)
                    && Choice("functionArguments") == "ifLong") key = "function";
                if (key is null || keepMultiline.Any(offset => offset >= f.StartOffset && offset < End(f))) continue;
                if (HasComment(parsed, f.StartOffset, End(f)) || TrailingComment(parsed, f)) continue;
                var flat = Flat(parsed, f);
                if (ContainsNewline(flat)) continue;
                if (key == "function")
                {
                    if (End(f) - f.StartOffset == flat.Length || f.StartOffset - LineStart(parsed.Source, f.StartOffset)
                        + flat.Length > options.General.MaxLineWidth) continue;
                    edits.Add(new TextEdit(new SqlTextSpan(f.StartOffset, f.FragmentLength), flat));
                    lastEnd = End(f);
                    continue;
                }
                var threshold = Threshold(key);
                if (!threshold.Enabled) continue;
                if (flat.Length >= threshold.Value || f.StartOffset - LineStart(parsed.Source, f.StartOffset)
                    + flat.Length > options.General.MaxLineWidth) continue;
                if (flat == parsed.Source.Substring(f.StartOffset, f.FragmentLength)) continue;
                edits.Add(new TextEdit(new SqlTextSpan(f.StartOffset, f.FragmentLength), flat));
                lastEnd = End(f);
            }
            return KeywordCasing.Apply(parsed.Source, edits, cancellationToken);
        }

        string Align(SqlParseResult parsed, bool definitionsOnly)
        {
            var edits = new Dictionary<int, TextEdit>();
            foreach (var f in definitionsOnly ? Fragments(parsed) : Array.Empty<TSqlFragment>())
            {
                if (Flag("alignDeclarationValues") && f is DeclareVariableStatement d) Definitions(d.Declarations.Cast<TSqlFragment>().ToArray());
                if (Flag("alignDeclarationValues") && f is ProcedureStatementBodyBase p) Definitions(p.Parameters.Cast<TSqlFragment>().ToArray());
                if (f is TableDefinition table && (Flag("alignDdlTypes") || Flag("alignDdlConstraints"))) Definitions(table.ColumnDefinitions.Cast<TSqlFragment>().ToArray());
            }
            if (!definitionsOnly && (Flag("alignListComments") || Flag("alignCommentGroups")))
            {
                var group = new List<TSqlParserToken>();
                TSqlParserToken? previous = null;
                foreach (var comment in parsed.Tokens)
                {
                    if (comment.TokenType == TSqlTokenType.WhiteSpace) continue;
                    var afterOperator = comment.TokenType == TSqlTokenType.SingleLineComment
                        && previous is not null && SqlSpacing.RequiresSpaceBeforeComment(previous, options);
                    previous = comment;
                    if (comment.TokenType != TSqlTokenType.SingleLineComment) continue;
                    var lineStart = LineStart(parsed.Source, comment.Offset);
                    var gapStart = comment.Offset;
                    while (gapStart > lineStart && parsed.Source[gapStart - 1] is ' ' or '\t') gapStart--;
                    var standalone = gapStart == lineStart;
                    var afterComma = !standalone && parsed.Source[gapStart - 1] == ',';
                    if (group.Count > 0 && (standalone || afterComma || afterOperator || comment.Line != group[group.Count - 1].Line + 1))
                    { AlignComments(group); group.Clear(); }
                    if (standalone)
                    {
                        if (lineStart == 0) Gap(0, comment.Offset, "");
                        continue;
                    }
                    if (afterComma || afterOperator)
                    {
                        if (afterOperator || NativeRules.Get(options, "spacing.afterComma").Choice == "insert")
                            Gap(gapStart, comment.Offset, " ");
                        continue;
                    }
                    group.Add(comment);
                }
                AlignComments(group);
            }
            return KeywordCasing.Apply(parsed.Source, edits.Values.OrderBy(e => e.Span.StartOffset).ToArray(), cancellationToken);

            void Definitions(TSqlFragment[] definitions)
            {
                var parts = new List<(TSqlFragment Name, SqlTextSpan Type, TSqlFragment? Value,
                    ColumnDefinition? Column, TSqlParserToken? As)>();
                foreach (var definition in definitions)
                {
                    if (definition is DeclareVariableElement { VariableName: { } name, DataType: { } variableType } v)
                    {
                        TSqlParserToken? asToken = null;
                        for (var i = name.LastTokenIndex + 1; i < variableType.FirstTokenIndex; i++)
                            if (v.ScriptTokenStream[i].TokenType == TSqlTokenType.As) asToken = v.ScriptTokenStream[i];
                        parts.Add((name, new SqlTextSpan(variableType.StartOffset, variableType.FragmentLength), v.Value, null, asToken));
                    }
                    if (definition is not ColumnDefinition { ColumnIdentifier: { } columnName } column) continue;
                    if (column.DataType is { } type)
                        parts.Add((columnName, new SqlTextSpan(type.StartOffset, type.FragmentLength), null, column, null));
                    else if (column.ComputedColumnExpression is { } expression)
                    {
                        // AS occupies the type column, but the following expression is not a constraint.
                        var keyword = parsed.Tokens.FirstOrDefault(t => t.Offset >= End(columnName)
                            && t.Offset < expression.StartOffset && t.TokenType == TSqlTokenType.As);
                        if (keyword is not null)
                            parts.Add((columnName, new SqlTextSpan(keyword.Offset, keyword.Text.Length), null, null, null));
                    }
                }
                if (parts.Count < 2 || parts.Select(p => p.Name.StartLine).Distinct().Count() != parts.Count) return;
                // In a parameter declared as "@name AS type", AS is part of the
                // prefix. Align the actual data types and keep AS next to its type.
                var nameWidth = parts.Max(p => p.Name.StartColumn + p.Name.FragmentLength
                    + (p.As is null ? 0 : 3));
                var typeWidth = parts.Max(p => p.Type.Length);
                var alignTypes = definitions[0] is not ColumnDefinition || Flag("alignDdlTypes");
                var typeEnds = parts.ToDictionary(p => p.Type.StartOffset, p =>
                {
                    var column = parsed.Source.Substring(LineStart(parsed.Source, p.Type.StartOffset),
                        p.Type.StartOffset - LineStart(parsed.Source, p.Type.StartOffset)).Sum(c => c == '\t' ? options.Indent.Size : 1);
                    var gap = parsed.Source.Substring(End(p.Name), p.Type.StartOffset - End(p.Name));
                    if (alignTypes && gap.All(c => c is ' ' or '\t')) column = nameWidth;
                    return column + p.Type.Length;
                });
                var constraintColumn = typeEnds.Values.Max() + 1;
                foreach (var p in parts)
                {
                    if (alignTypes)
                    {
                        var keyword = p.As;
                        var space = nameWidth - p.Name.StartColumn - p.Name.FragmentLength + 1;
                        Gap(End(p.Name), keyword?.Offset ?? p.Type.StartOffset, new string(' ', keyword is null ? space : space - 3));
                        if (keyword is not null) Gap(keyword.Offset + keyword.Text.Length, p.Type.StartOffset, " ");
                    }
                    if (Flag("alignDdlConstraints") && p.Column is { } column)
                    {
                        var next = parsed.Tokens.FirstOrDefault(t => t.Offset >= p.Type.EndOffset && t.Offset < End(column)
                            && t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile));
                        if (next is not null && next.TokenType is not (TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment))
                            Gap(p.Type.EndOffset, next.Offset, new string(' ', constraintColumn - typeEnds[p.Type.StartOffset]));
                    }
                    if (p.Value is null) continue;
                    var equals = parsed.Tokens.FirstOrDefault(t => t.Offset >= p.Type.EndOffset && t.Offset < p.Value.StartOffset && t.Text == "=");
                    if (equals is not null) Gap(p.Type.EndOffset, equals.Offset, new string(' ', typeWidth - p.Type.Length + 1));
                }
            }
            void Gap(int start, int end, string replacement)
            {
                var gap = parsed.Source.Substring(start, end - start);
                if (gap.All(c => c is ' ' or '\t')) edits[start] = new TextEdit(new SqlTextSpan(start, gap.Length), replacement);
            }
            void AlignComments(List<TSqlParserToken> group)
            {
                if (group.Count < 2) return;
                var width = group.Max(t => t.Offset - LineStart(parsed.Source, t.Offset));
                if (group.Any(t => width + t.Text.Length > options.General.MaxLineWidth)) return;
                foreach (var t in group)
                {
                    var lineStart = LineStart(parsed.Source, t.Offset);
                    var start = t.Offset;
                    while (start > lineStart && parsed.Source[start - 1] is ' ' or '\t') start--;
                    Gap(start, t.Offset, new string(' ', width - (start - lineStart)));
                }
            }
        }

        string Separate(SqlParseResult parsed)
        {
            var count = NativeRules.Get(options, "layout.blankLinesBetweenStatements").Integer;
            var batches = NativeRules.Get(options, "layout.blankLinesAfterBatch").Integer;
            if (count < 0 && batches < 0) return parsed.Source;
            var edits = new Dictionary<int, TextEdit>();
            if (count >= 0)
                foreach (var f in Fragments(parsed))
                {
                    IEnumerable<TSqlStatement>? statements = f switch
                    {
                        TSqlBatch b => b.Statements,
                        StatementList l => l.Statements,
                        _ => null
                    };
                    if (statements is null) continue;
                    var list = statements.Where(s => s.FragmentLength > 0).ToArray();
                    for (var i = 1; i < list.Length; i++) SetGap(End(list[i - 1]), list[i].StartOffset, count);
                }
            if (batches >= 0)
            {
                var tokens = parsed.Tokens.Where(t => t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile)).ToArray();
                for (var i = 0; i + 1 < tokens.Length; i++)
                {
                    if (tokens[i].TokenType != TSqlTokenType.Go) continue;
                    var end = i;
                    while (end + 1 < tokens.Length && tokens[end + 1].Line == tokens[end].Line
                        && tokens[end + 1].TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment)
                        end++;
                    if (end + 1 < tokens.Length)
                        SetGap(tokens[end].Offset + tokens[end].Text.Length, tokens[end + 1].Offset, batches);
                }
            }
            return KeywordCasing.Apply(parsed.Source, edits.Values.OrderBy(e => e.Span.StartOffset).ToArray(), cancellationToken);
            void SetGap(int start, int end, int blankLines)
            {
                if (end < start) return;
                var gap = parsed.Source.Substring(start, end - start);
                if (!gap.All(char.IsWhiteSpace)) return;
                edits[start] = new TextEdit(new SqlTextSpan(start, end - start), string.Concat(Enumerable.Repeat(options.General.Newline, blankLines + 1))
                    + new string(' ', LineIndent(parsed.Source, end, options.Indent.Size)));
            }
        }

        string Whitespace(SqlParseResult parsed)
        {
            if (parsed.Source.Length == 0) return parsed.Source;
            if (expanded) return ExpandedWhitespace(parsed, options, cancellationToken);
            var edits = parsed.Tokens.Where(t => t.TokenType == TSqlTokenType.WhiteSpace)
                .Select(t => new TextEdit(new SqlTextSpan(t.Offset, t.Text.Length), Regex.Replace(t.Text, @"\r\n|\r|\n", options.General.Newline)))
                .Where(e => parsed.Source.Substring(e.Span.StartOffset, e.Span.Length) != e.NewText).ToArray();
            var result = KeywordCasing.Apply(parsed.Source, edits, cancellationToken);
            return options.General.FinalNewline ? result.TrimEnd('\r', '\n') + options.General.Newline : result;
        }

        string Choice(string key) => NativeRules.Get(options, "layout." + key).Choice;
        bool Flag(string key) => NativeRules.Get(options, "layout." + key).Boolean;
        ThresholdRule Threshold(string key) => NativeRules.Get(options, "layout." + key).Threshold;
        IEnumerable<TSqlFragment> Fragments(SqlParseResult p) => new SqlFragmentWalker().Walk(p.Root!, cancellationToken);
        IEnumerable<TSqlFragment> FragmentsIn(TSqlFragment f) => new SqlFragmentWalker().Walk(f, cancellationToken);
    }

    private static string Flat(SqlParseResult parsed, TSqlFragment f) => Flat(parsed, f.StartOffset, End(f));

    private static string RestoreDirectives(string original, string formatted, ISqlParser parser,
        SqlDialectVersion dialect, CancellationToken cancellationToken)
    {
        var before = parser.Parse(original, dialect, cancellationToken);
        var after = parser.Parse(formatted, dialect, cancellationToken);
        var oldMarkers = Markers(before).ToArray();
        var newMarkers = Markers(after).ToArray();
        if (oldMarkers.Length == 0 || oldMarkers.Length != newMarkers.Length) return formatted;
        var edits = new List<TextEdit>();
        for (var i = 0; i < oldMarkers.Length; i++)
        {
            if (!IsOff(oldMarkers[i])) continue;
            var start = oldMarkers[i].Offset + oldMarkers[i].Text.Length;
            var newStart = newMarkers[i].Offset + newMarkers[i].Text.Length;
            var j = i + 1;
            while (j < oldMarkers.Length && IsOff(oldMarkers[j])) j++;
            var end = j < oldMarkers.Length ? oldMarkers[j].Offset : original.Length;
            var newEnd = j < newMarkers.Length ? newMarkers[j].Offset : formatted.Length;
            edits.Add(new TextEdit(new SqlTextSpan(newStart, newEnd - newStart), original.Substring(start, end - start)));
            i = j;
        }
        var restored = KeywordCasing.Apply(formatted, edits, cancellationToken);
        return parser.Parse(restored, dialect, cancellationToken).ParseSucceeded ? restored : original;
        static IEnumerable<TSqlParserToken> Markers(SqlParseResult p) => p.Tokens.Where(t => t.TokenType == TSqlTokenType.SingleLineComment
            && Regex.IsMatch(t.Text, @"^--\s*SQL Prompt formatting (off|on)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        static bool IsOff(TSqlParserToken t) => t.Text.TrimEnd().EndsWith("off", StringComparison.OrdinalIgnoreCase);
    }
    private static string Flat(SqlParseResult parsed, int start, int end, bool spaceAroundOver = false)
    {
        // Work on whitespace tokens only: never replace whitespace inside a literal or comment.
        var tokens = parsed.Tokens.Where(t => t.Offset >= start && t.Offset < end
            && t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile)).ToArray();
        var text = new System.Text.StringBuilder();
        TSqlParserToken? previous = null;
        foreach (var token in tokens)
        {
            if (previous is not null && (token.Offset > previous.Offset + previous.Text.Length
                || spaceAroundOver && (previous.TokenType == TSqlTokenType.Over || token.TokenType == TSqlTokenType.Over))
                && token.Text is not ("," or ";" or ")") && previous.Text != "(") text.Append(' ');
            text.Append(token.Text);
            previous = token;
        }
        return text.ToString();
    }
    private static bool HasComment(SqlParseResult p, int start, int end) => p.Tokens.Any(t => t.Offset >= start && t.Offset < end
        && t.TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment);
    private static bool TrailingComment(SqlParseResult p, TSqlFragment f)
    {
        var next = p.Tokens.FirstOrDefault(t => t.Offset >= End(f) && t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile));
        return next?.TokenType == TSqlTokenType.SingleLineComment && LineStart(p.Source, next.Offset) <= End(f);
    }
    private static IndentRule Zero() => new(true, 0);
    private static Func<TSqlParserToken, bool> Is(string word) => t => t.Text.Equals(word, StringComparison.OrdinalIgnoreCase);
    private static int End(TSqlFragment f) => f.StartOffset + f.FragmentLength;
    private static int LineStart(string text, int offset) => offset == 0 ? 0 : text.LastIndexOfAny(new[] { '\r', '\n' }, offset - 1) + 1;
    private static int LineIndent(string text, int offset, int size) => text.Substring(LineStart(text, offset), offset - LineStart(text, offset))
        .TakeWhile(c => c is ' ' or '\t').Sum(c => c == '\t' ? size : 1);
    private static bool ContainsNewline(string text) => text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0;
}
