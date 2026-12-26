using System.Data;
using System.Data.SqlTypes;
using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using TSqlFormatter.IdeShared;

namespace TSqlFormatter.Core.Tests;

public sealed class ResultExportTests
{
    private static readonly ExportColumn[] Columns =
    {
        new("id", "bigint"), new("amount", "decimal", 38, 4), new("flag", "bit"),
        new("id", "nvarchar"), new("", "varbinary"), new("date", "datetime2"),
        new("n", "nvarchar"), new("text", "nvarchar"), new("amount", "decimal", 38, 3),
        new("offset", "datetimeoffset"), new("id_2", "int"), new("message", "nvarchar")
    };

    private static readonly object?[] Values =
    {
        long.MaxValue, SqlDecimal.ConvertToPrecScale(new SqlDecimal(1234.5600m), 19, 4), SqlBoolean.True,
        "00017", new byte[] { 0, 1, 2 }, new DateTime(2026, 12, 24),
        DBNull.Value, "", SqlDecimal.Parse("12345678901234567890123456789012345.678"),
        new DateTimeOffset(2026, 1, 1, 15, 0, 0, TimeSpan.FromHours(3)), 42, "=1+2 & <текст>\r\n"
    };

    private static MemoryStream Export(ExportFormat format)
    {
        var stream = new MemoryStream();
        ResultExport.Write(stream, format, Columns, new[] { Values }, CancellationToken.None);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void Json_keeps_exact_numbers_null_and_duplicate_headers()
    {
        using var stream = Export(ExportFormat.Json);
        using var document = JsonDocument.Parse(stream);
        var row = document.RootElement[0];
        Assert.Equal(Columns.Length, row.EnumerateObject().Count());
        Assert.Equal("9223372036854775807", row.GetProperty("id").GetString());
        Assert.Equal(1234.56m, row.GetProperty("amount").GetDecimal());
        Assert.True(row.GetProperty("flag").GetBoolean());
        Assert.Equal("00017", row.GetProperty("id_2").GetString());
        Assert.Equal("AAEC", row.GetProperty("Column5").GetString());
        Assert.Equal(Values[5], row.GetProperty("date").GetDateTime());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("n").ValueKind);
        Assert.Equal("", row.GetProperty("text").GetString());
        Assert.Equal("12345678901234567890123456789012345.678", row.GetProperty("amount_2").GetString());
        Assert.Equal("2026-01-01T15:00:00.0000000+03:00", row.GetProperty("offset").GetString());
        Assert.Equal(42, row.GetProperty("id_2_2").GetInt32());
        Assert.Equal(Values[11], row.GetProperty("message").GetString());
    }

    [Fact]
    public void Xml_keeps_original_schema_and_distinguishes_empty_text_from_null()
    {
        using var stream = Export(ExportFormat.Xml);
        var result = XDocument.Load(stream).Root!;
        var schema = result.Element("columns")!.Elements("column").ToArray();
        Assert.Equal(Columns.Select(c => c.Name), schema.Select(c => (string?)c.Attribute("name")));
        Assert.Equal("decimal", (string?)schema[1].Attribute("type"));
        Assert.Equal("38", (string?)schema[1].Attribute("precision"));
        Assert.Equal("4", (string?)schema[1].Attribute("scale"));
        var cells = result.Descendants("cell").ToArray();
        Assert.Equal("1234.5600", cells[1].Value);
        Assert.Equal("true", cells[2].Value);
        Assert.Equal("AAEC", cells[4].Value);
        Assert.Equal("true", (string?)cells[6].Attribute(XNamespace.Get("http://www.w3.org/2001/XMLSchema-instance") + "nil"));
        Assert.Single(cells[7].Attributes());
        Assert.Empty(cells[7].Value);
        Assert.Equal(Values[11], cells[11].Value);
    }

