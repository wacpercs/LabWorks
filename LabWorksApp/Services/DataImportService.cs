using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LabWorksApp.Services;

public class DataImportService
{
    private static readonly HttpClient HttpClient = new();

    /// <summary>
    /// Парсит массив целых чисел из файла (.xlsx, .csv, .txt).
    /// </summary>
    public int[] ImportFromFile(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Файл '{filePath}' не найден.");

        string ext = Path.GetExtension(filePath).ToLowerInvariant();

        return ext switch
        {
            ".xlsx" => ImportFromExcel(filePath),
            ".csv" or ".txt" => ImportFromDelimitedText(File.ReadAllText(filePath)),
            _ => throw new NotSupportedException($"Формат файла '{ext}' не поддерживается. Используйте .xlsx, .csv или .txt.")
        };
    }

    /// <summary>
    /// Парсит данные напрямую из файла Excel (.xlsx) без внешних зависимостей через OpenXML.
    /// </summary>
    public int[] ImportFromExcel(string xlsxPath)
    {
        var numbers = new List<int>();

        using (var zip = ZipFile.OpenRead(xlsxPath))
        {
            // Проверим наличие sharedStrings.xml
            var sharedStrings = new List<string>();
            var sstEntry = zip.GetEntry("xl/sharedStrings.xml");
            if (sstEntry != null)
            {
                using var stream = sstEntry.Open();
                var sstDoc = XDocument.Load(stream);
                XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
                foreach (var si in sstDoc.Descendants(ns + "si"))
                {
                    sharedStrings.Add(si.Value);
                }
            }

            // Читаем первый лист sheet1.xml
            var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml")
                ?? zip.Entries.FirstOrDefault(e => e.FullName.StartsWith("xl/worksheets/sheet") && e.FullName.EndsWith(".xml"));

            if (sheetEntry == null)
                throw new InvalidOperationException("В файле Excel не найден рабочий лист.");

            using (var stream = sheetEntry.Open())
            {
                var doc = XDocument.Load(stream);
                XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

                foreach (var c in doc.Descendants(ns + "c"))
                {
                    string? type = c.Attribute("t")?.Value;
                    string? val = c.Element(ns + "v")?.Value;

                    if (string.IsNullOrWhiteSpace(val)) continue;

                    string cellText = val;
                    if (type == "s" && int.TryParse(val, out int sstIdx) && sstIdx >= 0 && sstIdx < sharedStrings.Count)
                    {
                        cellText = sharedStrings[sstIdx];
                    }

                    if (TryParseInt(cellText, out int parsedNum))
                    {
                        numbers.Add(parsedNum);
                    }
                }
            }
        }

        if (numbers.Count == 0)
            throw new InvalidOperationException("В файле Excel не найдено числовых значений для формирования массива.");

        return numbers.ToArray();
    }

    /// <summary>
    /// Загружает данные из Google Таблицы по URL публичного доступа.
    /// </summary>
    public async Task<int[]> ImportFromGoogleSheetsAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("Ссылка на Google Таблицу не может быть пустой.");

        string exportUrl = url.Trim();

        // Если передана стандартная ссылка вида https://docs.google.com/spreadsheets/d/{KEY}/edit...
        var match = Regex.Match(exportUrl, @"/spreadsheets/d/([a-zA-Z0-9-_]+)");
        if (match.Success)
        {
            string sheetId = match.Groups[1].Value;
            exportUrl = $"https://docs.google.com/spreadsheets/d/{sheetId}/export?format=csv";
        }
        else if (!exportUrl.Contains("format=csv", StringComparison.OrdinalIgnoreCase))
        {
            exportUrl = exportUrl.Contains('?') ? $"{exportUrl}&format=csv" : $"{exportUrl}?format=csv";
        }

