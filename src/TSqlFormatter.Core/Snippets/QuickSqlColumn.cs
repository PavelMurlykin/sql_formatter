using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Snippets;

public sealed class QuickSqlColumn
{
    internal QuickSqlColumn(string name, string type = "", string attributes = "", string qualifier = "")
    {
        Name = name;
        Type = type;
        Attributes = attributes;
        Qualifier = qualifier;
    }

    public string Name { get; }
    public string Type { get; }
    public string Attributes { get; }
    public string Qualifier { get; }
    internal QuickSqlColumn Qualify(string alias) => new(Name, Type, Attributes, alias);

    public static bool Stack(FormattingOptions profile, int start, IEnumerable<QuickSqlColumn> fields)
    {
        var mode = NativeRules.Get(profile, "select.list.stackColumns").Choice;
        if (mode == "off") return false;
        if (mode == "on" && NativeRules.Get(profile, "select.list.stackMode").Choice == "onePerLine") return true;
        if (mode == "inherit" && profile.Select.ColumnLayout == SelectColumnLayout.OnePerLine) return true;
        return start + fields.Sum(c => c.Name.Length + c.Qualifier.Length + 3) - 2 > profile.General.MaxLineWidth;
    }

    public static string Render(IEnumerable<QuickSqlColumn> fields, bool qualify = true,
        FormattingOptions? profile = null, int start = 0, bool? stack = null)
    {
        var list = fields.ToArray();
        string separator = ", ";
        if (profile != null && (stack ?? Stack(profile, start, list)))
        {
            var indent = profile.General.Newline + new string(' ', Math.Min(start, 256));
            separator = NativeRules.Get(profile, "stackedList.commaPlacement").Choice == "leading"
                ? indent + ", " : "," + indent;
        }
        return string.Join(separator, list.Select(c =>
            (qualify ? SqlIdentifierText.Format(c.Qualifier) + "." : "") + SqlIdentifierText.Format(c.Name)));
    }
}
