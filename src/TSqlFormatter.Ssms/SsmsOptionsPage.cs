using System;
using System.ComponentModel;
using Microsoft.VisualStudio.Shell;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Layout;

namespace TSqlFormatter.Ssms;

public enum SsmsProfileId
{
    Default,
    Compact,
    Expanded
}

/// <summary>Per-user SSMS defaults; a nearby .tsqlformatter.json overrides them.</summary>
public sealed class SsmsOptionsPage : DialogPage
{
    // The General page remains the source for legacy properties, including upgrades from 1.0.10.
    [Browsable(false), DefaultValue("")]
    public string QuickInputJson { get; set; } = "";

    internal QuickSqlSettings Input { get; private set; } = new();
    internal event Action? InputChanged;

    internal QuickSqlSettings ReadQuickInput()
    {
        var draft = Input.Copy();
        ReadGeneral(draft);
        return draft;
    }

    private void ReadGeneral(QuickSqlSettings draft)
    {
        draft.DataSnippets = DataSnippets;
        draft.QuickSql = QuickSql;
        draft.QuickSqlCatalog = QuickSqlCatalog;
        draft.SurroundSelection = SurroundSelection;
        draft.GenerateCommands = GenerateCommands;
        draft.GenerateGroupBy = GenerateGroupBy;
        draft.CommandTypes = CommandTypes;
        draft.DeclareInputs = DeclareInputs;
        draft.SuggestJoins = SuggestJoins;
        draft.JoinByName = JoinByName;
        draft.JoinRules = JoinRules;
    }

    internal void LoadQuickInput() => Input = QuickSqlSettings.FromStorage(QuickInputJson, ReadGeneral);

    internal void SaveQuickInput(QuickSqlSettings draft)
    {
        var before = ReadQuickInput();
        string old = QuickInputJson;
        var active = Input;
        try
        {
            QuickInputJson = draft.Serialize();
            UpdateQuickInput(draft);
            SaveSettingsToStorage();
        }
        catch
        {
            QuickInputJson = old;
            UpdateQuickInput(before);
            Input = active;
            throw;
        }
        InputChanged?.Invoke();
    }

    private void UpdateQuickInput(QuickSqlSettings draft)
    {
        Input = draft;
        DataSnippets = draft.DataSnippets;
        QuickSql = draft.QuickSql;
        QuickSqlCatalog = draft.QuickSqlCatalog;
        SurroundSelection = draft.SurroundSelection;
        GenerateCommands = draft.GenerateCommands;
        GenerateGroupBy = draft.GenerateGroupBy;
        CommandTypes = draft.CommandTypes;
        DeclareInputs = draft.DeclareInputs;
        SuggestJoins = draft.SuggestJoins;
        JoinByName = draft.JoinByName;
        JoinRules = draft.JoinRules;
    }

    private int maxLineLength = 100;
    private int indentSize = 4;

    [Category("Quick SQL"), DisplayName("Enable data modification snippets")]
    [Description("Allow Data templates in the picker and with Tab. Also enable INSERT and UPDATE generation.")]
    [DefaultValue(false)]
    public bool DataSnippets { get; set; }

    [Category("Quick SQL"), DisplayName("Expand SQL with Tab")]
    [Description("Expand SQL shortcuts and navigate snippet fields with Tab, Shift+Tab and Esc.")]
    [DefaultValue(true)]
    public bool QuickSql { get; set; } = true;

    [Category("Quick SQL"), DisplayName("Read catalog for * and JOIN")]
    [Description("Enable SQL Server catalog access for Quick SQL, including manual refresh. Disable to cancel reads and clear the cache.")]
    [DefaultValue(true)]
    public bool QuickSqlCatalog
    {
        get => catalog;
        set
        {
            if (catalog == value) return;
            catalog = value;
            CatalogChanged?.Invoke(value);
        }
    }

    [Category("Quick SQL"), DisplayName("Surround selection when typing")]
    [Description("With Quick SQL enabled, type (, [ or a single quote to wrap an ordinary text selection.")]
    [DefaultValue(false)]
    public bool SurroundSelection { get; set; }

    [Category("Quick SQL"), DisplayName("Generate SQL commands")]
    [Description("Expand INSERT, UPDATE, EXEC and ALTER from metadata. INSERT and UPDATE also require data modification snippets.")]
    [DefaultValue(true)]
    public bool GenerateCommands { get; set; } = true;

