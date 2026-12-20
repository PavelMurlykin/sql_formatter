using Newtonsoft.Json.Linq;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Layout;

namespace TSqlFormatter.Core.Tests;

public sealed class ProfileAProfileTests
{
    private static string Read(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NativeProfiles", name + ".json"));

    private static string[] AddedRules()
    {
        var syntax = new[] { "ProfileASyntax", "ProfileABlocks" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, folder, "input"),
                "dbo.*.sql"))
            .Select(file => "syntax." + Path.GetFileNameWithoutExtension(file)[4..]);
        var keys = syntax.Append("layout.normalizeCommentWhitespace").ToArray();
        Assert.Equal(20, keys.Distinct().Count());
        return keys;
    }

    [LocalProfilesFact]
    public void ProfileA_keeps_the_selected_layout_and_all_validated_switches_after_import()
    {
        var editor = new SettingsEditorModel();
        editor.Import(Read("ProfileA"));
        var options = new SqlFormatterConfigurationSerializer().Deserialize(editor.Export());
        Assert.Equal(160, options.General.MaxLineWidth);
        Assert.Equal(DocLineEnding.CrLf, options.General.LineEnding);
        Assert.True(options.General.FinalNewline);
        Assert.False(options.Indent.UseTabs);
        Assert.Equal(4, options.Indent.Size);
        var rules = options.Rules;
        Assert.Equal("leading", rules.Get("stackedList.commaPlacement").Choice);
        Assert.Equal("errorLogging", rules.Get("layout.concatSingleLine").Choice);
        Assert.Equal("ifLong", rules.Get("layout.functionArguments").Choice);
        Assert.Equal("expandedToStatement", rules.Get("layout.parenthesesStyle").Choice);
        Assert.Equal(new ThresholdRule(true, 120), rules.Get("layout.parenthesesCompact").Threshold);
        Assert.Equal(new ThresholdRule(true, 160), rules.Get("layout.subqueryCompact").Threshold);
        foreach (var role in new[] { "identifier", "variable", "alias" })
            Assert.Equal("preserve", rules.Get("textCase." + role).Choice);
        foreach (var key in AddedRules().Concat(new[]
        {
            "syntax.removeOptionalBrackets", "syntax.addSemicolons", "syntax.addFinalGo",
            "syntax.removeRedundantParentheses", "layout.respectFormattingDirectives",
            "layout.windowFunctionSingleLine", "layout.alignListComments", "layout.alignCommentGroups"
        }))
            Assert.True(rules.Get(key).Boolean, key);
    }

    [LocalProfilesTheory]
    [InlineData("Default")]
    [InlineData("ProfileB")]
    [InlineData("ProfileC")]
    public void Other_profiles_do_not_inherit_profileA_edits_when_switching_profiles(string name)
    {
        var editor = new SettingsEditorModel();
        editor.Import(Read("ProfileA"));
        if (name == "Default") editor.ResetAll();
        else editor.Import(Read(name));
        var store = new UserProfileStore();
        store.Save("Other", editor.Options);
        var options = UserProfileStore.Deserialize(store.Serialize()).Get("Other");
        foreach (var key in AddedRules())
            Assert.False(options.Rules.Get(key).Boolean, key);

        const string sql = "IF @MiXeD != 0 SELECT TOP 1 t.Id item FROM dbo.Items t; --note";
        var result = new ScriptDomSqlFormatter().Format(sql, options, new FormatRequest());
        Assert.True(result.ParseSucceeded);
        Assert.Empty(result.Diagnostics);
        Assert.DoesNotContain("BEGIN", result.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" AS ", result.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("!=", result.Text);
        Assert.Contains("--note", result.Text);
    }

    [LocalProfilesFact]
    public void Saved_profileA_retains_its_rules_until_explicit_replacement()
    {
        var serializer = new SqlFormatterConfigurationSerializer();
        var current = Read("ProfileA");
        var old = JObject.Parse(current);
        var keys = AddedRules();
        foreach (var key in keys) Assert.True(((JObject)old["rules"]!).Remove(key));
        var saved = new UserProfileStore();
        saved.Save("ProfileA", serializer.Deserialize(old.ToString()));
        saved.SetDefault("user:ProfileA");
        var loaded = UserProfileStore.Deserialize(saved.Serialize());
        var next = serializer.Deserialize(current);
        var active = loaded.ResolveDefault(next);
        foreach (var key in keys) Assert.False(active.Rules.Get(key).Boolean, key);
        Assert.Throws<ArgumentException>(() => loaded.Save("ProfileA", next));
        loaded.Save("ProfileA", next, replace: true);
        var updated = UserProfileStore.Deserialize(loaded.Serialize()).ResolveDefault(FormattingOptions.Default);
        foreach (var key in keys) Assert.True(updated.Rules.Get(key).Boolean, key);
    }

    [LocalProfilesTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Comment_previews_show_inline_alignment_and_continuation_independently(bool list, bool groups)
    {
        const string listKey = "layout.alignListComments";
        const string groupKey = "layout.alignCommentGroups";
        var editor = new SettingsEditorModel();
        editor.Import(Read("ProfileA"));
        editor.Set("rules." + listKey, list);
        editor.Set("rules." + groupKey, groups);
        var ui = new SettingsPresentation();
        var sql = ui.FieldExample(editor.Fields.Single(f => f.RuleKey == listKey));
        Assert.NotNull(sql);
        Assert.Equal(sql, ui.FieldExample(editor.Fields.Single(f => f.RuleKey == groupKey)));
        var preview = SettingsPreview.Format(sql, editor.Options);
        Assert.Empty(preview.Diagnostics);
        var text = preview.Result!.Text;
        var comments = text.Split('\n').Where(line => line.Contains("--", StringComparison.Ordinal))
            .Select(line => line.IndexOf("--", StringComparison.Ordinal)).ToArray();
        Assert.Equal(3, comments.Length);
        Assert.Equal(list || groups, comments[0] == comments[1]);
        Assert.Equal(groups, comments[1] == comments[2]);
        Assert.Equal(text, SettingsPreview.Format(text, editor.Options).Result!.Text);
    }

    [LocalProfilesFact]
    public void Comment_spacing_preview_matches_the_imported_option_in_both_languages()
    {
        const string key = "layout.normalizeCommentWhitespace";
        var editor = new SettingsEditorModel();
        editor.Import(Read("ProfileA"));
        var field = editor.Fields.Single(f => f.RuleKey == key);
        var enabled = editor.Options;
        editor.Set(field.Id, false);
        foreach (var ru in new[] { true, false })
        {
            var ui = new SettingsPresentation(ru);
            Assert.NotEmpty(ui.Title(field));
            var sql = ui.FieldExample(field);
            Assert.NotNull(sql);
            var active = SettingsPreview.Format(sql, enabled);
            var inactive = SettingsPreview.Format(sql, editor.Options);
            Assert.Empty(active.Diagnostics);
            Assert.Empty(inactive.Diagnostics);
            Assert.Contains("-- Example", active.Result!.Text);
            Assert.Contains("--Example", inactive.Result!.Text);
        }
    }

    [LocalProfilesFact]
    public void Explicit_project_false_overrides_one_inherited_switch_at_a_time()
    {
        var serializer = new SqlFormatterConfigurationSerializer();
        var baseline = serializer.Deserialize(Read("ProfileA"));
        var keys = AddedRules();
        foreach (var disabled in keys)
        {
            var json = new JObject { ["version"] = 2, ["rules"] = new JObject { [disabled] = false } };
            var result = serializer.Parse(json.ToString(), baseline);
            Assert.True(result.Succeeded);
            foreach (var key in keys)
                Assert.Equal(key != disabled, result.Options!.Rules.Get(key).Boolean);
        }
    }
}
