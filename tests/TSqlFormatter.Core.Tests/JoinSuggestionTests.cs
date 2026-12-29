using TSqlFormatter.Core.Metadata;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Tests;

public sealed class JoinSuggestionTests
{
    private static DatabaseCatalog Catalog(bool untrusted = false, bool disabled = false)
    {
        CatalogColumn Field(int id, int n, string name, int type = 56, bool hidden = false, string? collation = null)
            => new(id, n, name, type, 4, 10, 0, false, false, false, hidden, collation);
        CatalogObject Table(int id, string name) => new(id, 1, name, "U", DateTime.Today, false);
        var types = new Dictionary<int, SqlTypeInfo>();
        foreach (var id in new[] { 56, 127, 40, 241, 231 })
            types.Add(id, new SqlTypeInfo(id, 1, id == 56 ? "int" : "test", id, 4, 10, 0, false, false));
        return new DatabaseCatalog(new() { [1] = "dbo" }, types,
            new() { [1] = Table(1, "Users"), [2] = Table(2, "Orders"), [3] = Table(3, "Legacy"),
                [4] = Table(4, "Team"), [5] = Table(5, "Audit"), [6] = Table(6, "Text data") },
            new()
            {
                Field(1, 1, "Tenant"), Field(1, 2, "UserId"),
                Field(2, 1, "Tenant"), Field(2, 2, "UserId"), Field(2, 3, "OwnerId"), Field(2, 4, "OtherId"),
                Field(3, 1, "Tenant", 127), Field(3, 2, "UserId", 40), Field(3, 3, "Opaque", 241),
                Field(3, 4, "Hidden", hidden: true), Field(3, 5, "Code", 231, collation: "A"),
                Field(4, 1, "Id"), Field(4, 2, "ManagerId"),
                Field(5, 1, "Actor"), Field(5, 2, "Reviewer"),
                Field(6, 1, "Opaque", 241), Field(6, 2, "Hidden"), Field(6, 3, "Code", 231, collation: "B"),
                Field(6, 4, "x]y")
            }, new(), new(), new()
            {
                new CatalogForeignKey(10, "FK_Composite", 2, 1, disabled, untrusted),
                new CatalogForeignKey(11, "FK_Void", 2, 1, true, false),
                new CatalogForeignKey(12, "FK_Team", 4, 4, false, false),
                new CatalogForeignKey(14, "FK_B", 5, 1, false, false),
                new CatalogForeignKey(13, "FK_A", 5, 1, false, false)
            }, new()
            {
                new CatalogKeyColumn(10, 2, "UserId", "UserId"),
                new CatalogKeyColumn(10, 1, "Tenant", "Tenant"),
                new CatalogKeyColumn(11, 1, "OtherId", "UserId"),
                new CatalogKeyColumn(12, 1, "ManagerId", "Id"),
                new CatalogKeyColumn(14, 1, "Reviewer", "UserId"),
                new CatalogKeyColumn(13, 1, "Actor", "UserId")
            }, new());
    }

    [Fact]
    public void Missing_or_incompatible_rule_member_never_yields_a_partial_predicate()
    {
        const string query = "Users u FULL OUTER JOIN Legacy AS le";
        var db = Catalog();
        var result = db.SuggestJoins(Join(query), new[] { 1, 3 },
            "dbo.Users.Tenant = dbo.Legacy.Tenant AND dbo.Users.UserId = dbo.Legacy.UserId", false);
        Assert.Empty(result.Items);
        Assert.Equal(0, result.ErrorLine);
    }

    [Fact]
    public void Configured_relationship_beats_the_same_name_hint_but_still_needs_approval()
    {
        var request = Join("dbo.Users u JOIN dbo.Legacy AS le");
        var result = Catalog().SuggestJoins(request, new[] { 1, 3 },
            "dbo.Legacy.Tenant = dbo.Users.Tenant\r\ndbo.Users.Tenant = dbo.Legacy.Tenant", true);
        var suggestion = Assert.Single(result.Items);
        Assert.Equal(JoinOrigin.Rule, suggestion.Origin);
        Assert.Equal(" ON le.Tenant = u.Tenant", suggestion.Condition);
        Assert.Null(result.Automatic);
    }

    [Theory]
    [InlineData("SELECT * FROM dbo.T a JOIN dbo.T a")]
    [InlineData("SELECT * FROM dbo.T JOIN dbo.T")]
    [InlineData("SELECT * FROM dbo.T a JOIN #tmp t")]
    [InlineData("SELECT * FROM dbo.T a JOIN db.dbo.T t")]
    [InlineData("SELECT * FROM dbo.T a CROSS JOIN dbo.U u")]
    [InlineData("SELECT * FROM dbo.T a JOIN dbo.U u ON u.K=a.K")]
    [InlineData("WITH q AS (SELECT * FROM dbo.T) SELECT * FROM q a JOIN dbo.U u")]
    public void Never_guess_objects_outside_the_visible_join_scope(string text)
        => Assert.Null(QuickSql.Plan(text, text.Length));

    private static QuickSql Join(string sources)
    {
        string sql = "SELECT * FROM " + sources;
        return Assert.IsType<QuickSql>(QuickSql.Plan(sql, sql.Length));
    }

    private const string Orders = "dbo.Users u LEFT JOIN dbo.Orders o";
    private const string Pair = " ON o.Tenant = u.Tenant AND o.UserId = u.UserId";
    private const string Rule = "dbo.Users.UserId = dbo.Orders.OwnerId";

