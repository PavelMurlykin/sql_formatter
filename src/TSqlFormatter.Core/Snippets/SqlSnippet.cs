namespace TSqlFormatter.Core.Snippets;

/// <summary>A reusable SQL template with optional $parameter$ placeholders in the body.</summary>
public sealed class SqlSnippet
{
    public SqlSnippet(string name, string shortcut, string body, string? description = null,
        string? category = null, IEnumerable<string>? aliases = null, string? context = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("The snippet name must not be empty.", nameof(name));
        }

        if (body is null)
        {
            throw new ArgumentNullException(nameof(body));
        }

        Name = name.Trim();
        Shortcut = shortcut.Trim();
        if (Shortcut.Any(char.IsWhiteSpace))
        {
            throw new ArgumentException("The snippet shortcut must not contain whitespace.", nameof(shortcut));
        }

        Body = body;
        Description = description;
        Category = string.IsNullOrWhiteSpace(category) ? "Custom" : category!.Trim();
        Aliases = (aliases ?? Array.Empty<string>()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (Aliases.Any(a => string.IsNullOrWhiteSpace(a) || a.Any(char.IsWhiteSpace) ||
            a.Equals(Shortcut, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Aliases must be nonempty words distinct from the shortcut.", nameof(aliases));
        Context = context ?? "statement";
    }

    public string Name { get; }

    /// <summary>Short trigger word without whitespace; may be empty.</summary>
    public string Shortcut { get; }

    public string Body { get; }

    public string? Description { get; }
    public bool ChangesData => Category.Equals("Data", StringComparison.OrdinalIgnoreCase);
    public string Category { get; }
    public IReadOnlyList<string> Aliases { get; }
    public string Context { get; }
    public IEnumerable<string> Triggers => Shortcut.Length == 0 ? Aliases : new[] { Shortcut }.Concat(Aliases);

    /// <summary>Merge key: the shortcut when present, otherwise the name; case-insensitive.</summary>
    public string Key => Shortcut.Length > 0 ? Shortcut : Name;
}
