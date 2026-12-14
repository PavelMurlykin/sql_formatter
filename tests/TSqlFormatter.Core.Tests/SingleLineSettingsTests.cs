using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;

namespace TSqlFormatter.Core.Tests;

public sealed class SingleLineSettingsTests
{
    private const string Concat = "layout.concatSingleLine";
    private const string Window = "layout.windowFunctionSingleLine";
    private const string ConcatId = "rules." + Concat;
    private const string WindowId = "rules." + Window;

    [Theory]
    [InlineData("inherit", false)]
    [InlineData("inherit", true)]
    [InlineData("errorLogging", false)]
    [InlineData("errorLogging", true)]
    [InlineData("always", false)]
    [InlineData("always", true)]
    public void Independent_choices_survive_save_exchange_reimport_and_project_preview(string mode, bool window)
    {
        var model = new SettingsEditorModel();
        model.Set(ConcatId, mode);
        model.Set(WindowId, window);
        var rules = JObject.Parse(model.Export())["rules"]!;
        Assert.Equal(mode != "inherit", rules[Concat] != null);
        Assert.Equal(window, rules[Window] != null);
        var profiles = new UserProfileStore();
        profiles.Save("Test", model.Options);
        var saved = UserProfileStore.Deserialize(profiles.Serialize()).Get("Test");
        AssertSettings(saved, mode, window);

        var directory = Directory.CreateTempSubdirectory("tsql-single-line-");
        try
        {
            string path = Path.Combine(directory.FullName, ".tsqlformatter.json");
            string sqlPath = Path.Combine(directory.FullName, "query.sql");
            var exchange = new SqlFormatterProfileExchange();
            exchange.Export(path, saved);
            var imported = exchange.Import(path);
            Assert.True(imported.Succeeded);
            AssertSettings(imported.Options!, mode, window);
            var copy = new SettingsEditorModel();
            copy.Import(File.ReadAllText(path));
            Assert.Equal(model.Export(), copy.Export());

            // Project files can explicitly restore defaults over non-default IDE preferences.
            var baseline = new SettingsEditorModel();
            baseline.Set(ConcatId, mode == "always" ? "errorLogging" : "always");
            baseline.Set(WindowId, !window);
            var project = new JObject { ["version"] = 2, ["rules"] = new JObject { [Concat] = mode, [Window] = window } };
            File.WriteAllText(path, project.ToString());
            var resolved = new SqlFormatterConfigurationResolver().ResolveForSqlFile(sqlPath, baseline.Options);
            Assert.True(resolved.Succeeded);
            AssertSettings(resolved.Options!, mode, window);
            // These preferences alone must not enable whitespace cleanup on unrelated SQL.
            const string unrelated = "-- header\r\nselect a,b from t;\r\n\r\n";
            Assert.Equal(SettingsPreview.Format(unrelated, FormattingOptions.Default).Result!.Text,
                SettingsPreview.Format(unrelated, resolved.Options!).Result!.Text);
            var presentation = new SettingsPresentation();
            foreach (string id in new[] { ConcatId, WindowId })
            {
                string sample = presentation.Example(Assert.Single(model.Find(id)));
                var draft = SettingsPreview.Format(sample, copy.Options);
                var preview = SettingsPreview.Format(sample, baseline.Options, sqlPath);
                Assert.Contains(path, preview.Source);
                Assert.NotNull(draft.Result);
                Assert.NotNull(preview.Result);
                Assert.True(draft.Result.ParseSucceeded);
                Assert.True(preview.Result.ParseSucceeded);
                Assert.Equal(draft.Result.Text, preview.Result.Text);
            }
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void Project_and_reset_can_override_just_one_preference()
    {
        var model = new SettingsEditorModel();
        model.Set(ConcatId, "errorLogging");
        model.Set(WindowId, true);
        var serializer = new SqlFormatterConfigurationSerializer();
        var project = serializer.Parse("""{"version":2,"rules":{"layout.windowFunctionSingleLine":false}}""", model.Options);
        AssertSettings(project.Options!, "errorLogging", false);
        model.Reset(ConcatId);
        AssertSettings(model.Options, "inherit", true);
        model.Reset(WindowId);
        Assert.Empty(model.Options.Rules.Overrides);
    }

    [Theory]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"version":2,"rules":{"layout.functionArguments":"ifLong"}}""")]
    public void Existing_profiles_keep_their_layout_without_new_overrides(string legacy)
    {
        var model = new SettingsEditorModel();
        model.Import(legacy);
        AssertSettings(model.Options, "inherit", false);
        Assert.False(model.IsOverridden(ConcatId));
        Assert.False(model.IsOverridden(WindowId));
        var json = JObject.Parse(model.Export());
        Assert.Null(json["rules"]![Concat]);
        Assert.Null(json["rules"]![Window]);
        json["rules"]![Concat] = "inherit";
        json["rules"]![Window] = false;
        var explicitDefaults = new SqlFormatterConfigurationSerializer().Deserialize(json.ToString());
        var presentation = new SettingsPresentation();
        foreach (string id in new[] { ConcatId, WindowId })
        {
            string sql = presentation.Example(Assert.Single(model.Find(id)));
            Assert.Equal(SettingsPreview.Format(sql, model.Options).Result!.Text, SettingsPreview.Format(sql, explicitDefaults).Result!.Text);
        }
    }

    [Theory]
    [InlineData("""{"version":2,"rules":{"layout.concatSingleLine":"sometimes"}}""")]
    [InlineData("""{"version":2,"rules":{"layout.concatSingleLine":true}}""")]
    [InlineData("""{"version":2,"rules":{"layout.windowFunctionSingleLine":"true"}}""")]
    public void Invalid_settings_never_replace_the_active_profile(string json)
    {
        var model = new SettingsEditorModel();
        model.Set(ConcatId, "always");
        model.Set(WindowId, true);
        Assert.Throws<JsonSerializationException>(() => model.Import(json));
        AssertSettings(model.Options, "always", true);
    }

    private static void AssertSettings(FormattingOptions options, string mode, bool window)
    {
        Assert.Equal(mode, options.Rules.Get(Concat).Choice);
        Assert.Equal(window, options.Rules.Get(Window).Boolean);
    }
}
