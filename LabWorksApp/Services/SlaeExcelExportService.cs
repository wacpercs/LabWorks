using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using LabWorksApp.Models;

namespace LabWorksApp.Services;

/// <summary>
/// Экспорт матрицы A, вектора B и найденного вектора X в новый файл Excel (.xlsx),
/// добавление нового листа в существующий файл .xlsx и подготовка TSV для Google Таблиц.
/// </summary>
public class SlaeExcelExportService
{
    private static readonly XNamespace MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PkgRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace ContentTypesNs = "http://schemas.openxmlformats.org/package/2006/content-types";

    public void ExportToNewWorkbook(
        string xlsxPath,
        double[,] a,
        double[] b,
        SlaeEquationForm form,
        IReadOnlyList<SlaeMethodResult> results,
        string sheetName = "Решение СЛАУ")
    {
        if (File.Exists(xlsxPath))
            File.Delete(xlsxPath);

        string safeName = SanitizeSheetName(sheetName, Array.Empty<string>());
        var sheetDoc = BuildWorksheetXml(a, b, form, results);

        using var zip = ZipFile.Open(xlsxPath, ZipArchiveMode.Create);

        WriteXmlEntry(zip, "[Content_Types].xml", new XDocument(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(ContentTypesNs + "Types",
                new XElement(ContentTypesNs + "Default",
                    new XAttribute("Extension", "rels"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(ContentTypesNs + "Default",
                    new XAttribute("Extension", "xml"),
                    new XAttribute("ContentType", "application/xml")),
                new XElement(ContentTypesNs + "Override",
                    new XAttribute("PartName", "/xl/workbook.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
                new XElement(ContentTypesNs + "Override",
                    new XAttribute("PartName", "/xl/worksheets/sheet1.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")))));

        WriteXmlEntry(zip, "_rels/.rels", new XDocument(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(PkgRelNs + "Relationships",
                new XElement(PkgRelNs + "Relationship",
                    new XAttribute("Id", "rId1"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                    new XAttribute("Target", "xl/workbook.xml")))));

        WriteXmlEntry(zip, "xl/workbook.xml", new XDocument(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(MainNs + "workbook",
                new XAttribute(XNamespace.Xmlns + "r", RelNs.NamespaceName),
                new XElement(MainNs + "sheets",
                    new XElement(MainNs + "sheet",
                        new XAttribute("name", safeName),
                        new XAttribute("sheetId", "1"),
                        new XAttribute(RelNs + "id", "rId1"))))));

        WriteXmlEntry(zip, "xl/_rels/workbook.xml.rels", new XDocument(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(PkgRelNs + "Relationships",
                new XElement(PkgRelNs + "Relationship",
                    new XAttribute("Id", "rId1"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
                    new XAttribute("Target", "worksheets/sheet1.xml")))));

        WriteXmlEntry(zip, "xl/worksheets/sheet1.xml", sheetDoc);
    }

    public string AppendToNewWorksheet(
        string existingXlsxPath,
        double[,] a,
        double[] b,
        SlaeEquationForm form,
        IReadOnlyList<SlaeMethodResult> results,
        string preferredSheetName = "Решение СЛАУ")
    {
        if (!File.Exists(existingXlsxPath))
            throw new FileNotFoundException($"Файл '{existingXlsxPath}' не найден.");

        var sheetDoc = BuildWorksheetXml(a, b, form, results);

        using var zip = ZipFile.Open(existingXlsxPath, ZipArchiveMode.Update);

        var workbookEntry = zip.GetEntry("xl/workbook.xml")
            ?? throw new InvalidOperationException("Некорректный файл Excel: отсутствует xl/workbook.xml.");
        var workbookRelsEntry = zip.GetEntry("xl/_rels/workbook.xml.rels")
            ?? throw new InvalidOperationException("Некорректный файл Excel: отсутствует xl/_rels/workbook.xml.rels.");
        var contentTypesEntry = zip.GetEntry("[Content_Types].xml")
            ?? throw new InvalidOperationException("Некорректный файл Excel: отсутствует [Content_Types].xml.");

        var workbookDoc = ReadXmlEntry(workbookEntry);
        var relsDoc = ReadXmlEntry(workbookRelsEntry);
        var typesDoc = ReadXmlEntry(contentTypesEntry);

        var sheetsEl = workbookDoc.Root?.Element(MainNs + "sheets")
            ?? throw new InvalidOperationException("В workbook.xml отсутствует узел sheets.");
        var relsRoot = relsDoc.Root
            ?? throw new InvalidOperationException("В workbook.xml.rels отсутствует корневой элемент.");
        var typesRoot = typesDoc.Root
            ?? throw new InvalidOperationException("В [Content_Types].xml отсутствует корневой элемент.");

        var existingNames = sheetsEl.Elements(MainNs + "sheet")
            .Select(s => s.Attribute("name")?.Value ?? string.Empty)
            .ToList();

        int maxSheetId = sheetsEl.Elements(MainNs + "sheet")
            .Select(s => int.TryParse(s.Attribute("sheetId")?.Value, out int id) ? id : 0)
            .DefaultIfEmpty(0)
            .Max();

        int maxRidNum = relsRoot.Elements(PkgRelNs + "Relationship")
            .Select(r =>
            {
                string idVal = r.Attribute("Id")?.Value ?? "";
                return idVal.StartsWith("rId", StringComparison.OrdinalIgnoreCase) &&
                       int.TryParse(idVal[3..], out int num)
                    ? num
                    : 0;
            })
            .DefaultIfEmpty(0)
            .Max();

        int sheetFileIdx = 1;
        while (zip.GetEntry($"xl/worksheets/sheet{sheetFileIdx}.xml") != null)
        {
            sheetFileIdx++;
        }

        string safeName = SanitizeSheetName(preferredSheetName, existingNames);
        string newRid = $"rId{maxRidNum + 1}";
        string newSheetFile = $"worksheets/sheet{sheetFileIdx}.xml";
        string newEntryPath = $"xl/{newSheetFile}";

        sheetsEl.Add(new XElement(MainNs + "sheet",
            new XAttribute("name", safeName),
            new XAttribute("sheetId", (maxSheetId + 1).ToString(CultureInfo.InvariantCulture)),
            new XAttribute(RelNs + "id", newRid)));

        relsRoot.Add(new XElement(PkgRelNs + "Relationship",
            new XAttribute("Id", newRid),
            new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
            new XAttribute("Target", newSheetFile)));

        string partName = $"/{newEntryPath}";
        if (!typesRoot.Elements(ContentTypesNs + "Override").Any(o => o.Attribute("PartName")?.Value == partName))
        {
            typesRoot.Add(new XElement(ContentTypesNs + "Override",
                new XAttribute("PartName", partName),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")));
        }

        workbookEntry.Delete();
        workbookRelsEntry.Delete();
        contentTypesEntry.Delete();

        WriteXmlEntry(zip, "xl/workbook.xml", workbookDoc);
        WriteXmlEntry(zip, "xl/_rels/workbook.xml.rels", relsDoc);
        WriteXmlEntry(zip, "[Content_Types].xml", typesDoc);
        WriteXmlEntry(zip, newEntryPath, sheetDoc);

        return safeName;
    }

    public string BuildClipboardTsv(
        double[,] a,
        double[] b,
        SlaeEquationForm form,
        IReadOnlyList<SlaeMethodResult> results)
    {
        int n = b.Length;
        var sb = new StringBuilder();
        string eqText = form == SlaeEquationForm.AXPlusBEqualsZero ? "A*X + B = 0" : "A*X = B";

        sb.AppendLine($"Лабораторная работа №6 (СЛАУ)\tРазмерность N = {n}\tФорма: {eqText}");

        // Заголовок таблицы A | B | Неизвестная | Методы
        var headers = new List<string>();
        for (int j = 0; j < n; j++) headers.Add($"A[:,{j + 1}]");
        headers.Add("B");
        headers.Add("");
        headers.Add("Неизвестная");
        foreach (var r in results) headers.Add(r.MethodName);
        sb.AppendLine(string.Join("\t", headers));

        for (int i = 0; i < n; i++)
        {
            var cols = new List<string>();
            for (int j = 0; j < n; j++) cols.Add(a[i, j].ToString("G8", CultureInfo.InvariantCulture));
            cols.Add(b[i].ToString("G8", CultureInfo.InvariantCulture));
            cols.Add("");
            cols.Add($"X{i + 1}");
            foreach (var r in results)
            {
                cols.Add(r.IsSuccess && i < r.Solution.Length
                    ? r.Solution[i].ToString("G8", CultureInfo.InvariantCulture)
                    : r.ErrorMessage);
            }
            sb.AppendLine(string.Join("\t", cols));
        }

        sb.AppendLine();
        sb.AppendLine("Метод\tСтатус\tВремя\tCPU время\tdet(A)\tМакс. невязка");
        foreach (var r in results)
        {
            sb.AppendLine($"{r.MethodName}\t{r.FormattedStatus}\t{r.FormattedTime}\t{r.FormattedCpuTime}\t{r.FormattedDeterminant}\t{r.FormattedResidual}");
        }

        return sb.ToString();
    }

    private static XDocument BuildWorksheetXml(
        double[,] a,
        double[] b,
        SlaeEquationForm form,
        IReadOnlyList<SlaeMethodResult> results)
    {
        int n = b.Length;
        var rows = new List<XElement>();
        int rowIdx = 1;

        string eqText = form == SlaeEquationForm.AXPlusBEqualsZero ? "A*X + B = 0" : "A*X = B";
        rows.Add(CreateRow(rowIdx++, new object[]
        {
            "Лабораторная работа №6 — Решение СЛАУ",
            $"N = {n}",
            $"Форма: {eqText}"
        }));

        rowIdx++; // Пустая строка-отступ

        var headerCells = new List<object>();
        for (int j = 0; j < n; j++) headerCells.Add($"a_{j + 1}");
        headerCells.Add("B");
        headerCells.Add("");
        headerCells.Add("Вектор X");
        foreach (var r in results) headerCells.Add(r.MethodName);
        rows.Add(CreateRow(rowIdx++, headerCells));

        for (int i = 0; i < n; i++)
        {
            var dataCells = new List<object>();
            for (int j = 0; j < n; j++) dataCells.Add(a[i, j]);
            dataCells.Add(b[i]);
            dataCells.Add("");
            dataCells.Add($"X{i + 1}");
            foreach (var r in results)
            {
                if (r.IsSuccess && i < r.Solution.Length)
                    dataCells.Add(r.Solution[i]);
                else
                    dataCells.Add(r.ErrorMessage);
            }
            rows.Add(CreateRow(rowIdx++, dataCells));
        }

        rowIdx++; // Отступ перед метриками
        rows.Add(CreateRow(rowIdx++, new object[] { "Метод", "Статус", "Время (мс)", "CPU время (мс)", "det(A)", "Макс. невязка" }));
        foreach (var r in results)
        {
            rows.Add(CreateRow(rowIdx++, new object[]
            {
                r.MethodName,
                r.FormattedStatus,
                r.ElapsedMilliseconds,
                r.CpuMilliseconds,
                r.FormattedDeterminant,
                r.IsSuccess ? r.MaxResidual : 0.0
            }));
        }

        return new XDocument(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(MainNs + "worksheet",
                new XElement(MainNs + "sheetData", rows)));
    }

    private static XElement CreateRow(int rowNum, IReadOnlyList<object> values)
    {
        var cells = new List<XElement>(values.Count);
        for (int c = 0; c < values.Count; c++)
        {
            object val = values[c];
            string cellRef = $"{GetExcelColumnName(c)}{rowNum}";

            if (val is double d)
            {
                if (!double.IsNaN(d) && !double.IsInfinity(d))
                {
                    cells.Add(new XElement(MainNs + "c",
                        new XAttribute("r", cellRef),
                        new XElement(MainNs + "v", d.ToString("G15", CultureInfo.InvariantCulture))));
                }
                else
                {
                    cells.Add(CreateInlineTextCell(cellRef, d.ToString(CultureInfo.InvariantCulture)));
                }
            }
            else if (val is int intVal)
            {
                cells.Add(new XElement(MainNs + "c",
                    new XAttribute("r", cellRef),
                    new XElement(MainNs + "v", intVal.ToString(CultureInfo.InvariantCulture))));
            }
            else
            {
                string text = val?.ToString() ?? string.Empty;
                if (!string.IsNullOrEmpty(text))
                {
                    cells.Add(CreateInlineTextCell(cellRef, text));
                }
            }
        }

        return new XElement(MainNs + "row",
            new XAttribute("r", rowNum.ToString(CultureInfo.InvariantCulture)),
            cells);
    }

    private static XElement CreateInlineTextCell(string cellRef, string text) =>
        new(MainNs + "c",
            new XAttribute("r", cellRef),
            new XAttribute("t", "inlineStr"),
            new XElement(MainNs + "is",
                new XElement(MainNs + "t", text)));

    public static string GetExcelColumnName(int zeroBasedIndex)
    {
        int dividend = zeroBasedIndex + 1;
        var sb = new StringBuilder();
        while (dividend > 0)
        {
            int modulo = (dividend - 1) % 26;
            sb.Insert(0, (char)('A' + modulo));
            dividend = (dividend - modulo) / 26;
        }
        return sb.ToString();
    }

    private static string SanitizeSheetName(string preferred, IReadOnlyCollection<string> existing)
    {
        string cleaned = new string(preferred.Where(ch => ch is not ('\\' or '/' or '?' or '*' or '[' or ']' or ':')).ToArray()).Trim();
        if (string.IsNullOrWhiteSpace(cleaned)) cleaned = "Решение СЛАУ";
        if (cleaned.Length > 31) cleaned = cleaned[..31];

        string candidate = cleaned;
        int suffix = 2;
        while (existing.Any(n => string.Equals(n, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            string tag = $" ({suffix++})";
            int maxBase = Math.Max(1, 31 - tag.Length);
            candidate = (cleaned.Length > maxBase ? cleaned[..maxBase] : cleaned) + tag;
        }
        return candidate;
    }

    private static XDocument ReadXmlEntry(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        return XDocument.Load(stream);
    }

    private static void WriteXmlEntry(ZipArchive zip, string path, XDocument doc)
    {
        var entry = zip.CreateEntry(path);
        using var stream = entry.Open();
        doc.Save(stream);
    }
}
