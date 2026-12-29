using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Metadata;

public enum JoinOrigin { ForeignKey, UntrustedKey, Rule, Name }

public sealed class JoinSuggestion
{
    internal JoinSuggestion(JoinOrigin origin, string label, string condition)
    {
        Origin = origin;
        Label = label;
        Condition = condition;
    }

    public JoinOrigin Origin { get; }
    public string Label { get; }
    public string Condition { get; }
}

public sealed class JoinSuggestions
{
    internal JoinSuggestions(IReadOnlyList<JoinSuggestion> items, int errorLine = 0)
    {
        Items = items;
        ErrorLine = errorLine;
    }

    public IReadOnlyList<JoinSuggestion> Items { get; }
    public int ErrorLine { get; }
    public string? Automatic => Items.Count == 1 && Items[0].Origin == JoinOrigin.ForeignKey
        ? Items[0].Condition : null;
}

public sealed partial class DatabaseCatalog
{
    /// <summary>Bind the new table against each in-scope occurrence, not just distinct object IDs.</summary>
    internal JoinSuggestions SuggestJoins(QuickSql plan, int[] ids, string? mappings, bool byName,
        CancellationToken token = default)
    {
        var result = new List<JoinSuggestion>();
        var rules = JoinRule.Parse(mappings, out int errorLine);
        if (errorLine != 0 || plan.Action != QuickSqlAction.JoinCondition || ids.Length != plan.Sources.Count ||
            ids.Length < 2 || ids.Any(id => !Objects.TryGetValue(id, out var item) || item.Kind is not ("U" or "V"))) return new JoinSuggestions(result, errorLine);

        int last = ids[ids.Length - 1];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        // Never suggest a single member of a composite relationship as a complete ON.
        var covered = new HashSet<(int, string, string)>();
        void Add(JoinOrigin origin, string label, int earlier, IReadOnlyList<(string Joined, string Earlier)> parts)
        {
            if (parts.Count == 0) return;
            var pairs = parts.Select(p =>
                plan.Sources[ids.Length - 1].Column(p.Joined) + " = " + plan.Sources[earlier].Column(p.Earlier)).ToArray();
            string signature = string.Join("\0", pairs.OrderBy(x => x, StringComparer.Ordinal));
            if (!seen.Add(signature)) return;
            foreach (var pair in parts) covered.Add((earlier, pair.Joined, pair.Earlier));
            result.Add(new JoinSuggestion(origin, label, " ON " + string.Join(" AND ", pairs)));
        }

        // A self-reference with distinct aliases has two possible orientations.
        foreach (var fk in ForeignKeys.Where(f => !f.Disabled && (f.ChildId == last || f.ParentId == last))
            .OrderBy(f => f.Untrusted).ThenBy(f => f.Name, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            var parts = byConstraint[fk.Id].OrderBy(p => p.Ordinal).ToArray();
            var origin = fk.Untrusted ? JoinOrigin.UntrustedKey : JoinOrigin.ForeignKey;
            for (int i = 0; i < ids.Length - 1; i++)
            {
                if (last == fk.ChildId && ids[i] == fk.ParentId)
                    Add(origin, fk.Name, i, parts.Select(p => (p.Child, p.Parent)).ToArray());
                if (last == fk.ParentId && ids[i] == fk.ChildId)
                    Add(origin, fk.Name, i, parts.Select(p => (p.Parent, p.Child)).ToArray());
            }
        }
        if (!byName && rules.Count == 0) return new JoinSuggestions(result);

        var fields = ids.Distinct().ToDictionary(id => id,
            id => byObject[id].Where(c => !c.Hidden).ToDictionary(c => c.Name, StringComparer.Ordinal));
        var right = fields[last];
        string Table(int id)
        {
            var obj = Objects[id];
            if (!Schemas.TryGetValue(obj.SchemaId, out var schema)) return "";
            return "[" + schema.Replace("]", "]]") + "].[" + obj.Name.Replace("]", "]]") + "]";
        }
        foreach (var rule in rules)
        {
            for (int i = 0; i < ids.Length - 1; i++)
            {
                token.ThrowIfCancellationRequested();
                void Match(bool forward)
                {
                    if (Table(last) != (forward ? rule.Left : rule.Right) ||
                        Table(ids[i]) != (forward ? rule.Right : rule.Left)) return;
                    var pairs = new List<(string, string)>();
                    foreach (var p in rule.Pairs)
                    {
                        if (!right.TryGetValue(forward ? p.Left : p.Right, out var a) ||
                            !fields[ids[i]].TryGetValue(forward ? p.Right : p.Left, out var b) ||
                            !Comparable(a, b)) return;
                        pairs.Add((a.Name, b.Name));
                    }
                    Add(JoinOrigin.Rule, rule.Line.ToString(System.Globalization.CultureInfo.InvariantCulture), i, pairs);
                }

                Match(true);
                Match(false);
            }
        }

        if (byName)
        {
            for (int i = 0; i < ids.Length - 1; i++)
            {
                // Equal fields on two occurrences of the same table just match a row to itself.
                if (ids[i] == last) continue;
                var left = fields[ids[i]];
                foreach (var column in byObject[last])
                {
                    token.ThrowIfCancellationRequested();
                    if (column.Hidden || !left.TryGetValue(column.Name, out var other) ||
                        covered.Contains((i, column.Name, other.Name)) || !Comparable(column, other)) continue;
                    Add(JoinOrigin.Name, ColumnType(column) + " / " + ColumnType(other), i,
                        new[] { (column.Name, other.Name) });
                }
            }
        }
        return new JoinSuggestions(result);
    }

    private bool Comparable(CatalogColumn a, CatalogColumn b)
    {
        if (!Types.TryGetValue(a.TypeId, out var x) || !Types.TryGetValue(b.TypeId, out var y)) return false;
        int left = x.SystemTypeId, right = y.SystemTypeId;
        if (left is 34 or 35 or 99 or 240 or 241 || right is 34 or 35 or 99 or 240 or 241) return false;
        if (a.Collation != b.Collation) return false;
        return left == right || (IsInteger(left) && IsInteger(right)) ||
            (left is 106 or 108 && right is 106 or 108);
    }

    private static bool IsInteger(int type) => type is 48 or 52 or 56 or 127;
}