    [Fact]
    public void Workbook_has_typed_cells_and_untrusted_text_never_becomes_a_formula()
    {
        using var stream = Export(ExportFormat.Xlsx);
        using var zip = new ZipArchive(stream);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        using var part = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var sheet = XDocument.Load(part);
        var rows = sheet.Descendants(ns + "row").ToArray();
        Assert.Equal(2, rows.Length);
        Assert.Equal(Columns.Length, rows[0].Elements(ns + "c").Count());
        var cells = rows[1].Elements(ns + "c").ToArray();
        Assert.Equal("inlineStr", (string?)cells[0].Attribute("t"));
        Assert.Equal("9223372036854775807", cells[0].Value);
        Assert.Equal("1234.5600", cells[1].Element(ns + "v")!.Value);
        Assert.Equal("b", (string?)cells[2].Attribute("t"));
        Assert.Equal("00017", cells[3].Value);
        Assert.Equal("1", (string?)cells[5].Attribute("s"));
        Assert.Equal(((DateTime)Values[5]!).ToOADate(), (double)cells[5].Element(ns + "v")!);
        Assert.Empty(cells[6].Elements());
        Assert.Equal("inlineStr", (string?)cells[7].Attribute("t"));
        Assert.Equal("inlineStr", (string?)cells[8].Attribute("t"));
        Assert.Equal("inlineStr", (string?)cells[9].Attribute("t"));
        Assert.Empty(sheet.Descendants(ns + "f"));
        Assert.StartsWith("=1+2 & <текст>", cells[11].Value);
    }

    [Fact]
    public void Cancellation_error_or_refused_truncation_does_not_replace_an_existing_file()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(dir.FullName, "data.xlsx");
            File.WriteAllText(path, "old");
            void Save(object? value, Func<bool> accept, CancellationToken token = default) =>
                ResultExport.Save(path, ExportFormat.Xlsx, new[] { new ExportColumn("c", "nvarchar") },
                    new[] { new[] { value } }, accept, token);
            Assert.Throws<InvalidDataException>(() => Save(new string('x', 32768), () => true));
            Save("truncated", () => false);
            using var cancel = new CancellationTokenSource();
            Assert.Throws<OperationCanceledException>(() => Save("cancel", () => { cancel.Cancel(); return true; }, cancel.Token));
            Assert.Equal("old", File.ReadAllText(path));
            Assert.Single(dir.GetFiles());
            Save("_x0001_", () => true);
            using var archive = ZipFile.OpenRead(path);
            using var reader = new StreamReader(archive.GetEntry("xl/worksheets/sheet1.xml")!.Open());
            Assert.Contains("_x005F_x0001_", reader.ReadToEnd());
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Empty_results_preserve_the_schema_in_xml_and_headers_in_excel()
    {
        using var buffer = new MemoryStream();
        void Write(ExportFormat format)
        {
            buffer.SetLength(0);
            ResultExport.Write(buffer, format, Columns, Array.Empty<object?[]>(), CancellationToken.None);
            buffer.Position = 0;
        }
        Write(ExportFormat.Json);
        using (var json = JsonDocument.Parse(buffer)) Assert.Equal(0, json.RootElement.GetArrayLength());
        Write(ExportFormat.Xml);
        var result = XDocument.Load(buffer);
        Assert.Equal(Columns.Length, result.Descendants("column").Count());
        Assert.Empty(result.Descendants("row"));
        Write(ExportFormat.Xlsx);
        using var archive = new ZipArchive(buffer);
        using var sheet = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var headers = Assert.Single(XDocument.Load(sheet).Descendants(ns + "row"));
        Assert.Equal(Columns.Length, headers.Elements(ns + "c").Count());
    }

