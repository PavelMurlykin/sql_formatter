using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed partial class SqlPromptSingleLineTests
{
    private static FormattingOptions WithWindows(FormattingOptions options) =>
        options.With(rules: options.Rules.With("layout.windowFunctionSingleLine", RuleValue.FromBoolean(true)));

    private static FormattingOptions Narrow(FormattingOptions options) =>
        options.With(general: new GeneralOptions(24, options.General.LineEnding, options.General.FinalNewline));

    [LocalProfilesTheory]
    [InlineData("dbo.ranked_events.sql")]
    [InlineData("dbo.previous_balance.sql")]
    [InlineData("dbo.account_running_total.sql")]
    [InlineData("dbo.latest_shipment.sql")]
    public void Whole_window_overrides_width_and_parenthesis_limits_without_moving_aliases(string file)
    {
        string compact = Read("Compact", file), expanded = Read("Expanded", file);
        foreach (var options in new[] { WithWindows(Profile), WithWindows(WithConcat(Profile, "errorLogging")) })
        {
            Assert.Equal(compact, Format(expanded, options));
            Assert.Equal(compact, Format(compact, options));
        }
    }

    [LocalProfilesTheory]
    [InlineData("ROW_NUMBER()", "ORDER BY (SELECT NULL)")]
    [InlineData("COUNT(1)", "PARTITION BY e.account_id, e.kind")]
    [InlineData("MAX(e.a)", "")]
    [InlineData("MIN(e.a)", "ORDER BY e.id DESC RANGE UNBOUNDED PRECEDING")]
    [InlineData("SUM(e.a)", "PARTITION BY e.kind ORDER BY e.id ROWS BETWEEN 2 PRECEDING AND CURRENT ROW")]
    [InlineData("LAG(e.a, 1, e.b)", "PARTITION BY e.kind ORDER BY e.id DESC, e.a ASC")]
    [InlineData("LEAD(e.a, 2, e.b)", "ORDER BY e.id ASC, e.a DESC")]
    public void Entire_call_is_compact_in_structural_and_profile_layouts(string function, string clause)
    {
        string window = $"{function} OVER ({clause})";
        string broken = function.Replace(", ", ",\r\n    ", StringComparison.Ordinal)
            + "\r\nOVER\r\n(\r\n    " + clause.Replace(" ORDER BY", "\r\n    ORDER BY", StringComparison.Ordinal) + "\r\n)";
        string source = $"SELECT e.id, {broken} AS result FROM dbo.events AS e;";
        foreach (var baseline in new[] { FormattingOptions.Default, Profile })
        {
            var options = WithWindows(Narrow(baseline));
            string text = Format(source, options);
            Assert.Contains(window + " AS result", text);
            Assert.Equal(Tokens(Format(source, baseline)), Tokens(text));
            Assert.Equal(text, Format(text, options));
        }
    }

    [LocalProfilesFact]
    public void Window_and_concat_are_independent_and_cover_nested_and_adjacent_calls()
    {
        const string message = "CONCAT('message  ', e.id)";
        const string window = "LEAD(CONCAT('item  ', e.id), 1, 'n/a') OVER (PARTITION BY e.kind ORDER BY e.id)";
        const string source = $"SELECT {message} AS label, {window} AS next_item FROM dbo.events AS e;";
        var profile = Narrow(Profile);
        var stacked = profile.With(rules: profile.Rules.With("layout.functionArguments", RuleValue.FromChoice("always")));
        foreach (string mode in new[] { "inherit", "errorLogging", "always" })
        {
            var options = WithConcat(stacked, mode);
            string general = Format(source, options);
            string text = Format(source, WithWindows(options));
            Assert.DoesNotContain(window, general);
            Assert.Contains(window + " AS next_item", text);
            Assert.Equal(mode == "always", text.Contains(message, StringComparison.Ordinal));
            Assert.Equal(Tokens(general), Tokens(text));
            Assert.Equal(text, Format(text, WithWindows(options)));
        }
    }

    [LocalProfilesTheory]
    [InlineData("COUNT(1) OVER (PARTITION BY e.kind -- keep  this\r\n ORDER BY e.id)")]
    [InlineData("MIN(e.a) /* keep */ OVER (\r\n ORDER BY e.id)")]
    [InlineData("LAG(e.kind, 1, 'two\r\n  lines') OVER (\r\n ORDER BY e.id)")]
    public void Window_rule_skips_internal_comments_and_multiline_literals(string expression)
    {
        string source = $"SELECT {expression} AS result FROM dbo.events AS e;";
        Assert.Equal(Format(source, Profile), Format(source, WithWindows(Profile)));
    }

    [LocalProfilesFact]
    public void Window_rule_preserves_directives_and_keeps_a_trailing_comment_outside_the_call()
    {
        const string statement = "SELECT SUM(e.a) OVER (\r\n    ORDER BY e.id\r\n) AS running_total FROM dbo.events AS e;";
        const string guarded = "-- SQL Prompt formatting off\r\n" + statement + "\r\n-- SQL Prompt formatting on";
        const string tail = "\r\nSELECT MAX(e.a) OVER (\r\n ORDER BY e.id) AS latest -- keep  this\r\nFROM dbo.events AS e;";
        var options = WithWindows(Narrow(Profile));
        string text = Format(guarded + tail, options);
        Assert.Contains(guarded, text);
        Assert.Contains("MAX(e.a) OVER (ORDER BY e.id) AS latest -- keep  this", text);
        Assert.Equal(text, Format(text, options));
    }

    [LocalProfilesTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_a_fully_selected_window_can_change(bool complete)
    {
        const string broken = "ROW_NUMBER()OVER(\r\n ORDER BY e.id DESC\r\n)";
        const string compact = "ROW_NUMBER() OVER (ORDER BY e.id DESC)";
        const string source = $"select {broken} as a, {broken} as b from dbo.events as e;";
        int start = source.IndexOf(broken, StringComparison.Ordinal);
        var span = new SqlTextSpan(start, broken.Length - (complete ? 0 : 1));
        var result = new ScriptDomSqlFormatter().Format(source, WithWindows(Profile),
            new FormatRequest(FormatScope.Selection, span));
        Assert.True(result.ParseSucceeded);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(complete ? source.Remove(start, broken.Length).Insert(start, compact) : source, result.Text);
        Assert.Equal(Tokens(source), Tokens(result.Text));
        Assert.All(result.Edits, edit => Assert.True(edit.Span.StartOffset >= start && edit.Span.EndOffset <= span.EndOffset));
    }
}
