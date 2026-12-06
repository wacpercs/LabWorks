using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using LabWorksApp.Models;
using LabWorksApp.Services;
using LabWorksApp.Services.Mathematics;

namespace LabWorksApp.Views;

public partial class Lab3Window : Window
{
    private readonly LeastSquaresService _solver = new();
    private readonly PointGeneratorService _generator = new();
    private readonly DataImportService _importService = new();

    private readonly ObservableCollection<DataPointItem> _points = new();

    private LeastSquaresResult? _linearResult;
    private LeastSquaresResult? _quadraticResult;
    private double? _lastPredictX;

    public Lab3Window()
    {
        InitializeComponent();

        GridPoints.ItemsSource = _points;
        _points.CollectionChanged += (_, _) =>
        {
            ReindexPoints();
            UpdatePointsCountLabel();
        };

        Loaded += (_, _) => LoadPresetQuadraticAndCalculate();
    }

    private void UpdatePointsCountLabel()
    {
        TxtPointsCount.Text = $"Точек: {_points.Count:N0}";
    }

    private void ReindexPoints()
    {
        for (int i = 0; i < _points.Count; i++)
        {
            _points[i].Index = i + 1;
        }
    }

    private void LoadPointsIntoGrid(IEnumerable<(double X, double Y)> points, bool autoCalculate = true)
    {
        _points.Clear();
        foreach (var (x, y) in points)
        {
            _points.Add(new DataPointItem
            {
                Index = _points.Count + 1,
                X = x,
                Y = y
            });
        }

        ClearCalculatedOutputs();

        if (autoCalculate && _points.Count >= 2)
        {
            BtnCalculate_Click(this, new RoutedEventArgs());
        }
        else
        {
            PlotCurrentState();
        }
    }

    private void ClearCalculatedOutputs()
    {
        _linearResult = null;
        _quadraticResult = null;
        _lastPredictX = null;

        foreach (var item in _points)
        {
            item.LinearPredicted = null;
            item.QuadraticPredicted = null;
        }

        TxtLinearFormula.Text = "—";
        TxtLinearCoeffs.Text = "a₀ = — | a₁ = —";
        TxtLinearMetrics.Text = "SSE: — | СКО: — | R²: —";

        TxtQuadFormula.Text = "—";
        TxtQuadCoeffs.Text = "a₀ = — | a₁ = — | a₂ = —";
        TxtQuadMetrics.Text = "SSE: — | СКО: — | R²: —";

        TxtPredictLinear.Text = "f₁(x*) = —";
        TxtPredictQuad.Text = "f₂(x*) = —";
    }

