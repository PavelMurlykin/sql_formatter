using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

namespace TSqlFormatter.IdeShared;

// Forward-only SpreadsheetML. Inline strings avoid a workbook-sized shared string table.
internal static class ResultWorkbook
{
    private const int RowsPerSheet = 1048575; // Row 1 contains the headers.
    private const string Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Package = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string Content = "http://schemas.openxmlformats.org/package/2006/content-types";
    private static readonly Regex Escape = new(@"_x[0-9a-fA-F]{4}_|[\x00-\x08\x0B\x0C\x0E-\x1F\r\uFFFE\uFFFF]");

    internal static void Write(Stream stream, ExportColumn[] columns, string[] headers, IEnumerable<object?[]> rows, CancellationToken token)
    {
        if (headers.Length > 16384) throw new InvalidDataException("XLSX: > 16,384 columns.");
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, true);
        using var iterator = rows.GetEnumerator();
        bool more = iterator.MoveNext();
        int sheets = 0;
        do
        {
            sheets++;
            using var sheet = Part(zip, $"xl/worksheets/sheet{sheets}.xml");
            sheet.WriteStartElement("worksheet", Sheet);
            sheet.WriteStartElement("sheetData", Sheet);
            Row(sheet, headers, columns);
            for (int i = 0; i < RowsPerSheet && more; i++)
            {
                token.ThrowIfCancellationRequested();
                Row(sheet, iterator.Current, columns);
                more = iterator.MoveNext();
            }
            sheet.WriteEndElement();
            sheet.WriteEndElement();
        } while (more);
        WritePackage(zip, sheets);
    }

    private static void Row(XmlWriter sheet, object?[] row, ExportColumn[] columns)
    {
        sheet.WriteStartElement("row", Sheet);
        for (int i = 0; i < row.Length; i++)
        {
            var value = ResultExport.Normalize(row[i]);
            sheet.WriteStartElement("c", Sheet);
            switch (value)
            {
                case null: break;
                case bool flag:
                    sheet.WriteAttributeString("t", "b");
                    sheet.WriteElementString("v", Sheet, flag ? "1" : "0");
                    break;
                case DateTime date when date.Year >= 1900 && date.Ticks % TimeSpan.TicksPerMillisecond == 0:
                    var serial = date.ToOADate();
                    if (serial < 61) serial--; // Excel's fictitious 1900-02-29.
                    sheet.WriteAttributeString("s", columns[i].IsDate ? "2" : "1");
                    sheet.WriteElementString("v", Sheet, XmlConvert.ToString(serial));
                    break;
                case byte or short or int or long or float or decimal when !ResultExport.NeedsText(value):
                case double number when number == 0 || Math.Abs(number) >= 2.2250738585072014E-308:
                    sheet.WriteElementString("v", Sheet, ResultExport.Text(value));
                    break;
                default:
                    string text = ResultExport.Text(value);
                    if (text.Length > 32767) throw new InvalidDataException("XLSX: > 32,767 characters. JSON / XML.");
                    sheet.WriteAttributeString("t", "inlineStr");
                    sheet.WriteStartElement("is", Sheet);
                    sheet.WriteStartElement("t", Sheet);
                    sheet.WriteAttributeString("xml", "space", null, "preserve");
                    sheet.WriteString(Escape.Replace(text, m => m.Length == 1
                        ? "_x" + ((int)m.Value[0]).ToString("X4", CultureInfo.InvariantCulture) + "_"
                        : "_x005F_" + m.Value.Substring(1)));
                    sheet.WriteEndElement();
                    sheet.WriteEndElement();
                    break;
            }
            sheet.WriteEndElement();
        }
        sheet.WriteEndElement();
    }

    private static XmlWriter Part(ZipArchive zip, string name) =>
        XmlWriter.Create(zip.CreateEntry(name, CompressionLevel.Fastest).Open(),
            new XmlWriterSettings { CloseOutput = true, Encoding = new UTF8Encoding(false, true) });

    private static void WritePackage(ZipArchive zip, int count)
    {
        using (var types = Part(zip, "[Content_Types].xml"))
        {
            types.WriteStartElement("Types", Content);
            types.WriteStartElement("Default", Content);
            types.WriteAttributeString("Extension", "rels");
            types.WriteAttributeString("ContentType", "application/vnd.openxmlformats-package.relationships+xml");
            types.WriteEndElement();
            void Declare(string part, string kind)
            {
                types.WriteStartElement("Override", Content);
                types.WriteAttributeString("PartName", "/" + part);
                types.WriteAttributeString("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml." + kind + "+xml");
                types.WriteEndElement();
            }
            Declare("xl/workbook.xml", "sheet.main");
            Declare("xl/styles.xml", "styles");
            for (int i = 1; i <= count; i++) Declare($"xl/worksheets/sheet{i}.xml", "worksheet");
        }
        using (var root = Part(zip, "_rels/.rels"))
        {
            root.WriteStartElement("Relationships", Package);
            Relationship(root, 1, "officeDocument", "xl/workbook.xml");
        }
        using (var links = Part(zip, "xl/_rels/workbook.xml.rels"))
        {
            links.WriteStartElement("Relationships", Package);
            for (int i = 1; i <= count; i++) Relationship(links, i, "worksheet", $"worksheets/sheet{i}.xml");
            Relationship(links, count + 1, "styles", "styles.xml");
        }
        using (var book = Part(zip, "xl/workbook.xml"))
        {
            book.WriteStartElement("workbook", Sheet);
            book.WriteAttributeString("xmlns", "r", null, Relations);
            book.WriteStartElement("sheets", Sheet);
            for (int i = 1; i <= count; i++)
            {
                book.WriteStartElement("sheet", Sheet);
                book.WriteAttributeString("name", "Result_" + i);
                book.WriteAttributeString("sheetId", XmlConvert.ToString(i));
                book.WriteAttributeString("r", "id", Relations, "rId" + i);
                book.WriteEndElement();
            }
        }
        using var styles = Part(zip, "xl/styles.xml");
        styles.WriteStartElement("styleSheet", Sheet);
        styles.WriteRaw(
            "<numFmts count=\"2\"><numFmt numFmtId=\"164\" formatCode=\"yyyy-mm-dd hh:mm:ss.000\"/>" +
            "<numFmt numFmtId=\"165\" formatCode=\"yyyy-mm-dd\"/></numFmts>" +
            "<fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>" +
            "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>" +
            "<borders count=\"1\"><border/></borders>" +
            "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
            "<cellXfs count=\"3\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
            "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>" +
            "<xf numFmtId=\"165\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/></cellXfs>" +
            "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>");
        styles.WriteEndElement();
    }

    private static void Relationship(XmlWriter xml, int id, string type, string target)
    {
        xml.WriteStartElement("Relationship", Package);
        xml.WriteAttributeString("Id", "rId" + id);
        xml.WriteAttributeString("Type", Relations + "/" + type);
        xml.WriteAttributeString("Target", target);
        xml.WriteEndElement();
    }
}