        try
        {
            using var response = await HttpClient.GetAsync(exportUrl);
            response.EnsureSuccessStatusCode();
            string csvContent = await response.Content.ReadAsStringAsync();

            int[] numbers = ImportFromDelimitedText(csvContent);
            if (numbers.Length == 0)
                throw new InvalidOperationException("В загруженной Google Таблице не найдено числовых данных.");

            return numbers;
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"Ошибка загрузки Google Таблицы: {ex.Message}. Убедитесь, что таблица доступна по ссылке (доступ открыт для всех, у кого есть ссылка).", ex);
        }
    }

    /// <summary>
    /// Парсит числа из разделительного текста (CSV, TSV, пробелы, запятые, точки с запятой, переносы строк).
    /// </summary>
    public int[] ImportFromDelimitedText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Array.Empty<int>();

        var tokens = text.Split(new[] { ',', ';', '\t', '\r', '\n', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var result = new List<int>();

        foreach (var token in tokens)
        {
            if (TryParseInt(token, out int val))
            {
                result.Add(val);
            }
        }

        return result.ToArray();
    }

    private static bool TryParseInt(string? s, out int val)
    {
        val = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;

        s = s.Trim().Trim('"', '\'');
        if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
            return true;

        if (double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double dVal))
        {
            val = (int)Math.Round(dVal);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Парсит пары вещественных координат (X, Y) из файла (.xlsx, .csv, .txt).
    /// </summary>
    public List<(double X, double Y)> ImportPointsFromFile(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Файл '{filePath}' не найден.");

        string ext = Path.GetExtension(filePath).ToLowerInvariant();

        return ext switch
        {
            ".xlsx" => ImportPointsFromExcel(filePath),
            ".csv" or ".txt" => ImportPointsFromDelimitedText(File.ReadAllText(filePath)),
            _ => throw new NotSupportedException($"Формат файла '{ext}' не поддерживается. Используйте .xlsx, .csv или .txt.")
        };
    }

    /// <summary>
    /// Парсит пары координат (X, Y) построчно из Excel (.xlsx).
    /// </summary>
    public List<(double X, double Y)> ImportPointsFromExcel(string xlsxPath)
    {
        var points = new List<(double X, double Y)>();

        using (var zip = ZipFile.OpenRead(xlsxPath))
        {
            var sharedStrings = new List<string>();
            var sstEntry = zip.GetEntry("xl/sharedStrings.xml");
            if (sstEntry != null)
            {
                using var stream = sstEntry.Open();
                var sstDoc = XDocument.Load(stream);
                XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
                foreach (var si in sstDoc.Descendants(ns + "si"))
                {
                    sharedStrings.Add(si.Value);
                }
            }

            var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml")
                ?? zip.Entries.FirstOrDefault(e => e.FullName.StartsWith("xl/worksheets/sheet") && e.FullName.EndsWith(".xml"));

            if (sheetEntry == null)
                throw new InvalidOperationException("В файле Excel не найден рабочий лист.");

            using (var stream = sheetEntry.Open())
            {
                var doc = XDocument.Load(stream);
                XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

                foreach (var row in doc.Descendants(ns + "row"))
                {
                    var rowNums = new List<double>();
                    foreach (var c in row.Elements(ns + "c"))
                    {
                        string? type = c.Attribute("t")?.Value;
                        string? cellText = null;

                        if (type == "inlineStr")
                        {
                            cellText = c.Element(ns + "is")?.Value;
                        }
                        else
                        {
                            string? val = c.Element(ns + "v")?.Value;
                            if (string.IsNullOrWhiteSpace(val)) continue;

                            cellText = val;
                            if (type == "s" && int.TryParse(val, out int sstIdx) && sstIdx >= 0 && sstIdx < sharedStrings.Count)
                            {
                                cellText = sharedStrings[sstIdx];
                            }
                        }

                        if (TryParseDouble(cellText, out double parsed))
                        {
                            rowNums.Add(parsed);
                        }
                    }

                    if (rowNums.Count >= 2)
                    {
                        points.Add((rowNums[0], rowNums[1]));
                    }
                }
            }
        }

        if (points.Count == 0)
            throw new InvalidOperationException("В файле Excel не найдено строк с парами числовых координат (X, Y).");

        return points;
    }

    /// <summary>
    /// Загружает пары координат (X, Y) из Google Таблицы по публичной ссылке.
    /// </summary>
    public async Task<List<(double X, double Y)>> ImportPointsFromGoogleSheetsAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("Ссылка на Google Таблицу не может быть пустой.");

        string exportUrl = url.Trim();

        var match = Regex.Match(exportUrl, @"/spreadsheets/d/([a-zA-Z0-9-_]+)");
        if (match.Success)
        {
            string sheetId = match.Groups[1].Value;
            exportUrl = $"https://docs.google.com/spreadsheets/d/{sheetId}/export?format=csv";
        }
        else if (!exportUrl.Contains("format=csv", StringComparison.OrdinalIgnoreCase))
        {
            exportUrl = exportUrl.Contains('?') ? $"{exportUrl}&format=csv" : $"{exportUrl}?format=csv";
        }

        try
        {
            using var response = await HttpClient.GetAsync(exportUrl);
            response.EnsureSuccessStatusCode();
            string csvContent = await response.Content.ReadAsStringAsync();

            var points = ImportPointsFromDelimitedText(csvContent);
            if (points.Count == 0)
                throw new InvalidOperationException("В Google Таблице не найдено строк с парами чисел (X, Y).");

            return points;
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"Ошибка загрузки Google Таблицы: {ex.Message}. Убедитесь, что доступ открыт по ссылке.", ex);
        }
    }

    /// <summary>
    /// Парсит пары вещественных чисел (X, Y) из построчного текста (CSV, TSV, буфер обмена Excel/Google Таблиц).
    /// </summary>
    public List<(double X, double Y)> ImportPointsFromDelimitedText(string text)
    {
        var result = new List<(double X, double Y)>();
        if (string.IsNullOrWhiteSpace(text))
            return result;

        var lines = text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries);
        var validLines = lines.Where(l => !string.IsNullOrWhiteSpace(l)).ToList();

        if (validLines.Count == 1)
        {
            var singleLineTokens = SplitPointLine(validLines[0]);
            var flatNums = new List<double>();
            foreach (var t in singleLineTokens)
            {
                if (TryParseDouble(t, out double d))
                    flatNums.Add(d);
            }

            if (flatNums.Count >= 2)
            {
                for (int i = 0; i + 1 < flatNums.Count; i += 2)
                {
                    result.Add((flatNums[i], flatNums[i + 1]));
                }
            }
            return result;
        }

        foreach (var line in validLines)
        {
            var tokens = SplitPointLine(line);
            var rowNums = new List<double>();

            foreach (var token in tokens)
            {
                if (TryParseDouble(token, out double val))
                {
                    rowNums.Add(val);
                }
            }

            if (rowNums.Count >= 2)
            {
                result.Add((rowNums[0], rowNums[1]));
            }
        }

        return result;
    }

    private static string[] SplitPointLine(string line)
    {
        if (line.Contains(';'))
            return line.Split(';', StringSplitOptions.RemoveEmptyEntries);

        if (line.Contains('\t'))
            return line.Split('\t', StringSplitOptions.RemoveEmptyEntries);

        if (line.Contains('"'))
        {
            var matches = Regex.Matches(line, "(?<=^|,)\\s*(?:\"([^\"]*)\"|([^,]*))");
            var fields = new List<string>();
            foreach (Match m in matches)
            {
                string v = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                if (!string.IsNullOrWhiteSpace(v))
                    fields.Add(v);
            }
            if (fields.Count >= 2)
                return fields.ToArray();
        }

        if (line.Contains(','))
        {
            // Проверяем, не являются ли запятые десятичным разделителем при пробеле между столбцами (например: "1,5 2,3")
            var spaceParts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (spaceParts.Length >= 2 && spaceParts.All(p => TryParseDouble(p, out _)))
                return spaceParts;

            return line.Split(',', StringSplitOptions.RemoveEmptyEntries);
        }

        return line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private static bool TryParseDouble(string? s, out double val)
    {
        val = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;

        string normalized = s.Trim().Trim('"', '\'').Replace('\u00A0', ' ').Replace(" ", "").Replace(',', '.');
        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out val)
               && !double.IsNaN(val) && !double.IsInfinity(val);
    }

    /// <summary>
    /// Парсит расширенную матрицу СЛАУ [A | B] (N строк по N+1 чисел, 2 <= N <= 50) из файла (.xlsx, .csv, .txt).
    /// </summary>
    public (double[,] A, double[] B) ImportSlaeFromFile(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Файл '{filePath}' не найден.");

        string ext = Path.GetExtension(filePath).ToLowerInvariant();

        return ext switch
        {
            ".xlsx" => ImportSlaeFromExcel(filePath),
            ".csv" or ".txt" => ImportSlaeFromDelimitedText(File.ReadAllText(filePath)),
            _ => throw new NotSupportedException($"Формат файла '{ext}' не поддерживается. Используйте .xlsx, .csv или .txt.")
        };
    }

    /// <summary>
    /// Парсит расширенную матрицу СЛАУ [A | B] построчно с первого листа книги Excel (.xlsx).
    /// </summary>
    public (double[,] A, double[] B) ImportSlaeFromExcel(string xlsxPath)
    {
        var numericRows = new List<List<double>>();

        using (var zip = ZipFile.OpenRead(xlsxPath))
        {
            var sharedStrings = new List<string>();
            var sstEntry = zip.GetEntry("xl/sharedStrings.xml");
            if (sstEntry != null)
            {
                using var stream = sstEntry.Open();
                var sstDoc = XDocument.Load(stream);
                XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
                foreach (var si in sstDoc.Descendants(ns + "si"))
                {
                    sharedStrings.Add(si.Value);
                }
            }

            var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml")
                ?? zip.Entries.FirstOrDefault(e => e.FullName.StartsWith("xl/worksheets/sheet") && e.FullName.EndsWith(".xml"));

            if (sheetEntry == null)
                throw new InvalidOperationException("В файле Excel не найден рабочий лист.");

            using var sheetStream = sheetEntry.Open();
            var doc = XDocument.Load(sheetStream);
            XNamespace mainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

            foreach (var row in doc.Descendants(mainNs + "row"))
            {
                var rowNums = new List<double>();
                foreach (var c in row.Elements(mainNs + "c"))
                {
                    string? type = c.Attribute("t")?.Value;
                    string? cellText = null;

                    if (type == "inlineStr")
                    {
                        cellText = c.Element(mainNs + "is")?.Value;
                    }
                    else
                    {
                        string? val = c.Element(mainNs + "v")?.Value;
                        if (string.IsNullOrWhiteSpace(val)) continue;

                        cellText = val;
                        if (type == "s" && int.TryParse(val, out int sstIdx) && sstIdx >= 0 && sstIdx < sharedStrings.Count)
                        {
                            cellText = sharedStrings[sstIdx];
                        }
                    }

                    if (TryParseDouble(cellText, out double parsed))
                    {
                        rowNums.Add(parsed);
                    }
                }

                if (rowNums.Count >= 3)
                {
                    numericRows.Add(rowNums);
                }
            }
        }

        return BuildSlaeFromRows(numericRows);
    }

    /// <summary>
    /// Загружает расширенную матрицу СЛАУ [A | B] из Google Таблицы по ссылке.
    /// </summary>
    public async Task<(double[,] A, double[] B)> ImportSlaeFromGoogleSheetsAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("Ссылка на Google Таблицу не может быть пустой.");

        string exportUrl = url.Trim();
        var match = Regex.Match(exportUrl, @"/spreadsheets/d/([a-zA-Z0-9-_]+)");
        if (match.Success)
        {
            string sheetId = match.Groups[1].Value;
            exportUrl = $"https://docs.google.com/spreadsheets/d/{sheetId}/export?format=csv";
        }
        else if (!exportUrl.Contains("format=csv", StringComparison.OrdinalIgnoreCase))
        {
            exportUrl = exportUrl.Contains('?') ? $"{exportUrl}&format=csv" : $"{exportUrl}?format=csv";
        }

        try
        {
            using var response = await HttpClient.GetAsync(exportUrl);
            response.EnsureSuccessStatusCode();
            string csvContent = await response.Content.ReadAsStringAsync();
            return ImportSlaeFromDelimitedText(csvContent);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"Ошибка загрузки Google Таблицы: {ex.Message}. Убедитесь, что доступ открыт по ссылке.", ex);
        }
    }

    /// <summary>
    /// Парсит расширенную матрицу СЛАУ [A | B] из текста (CSV, TSV, пробелы).
    /// </summary>
    public (double[,] A, double[] B) ImportSlaeFromDelimitedText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("Входной текст пуст.");

        var lines = text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries);
        var numericRows = new List<List<double>>();

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var tokens = SplitPointLine(line);
            var rowNums = new List<double>();
            foreach (var token in tokens)
            {
                if (TryParseDouble(token, out double val))
                {
                    rowNums.Add(val);
                }
            }

            if (rowNums.Count >= 3)
            {
                numericRows.Add(rowNums);
            }
        }

        return BuildSlaeFromRows(numericRows);
    }

    private static (double[,] A, double[] B) BuildSlaeFromRows(List<List<double>> numericRows)
    {
        if (numericRows.Count < 2 || numericRows.Count > 50)
        {
            throw new InvalidOperationException(
                $"Число строк матрицы N должно быть от 2 до 50 (найдено числовых строк: {numericRows.Count}). Каждая строка должна содержать N коэффициентов матрицы A и свободный член B.");
        }

        int n = numericRows.Count;
        var a = new double[n, n];
        var b = new double[n];

        for (int i = 0; i < n; i++)
        {
            if (numericRows[i].Count < n + 1)
            {
                throw new InvalidOperationException(
                    $"В строке {i + 1} найдено {numericRows[i].Count} чисел, а для матрицы {n}x{n} + вектор B требуется не менее {n + 1} чисел.");
            }

            for (int j = 0; j < n; j++)
            {
                a[i, j] = numericRows[i][j];
            }
            b[i] = numericRows[i][n];
        }

        return (a, b);
    }
}
