using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed partial class SqlPromptSingleLineTests
{
    private static FormattingOptions ProfileA => new SqlFormatterConfigurationSerializer().Deserialize(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NativeProfiles", "ProfileA.json")));

    private static FormattingOptions Profile
    {
        get
        {
            var profile = ProfileA;
            return profile.With(rules: profile.Rules.With("layout.concatSingleLine", RuleValue.FromChoice("inherit"))
                .With("layout.windowFunctionSingleLine", RuleValue.FromBoolean(false)));
        }
    }

    private static FormattingOptions WithConcat(FormattingOptions options, string mode) =>
        options.With(rules: options.Rules.With("layout.concatSingleLine", RuleValue.FromChoice(mode)));

    public static TheoryData<string> Cases => new()
    {
        "dbo.log_failure.sql",
        "dbo.report_failure.sql",
        "dbo.account_running_total.sql",
        "dbo.latest_shipment.sql",
        "dbo.ranked_events.sql",
        "dbo.previous_balance.sql"
    };

    [LocalProfilesTheory]
    [MemberData(nameof(Cases))]
    public void Imported_profileA_converges_on_the_compact_form_without_directives(string file)
    {
        var options = ProfileA;
        var compact = Read("Compact", file);
        var expanded = Read("Expanded", file);
        Assert.DoesNotContain("SQL Prompt formatting", compact);
        Assert.DoesNotContain("SQL Prompt formatting", expanded);
        Assert.Equal(compact, Format(expanded, options));
        Assert.Equal(compact, Format(compact, options));
    }

    // The same two SQL files serve as inputs and as independent expected outputs.
    // The general layout expands both inputs. Compact is the reference for
    // the single-line rules, not a result obtained by widening the whole profile.
    [LocalProfilesTheory]
    [MemberData(nameof(Cases))]
    public void General_layout_converges_on_the_expanded_form(string file)
    {
        var compact = Read("Compact", file);
        var expanded = Read("Expanded", file);
        Assert.NotEqual(compact, expanded);
        Assert.Equal(Tokens(compact), Tokens(expanded));

        var options = Profile;
        Assert.Equal(expanded, Format(compact, options));
        Assert.Equal(expanded, Format(expanded, options));
    }

    [LocalProfilesTheory]
    [MemberData(nameof(Cases))]
    public void Explicit_directives_preserve_the_compact_expression(string file)
    {
        var compact = Read("Compact", file);
        var line = Assert.Single(compact.Split("\r\n"), s => s.Contains("CONCAT(") || s.Contains(" OVER ("));
        var indent = line[..(line.Length - line.TrimStart().Length)];
        var guarded = $"{indent}-- SQL Prompt formatting off\r\n{line}\r\n{indent}-- SQL Prompt formatting on";
        var source = compact.Replace(line, guarded, StringComparison.Ordinal);

        var options = Profile;
        var formatted = Format(source, options);
        Assert.Contains(guarded, formatted);
        Assert.Equal(Tokens(source), Tokens(formatted));
        Assert.Equal(formatted, Format(formatted, options));
    }

    [LocalProfilesFact]
    public void Long_error_message_grows_from_two_to_eleven_lines_including_the_assignment()
    {
        const string file = "dbo.log_failure.sql";
        static string[] Assignment(string text)
        {
            var start = text.IndexOf("SET @message =", StringComparison.Ordinal);
            return text[start..text.IndexOf(';', start)].Split("\r\n");
        }

        var compact = Read("Compact", file);
        var target = Assignment(compact);
        Assert.Equal(2, target.Length);
        Assert.StartsWith("CONCAT(", target[1].TrimStart());
        Assert.True(target[1].Length > Profile.General.MaxLineWidth);
        Assert.Equal(11, Assignment(Format(compact, Profile)).Length);
    }

    [LocalProfilesFact]
    public void Nested_message_expands_only_the_concat_branch_of_iif()
    {
        const string file = "dbo.report_failure.sql";
        var compact = Read("Compact", file);
        var target = compact.Split("\r\n");
        var actual = Format(compact, Profile).Split("\r\n");
        var branch = Array.FindIndex(target, line => line.TrimStart().StartsWith(", CONCAT(", StringComparison.Ordinal));
        Assert.True(branch > 0);
        Assert.Equal("@failure_id < 50000", target[branch - 1].Trim());
        Assert.Equal(", ERROR_MESSAGE()", target[branch + 1].Trim());
        Assert.True(target[branch].Length > Profile.General.MaxLineWidth);

        const int expandedLines = 10;
        Assert.Equal(target[..branch], actual[..branch]);
        Assert.Equal(", CONCAT(", actual[branch].Trim());
        Assert.Equal(")", actual[branch + expandedLines - 1].Trim());
        Assert.Equal(target[(branch + 1)..], actual[(branch + expandedLines)..]);
    }

    [LocalProfilesTheory]
    [InlineData("dbo.ranked_events.sql", true, false)]
    [InlineData("dbo.previous_balance.sql", false, true)]
    [InlineData("dbo.account_running_total.sql", true, true)]
    [InlineData("dbo.latest_shipment.sql", true, true)]
    public void Window_examples_exercise_the_two_limits_independently(string file, bool longContents, bool wide)
    {
        var line = Assert.Single(Read("Compact", file).Split("\r\n"), s => s.Contains(" OVER ("));
        var start = line.IndexOf("OVER (", StringComparison.Ordinal);
        var end = line.LastIndexOf(')');
        var options = Profile;
        var limit = options.Rules.Get("layout.parenthesesCompact").Threshold;
        Assert.True(limit.Enabled);
        Assert.Equal(longContents, end - (start + "OVER (".Length) > limit.Value);
        Assert.Equal(longContents, end + 1 - start >= limit.Value);
        Assert.Equal(wide, end + 1 > options.General.MaxLineWidth);
    }

    [LocalProfilesTheory]
    [InlineData("PARTITION BY ev.account_id, ev.region_id ORDER BY ev.created_at DESC", false)]
    [InlineData("PARTITION BY ev.event_id % @buckets ORDER BY ev.event_id", false)]
    [InlineData("PARTITION BY ev.account_id ORDER BY (SELECT NULL)", false)]
    [InlineData("ORDER BY ev.event_id", false)]
    [InlineData("PARTITION BY ev.account_id ORDER BY ev.created_at DESC", true)]
    public void Short_windows_already_fit_on_one_line(string clause, bool outerOrder)
    {
        var window = $"ROW_NUMBER() OVER ({clause})";
        var source = outerOrder
            ? $"SELECT TOP (1) WITH TIES ev.event_id, ev.region_id FROM dbo.events AS ev ORDER BY {window};"
            : $"SELECT ev.event_id, {window} AS rn FROM dbo.events AS ev;";
        var broken = source.Replace(window, $"ROW_NUMBER() OVER\r\n(\r\n    {clause}\r\n)", StringComparison.Ordinal);
        var options = Profile;
        var text = Format(source, options);
        Assert.Contains(outerOrder ? $"ORDER BY {window};" : $", {window} AS rn", text);
        Assert.Equal(text, Format(broken, options));
        Assert.Equal(text, Format(text, options));
    }

    [LocalProfilesTheory]
    [InlineData("dbo.log_failure.sql", "errorLogging")]
    [InlineData("dbo.report_failure.sql", "errorLogging")]
    [InlineData("dbo.log_failure.sql", "always")]
    [InlineData("dbo.report_failure.sql", "always")]
    public void Single_line_concat_preserves_the_outer_assignment_and_iif(string file, string mode)
    {
        var options = WithConcat(Profile, mode);
        var compact = Read("Compact", file);
        var expanded = Read("Expanded", file);
        Assert.Equal(compact, Format(expanded, options));
        Assert.Equal(compact, Format(compact, options));

        int start = expanded.LastIndexOf("        SET ", StringComparison.Ordinal);
        string assignment = expanded[start..(expanded.IndexOf(';', start) + 1)];
        string guarded = "        -- SQL Prompt formatting off\r\n" + assignment + "\r\n        -- SQL Prompt formatting on";
        Assert.Contains(guarded, Format(expanded.Replace(assignment, guarded, StringComparison.Ordinal), options));
    }

    [LocalProfilesTheory]
    [InlineData("CONCAT_WS(',', ERROR_MESSAGE(), ERROR_NUMBER())")]
    [InlineData("dbo.CONCAT('problem', ERROR_MESSAGE())")]
    [InlineData("CONCAT('problem', dbo.ERROR_MESSAGE())")]
    [InlineData("CONCAT('ERROR_MESSAGE()', ERROR_LINE())")]
    [InlineData("CONCAT('other', ERROR_NUMBER())")]
    [InlineData("IIF(@n > 0, CONCAT('one', 'two'), ERROR_MESSAGE())")]
    public void Logging_mode_requires_a_builtin_message_in_the_arguments(string expression)
    {
        var options = Profile;
        options = options.With(rules: options.Rules.With("layout.functionArguments", RuleValue.FromChoice("always")));
        string source = $"BEGIN TRY SELECT 1; END TRY BEGIN CATCH SET @msg = {expression}; END CATCH;";
        string general = Format(source, options);
        Assert.Equal(general, Format(source, WithConcat(options, "errorLogging")));
        if (expression.StartsWith("dbo.", StringComparison.Ordinal) || expression.StartsWith("CONCAT_WS", StringComparison.Ordinal))
            Assert.Equal(general, Format(source, WithConcat(options, "always")));
    }

    [LocalProfilesFact]
    public void Only_always_targets_the_try_block_and_calls_after_catch()
    {
        const string expression = "CONCAT('a', ERROR_MESSAGE())";
        string source = $"BEGIN TRY SET @s = {expression}; END TRY BEGIN CATCH THROW; END CATCH; SET @t = {expression};";
        var options = Profile;
        options = options.With(rules: options.Rules.With("layout.functionArguments", RuleValue.FromChoice("always")));
        var general = Format(source, options);
        Assert.DoesNotContain(expression, general);
        Assert.Equal(general, Format(source, WithConcat(options, "errorLogging")));
        var formatted = Format(source, WithConcat(options, "always"));
        Assert.Equal(2, formatted.Split(expression).Length - 1);
        Assert.Equal(formatted, Format(formatted, WithConcat(options, "always")));
    }

    [Theory]
    [InlineData("always")]
    [InlineData("errorLogging")]
    public void Standalone_rule_covers_nested_and_adjacent_calls_without_changing_literals(string mode)
    {
        const string call = "CONCAT(N'a  ''b'',  (x) ', CONCAT(@a, ISNULL(ERROR_MESSAGE(), '  ')))";
        const string broken = "CONCAT(N'a  ''b'',  (x) ',\r\n    CONCAT(@a,\r\n    ISNULL(ERROR_MESSAGE(), '  ')))";
        string source = $"BEGIN TRY THROW; END TRY BEGIN CATCH SET @s = {broken} + {broken}; -- keep  this\r\nEND CATCH;";
        var options = WithConcat(FormattingOptions.Default, mode);
        var formatted = Format(source, options);
        Assert.Equal(2, formatted.Split(call).Length - 1);
        Assert.Contains("-- keep  this", formatted);
        Assert.Equal(Tokens(source), Tokens(formatted));
        Assert.Equal(formatted, Format(formatted, options));
    }

    [LocalProfilesTheory]
    [InlineData("CONCAT('a', -- keep  this\r\n    ERROR_MESSAGE())")]
    [InlineData("CONCAT('a', /* do not\r\n   change */ ERROR_MESSAGE())")]
    [InlineData("CONCAT('a\r\n   b',\r\n    ERROR_MESSAGE())")]
    public void Comments_and_multiline_literals_are_not_flattened(string expression)
    {
        var source = $"BEGIN TRY THROW; END TRY BEGIN CATCH SET @s = {expression}; END CATCH;";
        var options = WithConcat(Profile, "errorLogging");
        var text = Format(source, options);
        Assert.Equal(Format(source, Profile), text);
        Assert.Equal(text, Format(text, options));
    }

    [LocalProfilesTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Partial_selection_can_only_change_complete_calls_and_retains_catch_context(bool complete)
    {
        const string broken = "CONCAT('fail',\r\n   ERROR_MESSAGE())";
        string source = $"begin try throw; end try begin catch set @s = {broken} + {broken}; end catch;";
        int start = source.IndexOf(broken, StringComparison.Ordinal);
        var span = new SqlTextSpan(start, broken.Length - (complete ? 0 : 1));
        var result = new ScriptDomSqlFormatter().Format(source, WithConcat(Profile, "errorLogging"),
            new FormatRequest(FormatScope.Selection, span));
        Assert.True(result.ParseSucceeded);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(complete ? source.Remove(start, broken.Length).Insert(start, "CONCAT('fail', ERROR_MESSAGE())") : source,
            result.Text);
        Assert.All(result.Edits, edit => Assert.True(edit.Span.StartOffset >= start && edit.Span.EndOffset <= span.EndOffset));
        Assert.Equal(Tokens(source), Tokens(result.Text));
    }

    [Fact]
    public void Selecting_an_unrelated_statement_in_the_same_block_does_not_format_the_error_handler()
    {
        const string target = "select 1;";
        const string handler = "begin catch set @s = CONCAT('fail',\r\n  ERROR_MESSAGE()); end catch;";
        const string source = "begin try " + target + " end try " + handler;
        var span = new SqlTextSpan(source.IndexOf(target, StringComparison.Ordinal), target.Length);
        var result = new ScriptDomSqlFormatter().Format(source, WithConcat(FormattingOptions.Default, "errorLogging"),
            new FormatRequest(FormatScope.Selection, span));
        Assert.Equal("begin try SELECT 1; end try " + handler, result.Text);
    }

    [Fact]
    public void Standalone_always_rule_handles_mixed_case_and_trailing_comment()
    {
        const string source = "SET @s = CoNcAt('a  b',\r\n   'x'); -- explanation";
        var options = WithConcat(FormattingOptions.Default, "always");
        var result = Format(source, options);
        Assert.Contains("CONCAT('a  b', 'x'); -- explanation", result, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(result, Format(result, options));
    }

    [LocalProfilesFact]
    public void Selection_respects_directives_outside_the_selected_statement()
    {
        const string statement = "SET @s = CONCAT('a',\r\n    'b');";
        const string source = "-- SQL Prompt formatting off\r\n" + statement + "\r\n-- SQL Prompt formatting on";
        var span = new SqlTextSpan(source.IndexOf(statement, StringComparison.Ordinal), statement.Length);
        var result = new ScriptDomSqlFormatter().Format(source, WithConcat(Profile, "always"),
            new FormatRequest(FormatScope.Selection, span));
        Assert.False(result.Changed);
        Assert.Equal(source, result.Text);
    }

    private static string Read(string shape, string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SingleLine", shape, file)).ReplaceLineEndings("\r\n");

    private static string Format(string source, FormattingOptions options)
    {
        var result = new ScriptDomSqlFormatter().Format(source, options,
            FormatRequest.ForFile("example.sql", SqlDialectVersion.Sql2019));
        Assert.True(result.ParseSucceeded);
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity != FormatterDiagnosticSeverity.Info);
        return result.Text;
    }

    private static IEnumerable<(TSqlTokenType, string)> Tokens(string source)
    {
        var parsed = new ScriptDomSqlParser().Parse(source, SqlDialectVersion.Sql2019);
        Assert.True(parsed.ParseSucceeded);
        return parsed.Tokens.Where(t => t.TokenType != TSqlTokenType.WhiteSpace)
            .Select(t => (t.TokenType, t.Text));
    }
}
