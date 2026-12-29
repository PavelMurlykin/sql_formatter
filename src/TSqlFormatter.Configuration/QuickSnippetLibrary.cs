using System;
using System.Collections.Generic;
using System.Linq;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Configuration;

/// <summary>Apply a private edit layer on the merged built-in and file templates.</summary>
public sealed class QuickSnippetLibrary
{
    private readonly Dictionary<string, QuickTemplate> originals = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<QuickTemplate> items = new();
    public IReadOnlyList<QuickTemplate> Rows => items;
    public IEnumerable<QuickTemplate> Visible => items.Where(t => !t.Removed);

    public QuickSnippetLibrary(IEnumerable<SqlSnippet> source, QuickSqlSettings draft)
    {
        foreach (var s in source) originals[s.Key] = QuickTemplate.From(s);
        var overrides = draft.Templates.ToDictionary(s => s.Original, StringComparer.OrdinalIgnoreCase);
        foreach (var entry in originals)
        {
            items.Add((overrides.TryGetValue(entry.Key, out var item) ? item : entry.Value).Copy());
            overrides.Remove(entry.Key);
        }
        items.AddRange(overrides.Values.Select(t => t.Copy()));
    }

    public QuickTemplate Add(string title, QuickTemplate? copy = null)
    {
        var row = copy?.Copy() ?? new QuickTemplate { Body = "SELECT $cursor$;" };
        row.Name = title;
        row.Original = Guid.NewGuid().ToString("N");
        row.Shortcut = "";
        row.Aliases = Array.Empty<string>();
        row.Enabled = true;
        items.Add(row);
        return row;
    }

    public void Delete(QuickTemplate row)
    {
        if (originals.ContainsKey(row.Original)) row.Removed = true;
        else items.Remove(row);
    }

    public void Restore(QuickTemplate row)
    {
        if (!originals.TryGetValue(row.Original, out var builtIn)) throw new ArgumentException("snippet");
        items[items.IndexOf(row)] = builtIn.Copy();
    }

    public bool CanRestore(QuickTemplate row) => originals.ContainsKey(row.Original);

    public void Validate(bool ignoreCase)
    {
        var compare = ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var reserved = new HashSet<string>(new[] { "INCL", "NINCL", "INSCL", "VALCL", "TTCL" }, StringComparer.OrdinalIgnoreCase);
        var owners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var taken = new HashSet<string>(compare);
        foreach (var t in Visible)
        {
            // Existing picker-only entries remain available until deliberately edited.
            bool original = originals.TryGetValue(t.Original, out var old);
            if (!original || !old!.Same(t)) t.Validate();
            if (original && old!.Category.Equals("Data", StringComparison.OrdinalIgnoreCase) &&
                !t.Category.Equals("Data", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("data:" + t.Shortcut);
            if (t.Shortcut.Length == 0 && !original) throw new ArgumentException("word:" + t.Name);
            if (!owners.Add(t.Shortcut.Length > 0 ? t.Shortcut : t.Name)) throw new ArgumentException("duplicate:" + t.Shortcut);
            if (!t.Enabled) continue;
            bool changed = !original || old!.Shortcut != t.Shortcut || !old.Aliases.SequenceEqual(t.Aliases);
            foreach (var word in t.Aliases.Concat(t.Shortcut.Length == 0 ? Array.Empty<string>() : new[] { t.Shortcut }))
            {
                if (!taken.Add(word) || changed && reserved.Contains(word))
                    throw new ArgumentException("duplicate:" + word);
            }
        }
    }

    public void SaveTo(QuickSqlSettings draft)
    {
        Validate(draft.IgnoreCase);
        draft.Templates = items.Where(t => !originals.TryGetValue(t.Original, out var old) || !old.Same(t))
            .Select(t => t.Copy()).ToList();
    }

    public void Merge(IEnumerable<SqlSnippet> snippets)
    {
        foreach (var s in snippets)
        {
            var t = QuickTemplate.From(s);
            var prior = items.FirstOrDefault(i => i.Original.Equals(s.Key, StringComparison.OrdinalIgnoreCase));
            if (prior != null) items.Remove(prior);
            items.Add(t);
        }
    }
}
