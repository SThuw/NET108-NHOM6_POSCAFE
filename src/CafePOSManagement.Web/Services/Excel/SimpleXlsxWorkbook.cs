using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace CafePOSManagement.Web.Services.Excel;

public enum XlsxCellStyle
{
    Normal = 0,
    Header = 1,
    Integer = 2,
    Decimal = 3,
    Note = 4,
    Wrapped = 5
}

public sealed record XlsxCell(object? Value, XlsxCellStyle? Style = null);

public sealed class XlsxSheetData
{
    public string Name { get; init; } = "Sheet1";
    public List<IReadOnlyList<XlsxCell>> Rows { get; init; } = [];
    public int? HeaderRowIndex { get; init; } = 0; // 0-based; enables autoFilter & freeze pane below header
    public bool AutoFilter { get; init; } = true;
}

public sealed record XlsxParsedSheet(string Name, List<string[]> Rows);

/// <summary>
/// Bộ đọc/ghi file Excel (.xlsx chuẩn OpenXML) và dự phòng .csv thuần .NET 8 BCL,
/// không cần cài thêm package bên ngoài, tương thích UTF-8 tiếng Việt trên Excel/LibreOffice/Google Sheets.
/// </summary>
public static class SimpleXlsxWorkbook
{
    private const long MaxExpandedBytes = 20L * 1024 * 1024;
    private const int MaxRowsPerSheet = 5000;

    private static readonly XNamespace MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PkgRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace ContentTypesNs = "http://schemas.openxmlformats.org/package/2006/content-types";
    private static readonly XNamespace XmlNs = XNamespace.Xml;

    public static byte[] BuildWorkbook(IReadOnlyList<XlsxSheetData> sheets)
    {
        if (sheets.Count == 0)
            throw new ArgumentException("Workbook cần ít nhất 1 sheet.", nameof(sheets));

        var sanitizedNames = EnsureUniqueSheetNames(sheets.Select(s => s.Name).ToList());

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteXmlEntry(zip, "[Content_Types].xml", BuildContentTypes(sheets.Count));
            WriteXmlEntry(zip, "_rels/.rels", BuildRootRels());
            WriteXmlEntry(zip, "xl/workbook.xml", BuildWorkbookXml(sanitizedNames));
            WriteXmlEntry(zip, "xl/_rels/workbook.xml.rels", BuildWorkbookRels(sheets.Count));
            WriteXmlEntry(zip, "xl/styles.xml", BuildStylesXml());

            for (var i = 0; i < sheets.Count; i++)
            {
                WriteXmlEntry(zip, $"xl/worksheets/sheet{i + 1}.xml", BuildWorksheetXml(sheets[i]));
            }
        }

