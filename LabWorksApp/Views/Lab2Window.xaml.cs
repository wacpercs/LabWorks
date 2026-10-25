using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using LabWorksApp.Models;
using LabWorksApp.Services.Mathematics;

namespace LabWorksApp.Views;

public partial class Lab2Window : Window
{
    private readonly GoldenSectionMinimizer _minimizer = new();
    private readonly GoldenSectionMaximizer _maximizer = new();
    private readonly SignChangeFinder _signChangeFinder = new();
    private readonly ExtremaAnalyzer _extremaAnalyzer = new();

    private List<GoldenSectionStep> _currentSteps = new();
    private List<FunctionPoint> _currentPoints = new();
    private Func<double, double>? _currentFunction;

    public Lab2Window()
    {
        InitializeComponent();
        Loaded += (_, _) => BtnPlot_Click(this, new RoutedEventArgs());
    }

    private bool TryParseInputs(out Func<double, double>? func, out double a, out double b, out double eps, out string formula)
    {
        func = null;
        a = 0;
        b = 0;
        eps = 0.001;
        formula = TxtFormula.Text.Trim();

        if (string.IsNullOrWhiteSpace(formula))
        {
            MessageBox.Show("Формула функции f(x) не может быть пустой.", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        try
        {
            func = MathExpressionParser.Parse(formula);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка в формуле f(x):\n{ex.Message}", "Синтаксическая ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        if (!double.TryParse(TxtA.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out a))
        {
            MessageBox.Show("Левая граница 'a' должна быть вещественным числом.", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (!double.TryParse(TxtB.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out b))
        {
            MessageBox.Show("Правая граница 'b' должна быть вещественным числом.", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (Math.Abs(b - a) < 1e-12)
        {
            MessageBox.Show("Границы интервала [a; b] не должны совпадать.", "Некорректный интервал", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (a > b)
        {
            (a, b) = (b, a);
            TxtA.Text = a.ToString("G4");
            TxtB.Text = b.ToString("G4");
        }

        if (!double.TryParse(TxtEpsilon.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out eps) || eps <= 0)
        {
            MessageBox.Show("Точность 'e' (погрешность) должна быть строго положительным числом (например, 0.001).", "Некорректная погрешность", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        return true;
    }

    private void BtnPlot_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseInputs(out var func, out double a, out double b, out _, out _))
            return;

        _currentFunction = func;
        PlotControl.Plot(func!, a, b);
        StatusMessage.Text = $"График функции f(x) успешно построен на интервале [{a:G4}; {b:G4}].";
    }

    private void BtnCalculate_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseInputs(out var func, out double a, out double b, out double eps, out _))
            return;

        _currentFunction = func;
        _currentSteps.Clear();
        _currentPoints.Clear();

        double totalMs = 0;

        if (RadioMin.IsChecked == true)
        {
            // Поиск минимума
            try
            {
                var res = _minimizer.FindMinimum(func!, a, b, eps);
                totalMs = res.ElapsedMilliseconds;
                _currentSteps.AddRange(res.Steps);

                var point = new FunctionPoint
                {
                    Type = FunctionPointType.Minimum,
                    X = res.BestX,
                    Y = res.BestY,
                    Interval = $"[{a:F3}; {b:F3}]",
                    Iterations = res.IterationsCount
                };
                _currentPoints.Add(point);

                TxtPrimaryHeader.Text = "ТОЧКА ЛОКАЛЬНОГО МИНИМУМА";
                TxtPrimaryHeader.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(2, 132, 199)); // Sky
                TxtResultX.Text = res.FormattedBestX;
                TxtResultY.Text = res.FormattedBestY;
                TxtResultIter.Text = res.IterationsCount.ToString();
                TxtResultFuncEvals.Text = res.FunctionEvaluationsCount.ToString();
                TxtResultPrecision.Text = res.FormattedPrecision;
                TxtResultNote.Text = res.Message;

                PlotControl.Plot(func!, a, b, _currentPoints);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка расчета минимума: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
        }
        else if (RadioMax.IsChecked == true)
        {
            // Поиск максимума
            try
            {
                var res = _maximizer.FindMaximum(func!, a, b, eps);
                totalMs = res.ElapsedMilliseconds;
                _currentSteps.AddRange(res.Steps);

                var point = new FunctionPoint
                {
                    Type = FunctionPointType.Maximum,
                    X = res.BestX,
                    Y = res.BestY,
                    Interval = $"[{a:F3}; {b:F3}]",
                    Iterations = res.IterationsCount
                };
                _currentPoints.Add(point);

                TxtPrimaryHeader.Text = "ТОЧКА ЛОКАЛЬНОГО МАКСИМУМА";
                TxtPrimaryHeader.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68)); // Red
                TxtResultX.Text = res.FormattedBestX;
                TxtResultY.Text = res.FormattedBestY;
                TxtResultIter.Text = res.IterationsCount.ToString();
                TxtResultFuncEvals.Text = res.FunctionEvaluationsCount.ToString();
                TxtResultPrecision.Text = res.FormattedPrecision;
                TxtResultNote.Text = res.Message;

                PlotControl.Plot(func!, a, b, _currentPoints);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка расчета максимума: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
        }
        else if (RadioRoots.IsChecked == true)
        {
            // Поиск точек смены знака (корней f(x) = 0)
            try
            {
                var roots = _signChangeFinder.FindSignChanges(func!, a, b, eps, out var firstResult);
                _currentPoints.AddRange(roots);

                if (firstResult != null)
                {
                    totalMs = firstResult.ElapsedMilliseconds;
                    _currentSteps.AddRange(firstResult.Steps);

                    TxtPrimaryHeader.Text = "ПЕРВЫЙ НАЙДЕННЫЙ КОРЕНЬ f(x)=0";
                    TxtPrimaryHeader.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 158, 11)); // Amber
                    TxtResultX.Text = firstResult.FormattedBestX;
                    TxtResultY.Text = firstResult.FormattedBestY;
                    TxtResultIter.Text = firstResult.IterationsCount.ToString();
                    TxtResultFuncEvals.Text = firstResult.FunctionEvaluationsCount.ToString();
                    TxtResultPrecision.Text = firstResult.FormattedPrecision;
                    TxtResultNote.Text = $"Найдено корней (точек перемены знака): {roots.Count}.";
                }
                else
                {
                    TxtPrimaryHeader.Text = "КОРНИ f(x)=0 НЕ НАЙДЕНЫ";
                    TxtResultX.Text = "—";
                    TxtResultY.Text = "—";
                    TxtResultIter.Text = "0";
                    TxtResultFuncEvals.Text = "—";
                    TxtResultPrecision.Text = "—";
                    TxtResultNote.Text = "На интервале функция сохраняет постоянный знак (нет смены знака).";
                }

                PlotControl.Plot(func!, a, b, _currentPoints);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка поиска смены знака: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
        }
        else if (RadioAll.IsChecked == true)
        {
            // Комплексный поиск всех экстремумов и корней
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var allPoints = _extremaAnalyzer.AnalyzeAll(func!, a, b, eps);
                sw.Stop();
                totalMs = sw.Elapsed.TotalMilliseconds;
                _currentPoints.AddRange(allPoints);

                // Также выполним базовое золотое сечение для минимума, чтобы заполнить протокол итераций
                var minRes = _minimizer.FindMinimum(func!, a, b, eps);
                _currentSteps.AddRange(minRes.Steps);

                TxtPrimaryHeader.Text = "КОМПЛЕКСНЫЙ АНАЛИЗ ОТРЕЗКА";
                TxtPrimaryHeader.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248)); // Sky
                TxtResultX.Text = minRes.FormattedBestX;
                TxtResultY.Text = minRes.FormattedBestY;
                TxtResultIter.Text = minRes.IterationsCount.ToString();
                TxtResultFuncEvals.Text = minRes.FunctionEvaluationsCount.ToString();
                TxtResultPrecision.Text = minRes.FormattedPrecision;
                TxtResultNote.Text = $"Найдено точек: {allPoints.Count} (Минимумов: {allPoints.Count(p => p.Type == FunctionPointType.Minimum)}, Максимумов: {allPoints.Count(p => p.Type == FunctionPointType.Maximum)}, Корней: {allPoints.Count(p => p.Type == FunctionPointType.Root)}).";

                PlotControl.Plot(func!, a, b, _currentPoints);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка комплексного анализа: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
        }

        // Обновляем время
        TxtResultTime.Text = totalMs < 1.0 ? $"{totalMs * 1000.0:F1} мкс" : $"{totalMs:F3} мс";

        // Обновляем таблицы
        GridSteps.ItemsSource = null;
        GridSteps.ItemsSource = _currentSteps;
        TxtStepsCount.Text = $"Шагов: {_currentSteps.Count}";

        GridExtrema.ItemsSource = null;
        GridExtrema.ItemsSource = _currentPoints;
        TxtExtremaCount.Text = $"Точек: {_currentPoints.Count}";

        GridSummaryPoints.ItemsSource = null;
        GridSummaryPoints.ItemsSource = _currentPoints;

        StatusMessage.Text = $"Расчет завершен успешно. Шагов протокола: {_currentSteps.Count}, найдено особых точек: {_currentPoints.Count}. Время: {TxtResultTime.Text}.";
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        TxtFormula.Text = "";
        TxtA.Text = "0";
        TxtB.Text = "5";
        TxtEpsilon.Text = "0.001";

        TxtResultX.Text = "—";
        TxtResultY.Text = "—";
        TxtResultIter.Text = "—";
        TxtResultFuncEvals.Text = "—";
        TxtResultPrecision.Text = "—";
        TxtResultTime.Text = "—";
        TxtResultNote.Text = "Данные очищены. Задайте новые параметры.";

        _currentSteps.Clear();
        _currentPoints.Clear();
        GridSteps.ItemsSource = null;
        GridExtrema.ItemsSource = null;
        GridSummaryPoints.ItemsSource = null;
        TxtStepsCount.Text = "Шагов: 0";
        TxtExtremaCount.Text = "Точек: 0";

        PlotControl.Clear();
        StatusMessage.Text = "Поля ввода и графики очищены.";
    }

    private void ComboPresets_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ComboPresets.SelectedItem is ComboBoxItem item)
        {
            string val = item.Content.ToString() ?? "";
            LoadPresetFormula(val);
        }
    }

    private void LoadPresetFormula(string formula)
    {
        TxtFormula.Text = formula;
        switch (formula)
        {
            case "x^2 - 4*x + 3":
                TxtA.Text = "0";
                TxtB.Text = "5";
                TxtEpsilon.Text = "0.001";
                RadioMin.IsChecked = true;
                break;
            case "x^3 - 3*x^2 - 9*x + 5":
                TxtA.Text = "-3";
                TxtB.Text = "5";
                TxtEpsilon.Text = "0.001";
                RadioAll.IsChecked = true;
                break;
            case "sin(x) - x / 2":
                TxtA.Text = "0";
                TxtB.Text = "4";
                TxtEpsilon.Text = "0.001";
                RadioRoots.IsChecked = true;
                break;
            case "x^4 - 4*x^3 + 4*x^2 - 1":
                TxtA.Text = "-1";
                TxtB.Text = "3";
                TxtEpsilon.Text = "0.001";
                RadioAll.IsChecked = true;
                break;
            case "exp(-x) * (x^2 - 2)":
                TxtA.Text = "0";
                TxtB.Text = "5";
                TxtEpsilon.Text = "0.001";
                RadioMin.IsChecked = true;
                break;
        }

        BtnPlot_Click(this, new RoutedEventArgs());
    }

    private void MenuExample1_Click(object sender, RoutedEventArgs e) => LoadPresetFormula("x^2 - 4*x + 3");
    private void MenuExample2_Click(object sender, RoutedEventArgs e) => LoadPresetFormula("x^3 - 3*x^2 - 9*x + 5");
    private void MenuExample3_Click(object sender, RoutedEventArgs e) => LoadPresetFormula("sin(x) - x / 2");
    private void MenuExample4_Click(object sender, RoutedEventArgs e) => LoadPresetFormula("x^4 - 4*x^3 + 4*x^2 - 1");
    private void MenuExample5_Click(object sender, RoutedEventArgs e) => LoadPresetFormula("exp(-x) * (x^2 - 2)");

    private void MenuExportSteps_Click(object sender, RoutedEventArgs e)
    {
        if (_currentSteps.Count == 0)
        {
            MessageBox.Show("Таблица шагов пуста. Сначала выполните расчет.", "Экспорт", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var sfd = new SaveFileDialog
        {
            Title = "Экспорт протокола итераций золотого сечения",
            Filter = "Текстовые файлы (*.txt)|*.txt|Таблицы CSV (*.csv)|*.csv|Все файлы (*.*)|*.*",
            FileName = "golden_section_steps.csv"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                using var writer = new StreamWriter(sfd.FileName, false, System.Text.Encoding.UTF8);
                writer.WriteLine("Шаг;a;b;x1;x2;f(x1);f(x2);|b-a|");
                foreach (var step in _currentSteps)
                {
                    writer.WriteLine($"{step.StepNumber};{step.A:F6};{step.B:F6};{step.X1:F6};{step.X2:F6};{step.F1:F6};{step.F2:F6};{step.IntervalLength:E4}");
                }
                MessageBox.Show($"Протокол успешно сохранен в файл:\n{sfd.FileName}", "Экспорт завершен", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка при сохранении файла: {ex.Message}", "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void MenuExportPoints_Click(object sender, RoutedEventArgs e)
    {
        if (_currentPoints.Count == 0)
        {
            MessageBox.Show("Список точек пуст. Сначала выполните расчет.", "Экспорт", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var sfd = new SaveFileDialog
        {
            Title = "Экспорт найденных экстремумов и корней",
            Filter = "Таблицы CSV (*.csv)|*.csv|Текстовые файлы (*.txt)|*.txt|Все файлы (*.*)|*.*",
            FileName = "golden_section_extrema_and_roots.csv"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                using var writer = new StreamWriter(sfd.FileName, false, System.Text.Encoding.UTF8);
                writer.WriteLine("Тип;x;f(x);Интервал;Итераций");
                foreach (var pt in _currentPoints)
                {
                    writer.WriteLine($"{pt.FormattedType};{pt.FormattedX};{pt.FormattedY};{pt.Interval};{pt.Iterations}");
                }
                MessageBox.Show($"Список точек успешно сохранен в файл:\n{sfd.FileName}", "Экспорт завершен", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка при сохранении файла: {ex.Message}", "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void MenuHelpTask_Click(object sender, RoutedEventArgs e)
    {
        string taskInfo =
            "ЗАДАНИЕ К ЛАБОРАТОРНОЙ РАБОТЕ №2:\n\n" +
            "Тема: Метод золотого сечения для исследования функций одной переменной.\n\n" +
            "1. Задачи исследования:\n" +
            "   - Поиск точки локального минимума функции на отрезке [a; b]\n" +
            "   - Поиск точки локального максимума функции на отрезке [a; b]\n" +
            "   - Поиск точек смены знака функции (корней уравнения f(x) = 0)\n" +
            "   - Комплексный поиск всех экстремумов и корней на отрезке\n\n" +
            "2. Требования к интерфейсу и функционалу:\n" +
            "   - Ввод произвольной формулы f(x) и готовые типовые пресеты\n" +
            "   - Задание границ [a; b] и требуемой погрешности epsilon\n" +
            "   - Интерактивный координатный график с отображением кривой, сетки, интервала и цветных маркеров\n" +
            "   - Пошаговый протокол сужения отрезка (DataGrid)\n" +
            "   - Сводная таблица найденных экстремумов и корней\n" +
            "   - Меню взаимодействия (Menu) и экспорт результатов в файлы";

        MessageBox.Show(taskInfo, "Задание — Лабораторная работа №2", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void MenuHelpTheory_Click(object sender, RoutedEventArgs e)
    {
        string theory =
            "МЕТОД ЗОЛОТОГО СЕЧЕНИЯ:\n\n" +
            "Метод золотого сечения является улучшением метода дихотомии.\n" +
            "Он делит интервал в золотом отношении:\n" +
            "φ = (√5 - 1) / 2 ≈ 0.6180339887...\n\n" +
            "Внутренние пробные точки:\n" +
            "x1 = a + (1 - φ) * (b - a)\n" +
            "x2 = a + φ * (b - a)\n\n" +
            "Главное преимущество перед методом дихотомии:\n" +
            "На каждом новом шаге пересчитывается ТОЛЬКО ОДНА точка и вычисляется ТОЛЬКО ОДНО значение функции f(x),\n" +
            "а вторая точка и её значение переносятся с предыдущей итерации.\n" +
            "Коэффициент сужения интервала на каждом шаге: (b - a)_{k+1} = 0.618 * (b - a)_k.";

        MessageBox.Show(theory, "Теория — Метод золотого сечения", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void MenuClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
