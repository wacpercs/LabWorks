using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using LabWorksApp.Models;
using LabWorksApp.Services.Mathematics;

namespace LabWorksApp.Views;

public partial class Lab5Window : Window
{
    private readonly DefiniteIntegralService _integralService = new();
    private readonly IntegralDataGeneratorService _generatorService = new();

    private readonly List<IntegrationResult> _results = new();
    private Func<double, double>? _currentFunction;
    private double _currentA;
    private double _currentB;

    private bool _isSyncingVisualState;
    private bool _isSuppressingPresetEvent;

    public Lab5Window()
    {
        InitializeComponent();
        Loaded += (_, _) => BtnCalculate_Click(this, new RoutedEventArgs());
    }

    private RectangleVariant GetSelectedRectVariant()
    {
        if (ComboRectVariant.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            return tag switch
            {
                "Left" => RectangleVariant.Left,
                "Right" => RectangleVariant.Right,
                _ => RectangleVariant.Midpoint
            };
        }
        return RectangleVariant.Midpoint;
    }

    private bool TryParseBound(string rawText, string fieldName, out double value)
    {
        value = 0;
        string normalized = rawText.Trim().Replace(',', '.');
        if (string.IsNullOrWhiteSpace(normalized))
        {
            MessageBox.Show($"Поле «{fieldName}» не может быть пустым.", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                MessageBox.Show($"Поле «{fieldName}» должно содержать конечное вещественное число.", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            return true;
        }

        // Разрешаем константные выражения вида pi, -pi, pi/2 (но без переменной x)
        if (!Regex.IsMatch(normalized, @"\bx\b", RegexOptions.IgnoreCase))
        {
            try
            {
                var constFunc = MathExpressionParser.Parse(normalized);
                value = constFunc(0.0);
                if (!double.IsNaN(value) && !double.IsInfinity(value))
                    return true;
            }
            catch
            {
                // Перейдем к стандартному предупреждению ниже
            }
        }

        MessageBox.Show($"Граница «{fieldName}» должна быть корректным вещественным числом (или выражением с pi / e).", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private bool TryParseInputs(
        out Func<double, double>? func,
        out double a,
        out double b,
        out double epsilon,
        out string formula)
    {
        func = null;
        a = 0;
        b = 0;
        epsilon = 0.001;
        formula = TxtFormula.Text.Trim();

        if (string.IsNullOrWhiteSpace(formula))
        {
            MessageBox.Show("Формула подынтегральной функции f(x) не может быть пустой.", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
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

        if (!TryParseBound(TxtA.Text, "a (нижний предел)", out a))
            return false;

        if (!TryParseBound(TxtB.Text, "b (верхний предел)", out b))
            return false;

        if (Math.Abs(b - a) < 1e-12)
        {
            MessageBox.Show("Границы интервала [a; b] не должны совпадать (для визуализации разбиения требуется ненулевая длина отрезка).", "Некорректный интервал", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        string epsText = TxtEpsilon.Text.Trim().Replace(',', '.');
        if (!double.TryParse(epsText, NumberStyles.Float, CultureInfo.InvariantCulture, out epsilon) ||
            double.IsNaN(epsilon) || double.IsInfinity(epsilon) || epsilon <= 0)
        {
            MessageBox.Show("Точность e (погрешность) должна быть строго положительным конечным числом (например, 0.001).", "Некорректная точность", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (epsilon < 1e-12)
        {
            MessageBox.Show("Указана слишком малая точность (< 1e-12), превышающая пределы машинной арифметики. Укажите e >= 1e-10.", "Сверхвысокая точность", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        return true;
    }

    private void BtnPlot_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseInputs(out var func, out double a, out double b, out _, out _))
            return;

        _currentFunction = func;
        _currentA = a;
        _currentB = b;

        PlotControl.PlotFunctionOnly(func!, a, b);
        StatusMessage.Text = $"Построен график функции f(x) на отрезке [{a:G4}; {b:G4}].";
    }

    private void BtnCalculate_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseInputs(out var func, out double a, out double b, out double eps, out _))
            return;

        var selectedMethods = new List<IntegrationMethodType>();
        if (ChkRectangles.IsChecked == true) selectedMethods.Add(IntegrationMethodType.Rectangles);
        if (ChkTrapezoid.IsChecked == true) selectedMethods.Add(IntegrationMethodType.Trapezoid);
        if (ChkSimpson.IsChecked == true) selectedMethods.Add(IntegrationMethodType.Simpson);

        if (selectedMethods.Count == 0)
        {
            MessageBox.Show("Выберите хотя бы один метод интегрирования с помощью CheckBox.", "Методы не выбраны", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _currentFunction = func;
        _currentA = a;
        _currentB = b;

        var rectVariant = GetSelectedRectVariant();
        var newResults = new List<IntegrationResult>();
        var errorMessages = new List<string>();

        foreach (var method in selectedMethods)
        {
            try
            {
                var res = _integralService.Calculate(func!, a, b, eps, method, rectVariant);
                newResults.Add(res);
            }
            catch (Exception ex)
            {
                string name = DefiniteIntegralService.GetDisplayName(method, rectVariant);
                errorMessages.Add($"{name}: {ex.Message}");
            }
        }

        if (newResults.Count == 0)
        {
            string combined = string.Join("\n", errorMessages);
            MessageBox.Show($"Не удалось вычислить интеграл на заданном отрезке:\n\n{combined}", "Ошибка интегрирования", MessageBoxButton.OK, MessageBoxImage.Error);
            PlotControl.PlotFunctionOnly(func!, a, b);
            StatusMessage.Text = "Ошибка вычисления: функция не определена или имеет разрыв на отрезке.";
            return;
        }

        if (errorMessages.Count > 0)
        {
            MessageBox.Show($"Часть методов не смогла завершиться:\n\n{string.Join("\n", errorMessages)}", "Предупреждение", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        _results.Clear();
        _results.AddRange(newResults);

        _isSyncingVisualState = true;
        GridComparison.ItemsSource = null;
        GridComparison.ItemsSource = _results;
        ComboDisplayMethod.ItemsSource = null;
        ComboDisplayMethod.ItemsSource = _results;
        _isSyncingVisualState = false;

        if (_results.Count > 0)
        {
            ComboDisplayMethod.SelectedIndex = 0;
        }

        string reverseNote = a > b ? " (обратный порядок пределов a > b учтён со знаком минус)" : "";
        StatusMessage.Text = $"Вычислено методов: {_results.Count} для ε = {eps:G4} на [{a:G4}; {b:G4}]{reverseNote}.";
    }

    private void BtnGenerate_Click(object sender, RoutedEventArgs e)
    {
        var data = _generatorService.GenerateRandom();

        _isSuppressingPresetEvent = true;
        ComboPresets.SelectedIndex = -1;
        _isSuppressingPresetEvent = false;

        TxtFormula.Text = data.Formula;
        TxtA.Text = data.FormattedA;
        TxtB.Text = data.FormattedB;
        TxtEpsilon.Text = data.FormattedEpsilon;

        StatusMessage.Text = $"Сгенерированы данные ({data.Description}): f(x) = {data.Formula}, [{data.FormattedA}; {data.FormattedB}], ε = {data.FormattedEpsilon}.";
        BtnCalculate_Click(this, new RoutedEventArgs());
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        _isSuppressingPresetEvent = true;
        ComboPresets.SelectedIndex = -1;
        _isSuppressingPresetEvent = false;

        TxtFormula.Text = "";
        TxtA.Text = "0";
        TxtB.Text = "1";
        TxtEpsilon.Text = "0.001";

        _currentFunction = null;
        _results.Clear();

        _isSyncingVisualState = true;
        GridComparison.ItemsSource = null;
        ComboDisplayMethod.ItemsSource = null;
        GridHistory.ItemsSource = null;
        SliderPartitionStep.Minimum = 0;
        SliderPartitionStep.Maximum = 0;
        SliderPartitionStep.Value = 0;
        _isSyncingVisualState = false;

        TxtHistoryCount.Text = "Шагов: 0";
        TxtStepPreviewStatus.Text = "—";
        TxtSelectedMethodTitle.Text = "ДЕТАЛИ ВЫБРАННОГО МЕТОДА";
        TxtDetailIntegral.Text = "—";
        TxtDetailPartitions.Text = "—";
        TxtDetailErrorEvals.Text = "—";
        TxtDetailNote.Text = "Данные очищены. Введите новую функцию или нажмите «Сгенерировать».";

        PlotControl.Clear();
        StatusMessage.Text = "Поля и графики очищены.";
    }

    private void ComboDisplayMethod_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingVisualState) return;
        if (ComboDisplayMethod.SelectedItem is not IntegrationResult result) return;

        ApplyDisplayedResult(result);
    }

    private void GridComparison_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingVisualState) return;
        if (GridComparison.SelectedItem is IntegrationResult result && ComboDisplayMethod.SelectedItem != result)
        {
            ComboDisplayMethod.SelectedItem = result;
        }
    }

    private void ApplyDisplayedResult(IntegrationResult result)
    {
        _isSyncingVisualState = true;

        if (GridComparison.SelectedItem != result)
        {
            GridComparison.SelectedItem = result;
        }

        // Обновляем карточку деталей справа
        TxtSelectedMethodTitle.Text = result.MethodName.ToUpperInvariant();
        TxtSelectedMethodTitle.Foreground = new SolidColorBrush(result.IsConverged
            ? Color.FromRgb(16, 185, 129)
            : Color.FromRgb(245, 158, 11));
        TxtDetailIntegral.Text = result.FormattedValue;
        TxtDetailPartitions.Text = $"n = {result.FormattedPartitions} (h = {result.FormattedStepH})";
        TxtDetailErrorEvals.Text = $"Δ = {result.FormattedError} / вызовов: {result.FunctionEvaluationsCount:N0}";
        TxtDetailNote.Text = result.Message;

        // Обновляем таблицу истории разбиений
        GridHistory.ItemsSource = null;
        GridHistory.ItemsSource = result.History;
        TxtHistoryCount.Text = $"Шагов подбора: {result.History.Count}";

        // Настраиваем слайдер (по умолчанию ставим на последний — оптимальный шаг)
        int maxIdx = Math.Max(0, result.History.Count - 1);
        SliderPartitionStep.Minimum = 0;
        SliderPartitionStep.Maximum = maxIdx;
        SliderPartitionStep.Value = maxIdx;
        _isSyncingVisualState = false;

        RenderHistoryStepAtIndex(result, maxIdx);
    }

    private void SliderPartitionStep_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSyncingVisualState) return;
        if (ComboDisplayMethod.SelectedItem is not IntegrationResult result || result.History.Count == 0) return;

        int idx = Math.Clamp((int)Math.Round(SliderPartitionStep.Value), 0, result.History.Count - 1);
        RenderHistoryStepAtIndex(result, idx);
    }

    private void GridHistory_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingVisualState) return;
        if (ComboDisplayMethod.SelectedItem is not IntegrationResult result) return;

        int idx = GridHistory.SelectedIndex;
        if (idx >= 0 && idx < result.History.Count)
        {
            RenderHistoryStepAtIndex(result, idx);
        }
    }

    private void BtnPrevStep_Click(object sender, RoutedEventArgs e)
    {
        if (ComboDisplayMethod.SelectedItem is not IntegrationResult result || result.History.Count == 0) return;
        int idx = Math.Max(0, (int)Math.Round(SliderPartitionStep.Value) - 1);
        RenderHistoryStepAtIndex(result, idx);
    }

    private void BtnNextStep_Click(object sender, RoutedEventArgs e)
    {
        if (ComboDisplayMethod.SelectedItem is not IntegrationResult result || result.History.Count == 0) return;
        int idx = Math.Min(result.History.Count - 1, (int)Math.Round(SliderPartitionStep.Value) + 1);
        RenderHistoryStepAtIndex(result, idx);
    }

    private void BtnOptimalStep_Click(object sender, RoutedEventArgs e)
    {
        if (ComboDisplayMethod.SelectedItem is not IntegrationResult result || result.History.Count == 0) return;
        RenderHistoryStepAtIndex(result, result.History.Count - 1);
    }

    private void RenderHistoryStepAtIndex(IntegrationResult result, int idx)
    {
        if (_currentFunction == null || idx < 0 || idx >= result.History.Count) return;

        var step = result.History[idx];

        _isSyncingVisualState = true;
        SliderPartitionStep.Value = idx;
        if (GridHistory.SelectedIndex != idx)
        {
            GridHistory.SelectedIndex = idx;
            GridHistory.ScrollIntoView(step);
        }
        _isSyncingVisualState = false;

        string statusLabel = step.IsOptimal ? "Оптимальное ✓" : "Неоптимальное";
        TxtStepPreviewStatus.Text = $"Шаг {step.StepNumber}/{result.History.Count}: n = {step.FormattedN} ({statusLabel})";
        TxtStepPreviewStatus.Foreground = new SolidColorBrush(step.IsOptimal
            ? Color.FromRgb(16, 185, 129)
            : Color.FromRgb(245, 158, 11));

        PlotControl.PlotPartition(
            _currentFunction,
            _currentA,
            _currentB,
            result.MethodType,
            result.RectVariant ?? RectangleVariant.Midpoint,
            step.PartitionCount,
            step.IsOptimal,
            step.IntegralValue,
            step.RungeErrorEstimate);
    }

    private void ChkAll_Click(object sender, RoutedEventArgs e)
    {
        bool check = ChkAll.IsChecked == true;
        ChkRectangles.IsChecked = check;
        ChkTrapezoid.IsChecked = check;
        ChkSimpson.IsChecked = check;
    }

    private void ChkMethod_Click(object sender, RoutedEventArgs e)
    {
        bool allChecked = ChkRectangles.IsChecked == true &&
                          ChkTrapezoid.IsChecked == true &&
                          ChkSimpson.IsChecked == true;
        ChkAll.IsChecked = allChecked;
    }

    private void ComboPresets_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSuppressingPresetEvent) return;
        if (ComboPresets.SelectedItem is ComboBoxItem item && item.Content is string formula)
        {
            ApplyExampleByFormula(formula);
        }
    }

    private void ApplyExampleByFormula(string formula)
    {
        TxtFormula.Text = formula;
        switch (formula)
        {
            case "x^2":
                TxtA.Text = "0";
                TxtB.Text = "3";
                TxtEpsilon.Text = "0.001";
                break;
            case "sin(x)":
                TxtA.Text = "0";
                TxtB.Text = "pi";
                TxtEpsilon.Text = "0.001";
                break;
            case "4 / (1 + x^2)":
                TxtA.Text = "0";
                TxtB.Text = "1";
                TxtEpsilon.Text = "0.001";
                break;
            case "exp(-x)":
                TxtA.Text = "0";
                TxtB.Text = "2";
                TxtEpsilon.Text = "0.001";
                break;
            case "x^3 - 3*x^2 + 2*x":
                TxtA.Text = "-0.5";
                TxtB.Text = "2.5";
                TxtEpsilon.Text = "0.001";
                break;
        }

        BtnCalculate_Click(this, new RoutedEventArgs());
    }

    private void MenuExample1_Click(object sender, RoutedEventArgs e) => ApplyExampleByFormula("x^2");
    private void MenuExample2_Click(object sender, RoutedEventArgs e) => ApplyExampleByFormula("sin(x)");
    private void MenuExample3_Click(object sender, RoutedEventArgs e) => ApplyExampleByFormula("4 / (1 + x^2)");
    private void MenuExample4_Click(object sender, RoutedEventArgs e) => ApplyExampleByFormula("exp(-x)");
    private void MenuExample5_Click(object sender, RoutedEventArgs e) => ApplyExampleByFormula("x^3 - 3*x^2 + 2*x");

    private void MenuExport_Click(object sender, RoutedEventArgs e)
    {
        if (_results.Count == 0)
        {
            MessageBox.Show("Нет данных для экспорта. Сначала выполните расчёт интеграла.", "Экспорт", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var sfd = new SaveFileDialog
        {
            Title = "Сохранить результаты и историю разбиений",
            Filter = "Таблицы CSV (*.csv)|*.csv|Текстовые файлы (*.txt)|*.txt|Все файлы (*.*)|*.*",
            FileName = "integral_lab5_results.csv"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine($"Формула f(x);{TxtFormula.Text.Trim()}");
                sb.AppendLine($"Интервал;[{TxtA.Text.Trim()}; {TxtB.Text.Trim()}]");
                sb.AppendLine($"Точность e;{TxtEpsilon.Text.Trim()}");
                sb.AppendLine();
                sb.AppendLine("Метод;Значение интеграла;Оптимальное n;Шаг h;Оценка Рунге;Вызовов f;Время;Статус");

                foreach (var r in _results)
                {
                    sb.AppendLine($"{r.MethodName};{r.FormattedValue};{r.OptimalPartitions};{r.FormattedStepH};{r.FormattedError};{r.FunctionEvaluationsCount};{r.FormattedTime};{r.FormattedStatus}");
                }

                foreach (var r in _results)
                {
                    sb.AppendLine();
                    sb.AppendLine($"История подбора разбиений: {r.MethodName}");
                    sb.AppendLine("Шаг;n;h;I_n;|I_n - I_prev|;Оценка Рунге;Статус");
                    foreach (var step in r.History)
                    {
                        sb.AppendLine($"{step.StepNumber};{step.PartitionCount};{step.FormattedH};{step.FormattedValue};{step.FormattedDelta};{step.FormattedRungeError};{step.StatusText}");
                    }
                }

                File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
                MessageBox.Show($"Результаты и полная история разбиений сохранены в:\n{sfd.FileName}", "Экспорт завершен", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка при сохранении файла: {ex.Message}", "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void MenuHelpTask_Click(object sender, RoutedEventArgs e)
    {
        string task =
            "ЗАДАНИЕ К ЛАБОРАТОРНОЙ РАБОТЕ №5:\n\n" +
            "Для определенного интеграла ∫[a..b] f(x)dx реализовать методы вычисления:\n" +
            "  • метод прямоугольников (левые / правые / средние);\n" +
            "  • метод трапеций;\n" +
            "  • метод парабол (метод Симпсона).\n\n" +
            "ТРЕБОВАНИЯ:\n" +
            "  1. Ввод формулы f(x), вещественных границ [a; b] и точности e через TextBox.\n" +
            "  2. Возможность генерации произвольных корректных данных из формы.\n" +
            "  3. Выбор нескольких методов одновременно с помощью CheckBox.\n" +
            "  4. Подбор оптимального числа разбиений n для достижения заданной точности.\n" +
            "  5. Визуализация функции, оптимального разбиения, а также истории неоптимальных разбиений.\n" +
            "  6. Управление действиями через MenuStrip (верхнее меню) и отказоустойчивость ввода.";

        MessageBox.Show(task, "Задание — Лабораторная работа №5", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void MenuHelpTheory_Click(object sender, RoutedEventArgs e)
    {
        string theory =
            "ТЕОРИЯ ЧИСЛЕННОГО ИНТЕГРИРОВАНИЯ:\n\n" +
            "1. Метод прямоугольников:\n" +
            "   • Левые / правые (порядок точности p = 1): I ≈ h · Σ f(x_i)\n" +
            "   • Средние (порядок точности p = 2): I ≈ h · Σ f(x_i + h/2)\n\n" +
            "2. Метод трапеций (порядок точности p = 2):\n" +
            "   I ≈ h · ((f(a) + f(b))/2 + Σ f(x_i))\n\n" +
            "3. Метод парабол / Симпсона (порядок точности p = 4, чётное n):\n" +
            "   I ≈ (h / 3) · (f(a) + f(b) + 4·Σ_неч f(x_i) + 2·Σ_чет f(x_i))\n\n" +
            "4. Правило Рунге (подбор оптимального числа разбиений):\n" +
            "   На каждом шаге число разбиений удваивается (n → 2n).\n" +
            "   Погрешность оценивается как Δ = |I_{2n} - I_n| / (2^p - 1).\n" +
            "   При Δ <= e разбиение 2n считается оптимальным.";

        MessageBox.Show(theory, "Теория — Методы интегрирования", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void MenuClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