        return ms.ToArray();
    }

    public static IReadOnlyList<XlsxParsedSheet> ReadSpreadsheet(Stream stream, string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext == ".csv")
            return [ReadCsv(stream, Path.GetFileNameWithoutExtension(fileName))];

        if (ext != ".xlsx")
            throw new InvalidDataException("Định dạng file không được hỗ trợ. Vui lòng chọn file .xlsx hoặc .csv (UTF-8).");

        return ReadXlsx(stream);
    }

    private static IReadOnlyList<XlsxParsedSheet> ReadXlsx(Stream stream)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);

        long totalBytes = 0;
        foreach (var entry in zip.Entries)
        {
            totalBytes += entry.Length;
            if (totalBytes > MaxExpandedBytes)
                throw new InvalidDataException("File Excel quá lớn sau khi giải nén (giới hạn 20 MB).");
        }

        var sharedStrings = ReadSharedStrings(zip);
        var relTargets = ReadWorkbookRelationships(zip);
        var sheetEntries = ReadWorkbookSheetList(zip, relTargets);

        var result = new List<XlsxParsedSheet>(sheetEntries.Count);
        foreach (var (name, path) in sheetEntries)
        {
            var entry = FindZipEntry(zip, path);
            if (entry is null) continue;

            var doc = LoadXmlSecure(entry);
            var rows = new List<string[]>();
            var rowElements = doc.Descendants(MainNs + "row").ToList();

            var parsedRaw = new List<(int RowIndex, Dictionary<int, string> Cells)>();
            var maxCol = -1;

            foreach (var rowEl in rowElements)
            {
                if (parsedRaw.Count >= MaxRowsPerSheet)
                    throw new InvalidDataException($"Sheet \"{name}\" vượt quá giới hạn {MaxRowsPerSheet:N0} dòng.");

                var rAttr = rowEl.Attribute("r")?.Value;
                var rowNum = int.TryParse(rAttr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedR)
                    ? parsedR
                    : (parsedRaw.Count + 1);

                var cells = new Dictionary<int, string>();
                var nextAutoCol = 0;

                foreach (var cEl in rowEl.Elements(MainNs + "c"))
                {
                    var cellRef = cEl.Attribute("r")?.Value;
                    var colIdx = string.IsNullOrWhiteSpace(cellRef) ? nextAutoCol : ColumnIndexFromReference(cellRef);
                    if (colIdx < 0) colIdx = nextAutoCol;
                    nextAutoCol = colIdx + 1;

                    var value = ExtractCellValue(cEl, sharedStrings);
                    cells[colIdx] = value;
                    if (colIdx > maxCol) maxCol = colIdx;
                }

                parsedRaw.Add((rowNum, cells));
            }

            if (maxCol < 0)
            {
                result.Add(new XlsxParsedSheet(name, rows));
                continue;
            }

            var currentRow = 1;
            foreach (var (rowIdx, cells) in parsedRaw.OrderBy(x => x.RowIndex))
            {
                // Giữ đúng chỉ số dòng nếu Excel bỏ qua các dòng trống ở giữa
                while (currentRow < rowIdx && rows.Count < MaxRowsPerSheet)
                {
                    rows.Add(new string[maxCol + 1]);
                    currentRow++;
                }

                var arr = new string[maxCol + 1];
                for (var c = 0; c <= maxCol; c++)
                {
                    arr[c] = cells.TryGetValue(c, out var v) ? v : string.Empty;
                }
                rows.Add(arr);
                currentRow = rowIdx + 1;
            }

            result.Add(new XlsxParsedSheet(name, rows));
        }

        return result;
    }

    private static XlsxParsedSheet ReadCsv(Stream stream, string fallbackSheetName)
    {
        using var reader = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var content = reader.ReadToEnd();
        if (string.IsNullOrWhiteSpace(content))
            return new XlsxParsedSheet(fallbackSheetName, []);

        var firstLine = content.Split(["\r\n", "\n", "\r"], 2, StringSplitOptions.None)[0];
        var delimiter = firstLine.Count(c => c == ';') > firstLine.Count(c => c == ',') ? ';' : ',';

        var rows = new List<string[]>();
        var currentRow = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < content.Length; i++)
        {
            var ch = content[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(ch);
                }
            }
            else if (ch == '"')
            {
                inQuotes = true;
            }
            else if (ch == delimiter)
            {
                currentRow.Add(field.ToString());
                field.Clear();
            }
            else if (ch == '\r' || ch == '\n')
            {
                if (ch == '\r' && i + 1 < content.Length && content[i + 1] == '\n') i++;
                currentRow.Add(field.ToString());
                field.Clear();
                rows.Add([.. currentRow]);
                currentRow.Clear();
                if (rows.Count >= MaxRowsPerSheet)
                    throw new InvalidDataException($"File CSV vượt quá giới hạn {MaxRowsPerSheet:N0} dòng.");
            }
            else
            {
                field.Append(ch);
            }
        }

        if (field.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(field.ToString());
            rows.Add([.. currentRow]);
        }

        return new XlsxParsedSheet(fallbackSheetName, rows);
    }

    private static List<string> ReadSharedStrings(ZipArchive zip)
    {
        var entry = FindZipEntry(zip, "xl/sharedStrings.xml");
        if (entry is null) return [];

        var doc = LoadXmlSecure(entry);
        var list = new List<string>();
        foreach (var si in doc.Descendants(MainNs + "si"))
        {
            var text = string.Concat(si.Descendants(MainNs + "t").Select(t => t.Value));
            list.Add(text);
        }
        return list;
    }

    private static Dictionary<string, string> ReadWorkbookRelationships(ZipArchive zip)
    {
        var entry = FindZipEntry(zip, "xl/_rels/workbook.xml.rels")
            ?? throw new InvalidDataException("File Excel không hợp lệ (thiếu xl/_rels/workbook.xml.rels).");

        var doc = LoadXmlSecure(entry);
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rel in doc.Descendants(PkgRelNs + "Relationship"))
        {
            var id = rel.Attribute("Id")?.Value;
            var target = rel.Attribute("Target")?.Value;
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(target)) continue;

            var normalized = target.Replace('\\', '/').TrimStart('/');
            if (!normalized.StartsWith("xl/", StringComparison.OrdinalIgnoreCase))
                normalized = "xl/" + normalized;

            map[id] = normalized;
        }
        return map;
    }

    private static List<(string Name, string Path)> ReadWorkbookSheetList(
        ZipArchive zip,
        IReadOnlyDictionary<string, string> relTargets)
    {
        var entry = FindZipEntry(zip, "xl/workbook.xml")
            ?? throw new InvalidDataException("File Excel không hợp lệ (thiếu xl/workbook.xml).");

        var doc = LoadXmlSecure(entry);
        var list = new List<(string Name, string Path)>();

        foreach (var sheet in doc.Descendants(MainNs + "sheet"))
        {
            var name = sheet.Attribute("name")?.Value?.Trim() ?? $"Sheet{list.Count + 1}";
            var rid = sheet.Attribute(RelNs + "id")?.Value;
            if (string.IsNullOrWhiteSpace(rid)) continue;
            if (relTargets.TryGetValue(rid, out var path))
                list.Add((name, path));
        }

        return list;
    }

    private static string ExtractCellValue(XElement cellEl, IReadOnlyList<string> sharedStrings)
    {
        var type = cellEl.Attribute("t")?.Value;
        if (type == "inlineStr")
        {
            return string.Concat(cellEl.Descendants(MainNs + "t").Select(t => t.Value));
        }

        var vText = cellEl.Element(MainNs + "v")?.Value;
        if (vText is null) return string.Empty;

        return type switch
        {
            "s" => int.TryParse(vText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var idx) &&
                   idx >= 0 && idx < sharedStrings.Count
                ? sharedStrings[idx]
                : string.Empty,
            "b" => vText == "1" ? "TRUE" : "FALSE",
            _ => vText
        };
    }

    private static int ColumnIndexFromReference(string cellRef)
    {
        var col = 0;
        var hasLetters = false;
        foreach (var ch in cellRef)
        {
            if (ch is >= 'A' and <= 'Z')
            {
                col = col * 26 + (ch - 'A' + 1);
                hasLetters = true;
            }
            else if (ch is >= 'a' and <= 'z')
            {
                col = col * 26 + (ch - 'a' + 1);
                hasLetters = true;
            }
            else
            {
                break;
            }
        }
        return hasLetters ? col - 1 : -1;
    }

    private static string ColumnNameFromIndex(int index)
    {
        var name = new StringBuilder();
        var n = index + 1;
        while (n > 0)
        {
            var rem = (n - 1) % 26;
            name.Insert(0, (char)('A' + rem));
            n = (n - 1) / 26;
        }
        return name.ToString();
    }

    private static XDocument LoadXmlSecure(ZipArchiveEntry entry)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        };
        using var s = entry.Open();
        using var reader = XmlReader.Create(s, settings);
        return XDocument.Load(reader);
    }

    private static ZipArchiveEntry? FindZipEntry(ZipArchive zip, string path)
    {
        var target = path.Replace('\\', '/').TrimStart('/');
        return zip.Entries.FirstOrDefault(e =>
            string.Equals(e.FullName.Replace('\\', '/').TrimStart('/'), target, StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> EnsureUniqueSheetNames(IReadOnlyList<string> rawNames)
    {
        var forbidden = new[] { '\\', '/', '?', '*', '[', ']', ':' };
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(rawNames.Count);

        for (var i = 0; i < rawNames.Count; i++)
        {
            var cleaned = new string((rawNames[i] ?? $"Sheet{i + 1}")
                .Select(ch => forbidden.Contains(ch) ? '_' : ch)
                .ToArray()).Trim();
            if (cleaned.Length == 0) cleaned = $"Sheet{i + 1}";
            if (cleaned.Length > 31) cleaned = cleaned[..31];

            var candidate = cleaned;
            var suffix = 2;
            while (!used.Add(candidate))
            {
                var tail = $"_{suffix++}";
                candidate = cleaned.Length + tail.Length > 31
                    ? cleaned[..(31 - tail.Length)] + tail
                    : cleaned + tail;
            }
            result.Add(candidate);
        }

        return result;
    }

    private static void WriteXmlEntry(ZipArchive zip, string path, XDocument doc)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var stream = entry.Open();
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = false,
            CloseOutput = false
        };
        using var writer = XmlWriter.Create(stream, settings);
        doc.Save(writer);
    }

    private static XDocument BuildContentTypes(int sheetCount)
    {
        var root = new XElement(ContentTypesNs + "Types",
            new XElement(ContentTypesNs + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(ContentTypesNs + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
            new XElement(ContentTypesNs + "Override", new XAttribute("PartName", "/xl/workbook.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
            new XElement(ContentTypesNs + "Override", new XAttribute("PartName", "/xl/styles.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml")));

        for (var i = 1; i <= sheetCount; i++)
        {
            root.Add(new XElement(ContentTypesNs + "Override",
                new XAttribute("PartName", $"/xl/worksheets/sheet{i}.xml"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")));
        }

        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), root);
    }

    private static XDocument BuildRootRels()
        => new(new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(PkgRelNs + "Relationships",
                new XElement(PkgRelNs + "Relationship",
                    new XAttribute("Id", "rId1"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                    new XAttribute("Target", "xl/workbook.xml"))));

    private static XDocument BuildWorkbookXml(IReadOnlyList<string> sheetNames)
    {
        var sheetsEl = new XElement(MainNs + "sheets");
        for (var i = 0; i < sheetNames.Count; i++)
        {
            sheetsEl.Add(new XElement(MainNs + "sheet",
                new XAttribute("name", sheetNames[i]),
                new XAttribute("sheetId", (i + 1).ToString(CultureInfo.InvariantCulture)),
                new XAttribute(RelNs + "id", $"rId{i + 1}")));
        }

        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(MainNs + "workbook",
                new XAttribute(XNamespace.Xmlns + "r", RelNs.NamespaceName),
                sheetsEl));
    }

    private static XDocument BuildWorkbookRels(int sheetCount)
    {
        var root = new XElement(PkgRelNs + "Relationships");
        for (var i = 1; i <= sheetCount; i++)
        {
            root.Add(new XElement(PkgRelNs + "Relationship",
                new XAttribute("Id", $"rId{i}"),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
                new XAttribute("Target", $"worksheets/sheet{i}.xml")));
        }

        root.Add(new XElement(PkgRelNs + "Relationship",
            new XAttribute("Id", $"rId{sheetCount + 1}"),
            new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"),
            new XAttribute("Target", "styles.xml")));

        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), root);
    }

    private static XDocument BuildStylesXml()
    {
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(MainNs + "styleSheet",
                new XElement(MainNs + "numFmts", new XAttribute("count", "2"),
                    new XElement(MainNs + "numFmt", new XAttribute("numFmtId", "164"), new XAttribute("formatCode", "#,##0")),
                    new XElement(MainNs + "numFmt", new XAttribute("numFmtId", "165"), new XAttribute("formatCode", "#,##0.##"))),
                new XElement(MainNs + "fonts", new XAttribute("count", "3"),
                    // 0: normal
                    new XElement(MainNs + "font",
                        new XElement(MainNs + "sz", new XAttribute("val", "11")),
                        new XElement(MainNs + "color", new XAttribute("rgb", "FF253041")),
                        new XElement(MainNs + "name", new XAttribute("val", "Calibri"))),
                    // 1: header bold white
                    new XElement(MainNs + "font",
                        new XElement(MainNs + "b"),
                        new XElement(MainNs + "sz", new XAttribute("val", "11")),
                        new XElement(MainNs + "color", new XAttribute("rgb", "FFFFFFFF")),
                        new XElement(MainNs + "name", new XAttribute("val", "Calibri"))),
                    // 2: note dark espresso
                    new XElement(MainNs + "font",
                        new XElement(MainNs + "sz", new XAttribute("val", "10")),
                        new XElement(MainNs + "color", new XAttribute("rgb", "FF5D4037")),
                        new XElement(MainNs + "name", new XAttribute("val", "Calibri")))),
                new XElement(MainNs + "fills", new XAttribute("count", "4"),
                    new XElement(MainNs + "fill", new XElement(MainNs + "patternFill", new XAttribute("patternType", "none"))),
                    new XElement(MainNs + "fill", new XElement(MainNs + "patternFill", new XAttribute("patternType", "gray125"))),
                    // 2: espresso header fill
                    new XElement(MainNs + "fill",
                        new XElement(MainNs + "patternFill", new XAttribute("patternType", "solid"),
                            new XElement(MainNs + "fgColor", new XAttribute("rgb", "FF4E342E")),
                            new XElement(MainNs + "bgColor", new XAttribute("indexed", "64")))),
                    // 3: warm cream note fill
                    new XElement(MainNs + "fill",
                        new XElement(MainNs + "patternFill", new XAttribute("patternType", "solid"),
                            new XElement(MainNs + "fgColor", new XAttribute("rgb", "FFFFF6E7")),
                            new XElement(MainNs + "bgColor", new XAttribute("indexed", "64"))))),
                new XElement(MainNs + "borders", new XAttribute("count", "2"),
                    new XElement(MainNs + "border",
                        new XElement(MainNs + "left"), new XElement(MainNs + "right"),
                        new XElement(MainNs + "top"), new XElement(MainNs + "bottom"),
                        new XElement(MainNs + "diagonal")),
                    new XElement(MainNs + "border",
                        new XElement(MainNs + "left", new XAttribute("style", "thin"), new XElement(MainNs + "color", new XAttribute("rgb", "FFE3DED8"))),
                        new XElement(MainNs + "right", new XAttribute("style", "thin"), new XElement(MainNs + "color", new XAttribute("rgb", "FFE3DED8"))),
                        new XElement(MainNs + "top", new XAttribute("style", "thin"), new XElement(MainNs + "color", new XAttribute("rgb", "FFE3DED8"))),
                        new XElement(MainNs + "bottom", new XAttribute("style", "thin"), new XElement(MainNs + "color", new XAttribute("rgb", "FFE3DED8"))),
                        new XElement(MainNs + "diagonal"))),
                new XElement(MainNs + "cellStyleXfs", new XAttribute("count", "1"),
                    new XElement(MainNs + "xf", new XAttribute("numFmtId", "0"), new XAttribute("fontId", "0"), new XAttribute("fillId", "0"), new XAttribute("borderId", "0"))),
                new XElement(MainNs + "cellXfs", new XAttribute("count", "6"),
                    // 0: Normal
                    new XElement(MainNs + "xf", new XAttribute("numFmtId", "0"), new XAttribute("fontId", "0"), new XAttribute("fillId", "0"), new XAttribute("borderId", "1"), new XAttribute("xfId", "0"), new XAttribute("applyBorder", "1"),
                        new XElement(MainNs + "alignment", new XAttribute("vertical", "center"))),
                    // 1: Header
                    new XElement(MainNs + "xf", new XAttribute("numFmtId", "0"), new XAttribute("fontId", "1"), new XAttribute("fillId", "2"), new XAttribute("borderId", "1"), new XAttribute("xfId", "0"), new XAttribute("applyFont", "1"), new XAttribute("applyFill", "1"), new XAttribute("applyBorder", "1"), new XAttribute("applyAlignment", "1"),
                        new XElement(MainNs + "alignment", new XAttribute("horizontal", "center"), new XAttribute("vertical", "center"), new XAttribute("wrapText", "1"))),
                    // 2: Integer
                    new XElement(MainNs + "xf", new XAttribute("numFmtId", "164"), new XAttribute("fontId", "0"), new XAttribute("fillId", "0"), new XAttribute("borderId", "1"), new XAttribute("xfId", "0"), new XAttribute("applyNumberFormat", "1"), new XAttribute("applyBorder", "1"), new XAttribute("applyAlignment", "1"),
                        new XElement(MainNs + "alignment", new XAttribute("horizontal", "right"), new XAttribute("vertical", "center"))),
                    // 3: Decimal
                    new XElement(MainNs + "xf", new XAttribute("numFmtId", "165"), new XAttribute("fontId", "0"), new XAttribute("fillId", "0"), new XAttribute("borderId", "1"), new XAttribute("xfId", "0"), new XAttribute("applyNumberFormat", "1"), new XAttribute("applyBorder", "1"), new XAttribute("applyAlignment", "1"),
                        new XElement(MainNs + "alignment", new XAttribute("horizontal", "right"), new XAttribute("vertical", "center"))),
                    // 4: Note / instruction
                    new XElement(MainNs + "xf", new XAttribute("numFmtId", "0"), new XAttribute("fontId", "2"), new XAttribute("fillId", "3"), new XAttribute("borderId", "1"), new XAttribute("xfId", "0"), new XAttribute("applyFont", "1"), new XAttribute("applyFill", "1"), new XAttribute("applyBorder", "1"), new XAttribute("applyAlignment", "1"),
                        new XElement(MainNs + "alignment", new XAttribute("vertical", "center"), new XAttribute("wrapText", "1"))),
                    // 5: Wrapped text
                    new XElement(MainNs + "xf", new XAttribute("numFmtId", "0"), new XAttribute("fontId", "0"), new XAttribute("fillId", "0"), new XAttribute("borderId", "1"), new XAttribute("xfId", "0"), new XAttribute("applyBorder", "1"), new XAttribute("applyAlignment", "1"),
                        new XElement(MainNs + "alignment", new XAttribute("vertical", "center"), new XAttribute("wrapText", "1"))))));
    }

    private static XDocument BuildWorksheetXml(XlsxSheetData sheet)
    {
        var maxCols = sheet.Rows.Count == 0 ? 1 : Math.Max(1, sheet.Rows.Max(r => r.Count));
        var colWidths = new double[maxCols];
        for (var c = 0; c < maxCols; c++) colWidths[c] = 14;

        var sheetDataEl = new XElement(MainNs + "sheetData");
        for (var r = 0; r < sheet.Rows.Count; r++)
        {
            var rowCells = sheet.Rows[r];
            var rowEl = new XElement(MainNs + "row", new XAttribute("r", (r + 1).ToString(CultureInfo.InvariantCulture)));
            if (sheet.HeaderRowIndex == r)
                rowEl.Add(new XAttribute("ht", "26"), new XAttribute("customHeight", "1"));

            for (var c = 0; c < rowCells.Count; c++)
            {
                var cell = rowCells[c];
                var cellRef = $"{ColumnNameFromIndex(c)}{r + 1}";
                var style = cell.Style ?? (sheet.HeaderRowIndex == r ? XlsxCellStyle.Header : InferStyle(cell.Value));
                var textLength = FormatWidthSample(cell.Value).Length;
                if (textLength > 0)
                {
                    var desired = Math.Clamp(textLength + 4, 12, 48);
                    if (desired > colWidths[c]) colWidths[c] = desired;
                }

                rowEl.Add(CreateCellElement(cellRef, cell.Value, style));
            }
            sheetDataEl.Add(rowEl);
        }

        var colsEl = new XElement(MainNs + "cols");
        for (var c = 0; c < maxCols; c++)
        {
            colsEl.Add(new XElement(MainNs + "col",
                new XAttribute("min", (c + 1).ToString(CultureInfo.InvariantCulture)),
                new XAttribute("max", (c + 1).ToString(CultureInfo.InvariantCulture)),
                new XAttribute("width", colWidths[c].ToString("0.##", CultureInfo.InvariantCulture)),
                new XAttribute("customWidth", "1")));
        }

        var sheetViewsEl = new XElement(MainNs + "sheetViews",
            new XElement(MainNs + "sheetView", new XAttribute("workbookViewId", "0"),
                sheet.HeaderRowIndex.HasValue
                    ? new XElement(MainNs + "pane",
                        new XAttribute("ySplit", (sheet.HeaderRowIndex.Value + 1).ToString(CultureInfo.InvariantCulture)),
                        new XAttribute("topLeftCell", $"A{sheet.HeaderRowIndex.Value + 2}"),
                        new XAttribute("activePane", "bottomLeft"),
                        new XAttribute("state", "frozen"))
                    : null));

        var lastRef = $"{ColumnNameFromIndex(maxCols - 1)}{Math.Max(1, sheet.Rows.Count)}";
        var wsEl = new XElement(MainNs + "worksheet",
            new XElement(MainNs + "dimension", new XAttribute("ref", $"A1:{lastRef}")),
            sheetViewsEl,
            colsEl,
            sheetDataEl);

        if (sheet.AutoFilter && sheet.HeaderRowIndex.HasValue && sheet.Rows.Count > sheet.HeaderRowIndex.Value)
        {
            var filterStartRow = sheet.HeaderRowIndex.Value + 1;
            var filterEndCol = ColumnNameFromIndex(maxCols - 1);
            wsEl.Add(new XElement(MainNs + "autoFilter",
                new XAttribute("ref", $"A{filterStartRow}:{filterEndCol}{sheet.Rows.Count}")));
        }

        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), wsEl);
    }

    private static XlsxCellStyle InferStyle(object? value) => value switch
    {
        int or long or short => XlsxCellStyle.Integer,
        decimal d when d == Math.Truncate(d) => XlsxCellStyle.Integer,
        decimal or double or float => XlsxCellStyle.Decimal,
        _ => XlsxCellStyle.Normal
    };

    private static string FormatWidthSample(object? value) => value switch
    {
        null => "",
        string s => s.Length > 44 ? s[..44] : s,
        decimal d => d.ToString("#,##0.##", CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };

    private static XElement CreateCellElement(string cellRef, object? value, XlsxCellStyle style)
    {
        var styleAttr = new XAttribute("s", ((int)style).ToString(CultureInfo.InvariantCulture));
        if (value is null)
            return new XElement(MainNs + "c", new XAttribute("r", cellRef), styleAttr);

        switch (value)
        {
            case int i:
                return new XElement(MainNs + "c", new XAttribute("r", cellRef), styleAttr,
                    new XElement(MainNs + "v", i.ToString(CultureInfo.InvariantCulture)));
            case long l:
                return new XElement(MainNs + "c", new XAttribute("r", cellRef), styleAttr,
                    new XElement(MainNs + "v", l.ToString(CultureInfo.InvariantCulture)));
            case decimal dec:
                return new XElement(MainNs + "c", new XAttribute("r", cellRef), styleAttr,
                    new XElement(MainNs + "v", dec.ToString(CultureInfo.InvariantCulture)));
            case double dbl:
                return new XElement(MainNs + "c", new XAttribute("r", cellRef), styleAttr,
                    new XElement(MainNs + "v", dbl.ToString(CultureInfo.InvariantCulture)));
            case bool b:
                return new XElement(MainNs + "c", new XAttribute("r", cellRef), new XAttribute("t", "b"), styleAttr,
                    new XElement(MainNs + "v", b ? "1" : "0"));
            default:
                var text = SanitizeXmlText(value.ToString() ?? string.Empty);
                return new XElement(MainNs + "c", new XAttribute("r", cellRef), new XAttribute("t", "inlineStr"), styleAttr,
                    new XElement(MainNs + "is",
                        new XElement(MainNs + "t", new XAttribute(XmlNs + "space", "preserve"), text)));
        }
    }

    private static string SanitizeXmlText(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (ch == '\t' || ch == '\n' || ch == '\r' || ch >= 0x20)
                sb.Append(ch);
        }
        return sb.ToString();
    }
}
