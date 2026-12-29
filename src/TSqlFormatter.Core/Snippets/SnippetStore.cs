namespace TSqlFormatter.Core.Snippets;

/// <summary>
/// Loads built-in snippets and user snippets from
/// %USERPROFILE%\.tsqlformatter\snippets\*.json (created on demand).
/// User snippets override built-ins with the same shortcut or name.
/// Invalid user files are skipped.
/// </summary>
public sealed class SnippetStore
{
    private static IReadOnlyList<SqlSnippet> LoadLibrary()
    {
        using var stream = typeof(SnippetStore).Assembly.GetManifestResourceStream("TSqlFormatter.Snippets.BuiltIn.json");
        using var reader = new StreamReader(stream!);
        return SnippetJson.Parse(reader.ReadToEnd());
    }

    private readonly string? _userDirectory;

    public SnippetStore(string? userDirectory = null)
    {
        _userDirectory = userDirectory;
    }

    public static string DefaultUserDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".tsqlformatter", "snippets");

    public static IReadOnlyList<SqlSnippet> BuiltIn { get; } = LoadLibrary();

    /// <summary>Save a user template without silently replacing a shortcut, alias or file.</summary>
    public string SaveSelection(string key, string sql)
    {
        if (string.IsNullOrEmpty(key) || key.Length > 64 || !char.IsLetter(key[0]) ||
            key.Any(c => !char.IsLetterOrDigit(c) && c != '_') || string.IsNullOrWhiteSpace(sql))
            throw new ArgumentException("Use letters, digits and underscores, starting with a letter.");
        var catalog = new SnippetShortcuts(Load());
        if (catalog.TryFind(key, key.Length, out _, out _) || catalog.TryClipboard(key, key.Length, out _, out _))
            throw new ArgumentException("This shortcut is already in use.");
        var directory = _userDirectory ?? DefaultUserDirectory;
        string path = Path.Combine(directory, "snippet-" + key + ".json");
        var json = Newtonsoft.Json.JsonConvert.SerializeObject(new { name = key, shortcut = key, body = sql },
            Newtonsoft.Json.Formatting.Indented);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new StreamWriter(stream);
        writer.Write(json);
        return path;
    }

    public IReadOnlyList<SqlSnippet> Load()
    {
        var merged = new Dictionary<string, SqlSnippet>(StringComparer.OrdinalIgnoreCase);
        foreach (var snippet in BuiltIn)
        {
            merged[snippet.Key] = snippet;
        }

        var directory = _userDirectory ?? DefaultUserDirectory;
        try
        {
            Directory.CreateDirectory(directory);
            foreach (var file in Directory.EnumerateFiles(directory, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var json = File.ReadAllText(file);
                    if (SnippetJson.TryParse(json, out var snippets, out _))
                    {
                        foreach (var snippet in snippets)
                        {
                            // A replacement of a primary key inherits its synonyms. An explicit
                            // override of one synonym hides that spelling on its former owner.
                            merged.TryGetValue(snippet.Key, out var original);
                            var aliases = snippet.Aliases.Concat(original?.Aliases ?? Array.Empty<string>()).ToArray();
                            aliases = aliases.Where(a => !merged.ContainsKey(a)).ToArray();
                            var reserved = new HashSet<string>(aliases, StringComparer.OrdinalIgnoreCase) { snippet.Key };
                            foreach (var other in merged.Values.Where(s => s.Aliases.Any(reserved.Contains)).ToArray())
                                merged[other.Key] = new SqlSnippet(other.Name, other.Shortcut, other.Body, other.Description,
                                    other.Category, other.Aliases.Where(a => !reserved.Contains(a)), other.Context);
                            merged[snippet.Key] = new SqlSnippet(snippet.Name, snippet.Shortcut, snippet.Body,
                                snippet.Description, original?.ChangesData == true ? original.Category : snippet.Category, aliases, original?.Context ?? snippet.Context);
                        }
                    }
                }
                catch (Exception)
                {
                    // Invalid user snippet files are skipped without failing the load.
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Built-in snippets stay available when the user directory is unreadable.
        }

        return merged.Values
            .OrderBy(snippet => snippet.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
