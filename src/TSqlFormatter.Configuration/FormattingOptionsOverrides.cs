using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Layout;

namespace TSqlFormatter.Configuration;

/// <summary>Explicit option values (for example, from CLI flags) layered over a baseline.</summary>
public sealed class FormattingOptionsOverrides
{
    public FormattingOptionsOverrides(
        int? maxLineLength = null,
        DocLineEnding? lineEnding = null,
        bool? finalNewLine = null,
        int? indentSize = null,
        bool? useTabs = null,
        KeywordCase? keywordCase = null,
        SelectColumnLayout? selectColumns = null,
        ClauseItemLayout? groupByLayout = null,
        ClauseItemLayout? orderByLayout = null,
        bool? joinClauseNewLine = null,
        bool? joinConditionNewLine = null,
        bool? whereConditionNewLine = null,
        bool? booleanOperatorNewLine = null,
        bool? alignSelectAliases = null,
        bool? alignSetAssignments = null,
        bool? alignDeclareTypes = null)
    {
        MaxLineLength = maxLineLength;
        LineEnding = lineEnding;
        FinalNewLine = finalNewLine;
        IndentSize = indentSize;
        UseTabs = useTabs;
        KeywordCase = keywordCase;
        SelectColumns = selectColumns;
        GroupByLayout = groupByLayout;
        OrderByLayout = orderByLayout;
        JoinClauseNewLine = joinClauseNewLine;
        JoinConditionNewLine = joinConditionNewLine;
        WhereConditionNewLine = whereConditionNewLine;
        BooleanOperatorNewLine = booleanOperatorNewLine;
        AlignSelectAliases = alignSelectAliases;
        AlignSetAssignments = alignSetAssignments;
        AlignDeclareTypes = alignDeclareTypes;
    }

    public int? MaxLineLength { get; }
    public DocLineEnding? LineEnding { get; }
    public bool? FinalNewLine { get; }
    public int? IndentSize { get; }
    public bool? UseTabs { get; }
    public KeywordCase? KeywordCase { get; }
    public SelectColumnLayout? SelectColumns { get; }
    public ClauseItemLayout? GroupByLayout { get; }
    public ClauseItemLayout? OrderByLayout { get; }
    public bool? JoinClauseNewLine { get; }
    public bool? JoinConditionNewLine { get; }
    public bool? WhereConditionNewLine { get; }
    public bool? BooleanOperatorNewLine { get; }
    public bool? AlignSelectAliases { get; }
    public bool? AlignSetAssignments { get; }
    public bool? AlignDeclareTypes { get; }

    public FormattingOptions ApplyTo(FormattingOptions baseline)
    {
        if (baseline is null) throw new ArgumentNullException(nameof(baseline));

        return new FormattingOptions(
            new GeneralOptions(
                MaxLineLength ?? baseline.General.MaxLineWidth,
                LineEnding ?? baseline.General.LineEnding,
                FinalNewLine ?? baseline.General.FinalNewline,
                baseline.General.TrimTrailingWhitespace),
            new IndentOptions(
                IndentSize ?? baseline.Indent.Size,
                UseTabs ?? baseline.Indent.UseTabs),
            new KeywordOptions(KeywordCase ?? baseline.Keywords.Case),
            new SelectOptions(SelectColumns ?? baseline.Select.ColumnLayout),
            new QueryClauseOptions(
                GroupByLayout ?? baseline.Clauses.GroupByLayout,
                OrderByLayout ?? baseline.Clauses.OrderByLayout),
            new JoinOptions(
                JoinClauseNewLine ?? baseline.Joins.ClauseNewLine,
                JoinConditionNewLine ?? baseline.Joins.ConditionNewLine),
            new WhereOptions(
                WhereConditionNewLine ?? baseline.Where.ConditionNewLine,
                BooleanOperatorNewLine ?? baseline.Where.BooleanOperatorNewLine),
            new AlignmentOptions(
                AlignSelectAliases ?? baseline.Alignment.SelectAliases,
                AlignSetAssignments ?? baseline.Alignment.SetAssignments,
                AlignDeclareTypes ?? baseline.Alignment.DeclareTypes),
            baseline.Rules);
    }
}