    [Fact]
    public void Trusted_composite_remains_atomic_and_prioritized_in_both_directions()
    {
        var db = Catalog();
        var result = db.SuggestJoins(Join(Orders), new[] { 1, 2 }, null, true);
        Assert.Equal(Pair, result.Automatic);
        Assert.Equal("FK_Composite", Assert.Single(result.Items).Label);
        Assert.Equal(" ON u.Tenant = o.Tenant AND u.UserId = o.UserId",
            db.SuggestJoins(Join("Orders o JOIN Users u"), new[] { 2, 1 }, null, false).Automatic);
        Assert.Null(Catalog(untrusted: true).SuggestJoins(Join(Orders), new[] { 1, 2 }, null, true).Automatic);
        Assert.Empty(Catalog(disabled: true).SuggestJoins(Join(Orders), new[] { 1, 2 }, null, false).Items);
    }

    [Fact]
    public void Distinct_foreign_keys_and_aliases_require_a_choice()
    {
        var two = Catalog().SuggestJoins(Join("Users u JOIN Audit a"), new[] { 1, 5 }, null, true);
        Assert.Null(two.Automatic);
        Assert.Equal(new[] { " ON a.Actor = u.UserId", " ON a.Reviewer = u.UserId" }, two.Items.Select(c => c.Condition));
        var several = Catalog().SuggestJoins(Join("Users u JOIN Users x ON x.Tenant=u.Tenant JOIN Audit a"),
            new[] { 1, 1, 5 }, null, true);
        Assert.Equal(4, several.Items.Count);
        Assert.Contains(several.Items, c => c.Condition == " ON a.Actor = x.UserId");
    }

    [Fact]
    public void Self_join_offers_both_directions_never_automatic()
    {
        var result = Catalog().SuggestJoins(Join("Team e JOIN Team m"), new[] { 4, 4 }, null, true);
        Assert.Null(result.Automatic);
        Assert.Equal(new[] { " ON m.ManagerId = e.Id", " ON m.Id = e.ManagerId" }, result.Items.Select(x => x.Condition));
    }

    [Fact]
    public void Explicit_rules_are_bidirectional_compound_atomic_and_cannot_override_a_foreign_key()
    {
        var db = Catalog();
        string rules = Rule + "\n" + Rule + " AND dbo.Users.Tenant = dbo.Orders.Tenant";
        var choice = db.SuggestJoins(Join(Orders), new[] { 1, 2 }, rules, true);
        Assert.Null(choice.Automatic);
        Assert.Equal(new[] { Pair, " ON o.OwnerId = u.UserId", " ON o.OwnerId = u.UserId AND o.Tenant = u.Tenant" },
            choice.Items.Select(c => c.Condition));
        Assert.Equal(JoinOrigin.Rule, choice.Items[1].Origin);
        Assert.Equal(" ON u.UserId = o.OwnerId", db.SuggestJoins(Join("Orders o JOIN Users u"),
            new[] { 2, 1 }, Rule, false).Items[1].Condition);
        string same = "dbo.Users.UserId = dbo.Orders.UserId AND dbo.Users.Tenant = dbo.Orders.Tenant";
        Assert.Equal(Pair, db.SuggestJoins(Join(Orders), new[] { 1, 2 }, same, true).Automatic);
        Assert.Equal(Pair, db.SuggestJoins(Join(Orders), new[] { 1, 2 }, rules + " AND dbo.Users.Absent = dbo.Orders.OtherId",
            false).Items[0].Condition);
    }

    [Fact]
    public void Suggestions_require_visible_compatible_types_and_always_quote_join_identifiers()
    {
        var db = Catalog();
        var guess = db.SuggestJoins(Join("Users [old u] JOIN Legacy [or]"), new[] { 1, 3 }, null, true);
        Assert.Equal(" ON [or].Tenant = [old u].Tenant", Assert.Single(guess.Items).Condition);
        Assert.Null(guess.Automatic);
        Assert.Empty(db.SuggestJoins(Join("Users a JOIN Legacy b"), new[] { 1, 3 }, null, false).Items);
        Assert.Empty(db.SuggestJoins(Join("Legacy l JOIN [Text data] t"), new[] { 3, 6 }, null, true).Items);
        var mapped = db.SuggestJoins(Join("Users a JOIN [Text data] t"), new[] { 1, 6 },
            "dbo.Users.UserId = dbo.[Text data].[x]]y]", false);
        Assert.Equal(" ON t.[x]]y] = a.UserId", Assert.Single(mapped.Items).Condition);
        Assert.Null(mapped.Automatic);
        Assert.Empty(db.SuggestJoins(Join(Orders), new[] { 0, 2 }, Rule, true).Items);
    }

    [Theory]
    [InlineData("dbo.Users.UserId = dbo.Orders.OwnerId OR 1 = 1")]
    [InlineData("dbo.Users.Id = dbo.Orders.Id; DELETE FROM dbo.Orders")]
    [InlineData("dbo.Users.Id = dbo.Orders.Id AND dbo.Users.Tenant = dbo.T.Tenant")]
    [InlineData("dbo.Users.Id = CAST(dbo.Orders.Id AS int)")]
    [InlineData("Users.Id = Orders.Id")]
    [InlineData("db.dbo.Users.Id = db.dbo.Orders.Id")]
    public void Invalid_rule_line_never_falls_back_to_an_automatic_edit(string bad)
    {
        var result = Catalog().SuggestJoins(Join(Orders), new[] { 1, 2 }, Rule + "\n\n" + bad, true);
        Assert.Equal(3, result.ErrorLine);
        Assert.Null(result.Automatic);
        Assert.Empty(result.Items);
    }
}
