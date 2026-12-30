using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TSqlFormatter.Configuration;

public sealed class QuickSqlKeys
{
    private QuickSqlKeys(int id, string ru, string en, string key = "")
    {
        Id = id;
        Ru = ru;
        En = en;
        Default = key;
    }

    public int Id { get; }
    public string Code => Id.ToString("X4");
    public string Ru { get; }
    public string En { get; }
    public string Default { get; }

    public static IReadOnlyList<QuickSqlKeys> Commands { get; } = new QuickSqlKeys[]
    {
        new(0x0220, "Вставить сниппет", "Insert snippet"),
        new(0x0221, "Обновить метаданные", "Refresh metadata", "Ctrl+Shift+D"),
        new(0x0222, "Выбор столбцов", "Column picker"),
        new(0x02C0, "Выделить оператор", "Select Statement", "Ctrl+Shift+Alt+S"),
        new(0x02C1, "Предыдущий оператор", "Previous Statement", "Ctrl+Shift+Alt+B"),
        new(0x02C2, "Следующий оператор", "Next Statement", "Ctrl+Shift+Alt+N"),
        new(0x02C3, "Перейти к парной конструкции", "Go to Matching Pair", "Ctrl+Shift+Alt+M"),
        new(0x02C4, "Уточнить имена объектов и столбцов", "Qualify Object and Column Names", "Ctrl+Shift+Alt+Q"),
        new(0x02C5, "Круглые скобки", "Parentheses", ""),
        new(0x02C6, "Квадратные скобки", "Square Brackets", ""),
        new(0x02C7, "Строка Unicode", "Unicode String", ""),
        new(0x02C8, "Блок TRY/CATCH", "TRY/CATCH Block", ""),
        new(0x02C9, "Транзакция с обработкой ошибок", "Transaction with Error Handling", ""),
        new(0x02CA, "Общее табличное выражение", "Common Table Expression", ""),
        new(0x02CB, "Проверка IF EXISTS", "IF EXISTS", ""),
        new(0x02CC, "Подзапрос в FROM", "Derived Table", ""),
        new(0x02CD, "Создать сниппет из выделения", "Create Snippet from Selection", "")
    };

    // Use one spelling for comparisons, regardless of key order in the editor or VSCT.
    public static string Normalize(string binding)
    {
        if (string.IsNullOrWhiteSpace(binding)) return "";
        var parts = binding.Split('+').Select(p => p.Trim().ToUpperInvariant()).ToArray();
        string key = parts.Last();
        bool function = Regex.IsMatch(key, @"^F([1-9]|1[0-9]|2[0-4])$");
        if (!(function || Regex.IsMatch(key, "^[A-Z0-9]$")) ||
            !parts.Contains("CTRL") && !parts.Contains("ALT") && !function ||
            parts.Distinct().Count() != parts.Length ||
            parts.Take(parts.Length - 1).Any(p => p is not ("CTRL" or "SHIFT" or "ALT")))
            throw new ArgumentException("key:" + binding);
        return (parts.Contains("CTRL") ? "Ctrl+" : "") + (parts.Contains("SHIFT") ? "Shift+" : "") +
            (parts.Contains("ALT") ? "Alt+" : "") + key;
    }

    public static void Validate(Dictionary<string, string> assignments, string? format)
    {
        if (assignments.Keys.Any(id => !Commands.Any(c => c.Code == id))) throw new ArgumentException("key");
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var k in (format ?? "").Split(';'))
        {
            string primary = k.Split(',')[0].Trim();
            if (primary.Length == 0) continue;
            try { used.Add(Normalize(primary)); }
            catch (ArgumentException) { used.Add(primary); } // Localized or extended IDE key names.
        }
        foreach (var c in Commands)
        {
            string key = assignments.TryGetValue(c.Code, out string? input) ? Normalize(input) : c.Default;
            if (key.Length > 0 && !used.Add(key)) throw new ArgumentException("conflict:" + key);
        }
    }
}
