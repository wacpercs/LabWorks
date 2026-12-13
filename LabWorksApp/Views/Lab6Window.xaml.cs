using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;
using LabWorksApp.Models;
using LabWorksApp.Services;
using LabWorksApp.Services.Mathematics;

namespace LabWorksApp.Views;

public partial class Lab6Window : Window
{
    private readonly SlaeSolverService _solver = new();
    private readonly MatrixGeneratorService _generator = new();
    private readonly DataImportService _importService = new();
    private readonly SlaeExcelExportService _exportService = new();

    private DataTable _matrixTable = new();
    private readonly List<SlaeMethodResult> _results = new();
    private int _currentN = 3;
    private bool _isCalculating;

    public Lab6Window()
    {
        InitializeComponent();
        Loaded += (_, _) => LoadExample3x3();
    }

    private SlaeEquationForm GetSelectedForm() =>
        RadioFormAxPlusB.IsChecked == true
            ? SlaeEquationForm.AXPlusBEqualsZero
            : SlaeEquationForm.AXEqualsB;

    private static bool TryParseReal(string? raw, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        string normalized = raw.Trim().Replace(',', '.');
        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
               && !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private void RebuildMatrixTable(int n, double[,]? a = null, double[]? b = null)
    {
        _currentN = n;
        TxtDimensionN.Text = n.ToString(CultureInfo.InvariantCulture);

        var dt = new DataTable();
        var indexCol = new DataColumn("№", typeof(int)) { ReadOnly = true };
        dt.Columns.Add(indexCol);

        for (int j = 0; j < n; j++)
        {
            dt.Columns.Add($"x{j + 1}", typeof(string));
        }
        dt.Columns.Add("B", typeof(string));

        for (int i = 0; i < n; i++)
        {
            var row = dt.NewRow();
            row["№"] = i + 1;

            for (int j = 0; j < n; j++)
            {
                double val = a != null ? a[i, j] : (i == j ? 1.0 : 0.0);
                row[j + 1] = FormatMatrixNumber(val);
            }

            double bVal = b != null ? b[i] : 0.0;
            row[n + 1] = FormatMatrixNumber(bVal);
            dt.Rows.Add(row);
        }

        _matrixTable = dt;
        GridMatrix.ItemsSource = null;
        GridMatrix.ItemsSource = _matrixTable.DefaultView;

        UpdateMatrixMetaLabel();
        ClearResultsDisplay();
    }

    private static string FormatMatrixNumber(double val)
    {
        if (Math.Abs(val) < 1e-12) return "0";
        return val.ToString("G8", CultureInfo.InvariantCulture);
    }

    private void UpdateMatrixMetaLabel()
    {
        string formLabel = GetSelectedForm() == SlaeEquationForm.AXPlusBEqualsZero
            ? "A·X + B = 0"
            : "A·X = B";
        TxtMatrixMeta.Text = $"Размер: {_currentN} × {_currentN} | Форма: {formLabel}";
    }

    private void ClearResultsDisplay()
    {
        _results.Clear();
        GridMethodStats.ItemsSource = null;
        GridSolutionX.ItemsSource = null;
        TxtTotalTiming.Text = "Время расчёта: — | CPU: —";
        TxtEndpointsSummary.Text = "—";
        TxtSolutionCount.Text = "Переменных: 0";
    }

    private bool TryExtractSystemFromGrid(out double[,] a, out double[] b)
    {
        GridMatrix.CommitEdit(DataGridEditingUnit.Cell, true);
        GridMatrix.CommitEdit(DataGridEditingUnit.Row, true);

        int n = _currentN;
        a = new double[n, n];
        b = new double[n];

        if (_matrixTable.Rows.Count != n || _matrixTable.Columns.Count != n + 2)
        {
            MessageBox.Show("Таблица матрицы повреждена. Задайте размерность N заново.", "Ошибка структуры", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        for (int i = 0; i < n; i++)
        {
            var row = _matrixTable.Rows[i];
            for (int j = 0; j < n; j++)
            {
                string? rawA = row[j + 1]?.ToString();
                if (!TryParseReal(rawA, out double aVal))
                {
                    MessageBox.Show($"Некорректное число в матрице A (строка {i + 1}, столбец x{j + 1}): «{rawA}».", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
                a[i, j] = aVal;
            }

            string? rawB = row[n + 1]?.ToString();
            if (!TryParseReal(rawB, out double bVal))
            {
                MessageBox.Show($"Некорректное число в векторе B (строка {i + 1}): «{rawB}».", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            b[i] = bVal;
        }

        return true;
    }

    private void BtnApplySize_Click(object sender, RoutedEventArgs e)
    {
        if (_isCalculating) return;

        if (!int.TryParse(TxtDimensionN.Text.Trim(), out int n) ||
            n < SlaeSolverService.MinDimension || n > SlaeSolverService.MaxDimension)
        {
            MessageBox.Show($"Размерность квадратной матрицы N должна быть целым числом от {SlaeSolverService.MinDimension} до {SlaeSolverService.MaxDimension}.", "Некорректный размер", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // Сохраним старые коэффициенты на пересечении размеров
        var newA = new double[n, n];
        var newB = new double[n];
        int copyN = Math.Min(_currentN, _matrixTable.Rows.Count);
        int limit = Math.Min(n, copyN);

        for (int i = 0; i < n; i++)
        {
            if (i < limit && _matrixTable.Columns.Count >= copyN + 2)
            {
                for (int j = 0; j < n; j++)
                {
                    if (j < limit && TryParseReal(_matrixTable.Rows[i][j + 1]?.ToString(), out double v))
                        newA[i, j] = v;
                    else
                        newA[i, j] = (i == j) ? 1.0 : 0.0;
                }

                if (TryParseReal(_matrixTable.Rows[i][copyN + 1]?.ToString(), out double bv))
                    newB[i] = bv;
            }
            else
            {
                newA[i, i] = 1.0;
            }
        }

        RebuildMatrixTable(n, newA, newB);
        StatusMessage.Text = $"Установлена размерность матрицы {n}×{n}. Заполните коэффициенты или нажмите «Сгенерировать».";
    }

    private void BtnGenerate_Click(object sender, RoutedEventArgs e)
    {
        if (_isCalculating) return;

        if (!int.TryParse(TxtDimensionN.Text.Trim(), out int n) ||
            n < SlaeSolverService.MinDimension || n > SlaeSolverService.MaxDimension)
        {
            MessageBox.Show($"Размерность квадратной матрицы N должна быть от {SlaeSolverService.MinDimension} до {SlaeSolverService.MaxDimension}.", "Некорректный размер", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!TryParseReal(TxtGenMin.Text, out double minVal) || !TryParseReal(TxtGenMax.Text, out double maxVal))
        {
            MessageBox.Show("Границы диапазона («от» и «до») должны быть корректными вещественными числами.", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            bool integersOnly = ChkIntegersOnly.IsChecked == true;
            var (a, b) = _generator.Generate(n, minVal, maxVal, integersOnly);

            TxtGenMin.Text = Math.Min(minVal, maxVal).ToString("G6", CultureInfo.InvariantCulture);
            TxtGenMax.Text = Math.Max(minVal, maxVal).ToString("G6", CultureInfo.InvariantCulture);

            RebuildMatrixTable(n, a, b);
            StatusMessage.Text = $"Сгенерирована невырожденная система {n}×{n} со значениями в [{TxtGenMin.Text}; {TxtGenMax.Text}].";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка генерации: {ex.Message}", "Генерация матрицы", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void BtnCalculate_Click(object sender, RoutedEventArgs e)
    {
        if (_isCalculating) return;

        if (!TryExtractSystemFromGrid(out double[,] a, out double[] b))
            return;

        var selectedMethods = new List<SlaeMethodType>();
        if (ChkGauss.IsChecked == true) selectedMethods.Add(SlaeMethodType.Gauss);
        if (ChkGaussJordan.IsChecked == true) selectedMethods.Add(SlaeMethodType.GaussJordan);
        if (ChkCramer.IsChecked == true) selectedMethods.Add(SlaeMethodType.Cramer);

        if (selectedMethods.Count == 0)
        {
            MessageBox.Show("Выберите хотя бы один метод решения СЛАУ с помощью CheckBox.", "Методы не выбраны", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var form = GetSelectedForm();
        SetCalculatingState(true);
        ClearResultsDisplay();
        StatusMessage.Text = $"Выполняется последовательный асинхронный расчёт СЛАУ {_currentN}×{_currentN}...";

        try
        {
            var collected = new List<SlaeMethodResult>();

            // Запускаем методы асинхронно, но строго по очереди (без конкуренции за CPU и без параллельного счётчика)
            foreach (var method in selectedMethods)
            {
                var res = await _solver.SolveAsync(a, b, method, form);
                collected.Add(res);
            }

            _results.AddRange(collected);
            DisplaySolutionResults();

            int okCount = _results.Count(r => r.IsSuccess);
            StatusMessage.Text = okCount > 0
                ? $"Расчёт СЛАУ {_currentN}×{_currentN} завершён ({okCount} из {_results.Count} успешно)."
                : "Матрица вырождена (det(A) = 0) — единственное решение не найдено.";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка при решении СЛАУ:\n{ex.Message}", "Ошибка расчёта", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusMessage.Text = "Ошибка вычисления СЛАУ.";
        }
        finally
        {
            SetCalculatingState(false);
        }
    }

    private void DisplaySolutionResults()
    {
        GridMethodStats.ItemsSource = null;
        GridMethodStats.ItemsSource = _results;

        double totalWallMs = _results.Sum(r => r.ElapsedMilliseconds);
        double totalCpuMs = _results.Sum(r => r.CpuMilliseconds);

        string wallStr = totalWallMs < 1.0 ? $"{totalWallMs * 1000.0:F1} мкс" : $"{totalWallMs:F3} мс";
        string cpuStr = totalCpuMs <= 0.0
            ? "< 0.001 мс"
            : totalCpuMs < 1.0 ? $"{totalCpuMs * 1000.0:F1} мкс" : $"{totalCpuMs:F3} мс";
        TxtTotalTiming.Text = $"Время всего: {wallStr} | CPU: {cpuStr}";

        var firstOk = _results.FirstOrDefault(r => r.IsSuccess);
        if (firstOk != null)
        {
            TxtEndpointsSummary.Text = firstOk.EndpointsSummary;
        }
        else
        {
            var errMsg = _results.FirstOrDefault()?.ErrorMessage ?? "Решение не найдено";
            TxtEndpointsSummary.Text = errMsg;
        }

        // Формирование таблицы X1 .. Xn для всех выбранных методов
        var gaussRes = _results.FirstOrDefault(r => r.MethodType == SlaeMethodType.Gauss && r.IsSuccess);
        var jordanRes = _results.FirstOrDefault(r => r.MethodType == SlaeMethodType.GaussJordan && r.IsSuccess);
        var cramerRes = _results.FirstOrDefault(r => r.MethodType == SlaeMethodType.Cramer && r.IsSuccess);

        var rows = new List<SlaeSolutionRow>(_currentN);
        for (int i = 0; i < _currentN; i++)
        {
            rows.Add(new SlaeSolutionRow
            {
                Index = i + 1,
                UnknownName = $"X{i + 1} =",
                GaussValue = gaussRes != null && i < gaussRes.Solution.Length ? gaussRes.Solution[i].ToString("F6") : "—",
                GaussJordanValue = jordanRes != null && i < jordanRes.Solution.Length ? jordanRes.Solution[i].ToString("F6") : "—",
                CramerValue = cramerRes != null && i < cramerRes.Solution.Length ? cramerRes.Solution[i].ToString("F6") : "—"
            });
        }

        GridSolutionX.ItemsSource = rows;
        TxtSolutionCount.Text = $"Переменных: {_currentN}";
    }

    private void SetCalculatingState(bool busy)
    {
        _isCalculating = busy;
        BtnCalculate.IsEnabled = !busy;
        BtnGenerate.IsEnabled = !busy;
        BtnApplySize.IsEnabled = !busy;
        BtnClear.IsEnabled = !busy;
        MainMenuStrip.IsEnabled = !busy;
        Cursor = busy ? System.Windows.Input.Cursors.Wait : System.Windows.Input.Cursors.Arrow;
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        if (_isCalculating) return;
        GridMatrix.CancelEdit(DataGridEditingUnit.Row);
        RebuildMatrixTable(_currentN, null, null);
        StatusMessage.Text = $"Матрица {_currentN}×{_currentN} сброшена.";
    }

    private void RadioForm_Click(object sender, RoutedEventArgs e)
    {
        UpdateMatrixMetaLabel();
        if (_results.Count > 0 && !_isCalculating)
        {
            BtnCalculate_Click(this, new RoutedEventArgs());
        }
    }

    private void ChkAll_Click(object sender, RoutedEventArgs e)
    {
        bool check = ChkAll.IsChecked == true;
        ChkGauss.IsChecked = check;
        ChkGaussJordan.IsChecked = check;
        ChkCramer.IsChecked = check;
    }

    private void ChkMethod_Click(object sender, RoutedEventArgs e)
    {
        ChkAll.IsChecked = ChkGauss.IsChecked == true &&
                           ChkGaussJordan.IsChecked == true &&
                           ChkCramer.IsChecked == true;
    }

    private void GridMatrix_AutoGeneratingColumn(object? sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        if (e.Column is not DataGridTextColumn col) return;

        if (e.PropertyName == "№")
        {
            col.IsReadOnly = true;
            col.Width = new DataGridLength(42);
            col.Header = "№";
        }
        else if (e.PropertyName == "B")
        {
            col.Width = new DataGridLength(78);
            col.Header = "B (своб.)";

            if (Application.Current.TryFindResource(typeof(DataGridColumnHeader)) is Style baseHeaderStyle)
            {
                var bHeaderStyle = new Style(typeof(DataGridColumnHeader), baseHeaderStyle);
                bHeaderStyle.Setters.Add(new Setter(BackgroundProperty, new SolidColorBrush(Color.FromRgb(23, 37, 84))));
                bHeaderStyle.Setters.Add(new Setter(ForegroundProperty, new SolidColorBrush(Color.FromRgb(56, 189, 248))));
                col.HeaderStyle = bHeaderStyle;
            }

            var baseCellStyle = Application.Current.TryFindResource(typeof(DataGridCell)) as Style;
            col.CellStyle = new Style(typeof(DataGridCell), baseCellStyle)
            {
                Setters =
                {
                    new Setter(ForegroundProperty, new SolidColorBrush(Color.FromRgb(125, 211, 252))),
                    new Setter(FontWeightProperty, FontWeights.Bold)
                }
            };
        }
        else
        {
            col.Width = new DataGridLength(62);
        }
    }

    private void GridMatrix_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit) return;

        string? header = e.Column.Header?.ToString();
        if (header == "№") return;

        if (e.EditingElement is TextBox tb)
        {
            if (!TryParseReal(tb.Text, out double parsed))
            {
                e.Cancel = true;
                MessageBox.Show($"Ячейка «{header}» должна содержать корректное вещественное число (например, 3.5 или -2,1).", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            tb.Text = FormatMatrixNumber(parsed);
            if (_results.Count > 0)
            {
                ClearResultsDisplay();
            }
        }
    }

    private void LoadExample3x3()
    {
        // Для формы A*X + B = 0: X = [2, -1, 3] => A*X = [2 - 1 + 3 = 4; 4 + 2 - 3 = 3; -2 - 1 + 6 = 3], значит B = [-4, -3, -3]
        RadioFormAxPlusB.IsChecked = true;
        var a = new double[,]
        {
            { 1, 1, 1 },
            { 2, -2, -1 },
            { -1, 1, 2 }
        };
        var b = new double[] { -4, -3, -3 };
        RebuildMatrixTable(3, a, b);
        BtnCalculate_Click(this, new RoutedEventArgs());
    }

    private void MenuExample3x3_Click(object sender, RoutedEventArgs e) => LoadExample3x3();

    private void MenuExample4x4_Click(object sender, RoutedEventArgs e)
    {
        // С нулями на диагонали (проверка перестановки строк)
        var a = new double[,]
        {
            { 0, 2, 1, -1 },
            { 3, 0, -1, 2 },
            { 1, 1, 0, 1 },
            { 2, -1, 3, 0 }
        };
        var b = new double[] { -5, -1, -4, -3 };
        RebuildMatrixTable(4, a, b);
        BtnCalculate_Click(this, new RoutedEventArgs());
    }

    private void MenuExample10x10_Click(object sender, RoutedEventArgs e)
    {
        var (a, b) = _generator.Generate(10, -25, 25, integersOnly: true);
        RebuildMatrixTable(10, a, b);
        BtnCalculate_Click(this, new RoutedEventArgs());
    }

    private void MenuExampleSingular_Click(object sender, RoutedEventArgs e)
    {
        var a = new double[,]
        {
            { 1, 2, 3 },
            { 2, 4, 6 },
            { 1, 1, 1 }
        };
        var b = new double[] { -6, -12, -3 };
        RebuildMatrixTable(3, a, b);
        BtnCalculate_Click(this, new RoutedEventArgs());
    }

    private void MenuLoadExcel_Click(object sender, RoutedEventArgs e)
    {
        var ofd = new OpenFileDialog
        {
            Title = "Выберите файл Excel или CSV с расширенной матрицей [A | B]",
            Filter = "Файлы данных (*.xlsx;*.csv;*.txt)|*.xlsx;*.csv;*.txt|Книги Excel (*.xlsx)|*.xlsx|Текстовые файлы (*.csv;*.txt)|*.csv;*.txt|Все файлы (*.*)|*.*"
        };

        if (ofd.ShowDialog() == true)
        {
            try
            {
                var (a, b) = _importService.ImportSlaeFromFile(ofd.FileName);
                RebuildMatrixTable(b.Length, a, b);
                BtnCalculate_Click(this, new RoutedEventArgs());
                MessageBox.Show($"Загружена система {b.Length}×{b.Length} из файла {ofd.SafeFileName}.", "Импорт завершён", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка импорта: {ex.Message}", "Ошибка импорта", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void MenuLoadGoogleSheets_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new GoogleSheetsImportDialog(GoogleImportMode.SlaeMatrix) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.ResultSlae.HasValue)
        {
            var (a, b) = dlg.ResultSlae.Value;
            RebuildMatrixTable(b.Length, a, b);
            BtnCalculate_Click(this, new RoutedEventArgs());
            MessageBox.Show($"Загружена система {b.Length}×{b.Length} из Google Таблиц.", "Импорт завершён", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void MenuPasteClipboard_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string text = Clipboard.GetText();
            if (string.IsNullOrWhiteSpace(text))
            {
                MessageBox.Show("Буфер обмена пуст.", "Вставка", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var (a, b) = _importService.ImportSlaeFromDelimitedText(text);
            RebuildMatrixTable(b.Length, a, b);
            BtnCalculate_Click(this, new RoutedEventArgs());
            MessageBox.Show($"Вставлена система {b.Length}×{b.Length} из буфера обмена.", "Вставка завершена", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка вставки: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MenuExportNewExcel_Click(object sender, RoutedEventArgs e)
    {
        if (!TryPrepareExportData(out double[,] a, out double[] b))
            return;

        var sfd = new SaveFileDialog
        {
            Title = "Экспорт A, B и X в новый файл Excel",
            Filter = "Книга Excel (*.xlsx)|*.xlsx",
            FileName = $"slae_{b.Length}x{b.Length}_solution.xlsx"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                _exportService.ExportToNewWorkbook(sfd.FileName, a, b, GetSelectedForm(), _results);
                MessageBox.Show($"Матрица A и векторы B, X сохранены в новый файл Excel:\n{sfd.FileName}", "Экспорт завершён", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка при экспорте Excel: {ex.Message}", "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void MenuExportAppendSheet_Click(object sender, RoutedEventArgs e)
    {
        if (!TryPrepareExportData(out double[,] a, out double[] b))
            return;

        var ofd = new OpenFileDialog
        {
            Title = "Выберите существующий файл Excel (.xlsx) для добавления нового листа",
            Filter = "Книга Excel (*.xlsx)|*.xlsx"
        };

        if (ofd.ShowDialog() == true)
        {
            try
            {
                string sheetName = _exportService.AppendToNewWorksheet(ofd.FileName, a, b, GetSelectedForm(), _results, $"СЛАУ {b.Length}x{b.Length}");
                MessageBox.Show($"Матрица A и векторы B, X успешно добавлены на новый лист «{sheetName}» в файле:\n{ofd.FileName}", "Новый лист добавлен", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Не удалось добавить лист в файл Excel: {ex.Message}", "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void MenuExportGoogleSheets_Click(object sender, RoutedEventArgs e)
    {
        if (!TryPrepareExportData(out double[,] a, out double[] b))
            return;

        try
        {
            string tsv = _exportService.BuildClipboardTsv(a, b, GetSelectedForm(), _results);
            Clipboard.SetText(tsv);

            var answer = MessageBox.Show(
                "Таблица с матрицей A, векторами B, X и временем скопирована в буфер обмена (формат TSV).\n\nОткрыть новую Google Таблицу в браузере (https://sheets.new), чтобы сразу вставить данные клавишами Ctrl+V?",
                "Экспорт в Google Таблицы",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (answer == MessageBoxResult.Yes)
            {
                Process.Start(new ProcessStartInfo("https://sheets.new") { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка подготовки данных: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private bool TryPrepareExportData(out double[,] a, out double[] b)
    {
        a = new double[0, 0];
        b = Array.Empty<double>();

        if (_results.Count == 0)
        {
            MessageBox.Show("Сначала выполните расчёт решения СЛАУ («Рассчитать»), чтобы экспортировать A, B и найденный вектор X.", "Нет результатов", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        return TryExtractSystemFromGrid(out a, out b);
    }

    private void MenuHelpTask_Click(object sender, RoutedEventArgs e)
    {
        string task =
            "ЗАДАНИЕ К ЛАБОРАТОРНОЙ РАБОТЕ №6:\n\n" +
            "Для СЛАУ вида A·X + B = 0 (а также классической A·X = B) реализовать методы нахождения вектора X:\n" +
            "  • метод Гаусса;\n" +
            "  • метод Жордана — Гаусса;\n" +
            "  • метод Крамера.\n\n" +
            "ТРЕБОВАНИЯ:\n" +
            "  1. Ввод квадратной матрицы A размером N×N (2 <= N <= 50) и вектора B через DataGrid.\n" +
            "  2. Случайная генерация коэффициентов, загрузка из Excel и Google Таблиц.\n" +
            "  3. Выбор одного или нескольких методов через CheckBox.\n" +
            "  4. Последовательная асинхронная работа с выводом X1 .. Xn, точного и процессорного времени (без параллельного счётчика).\n" +
            "  5. Экспорт A, B и X на новый лист Excel / Google Таблиц.";

        MessageBox.Show(task, "Задание — Лабораторная работа №6", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void MenuHelpTheory_Click(object sender, RoutedEventArgs e)
    {
        string theory =
            "МЕТОДЫ РЕШЕНИЯ СЛАУ:\n\n" +
            "1. Форма уравнения:\n" +
            "   A·X + B = 0 эквивалентна системе A·X = -B.\n\n" +
            "2. Метод Гаусса (O(N³)):\n" +
            "   Прямым ходом с выбором главного элемента по столбцу приводит матрицу к верхнетреугольному виду, обратным ходом находит Xn .. X1.\n\n" +
            "3. Метод Жордана — Гаусса (O(N³)):\n" +
            "   Исключает неизвестные и ниже, и выше диагонали, приводя расширенную матрицу [A | -B] к [I | X].\n\n" +
            "4. Метод Крамера (O(N⁴) через определитель Гаусса):\n" +
            "   Xk = det(A_k) / det(A). Для защиты от переполнения при N до 50 отношение определителей вычисляется в логарифмическом масштабе.";

        MessageBox.Show(theory, "Теория — Методы решения СЛАУ", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void MenuClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