    [Category("Quick SQL"), DisplayName("Generate GROUP BY")]
    [Description("Fill the built-in GB template from the SELECT list when grouping is unambiguous.")]
    [DefaultValue(true)]
    public bool GenerateGroupBy { get; set; } = true;

    [Category("Quick SQL"), DisplayName("Include type comments")]
    [Description("Show data types in generated INSERT, UPDATE and EXEC commands.")]
    [DefaultValue(true)]
    public bool CommandTypes { get; set; } = true;

    [Category("Quick SQL"), DisplayName("Declare EXEC input variables")]
    [Description("Declare variables for required inputs. OUTPUT parameters and table types always use variables.")]
    [DefaultValue(false)]
    public bool DeclareInputs { get; set; }

    [Category("Quick SQL"), DisplayName("Suggest JOIN conditions")]
    [Description("Press Tab immediately after a joined table or its alias. Only a single trusted foreign key is automatic.")]
    [DefaultValue(true)]
    public bool SuggestJoins { get; set; } = true;

    [Category("Quick SQL"), DisplayName("Match JOIN columns by name and type")]
    [Description("Include suggestions for same-name columns with compatible SQL types. Requires confirmation.")]
    [DefaultValue(true)]
    public bool JoinByName { get; set; } = true;

    [Category("Quick SQL"), DisplayName("JOIN mapping rules")]
    [Description("One relationship per line. Example: dbo.Orders.OwnerId = dbo.Users.Id. Use AND for composite relationships. Match catalog spelling, including schema. Rules always require confirmation.")]
    [Editor(typeof(System.ComponentModel.Design.MultilineStringEditor), typeof(System.Drawing.Design.UITypeEditor))]
    [DefaultValue("")]
    public string JoinRules { get; set; } = "";

    private bool catalog = true;
    internal event Action<bool>? CatalogChanged;

    [Category("Profile"), DisplayName("Built-in profile")]
    [Description("Default uses the fields below. Compact and Expanded use their built-in settings; a nearby JSON config can override either.")]
    [DefaultValue(SsmsProfileId.Default)]
    public SsmsProfileId Profile { get; set; } = SsmsProfileId.Default;

    [Category("General"), DisplayName("Maximum line length")]
    [Description("Preferred maximum width of a formatted SQL line (1–4096). Used by the Default profile.")]
    [DefaultValue(100)]
    public int MaxLineLength
    {
        get => maxLineLength;
        set => maxLineLength = value >= 1 && value <= 4096
            ? value : throw new ArgumentOutOfRangeException(nameof(value), "Use a value from 1 to 4096.");
    }

    [Category("General"), DisplayName("Line ending")]
    [DefaultValue(DocLineEnding.Lf)]
    public DocLineEnding LineEnding { get; set; } = DocLineEnding.Lf;

    [Category("General"), DisplayName("Final newline")]
    [DefaultValue(false)]
    public bool FinalNewLine { get; set; }

    [Category("Indent"), DisplayName("Indent size")]
    [Description("Indent width (0–32). Used by the Default profile.")]
    [DefaultValue(4)]
    public int IndentSize
    {
        get => indentSize;
        set => indentSize = value >= 0 && value <= 32
            ? value : throw new ArgumentOutOfRangeException(nameof(value), "Use a value from 0 to 32.");
    }

    [Category("Indent"), DisplayName("Use tabs")]
    [DefaultValue(false)]
    public bool UseTabs { get; set; }

    [Category("Keywords"), DisplayName("Keyword casing")]
    [DefaultValue(KeywordCase.Upper)]
    public KeywordCase KeywordCase { get; set; } = KeywordCase.Upper;

    [Browsable(false)]
    [Description("Stores a local snapshot of every saved SQL document under %USERPROFILE%\\.tsqlformatter\\history so it can be restored later. All data stays on this machine.")]
    [DefaultValue(true)]
    public bool KeepEditorHistory { get; set; } = true;

    public FormattingOptions CreateOptions()
    {
        if (Profile != SsmsProfileId.Default)
        {
            if (!new FormattingProfileCatalog().TryGet(Profile.ToString(), out var profile) || profile == null)
                throw new InvalidOperationException($"Unknown SSMS formatting profile '{Profile}'.");
            return profile.Options;
        }

        return FormattingOptions.Default.With(
            general: new GeneralOptions(MaxLineLength, LineEnding, FinalNewLine),
            indent: new IndentOptions(IndentSize, UseTabs),
            keywords: new KeywordOptions(KeywordCase));
    }
}