    private static bool TryParseReal(string? raw, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        string normalized = raw.Trim().Replace(',', '.');
        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
               && !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private void BtnGenerate_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseReal(TxtXMin.Text, out double xMin) || !TryParseReal(TxtXMax.Text, out double xMax))
        {
            MessageBox.Show("Границы диапазона X («от» и «до») должны быть корректными вещественными числами.", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!TryParseReal(TxtYMin.Text, out double yMin) || !TryParseReal(TxtYMax.Text, out double yMax))
        {
            MessageBox.Show("Границы диапазона Y («от» и «до») должны быть корректными вещественными числами.", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse(TxtCountN.Text.Trim(), out int n) || n < PointGeneratorService.MinPoints || n > PointGeneratorService.MaxPoints)
        {
            MessageBox.Show($"Количество точек n должно быть целым числом от {PointGeneratorService.MinPoints} до {PointGeneratorService.MaxPoints:N0}.", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var generated = _generator.GenerateRandomPoints(xMin, xMax, yMin, yMax, n);
            TxtXMin.Text = Math.Min(xMin, xMax).ToString("G6", CultureInfo.InvariantCulture);
            TxtXMax.Text = Math.Max(xMin, xMax).ToString("G6", CultureInfo.InvariantCulture);
            TxtYMin.Text = Math.Min(yMin, yMax).ToString("G6", CultureInfo.InvariantCulture);
            TxtYMax.Text = Math.Max(yMin, yMax).ToString("G6", CultureInfo.InvariantCulture);

            LoadPointsIntoGrid(generated, autoCalculate: true);
            StatusMessage.Text = $"Сгенерировано {generated.Count:N0} случайных точек (X ∈ [{TxtXMin.Text}; {TxtXMax.Text}], Y ∈ [{TxtYMin.Text}; {TxtYMax.Text}]).";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка генерации: {ex.Message}", "Генерация точек", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnCalculate_Click(object sender, RoutedEventArgs e)
    {
        GridPoints.CommitEdit(DataGridEditingUnit.Row, true);

        if (_points.Count == 0)
        {
            MessageBox.Show("Таблица точек пуста. Введите точки вручную, загрузите из файла или сгенерируйте случайные (X, Y).", "Нет данных", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        bool runLinear = ChkLinear.IsChecked == true;
        bool runQuadratic = ChkQuadratic.IsChecked == true;

        if (!runLinear && !runQuadratic)
        {
            MessageBox.Show("Выберите хотя бы один тип аппроксимации с помощью CheckBox (линейная или квадратичная).", "Модель не выбрана", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        ClearCalculatedOutputs();
        var errors = new List<string>();

        if (runLinear)
        {
            try
            {
                _linearResult = _solver.Fit(_points, 1);
                foreach (var pt in _points)
                {
                    pt.LinearPredicted = _linearResult.Evaluate(pt.X);
                }

                TxtLinearFormula.Text = _linearResult.FormulaText;
                TxtLinearCoeffs.Text = $"a₀ = {_linearResult.FormattedA0}  |  a₁ = {_linearResult.FormattedA1}";
                TxtLinearMetrics.Text = $"SSE: {_linearResult.FormattedSSE}  |  СКО: {_linearResult.FormattedRMSE}  |  R²: {_linearResult.FormattedR2}  ({_linearResult.FormattedTime})";
            }
            catch (Exception ex)
            {
                errors.Add($"Линейная (n=1): {ex.Message}");
            }
        }

        if (runQuadratic)
        {
            try
            {
                _quadraticResult = _solver.Fit(_points, 2);
                foreach (var pt in _points)
                {
                    pt.QuadraticPredicted = _quadraticResult.Evaluate(pt.X);
                }

                TxtQuadFormula.Text = _quadraticResult.FormulaText;
                TxtQuadCoeffs.Text = $"a₀ = {_quadraticResult.FormattedA0}  |  a₁ = {_quadraticResult.FormattedA1}  |  a₂ = {_quadraticResult.FormattedA2}";
                TxtQuadMetrics.Text = $"SSE: {_quadraticResult.FormattedSSE}  |  СКО: {_quadraticResult.FormattedRMSE}  |  R²: {_quadraticResult.FormattedR2}  ({_quadraticResult.FormattedTime})";
            }
            catch (Exception ex)
            {
                errors.Add($"Квадратичная (n=2): {ex.Message}");
            }
        }

        if (errors.Count > 0 && _linearResult == null && _quadraticResult == null)
        {
            MessageBox.Show($"Не удалось выполнить расчёт МНК:\n\n{string.Join("\n", errors)}", "Ошибка расчёта", MessageBoxButton.OK, MessageBoxImage.Error);
            PlotCurrentState();
            StatusMessage.Text = "Ошибка расчёта МНК: проверьте достаточность и разброс точек X.";
            return;
        }

        if (errors.Count > 0)
        {
            MessageBox.Show($"Часть моделей не удалось построить:\n\n{string.Join("\n", errors)}", "Предупреждение", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        UpdatePredictionOutputs(silent: true);
        PlotCurrentState();
        StatusMessage.Text = $"Расчёт МНК завершён по {_points.Count:N0} точкам.";
    }

    private void BtnPlotPoints_Click(object sender, RoutedEventArgs e)
    {
        GridPoints.CommitEdit(DataGridEditingUnit.Row, true);
        if (_points.Count == 0)
        {
            MessageBox.Show("Нет точек для построения графика.", "График", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        ClearCalculatedOutputs();
        PlotCurrentState();
        StatusMessage.Text = $"Построен график исходных точек ({_points.Count:N0} шт.). Нажмите «Рассчитать» для аппроксимации.";
    }

    private void BtnPredict_Click(object sender, RoutedEventArgs e)
    {
        if (_linearResult == null && _quadraticResult == null)
        {
            MessageBox.Show("Сначала выполните расчёт формул МНК («Рассчитать»).", "Прогноз", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        UpdatePredictionOutputs(silent: false);
        PlotCurrentState();
    }

    private void UpdatePredictionOutputs(bool silent)
    {
        if (string.IsNullOrWhiteSpace(TxtPredictX.Text))
        {
            _lastPredictX = null;
            TxtPredictLinear.Text = "f₁(x*) = —";
            TxtPredictQuad.Text = "f₂(x*) = —";
            return;
        }

        if (!TryParseReal(TxtPredictX.Text, out double xStar))
        {
            if (!silent)
            {
                MessageBox.Show("Введите корректное вещественное число x* для вычисления значения функции.", "Некорректный x*", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            _lastPredictX = null;
            return;
        }

        _lastPredictX = xStar;
        TxtPredictLinear.Text = _linearResult != null
            ? $"f₁({xStar:G4}) = {_linearResult.Evaluate(xStar):F4}"
            : "f₁(x*) = —";
        TxtPredictQuad.Text = _quadraticResult != null
            ? $"f₂({xStar:G4}) = {_quadraticResult.Evaluate(xStar):F4}"
            : "f₂(x*) = —";
    }

    private void PlotCurrentState()
    {
        var tupleList = _points.Select(p => (p.X, p.Y)).ToList();
        bool showResiduals = ChkShowResiduals.IsChecked == true;
        PlotControl.Plot(tupleList, _linearResult, _quadraticResult, showResiduals, _lastPredictX);
    }

    private void ChkModelOption_Click(object sender, RoutedEventArgs e)
    {
        if (_points.Count >= 2 && (ChkLinear.IsChecked == true || ChkQuadratic.IsChecked == true))
        {
            BtnCalculate_Click(this, new RoutedEventArgs());
        }
        else
        {
            ClearCalculatedOutputs();
            PlotCurrentState();
        }
    }

    private void ChkResiduals_Click(object sender, RoutedEventArgs e)
    {
        PlotCurrentState();
    }

    private void BtnAddRow_Click(object sender, RoutedEventArgs e)
    {
        GridPoints.CommitEdit(DataGridEditingUnit.Row, true);
        double nextX = _points.Count == 0 ? 0.0 : Math.Round(_points[^1].X + 1.0, 2);
        var item = new DataPointItem
        {
            Index = _points.Count + 1,
            X = nextX,
            Y = 0.0
        };
        _points.Add(item);
        GridPoints.SelectedItem = item;
        GridPoints.ScrollIntoView(item);
        StatusMessage.Text = $"Добавлена точка №{item.Index} ({item.FormattedX}; {item.FormattedY}). Отредактируйте значения и нажмите «Рассчитать».";
    }

    private void BtnRemoveRow_Click(object sender, RoutedEventArgs e)
    {
        GridPoints.CommitEdit(DataGridEditingUnit.Row, true);
        if (GridPoints.SelectedItem is DataPointItem selected)
        {
            _points.Remove(selected);
            ClearCalculatedOutputs();
            PlotCurrentState();
            StatusMessage.Text = "Выбранная точка удалена.";
        }
        else if (_points.Count > 0)
        {
            _points.RemoveAt(_points.Count - 1);
            ClearCalculatedOutputs();
            PlotCurrentState();
            StatusMessage.Text = "Удалена последняя точка.";
        }
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        GridPoints.CancelEdit(DataGridEditingUnit.Row);
        _points.Clear();
        ClearCalculatedOutputs();
        PlotControl.Clear();
        StatusMessage.Text = "Таблица и график очищены.";
    }

    private void GridPoints_AddingNewItem(object sender, AddingNewItemEventArgs e)
    {
        e.NewItem = new DataPointItem { Index = _points.Count + 1, X = 0.0, Y = 0.0 };
    }

    private void GridPoints_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit) return;

        string? header = e.Column.Header?.ToString();
        if (header is not ("X" or "Y")) return;

        if (e.EditingElement is TextBox tb)
        {
            if (!TryParseReal(tb.Text, out double parsed))
            {
                e.Cancel = true;
                MessageBox.Show($"Координата {header} должна быть корректным вещественным числом (например, 3.5 или -2,1).", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Приводим к InvariantCulture, чтобы стандартный WPF-конвертер double корректно принял и точку, и запятую
            tb.Text = parsed.ToString("G8", CultureInfo.InvariantCulture);
        }
    }

    private void LoadPresetLinearAndCalculate()
    {
        var pts = new (double X, double Y)[]
        {
            (-2, -3.1), (-1, -0.8), (0, 1.2), (1, 2.9), (2, 5.3), (3, 6.8), (4, 9.2)
        };
        LoadPointsIntoGrid(pts, autoCalculate: true);
        StatusMessage.Text = "Загружен линейный пример (7 точек, тренд y ≈ 2x + 1).";
    }

    private void LoadPresetQuadraticAndCalculate()
    {
        var pts = new (double X, double Y)[]
        {
            (-2, 9.3), (-1, 5.4), (0, 3.1), (1, 1.4), (2, 1.1), (3, 1.6), (4, 2.8), (5, 5.7), (6, 9.1)
        };
        LoadPointsIntoGrid(pts, autoCalculate: true);
        StatusMessage.Text = "Загружен квадратичный пример (9 точек, тренд y ≈ 0.5x² - 2x + 3).";
    }

    private void LoadPresetExperimentAndCalculate()
    {
        var pts = new (double X, double Y)[]
        {
            (1, 2.4), (2, 3.1), (3, 4.9), (4, 6.2), (5, 8.7),
            (6, 11.4), (7, 15.1), (8, 19.3), (9, 23.8), (10, 29.5)
        };
        LoadPointsIntoGrid(pts, autoCalculate: true);
        StatusMessage.Text = "Загружен набор экспериментальных измерений (10 точек).";
    }

    private void MenuExampleLinear_Click(object sender, RoutedEventArgs e) => LoadPresetLinearAndCalculate();
    private void MenuExampleQuadratic_Click(object sender, RoutedEventArgs e) => LoadPresetQuadraticAndCalculate();
    private void MenuExampleExperiment_Click(object sender, RoutedEventArgs e) => LoadPresetExperimentAndCalculate();

    private void MenuLoadExcel_Click(object sender, RoutedEventArgs e)
    {
        var ofd = new OpenFileDialog
        {
            Title = "Выберите файл Excel или CSV с точками (X, Y)",
            Filter = "Файлы данных (*.xlsx;*.csv;*.txt)|*.xlsx;*.csv;*.txt|Книги Excel (*.xlsx)|*.xlsx|Текстовые файлы (*.csv;*.txt)|*.csv;*.txt|Все файлы (*.*)|*.*"
        };

        if (ofd.ShowDialog() == true)
        {
            try
            {
                var pts = _importService.ImportPointsFromFile(ofd.FileName);
                LoadPointsIntoGrid(pts, autoCalculate: true);
                MessageBox.Show($"Импортировано {pts.Count:N0} точек (X, Y) из файла {ofd.SafeFileName}.", "Импорт завершён", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка импорта файла: {ex.Message}", "Ошибка импорта", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void MenuLoadGoogleSheets_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new GoogleSheetsImportDialog(pointsMode: true) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.ResultPoints != null)
        {
            LoadPointsIntoGrid(dlg.ResultPoints, autoCalculate: true);
            MessageBox.Show($"Импортировано {dlg.ResultPoints.Count:N0} точек (X, Y) из Google Таблиц.", "Импорт завершён", MessageBoxButton.OK, MessageBoxImage.Information);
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

            var pts = _importService.ImportPointsFromDelimitedText(text);
            if (pts.Count == 0)
            {
                MessageBox.Show("В буфере обмена не найдено строк с парами координат (X, Y).", "Вставка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            LoadPointsIntoGrid(pts, autoCalculate: true);
            MessageBox.Show($"Вставлено {pts.Count:N0} точек (X, Y) из буфера обмена.", "Вставка завершена", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка вставки: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MenuExport_Click(object sender, RoutedEventArgs e)
    {
        if (_points.Count == 0)
        {
            MessageBox.Show("Таблица точек пуста. Нечего экспортировать.", "Экспорт", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var sfd = new SaveFileDialog
        {
            Title = "Экспорт отчёта МНК (формулы и таблица значений)",
            Filter = "Таблицы CSV (*.csv)|*.csv|Текстовые файлы (*.txt)|*.txt|Все файлы (*.*)|*.*",
            FileName = "least_squares_lab3_report.csv"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                var sb = new StringBuilder();
                if (_linearResult != null)
                {
                    sb.AppendLine($"Линейная (n=1);{_linearResult.FormulaText};a0={_linearResult.FormattedA0};a1={_linearResult.FormattedA1};SSE={_linearResult.FormattedSSE};RMSE={_linearResult.FormattedRMSE};R2={_linearResult.FormattedR2}");
                }
                if (_quadraticResult != null)
                {
                    sb.AppendLine($"Квадратичная (n=2);{_quadraticResult.FormulaText};a0={_quadraticResult.FormattedA0};a1={_quadraticResult.FormattedA1};a2={_quadraticResult.FormattedA2};SSE={_quadraticResult.FormattedSSE};RMSE={_quadraticResult.FormattedRMSE};R2={_quadraticResult.FormattedR2}");
                }
                sb.AppendLine();
                sb.AppendLine("№;X;Y;f1(x);Delta1;f2(x);Delta2");
                foreach (var p in _points)
                {
                    sb.AppendLine($"{p.Index};{p.FormattedX};{p.FormattedY};{p.FormattedLinearY};{p.FormattedLinearErr};{p.FormattedQuadY};{p.FormattedQuadErr}");
                }

                File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
                MessageBox.Show($"Отчёт успешно сохранён в файл:\n{sfd.FileName}", "Экспорт завершён", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка сохранения файла: {ex.Message}", "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void MenuHelpTask_Click(object sender, RoutedEventArgs e)
    {
        string task =
            "ЗАДАНИЕ К ЛАБОРАТОРНОЙ РАБОТЕ №3:\n\n" +
            "Используя метод наименьших квадратов на множестве точек (X, Y), найти коэффициенты функции f(x) вида Σ a_i * x^i для:\n" +
            "  • n = 1 (линейная аппроксимация: a₁x + a₀);\n" +
            "  • n = 2 (квадратичная аппроксимация: a₂x² + a₁x + a₀).\n\n" +
            "ВОЗМОЖНОСТИ ПРИЛОЖЕНИЯ:\n" +
            "  1. Ручной ввод и редактирование точек в DataGrid, а также импорт из Excel (.xlsx/.csv) и Google Таблиц.\n" +
            "  2. Генерация случайных независимых точек (X, Y) в заданных диапазонах «от/до» количеством n.\n" +
            "  3. Интерактивный график с точками, кривыми n=1 и n=2, формулами, значениями в точках и прогнозом для произвольного x*.";

        MessageBox.Show(task, "Задание — Лабораторная работа №3", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void MenuHelpTheory_Click(object sender, RoutedEventArgs e)
    {
        string theory =
            "МЕТОД НАИМЕНЬШИХ КВАДРАТОВ (МНК):\n\n" +
            "Цель МНК — подобрать такие коэффициенты a_0, ..., a_n, чтобы минимизировать сумму квадратов отклонений между исходными y_i и кривой f(x_i):\n" +
            "S = Σ (y_i - f(x_i))² → min.\n\n" +
            "Приравнивая частные производные ∂S / ∂a_k = 0, получаем систему линейных нормальных уравнений Гаусса:\n" +
            "  • Для n = 1: система 2×2 относительно (a₀, a₁);\n" +
            "  • Для n = 2: система 3×3 относительно (a₀, a₁, a₂).\n\n" +
            "Качество приближения оценивается по SSE (сумма квадратов), СКО (RMSE = √(SSE/m)) и коэффициенту детерминации R² (ближе к 1 — точнее модель).";

        MessageBox.Show(theory, "Теория — Метод наименьших квадратов", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void MenuClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
