using System;
using System.Collections.Generic;
using System.Data.SqlTypes;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Xml;
using Newtonsoft.Json;

namespace TSqlFormatter.IdeShared;

internal enum ExportFormat { Xlsx, Json, Xml }

internal sealed class ExportColumn
{
    internal ExportColumn(string name, string sqlType, int? precision = null, int? scale = null)
    {
        Name = name;
        SqlType = sqlType;
        Precision = precision;
        Scale = scale;
    }

    internal string Name { get; }
    internal string SqlType { get; }
    internal int? Precision { get; }
    internal int? Scale { get; }
    internal bool IsDate => string.Equals(SqlType, "date", StringComparison.OrdinalIgnoreCase);
}

internal static class ResultExport
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    // Keep an existing destination intact even when the host closes the grid midway.
    internal static bool Save(string path, ExportFormat format, ExportColumn[] columns,
        IEnumerable<object?[]> rows, Func<bool> confirm, CancellationToken token)
    {
        string temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, Path.GetRandomFileName());
        bool replace = File.Exists(path);
        bool created = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                Write(stream, format, columns, rows, token);
            }
            token.ThrowIfCancellationRequested();
            if (!confirm()) return false;
            token.ThrowIfCancellationRequested();
            if (replace) File.Replace(temp, path, null);
            else File.Move(temp, path);
            return true;
        }
        finally { if (created) File.Delete(temp); }
    }

    internal static void Write(Stream stream, ExportFormat format, ExportColumn[] columns,
        IEnumerable<object?[]> rows, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (format == ExportFormat.Xlsx)
        {
            ResultWorkbook.Write(stream, columns, UniqueNames(columns), rows, token);
            return;
        }
        if (format == ExportFormat.Json)
        {
            var names = UniqueNames(columns);
            using var output = new StreamWriter(stream, Utf8, 16384, true);
            using var json = new JsonTextWriter(output);
            json.WriteStartArray();
            foreach (var row in rows)
            {
                token.ThrowIfCancellationRequested();
                json.WriteStartObject();
                for (int i = 0; i < columns.Length; i++)
                {
                    json.WritePropertyName(names[i]);
                    object? value = Normalize(row[i], columns[i].IsDate);
                    json.WriteValue(NeedsText(value, true) ? Text(value!) : value);
                }
                json.WriteEndObject();
            }
            json.WriteEndArray();
            return;
        }

        const string xsi = "http://www.w3.org/2001/XMLSchema-instance";
        using var xml = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = Utf8, NewLineHandling = NewLineHandling.Entitize });
        xml.WriteStartElement("result");
        xml.WriteAttributeString("xmlns", "xsi", null, xsi);
        xml.WriteStartElement("columns");
        for (int i = 0; i < columns.Length; i++)
        {
            var column = columns[i];
            xml.WriteStartElement("column");
            xml.WriteAttributeString("ordinal", XmlConvert.ToString(i));
            xml.WriteAttributeString("name", column.Name);
            xml.WriteAttributeString("type", column.SqlType);
            if (column.Precision.HasValue) xml.WriteAttributeString("precision", XmlConvert.ToString(column.Precision.Value));
            if (column.Scale.HasValue) xml.WriteAttributeString("scale", XmlConvert.ToString(column.Scale.Value));
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        xml.WriteStartElement("rows");
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            xml.WriteStartElement("row");
            for (int i = 0; i < columns.Length; i++)
            {
                xml.WriteStartElement("cell");
                xml.WriteAttributeString("ordinal", XmlConvert.ToString(i));
                var value = Normalize(row[i], columns[i].IsDate);
                if (value == null) xml.WriteAttributeString("xsi", "nil", xsi, "true");
                else xml.WriteString(Text(value));
                xml.WriteEndElement();
            }
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private static string[] UniqueNames(ExportColumn[] columns)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var suffixes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var names = new string[columns.Length];
        for (int i = 0; i < columns.Length; i++)
        {
            string name = string.IsNullOrEmpty(columns[i].Name) ? "Column" + (i + 1) : columns[i].Name;
            string key = name;
            if (!used.Add(key))
            {
                if (!suffixes.TryGetValue(name, out int n)) n = 2;
                do { key = name + "_" + n++; } while (!used.Add(key));
                suffixes[name] = n;
            }
            names[i] = key;
        }
        return names;
    }

    internal static object? Normalize(object? value, bool dateOnly = false) => value switch
    {
        null or DBNull or INullable { IsNull: true } => null,
        SqlBoolean v => v.Value,
        SqlByte v => v.Value,
        SqlInt16 v => v.Value,
        SqlInt32 v => v.Value,
        SqlInt64 v => v.Value,
        SqlSingle v => v.Value,
        SqlDouble v => v.Value,
        SqlMoney v => v.Value,
        SqlGuid v => v.Value,
        SqlDateTime v => v.Value,
        SqlString v => v.Value,
        SqlBinary v => v.Value,
        SqlBytes v => v.Value,
        SqlChars v => new string(v.Value),
        SqlXml v => v.Value,
        SqlDecimal v => ExactNumber(v),
        DateTime date when dateOnly => date.ToString("yyyy-MM-dd", Invariant),
        DateTime date => DateTime.SpecifyKind(date, DateTimeKind.Unspecified),
        DateTimeOffset or Guid or TimeSpan => Text(value),
        bool or string or byte[] or byte or short or int or long or decimal or float or double => value,
        _ => Text(value)
    };

    // SSMS returns SqlDecimal with the declared precision even for a small amount.
    // SqlDecimal.Value can overflow for a 38-digit integer or a scale greater than 28.
    private static object ExactNumber(SqlDecimal value)
    {
        if (value.Precision <= 28) return value.Value;
        string text = value.ToString().Replace(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, ".");
        if (value.Scale <= 28 && decimal.TryParse(text, NumberStyles.Number, Invariant, out decimal exact) &&
            !NeedsText(exact)) return exact;
        return text;
    }

    internal static bool NeedsText(object? value, bool json = false)
    {
        if (value is long number)
            return json ? number < -9007199254740991L || number > 9007199254740991L :
                number < -999999999999999L || number > 999999999999999L;
        if (value is decimal exact)
            return exact.ToString(Invariant).TrimStart('-').Replace(".", "").TrimStart('0').Length > 15;
        return false;
    }

    internal static string Text(object value) => value switch
    {
        byte[] bytes => Convert.ToBase64String(bytes),
        DateTime date => date.ToString("O", Invariant),
        DateTimeOffset offset => offset.ToString("O", Invariant),
        TimeSpan time => time.ToString("c", Invariant),
        bool flag => XmlConvert.ToString(flag),
        double number => XmlConvert.ToString(number),
        float number => XmlConvert.ToString(number),
        _ => Convert.ToString(value, Invariant) ?? ""
    };
}
