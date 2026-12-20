using System.Text.RegularExpressions;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed partial class ProfileASyntaxTests
{
    private static string Compact(string sql, FormattingOptions? options = null) =>
        Regex.Replace(Format(sql, options).Trim(), @"\s+", " ");

    [LocalProfilesTheory]
    [InlineData("IF @a = 1 IF @b = 2 RETURN 1; ELSE RETURN 2; ELSE RETURN 3;",
        "IF @a = 1 BEGIN IF @b = 2 BEGIN RETURN 1; END; ELSE BEGIN RETURN 2; END; END; ELSE BEGIN RETURN 3; END;")]
    [InlineData("IF @a = 1 IF @b = 2 RETURN 1; ELSE BEGIN IF @c = 3 RETURN 2; END; ELSE RETURN 3;",
        "IF @a = 1 BEGIN IF @b = 2 BEGIN RETURN 1; END; ELSE IF @c = 3 BEGIN RETURN 2; END; END; ELSE BEGIN RETURN 3; END;")]
    [InlineData("IF @a = 1 RETURN; ELSE BEGIN IF @b = 2 PRINT 2; PRINT 3; END;",
        "IF @a = 1 BEGIN RETURN; END; ELSE BEGIN IF @b = 2 BEGIN PRINT 2; END; PRINT 3; END;")]
    [InlineData("WHILE @n < 10 IF @n = 2 BREAK; ELSE CONTINUE;",
        "WHILE @n < 10 BEGIN IF @n = 2 BEGIN BREAK; END; ELSE BEGIN CONTINUE; END; END;")]
    [InlineData("BEGIN TRY IF @a = 1 GOTO fail; RETURN; END TRY BEGIN CATCH THROW; END CATCH; fail: RETURN 2;",
        "BEGIN TRY IF @a = 1 BEGIN GOTO fail; END; RETURN; END TRY BEGIN CATCH; THROW; END CATCH; fail: RETURN 2;")]
    [InlineData("BEGIN TRY THROW 50000, 'bad', 1; END TRY BEGIN CATCH THROW; END CATCH;",
        "BEGIN TRY; THROW 50000, 'bad', 1; END TRY BEGIN CATCH; THROW; END CATCH;")]
    [InlineData("IF @e >= 50000 THROW @e, @msg, 1; ELSE IF @e > 0 THROW 50000, @msg, 1;",
        "IF @e >= 50000 BEGIN; THROW @e, @msg, 1; END; ELSE IF @e > 0 BEGIN; THROW 50000, @msg, 1; END;")]
    [InlineData("THROW 50000, 'bad', 1;", ";THROW 50000, 'bad', 1;")]
    [InlineData("CREATE TRIGGER dbo.tr ON dbo.t AFTER INSERT AS RETURN;",
        "CREATE TRIGGER dbo.tr ON dbo.t AFTER INSERT AS BEGIN RETURN; END;")]
    [InlineData("ALTER PROCEDURE dbo.p AS IF @a = 1 GOTO done; PRINT 1; done: RETURN;",
        "ALTER PROCEDURE dbo.p AS BEGIN IF @a = 1 BEGIN GOTO done; END; PRINT 1; done: RETURN; END;")]
    [InlineData("CREATE FUNCTION dbo.f() RETURNS TABLE AS RETURN SELECT 1 AS id;",
        "CREATE FUNCTION dbo.f () RETURNS TABLE AS RETURN SELECT 1 AS id;")]
    public void Blocks_preserve_control_flow_and_statement_order(string input, string expected) =>
        Assert.Equal(expected + " GO", Compact(input));

    [LocalProfilesFact]
    public void Separating_throw_alone_never_terminates_a_condition()
    {
        var p = Profile;
        var off = RuleValue.FromBoolean(false);
        var separate = p.With(rules: p.Rules.With("syntax.wrapIfBranches", off)
            .With("syntax.wrapWhileBodies", off).With("syntax.addSemicolons", off));
        const string conditional = "IF @x = 1 THROW 50000, 'bad', 1; ELSE THROW 50000, 'worse', 2;";
        Assert.Equal(conditional + " GO", Compact(conditional, separate));
        Assert.Equal("WHILE @x = 1 THROW 50000, 'bad', 1; GO", Compact("WHILE @x = 1 THROW 50000, 'bad', 1;", separate));
        Assert.Equal("BEGIN; THROW 50000, 'bad', 1; END; GO", Compact("BEGIN THROW 50000, 'bad', 1; END;", separate));
        Assert.Equal("PRINT 1; THROW 50000, 'bad', 1; GO", Compact("PRINT 1\r\nTHROW 50000, 'bad', 1;", separate));
        const string nested = "IF @a = 1 IF @b = 2 RETURN 1; ELSE BEGIN IF @c = 3 RETURN 2; END; ELSE RETURN 3;";
        Assert.Equal(nested + " GO", Compact(nested, separate));
    }

    [LocalProfilesFact]
    public void Blocks_preserve_trailing_comments_directives_and_partial_selections()
    {
        const string off = "-- SQL Prompt formatting off\r\nIF @z=0    RETURN;\r\n-- SQL Prompt formatting on";
        var text = Format(off + "\r\nIF @i = 0 THROW 50000, 'bad', 1; -- first\r\nELSE RETURN; -- next\r\n");
        Assert.Contains(off, text);
        Assert.Matches(@"BEGIN;\s+THROW 50000, 'bad', 1;\s+-- first\r\nEND;\s+ELSE\s+BEGIN\s+RETURN;\s+-- next\r\nEND;", text);
        var flat = Format("IF @a = 0 RETURN; ELSE BEGIN /* keep */ IF @b = 1 RETURN; /* tail */ END;");
        Assert.Matches(@"ELSE\s+/\* keep \*/\s+IF @b = 1", flat);
        Assert.Contains("/* tail */", flat);
        const string prefix = "IF @x=1 ";
        const string body = "RETURN;";
        const string suffix = " ELSE RETURN;";
        var edited = new EditorSqlFormatter().Format(prefix + body + suffix, Profile,
            new SqlTextSpan(prefix.Length, body.Length));
        Assert.Empty(edited.Diagnostics);
        Assert.Equal(prefix + body + suffix, edited.Text);
    }

    [LocalProfilesTheory]
    [InlineData("IF @a = 1 IF @b = 2 RETURN 1; ELSE RETURN 2;",
        "IF @a = 1 BEGIN IF @b = 2 BEGIN RETURN 1; END; END; ELSE BEGIN RETURN 2; END;")]
    [InlineData("IF @a = 1 THROW 50000, 'bad', 1; ELSE RETURN;",
        "IF @a = 1 BEGIN RETURN; END; THROW 50000, 'bad', 1;")]
    [InlineData("WHILE @a = 1 SET @a += 1; PRINT @a;",
        "WHILE @a = 1 BEGIN SET @a += 1; PRINT @a; END;")]
    [InlineData("CREATE PROCEDURE dbo.p AS GOTO done; PRINT 1; done: RETURN;",
        "CREATE PROCEDURE dbo.p AS BEGIN GOTO done; done: PRINT 1; RETURN; END;")]
    public void Rejects_rebinding_moving_or_reordering_statements(string sql, string changed)
    {
        var before = Parse(sql);
        var after = Parse(changed);
        Assert.True(before.ParseSucceeded && after.ParseSucceeded);
        Assert.False(SqlTokenSafety.PreservesTokens(before, after, Profile));
    }
}
