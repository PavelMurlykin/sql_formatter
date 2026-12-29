using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Configuration;

public static class QuickSqlExchange
{
    // Full settings replace only the Quick SQL draft. A legacy snippet file merges by primary key.
    public static QuickSqlSettings Import(string json, IReadOnlyList<SqlSnippet> source, Func<QuickSqlSettings> readDraft)
    {
        if (string.IsNullOrWhiteSpace(json) || System.Text.Encoding.UTF8.GetByteCount(json) > QuickSqlSettings.Limit)
            throw new ArgumentException("size");

        bool profile;
        try { profile = JToken.Parse(json) is JObject obj && obj.Property("Version") != null; }
        catch (JsonException ex) { throw new ArgumentException("json", ex); }
        var result = profile ? QuickSqlSettings.Parse(json) : readDraft().Copy();
        var library = new QuickSnippetLibrary(source, result);
        if (!profile)
        {
            if (!SnippetJson.TryParse(json, out var snippets, out _)) throw new ArgumentException("json");
            if (snippets.Select(s => s.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != snippets.Count)
                throw new ArgumentException("duplicate");
            library.Merge(snippets);
        }
        library.SaveTo(result);
        result.Validate();
        return result;
    }

    public static string Export(QuickSqlSettings draft, IReadOnlyList<SqlSnippet> source)
    {
        var portable = draft.Copy();
        var library = new QuickSnippetLibrary(source, portable);
        library.Validate(draft.IgnoreCase);
        // Include user JSON files for portability. Do not freeze unmodified built-ins across upgrades.
        var shipped = new QuickSnippetLibrary(SnippetStore.BuiltIn, new QuickSqlSettings());
        portable.Templates = library.Rows.Where(t => !shipped.Rows.Any(b => b.Original == t.Original && b.Same(t)))
            .Select(t => t.Copy()).ToList();
        return portable.Serialize();
    }
}