    [Fact]
    public void Cancellation_during_streaming_stops_reading_all_formats()
    {
        using var stream = new MemoryStream();
        foreach (var format in Enum.GetValues<ExportFormat>())
        {
            using var cancel = new CancellationTokenSource();
            IEnumerable<object?[]> Rows()
            {
                yield return Values;
                cancel.Cancel();
                yield return Values;
                throw new InvalidOperationException("The writer read past cancellation.");
            }
            Assert.Throws<OperationCanceledException>(() =>
                ResultExport.Write(stream, format, Columns, Rows(), cancel.Token));
        }
    }

    [Fact]
    public void Schema_distinguishes_date_from_datetime_and_ignores_unknown_provider_metadata()
    {
        var source = new QEResultSet { StoredAllData = true };
        DataTable schema = source.GetSchemaRow(0).Table;
        schema.Columns.Add("NumericPrecision", typeof(short));
        schema.Columns.Add("NumericScale", typeof(short));
        schema.Rows[0]["NumericPrecision"] = 19;
        schema.Rows[0]["NumericScale"] = 255;
        schema.Rows[1]["NumericPrecision"] = 255;
        var columns = new ResultGridReader(source).Columns;
        Assert.Equal(19, columns[0].Precision);
        Assert.Null(columns[0].Scale);
        Assert.Null(columns[1].Precision);
        Assert.Null(columns[1].Scale);

        ExportColumn[] dates = { new("d", "date"), new("dt", "datetime2") };
        object?[][] rows = { new object?[] { Values[5], Values[5] } };
        using var buffer = new MemoryStream();
        ResultExport.Write(buffer, ExportFormat.Json, dates, rows, CancellationToken.None);
        buffer.Position = 0;
        using var doc = JsonDocument.Parse(buffer);
        Assert.Equal("2026-12-24", doc.RootElement[0].GetProperty("d").GetString());
        Assert.Equal("2026-12-24T00:00:00", doc.RootElement[0].GetProperty("dt").GetString());
        buffer.SetLength(0);
        ResultExport.Write(buffer, ExportFormat.Xlsx, dates, rows, CancellationToken.None);
        buffer.Position = 0;
        using var archive = new ZipArchive(buffer);
        using var sheet = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var cells = XDocument.Load(sheet).Descendants(ns + "row").Last().Elements(ns + "c");
        Assert.Equal(new[] { "2", "1" }, cells.Select(c => (string?)c.Attribute("s")));
    }

    [Fact]
    public void Reader_uses_grid_ordinals_and_rejects_pending_or_changed_results()
    {
        var data = new QEResultSet { StoredAllData = false };
        Assert.False(ResultGridReader.Ready(data));
        data.StoredAllData = true;
        var grid = new ResultGridReader(data);
        Assert.Equal("nvarchar", grid.Columns[1].SqlType);
        Assert.Equal(257, grid.Count);
        var batch = grid.ReadBatch(CancellationToken.None);
        Assert.Equal(256, batch.Length);
        Assert.Equal(0L, batch[0][0]);
        Assert.Equal(255L, batch[255][0]);
        Assert.True(grid.PossibleTruncation);
        data.TotalNumberOfRows = 1;
        Assert.Throws<InvalidOperationException>(() => grid.ReadBatch(CancellationToken.None));
    }

    private sealed class QEResultSet
    {
        private readonly DataTable schema = new();
        public bool GridMode => true;
        public bool StoredAllData { get; set; }
        public long TotalNumberOfRows { get; set; } = 257;
        public int NumberOfDataColumns => 2;
        public readonly object m_storage = new { MaxCharsToStore = 3, MaxXmlCharsToStore = 20 };

        public QEResultSet()
        {
            schema.Columns.Add("ColumnName");
            schema.Rows.Add("id");
            schema.Rows.Add("item");
        }
        public object GetCellData(long row, int column) => column switch
        {
            1 => row,
            2 => "abc",
            _ => throw new IndexOutOfRangeException()
        };
        public DataRow GetSchemaRow(int ordinal) => schema.Rows[ordinal];
        public string GetServerDataTypeName(int ordinal) => ordinal == 0 ? "bigint" : "nvarchar";
    }
}
