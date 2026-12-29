using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TSqlFormatter.Core.Metadata;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Configuration;

/// <summary>SSMS-only draft. A saved profile contains changes to the library, never the watched files themselves.</summary>
public sealed class QuickSqlSettings
{
    public const int Limit = 4 * 1024 * 1024;
    public int Version { get; set; } = 1;
    public bool DataSnippets { get; set; }
    public bool QuickSql { get; set; } = true;
    public bool QuickSqlCatalog { get; set; } = true;
    public bool SurroundSelection { get; set; }
    public bool GenerateCommands { get; set; } = true;
    public bool GenerateGroupBy { get; set; } = true;
    public bool CommandTypes { get; set; } = true;
    public bool DeclareInputs { get; set; }
    public bool SuggestJoins { get; set; } = true;
    public bool JoinByName { get; set; } = true;
    public string JoinRules { get; set; } = "";
    public bool ExpandOnTab { get; set; } = true;
    public bool ExpandOnSpace { get; set; }
    public bool IgnoreCase { get; set; } = true;
    public bool FormatTemplates { get; set; } = true;
    public bool NavigateFields { get; set; } = true;
    public bool ExpandStars { get; set; } = true;
    public bool ColumnPrefixes { get; set; } = true;
    public bool PickColumns { get; set; }
    public bool AutoJoin { get; set; } = true;
    public int CacheMinutes { get; set; } = 2;
    public int TimeoutSeconds { get; set; } = 8;
    public string ColumnLayout { get; set; } = "Profile";
    public List<QuickTemplate> Templates { get; set; } = new();
    public Dictionary<string, string> Keys { get; set; } = new();

    public string Serialize()
    {
        Validate();
        string json = JsonConvert.SerializeObject(this, Formatting.Indented);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > Limit) throw new ArgumentException("size");
        return json;
    }

    /// <summary>Upgrade the SSMS page in memory only. Import uses Parse directly, including legacy switches.</summary>
    public static QuickSqlSettings FromStorage(string? json, Action<QuickSqlSettings> readGeneral)
    {
        var value = new QuickSqlSettings();
        if (!string.IsNullOrWhiteSpace(json))
        {
            try { value = Parse(json!); }
            catch (ArgumentException) { /* An explicit Save is required before replacing invalid stored data. */ }
        }
        readGeneral(value);
        return value;
    }

    public static QuickSqlSettings Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || System.Text.Encoding.UTF8.GetByteCount(json) > Limit)
            throw new ArgumentException("size");
        try
        {
            using var input = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None, MaxDepth = 12 };
            var root = JObject.Load(input, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (input.Read() || root["Version"]?.Type != JTokenType.Integer) throw new ArgumentException("version");
            // Newtonsoft otherwise accepts "false", 1 and rounded numbers as settings values.
            foreach (var field in root.Properties())
            {
                var member = typeof(QuickSqlSettings).GetProperty(field.Name);
                if (member == null) throw new ArgumentException("json");
                JTokenType expected = member.PropertyType == typeof(bool) ? JTokenType.Boolean :
                    member.PropertyType == typeof(int) ? JTokenType.Integer :
                    member.PropertyType == typeof(string) ? JTokenType.String :
                    member.PropertyType == typeof(Dictionary<string, string>) ? JTokenType.Object : JTokenType.Array;
                if (field.Value.Type != expected) throw new ArgumentException("json");
            }
            if (root["Keys"] is JObject map && map.Properties().Any(p => p.Value.Type != JTokenType.String))
                throw new ArgumentException("key");
            if (root["Templates"] is JArray rows)
            {
                foreach (var token in rows)
                {
                    if (token is not JObject template) throw new ArgumentException("snippet");
                    foreach (var property in template.Properties())
                    {
                        var field = typeof(QuickTemplate).GetProperty(property.Name);
                        if (field == null || (field.PropertyType == typeof(bool) ? property.Value.Type != JTokenType.Boolean :
                            field.PropertyType == typeof(string[]) ? property.Value is not JArray list ||
                                list.Any(x => x.Type != JTokenType.String) : property.Value.Type != JTokenType.String))
                            throw new ArgumentException("snippet");
                    }
                }
            }
            var serializer = JsonSerializer.Create(new JsonSerializerSettings
            {
                MissingMemberHandling = MissingMemberHandling.Error,
                ObjectCreationHandling = ObjectCreationHandling.Replace
            });
            var value = root.ToObject<QuickSqlSettings>(serializer)!;
            value.Validate();
            return value;
        }
        catch (JsonException ex) { throw new ArgumentException("json", ex); }
    }

    public QuickSqlSettings Copy() => new()
    {
        DataSnippets = DataSnippets,
        QuickSql = QuickSql,
        QuickSqlCatalog = QuickSqlCatalog,
        SurroundSelection = SurroundSelection,
        GenerateCommands = GenerateCommands,
        GenerateGroupBy = GenerateGroupBy,
        CommandTypes = CommandTypes,
        DeclareInputs = DeclareInputs,
        SuggestJoins = SuggestJoins,
        JoinByName = JoinByName,
        JoinRules = JoinRules,
        ExpandOnTab = ExpandOnTab,
        ExpandOnSpace = ExpandOnSpace,
        IgnoreCase = IgnoreCase,
        FormatTemplates = FormatTemplates,
        NavigateFields = NavigateFields,
        ExpandStars = ExpandStars,
        ColumnPrefixes = ColumnPrefixes,
        PickColumns = PickColumns,
        AutoJoin = AutoJoin,
        CacheMinutes = CacheMinutes,
        TimeoutSeconds = TimeoutSeconds,
        ColumnLayout = ColumnLayout,
        Templates = Templates.Select(s => s.Copy()).ToList(),
        Keys = new Dictionary<string, string>(Keys)
    };

    public void Validate(string? formatShortcut = null)
    {
        if (Version != 1) throw new ArgumentException("version");
        if (CacheMinutes is < 0 or > 60 || TimeoutSeconds is < 1 or > 60 ||
            ColumnLayout is not ("Profile" or "Inline" or "Stack")) throw new ArgumentException("range");
        if (JoinRules == null || JoinRules.Length > 65536) throw new ArgumentException("join");
        int error = JoinRule.InvalidLine(JoinRules);
        if (error != 0) throw new ArgumentException("join:" + error);
        if (Keys == null || Keys.Values.Any(k => k == null)) throw new ArgumentException("key");
        QuickSqlKeys.Validate(Keys, formatShortcut);
        if (Templates == null || Templates.Count > 2000 || Templates.Any(t => t == null)) throw new ArgumentException("snippet");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in Templates)
        {
            t.Validate();
            if (string.IsNullOrWhiteSpace(t.Original) || !seen.Add(t.Original)) throw new ArgumentException("snippet:" + t.Original);
        }
    }

    public IReadOnlyList<SqlSnippet> Available(IEnumerable<SqlSnippet> library) =>
        new QuickSnippetLibrary(library, this).Rows.Where(t => t.Enabled && !t.Removed)
            .Select(t => t.ToSnippet()).Where(s => DataSnippets || !s.ChangesData).ToArray();
}

