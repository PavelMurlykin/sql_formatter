using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed class SqlPromptSingleLineTests
{
    private static FormattingOptions Profile => new SqlFormatterConfigurationSerializer().Deserialize(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NativeProfiles", "ADIR_SQL_Main.json")));

    public static TheoryData<string> Cases => new()
    {
        "dbo.log_failure.sql",
        "dbo.report_failure.sql",
        "dbo.account_running_total.sql",
        "dbo.latest_shipment.sql",
        "dbo.ranked_events.sql",
        "dbo.previous_balance.sql"
    };

    // The same two SQL files serve as inputs and as independent expected outputs.
    // The current ADIR profile expands both inputs. Compact is the reference for
    // the single-line rules, not a result obtained by widening the whole profile.
    [Theory]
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

    [Theory]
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

    [Fact]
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

    [Fact]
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

    [Theory]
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

    [Theory]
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
