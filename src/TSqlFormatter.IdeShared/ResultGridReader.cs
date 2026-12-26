using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Reflection;
using System.Threading;

namespace TSqlFormatter.IdeShared;

/// <summary>Late binding keeps the VSIX independent of the SQL editor's private assembly versions.</summary>
internal sealed class ResultGridReader
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private readonly object result;
    private readonly Func<long, int, object?> read;
    private readonly int textLimit;
    private readonly int xmlLimit;
    private long position;

    internal ExportColumn[] Columns { get; }
    internal long Count { get; }
    internal bool PossibleTruncation { get; private set; }

    internal static object? Property(object? target, string name) =>
        target?.GetType().GetProperty(name, Instance)?.GetValue(target);

    internal static bool Ready(object? storage) =>
        storage?.GetType().Name == "QEResultSet" && Property(storage, "GridMode") is true &&
        Property(storage, "StoredAllData") is true && Property(storage, "NumberOfDataColumns") is > 0;

    internal ResultGridReader(object storage)
    {
        if (!Ready(storage)) throw new InvalidOperationException();
        result = storage;
        var type = result.GetType();
        Count = (long)Property(result, "TotalNumberOfRows")!;
        var disk = type.GetField("m_storage", Instance)?.GetValue(result);
        textLimit = Property(disk, "MaxCharsToStore") as int? ?? 0;
        xmlLimit = Property(disk, "MaxXmlCharsToStore") as int? ?? 0;

        T Bind<T>(string name) where T : Delegate =>
            (T)type.GetMethod(name, Instance)!.CreateDelegate(typeof(T), result);
        read = Bind<Func<long, int, object?>>("GetCellData");
        var schema = Bind<Func<int, DataRow>>("GetSchemaRow");
        var serverType = Bind<Func<int, string>>("GetServerDataTypeName");
        Columns = new ExportColumn[(int)Property(result, "NumberOfDataColumns")!];
        for (int i = 0; i < Columns.Length; i++)
        {
            DataRow row = schema(i);
            Columns[i] = new ExportColumn((string)row["ColumnName"], serverType(i),
                Number(row, "NumericPrecision"), Number(row, "NumericScale"));
        }
    }

    private static int? Number(DataRow row, string name)
    {
        if (!row.Table.Columns.Contains(name) || row.IsNull(name)) return null;
        int number = Convert.ToInt32(row[name], CultureInfo.InvariantCulture);
        // SQL Server uses 0xFF for an inapplicable precision or scale.
        return number == byte.MaxValue ? null : number;
    }

    // DiskStorageView has a mutable read cursor shared with the grid. Read on the UI
    // thread in bounded batches; only detached cell values reach the file writer.
    internal object?[][] ReadBatch(CancellationToken token)
    {
        if (!Ready(result) || !Equals(Property(result, "TotalNumberOfRows"), Count))
            throw new InvalidOperationException();
        var rows = new List<object?[]>();
        long size = 0;
        while (position < Count && rows.Count < 256 && size < 1024 * 1024)
        {
            var row = new object?[Columns.Length];
            for (int i = 0; i < row.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                // Grid mode reserves column zero for the row number. Schema ordinals start at zero.
                object? cell = read(position, i + 1);
                if (cell is System.Data.SqlTypes.INullable) cell = ResultExport.Normalize(cell);
                row[i] = cell;
                int limit = string.Equals(Columns[i].SqlType, "xml", StringComparison.OrdinalIgnoreCase) ? xmlLimit : textLimit;
                if (cell is string text)
                {
                    size += text.Length * 2;
                    PossibleTruncation |= limit <= 0 || text.Length >= limit;
                }
                else if (cell is byte[] bytes)
                {
                    size += bytes.Length;
                    PossibleTruncation |= limit <= 0 || bytes.Length >= limit;
                }
            }
            size += 24L * row.Length;
            rows.Add(row);
            position++;
        }
        return rows.ToArray();
    }
}