public sealed class QuickTemplate
{
    public string Original { get; set; } = "";
    public string Name { get; set; } = "";
    public string Shortcut { get; set; } = "";
    public string Body { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "Custom";
    public string Context { get; set; } = "statement";
    public string[] Aliases { get; set; } = Array.Empty<string>();
    public bool Enabled { get; set; } = true;
    public bool Removed { get; set; }

    internal static QuickTemplate From(SqlSnippet s) => new()
    {
        Original = s.Key, Name = s.Name, Shortcut = s.Shortcut, Body = s.Body,
        Category = s.Category, Aliases = s.Aliases.ToArray(), Description = s.Description ?? "", Context = s.Context
    };

    public QuickTemplate Copy()
    {
        var item = (QuickTemplate)MemberwiseClone();
        item.Aliases = Aliases.ToArray();
        return item;
    }

    internal bool Same(QuickTemplate other) =>
        Name == other.Name && Shortcut == other.Shortcut && Body == other.Body && Description == other.Description &&
        Category == other.Category && Context == other.Context && Enabled == other.Enabled && Removed == other.Removed &&
        Aliases.SequenceEqual(other.Aliases);

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Shortcut == null || string.IsNullOrWhiteSpace(Body) ||
            string.IsNullOrWhiteSpace(Category) || Description == null || Aliases == null ||
            Context is not ("statement" or "clause" or "expression") || Body.Length > 256 * 1024 ||
            Name.Length > 256 || Aliases.Length > 64)
            throw new ArgumentException("snippet:" + Original);
        foreach (var trigger in new[] { Shortcut }.Where(t => t.Length > 0).Concat(Aliases))
            if (string.IsNullOrEmpty(trigger) || trigger.Length > 128 || char.IsDigit(trigger[0]) ||
                trigger.Any(c => !char.IsLetterOrDigit(c) && c != '_'))
                throw new ArgumentException("word:" + trigger);
        if (Shortcut.Length == 0 && Aliases.Length > 0) throw new ArgumentException("word:" + Name);
    }

    public SqlSnippet ToSnippet() => new(Name, Shortcut, Body, Description, Category, Aliases, Context);
}
