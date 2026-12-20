using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;

namespace TSqlFormatter.GoldenTests;

public sealed class ProfileAGoldenTests
{
    [LocalProfilesTheory]
    [InlineData("-- ids\nselect item_id from dbo.items\nGO", "-- ids\r\nSELECT item_id FROM dbo.items;\r\nGO\r\n")]
    [InlineData("select 1 -- keep\nGO", "SELECT 1; -- keep\r\nGO\r\n")]
    [InlineData("select 1\nGO\nselect 2\nGO", "SELECT 1;\r\nGO\r\n\r\nSELECT 2;\r\nGO\r\n")]
    [InlineData("SELECT CAST(CASE WHEN @x = 1 THEN 1 ELSE 0 END AS BIT);",
        "SELECT CAST(CASE WHEN @x = 1 THEN 1 ELSE 0 END AS BIT);\r\n")]
    [InlineData("CREATE PROCEDURE dbo.p AS BEGIN SET NOCOUNT ON; SELECT 1; END;\nGO",
        "CREATE PROCEDURE dbo.p\r\nAS\r\nBEGIN\r\n    SET NOCOUNT ON;\r\n\r\n    SELECT 1;\r\nEND;\r\nGO\r\n")]
    public void Released_profile_preserves_batch_boundaries_comments_and_procedure_signature(string sql, string expected)
    {
        var profile = new SqlFormatterConfigurationSerializer().Deserialize(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NativeProfiles", "ProfileA.json")));
        var formatter = new ScriptDomSqlFormatter();
        var result = formatter.Format(sql, profile, new FormatRequest());
        Assert.True(result.ParseSucceeded);
        Assert.Equal(expected, result.Text);
        var second = formatter.Format(result.Text, profile, new FormatRequest());
        Assert.True(second.ParseSucceeded);
        Assert.Equal(expected, second.Text);
        Assert.False(second.Changed);
    }
}
