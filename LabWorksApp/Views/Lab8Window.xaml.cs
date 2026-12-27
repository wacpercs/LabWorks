using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using LabWorksApp.Models;
using LabWorksApp.Services.Mathematics;

namespace LabWorksApp.Views;

public partial class Lab8Window : Window
{
    private readonly CoordinateDescentService _descentService = new();
    private readonly DispatcherTimer _autoTimer;

    private CoordinateDescentResult? _currentResult;
    private Func<double, double, double>? _currentFunction;
    private string _currentFormula = string.Empty;
    private double _xMin, _xMax, _yMin, _yMax;
    private int _currentStepIndex;

    private bool _isSyncingUI;
    private bool _isSuppressingPresetEvent;

    public Lab8Window()
    {
        InitializeComponent();

        _autoTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(550)
        };
        _autoTimer.Tick += AutoTimer_Tick;

        PlotControl.StartPointPicked += OnPlotStartPointPicked;
        Loaded += (_, _) => BtnCalculate_Click(this, new RoutedEventArgs());
    }

    protected override void OnClosed(EventArgs e)
    {
        StopAutoStep();
        base.OnClosed(e);
    }

    private void OnPlotStartPointPicked(double pickedX, double pickedY)
    {
        StopAutoStep();
        TxtX0.Text = pickedX.ToString("G5", CultureInfo.InvariantCulture);
        TxtY0.Text = pickedY.ToString("G5", CultureInfo.InvariantCulture);
        BtnCalculate_Click(this, new RoutedEventArgs());
    }

    private CoordinateOptimizationGoal GetSelectedGoal() =>
        RadioGoalMax?.IsChecked == true
            ? CoordinateOptimizationGoal.Maximum
            : CoordinateOptimizationGoal.Minimum;

    private AxisSelectionStrategy GetSelectedStrategy()
    {
        if (ComboAxisStrategy?.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            return tag switch
            {
                "Steepest" => AxisSelectionStrategy.SteepestPartialDerivative,
                "Random" => AxisSelectionStrategy.RandomAxis,
                _ => AxisSelectionStrategy.Cyclic
            };
        }
        return AxisSelectionStrategy.Cyclic;
    }

    private OneDimensionalSearchMethod GetSelectedLineMethod()
    {
        if (ComboLineMethod?.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            return tag switch
            {
                "Dichotomy" => OneDimensionalSearchMethod.Dichotomy,
                "Newton" => OneDimensionalSearchMethod.Newton,
                _ => OneDimensionalSearchMethod.GoldenSection
            };
        }
        return OneDimensionalSearchMethod.GoldenSection;
    }

    private bool TryParseReal(string rawText, string fieldName, out double value)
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

        if (!Regex.IsMatch(normalized, @"\b(x|y|x1|x2)\b", RegexOptions.IgnoreCase))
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
                // Перейдём к стандартному предупреждению ниже
            }
        }

        MessageBox.Show($"Поле «{fieldName}» должно быть корректным вещественным числом (или константным выражением с pi / e).",
            "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private bool TryParseInputs(
        out Func<double, double, double>? func,
        out double xMin,
        out double xMax,
        out double yMin,
        out double yMax,
        out double x0,
        out double y0,
        out double epsilon,
        out string formula)
    {
        func = null;
        xMin = xMax = yMin = yMax = x0 = y0 = 0;
        epsilon = 0.0001;
        formula = TxtFormula.Text.Trim();

        if (string.IsNullOrWhiteSpace(formula))
        {
            MessageBox.Show("Формула целевой функции f(x, y) не может быть пустой.", "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        try
        {
            func = MathExpressionParser.ParseTwoVariables(formula);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка синтаксиса в формуле f(x, y):\n{ex.Message}", "Синтаксическая ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        if (!TryParseReal(TxtXMin.Text, "x_min", out xMin) ||
            !TryParseReal(TxtXMax.Text, "x_max", out xMax) ||
            !TryParseReal(TxtYMin.Text, "y_min", out yMin) ||
            !TryParseReal(TxtYMax.Text, "y_max", out yMax))
        {
            return false;
        }

        if (Math.Abs(xMax - xMin) < 1e-12 || Math.Abs(yMax - yMin) < 1e-12)
        {
            MessageBox.Show("Границы области поиска по X и по Y не должны совпадать.", "Некорректная область", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (xMin > xMax) (xMin, xMax) = (xMax, xMin);
        if (yMin > yMax) (yMin, yMax) = (yMax, yMin);

        if (!TryParseReal(TxtX0.Text, "x0 (начальная координата X)", out x0) ||
            !TryParseReal(TxtY0.Text, "y0 (начальная координата Y)", out y0))
        {
            return false;
        }

        if (x0 < xMin - 1e-12 || x0 > xMax + 1e-12 || y0 < yMin - 1e-12 || y0 > yMax + 1e-12)
        {
            MessageBox.Show(
                $"Начальная точка ({x0:G5}; {y0:G5}) выходит за пределы заданной области [{xMin:G5}; {xMax:G5}] × [{yMin:G5}; {yMax:G5}].",
                "Выход за границы области", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        x0 = Math.Clamp(x0, xMin, xMax);
        y0 = Math.Clamp(y0, yMin, yMax);

        string epsText = TxtEpsilon.Text.Trim().Replace(',', '.');
        if (!double.TryParse(epsText, NumberStyles.Float, CultureInfo.InvariantCulture, out epsilon) ||
            double.IsNaN(epsilon) || double.IsInfinity(epsilon) || epsilon <= 0)
        {
            MessageBox.Show("Точность e должна быть строго положительным вещественным числом (например, 0.0001).",
                "Некорректная точность", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (epsilon < 1e-10)
        {
            MessageBox.Show("Указана слишком малая точность (< 1e-10). Укажите значение e >= 1e-9.",
                "Слишком малая точность", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        return true;
    }

    private void BtnPlot_Click(object sender, RoutedEventArgs e)
    {
        StopAutoStep();

        if (!TryParseInputs(out var func, out double xMin, out double xMax, out double yMin, out double yMax, out _, out _, out _, out string formula))
            return;

        _currentFunction = func;
        _currentFormula = formula;
        _xMin = xMin;
        _xMax = xMax;
        _yMin = yMin;
        _yMax = yMax;
        _currentResult = null;
        _currentStepIndex = 0;

        ResetSummaryUI();
        PlotControl.PlotSurfaceOnly(func!, xMin, xMax, yMin, yMax);
        StatusMessage.Text = $"Построена карта линий уровня f(x, y) = {formula}. Кликните ПКМ по карте или нажмите «Рассчитать».";
    }

    private void BtnCalculate_Click(object sender, RoutedEventArgs e)
    {
        StopAutoStep();

        if (!TryParseInputs(out var func, out double xMin, out double xMax, out double yMin, out double yMax,
                out double x0, out double y0, out double epsilon, out string formula))
        {
            return;
        }

        var goal = GetSelectedGoal();
        var strategy = GetSelectedStrategy();
        var lineMethod = GetSelectedLineMethod();

        // При случайной стратегии используем новый seed на каждый запуск, чтобы показать стохастический выбор осей
        int? seed = strategy == AxisSelectionStrategy.RandomAxis ? Environment.TickCount : null;

        CoordinateDescentResult result;
        try
        {
            result = _descentService.Optimize(func!, xMin, xMax, yMin, yMax, x0, y0, epsilon, goal, strategy, lineMethod, seed);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка при выполнении метода покоординатного спуска:\n{ex.Message}",
                "Ошибка расчёта", MessageBoxButton.OK, MessageBoxImage.Warning);
            StatusMessage.Text = $"Ошибка: {ex.Message}";
            return;
        }

        _currentFunction = func;
        _currentFormula = formula;
        _xMin = xMin;
        _xMax = xMax;
        _yMin = yMin;
        _yMax = yMax;
        _currentResult = result;

        // По умолчанию показываем полную построенную лесенку (финальный шаг), а кнопками «⏮ В старт / ⏯ Автошаг / ◀ Шаг» можно пройти по шагам
        int lastIdx = Math.Max(0, result.Steps.Count - 1);
        _currentStepIndex = lastIdx;

        _isSyncingUI = true;
        try
        {
            GridSteps.ItemsSource = result.Steps;
            TxtStepsCount.Text = $"Шагов: {result.Steps.Count}";

            SliderStep.IsEnabled = result.Steps.Count > 1;
            SliderStep.Maximum = lastIdx;
            SliderStep.Value = _currentStepIndex;

            if (result.Steps.Count > 0)
            {
                GridSteps.SelectedIndex = _currentStepIndex;
                GridSteps.ScrollIntoView(result.Steps[_currentStepIndex]);
            }

            PopulateSummaryPanel(result);
            UpdateActiveStepLabels();
            PlotControl.PlotOptimization(func!, xMin, xMax, yMin, yMax, result, _currentStepIndex);
        }
        finally
        {
            _isSyncingUI = false;
        }

        StatusMessage.Text = $"{result.SummaryMessage} Нажмите «⏯ Автошаг» или «⏮ В старт» для пошагового просмотра лесенки спуска.";
    }

    private void PopulateSummaryPanel(CoordinateDescentResult res)
    {
        bool isMin = res.Goal == CoordinateOptimizationGoal.Minimum;
        Color badgeColor = isMin ? Color.FromRgb(16, 185, 129) : Color.FromRgb(248, 113, 113);

        TxtResultBadge.Text = isMin ? "ЛОКАЛЬНЫЙ МИНИМУМ (СПУСК)" : "ЛОКАЛЬНЫЙ МАКСИМУМ (ПОДЪЁМ)";
        TxtResultBadge.Foreground = new SolidColorBrush(badgeColor);

        TxtBestPoint.Text = res.FormattedBestPoint;
        TxtBestF.Text = res.FormattedBestF;
        TxtInitPoint.Text = res.FormattedInitialPoint;
        TxtInitF.Text = res.FormattedInitialF;
        TxtGradInfo.Text = res.FormattedGrad;

        TxtUsedStrategy.Text = res.FormattedStrategy;
        TxtUsedLineMethod.Text = res.FormattedLineMethod;
        TxtTotalSteps.Text = $"{res.TotalSteps} {(res.IsConverged ? "✓" : "(лимит)")}";
        TxtLineIters.Text = res.LineSearchTotalIterations.ToString();
        TxtEvalsAndTime.Text = $"{res.FunctionEvaluationsCount} выч.  |  {res.FormattedTime}";
    }

    private void ApplyStepIndex(int newIndex)
    {
        if (_currentResult == null || _currentResult.Steps.Count == 0)
            return;

        int clamped = Math.Clamp(newIndex, 0, _currentResult.Steps.Count - 1);
        _currentStepIndex = clamped;

        _isSyncingUI = true;
        try
        {
            SliderStep.Value = clamped;
            GridSteps.SelectedIndex = clamped;
            GridSteps.ScrollIntoView(_currentResult.Steps[clamped]);
            UpdateActiveStepLabels();
            PlotControl.SetActiveStep(clamped);
        }
        finally
        {
            _isSyncingUI = false;
        }
    }

    private void UpdateActiveStepLabels()
    {
        if (_currentResult == null || _currentResult.Steps.Count == 0)
        {
            TxtStepStatus.Text = "Шаг: —";
            TxtActiveStepSummary.Text = "Выполните расчёт для просмотра одномерных шагов вдоль координатных осей.";
            return;
        }

        var step = _currentResult.Steps[_currentStepIndex];
        TxtStepStatus.Text = $"Шаг {step.StepNumber} / {_currentResult.Steps.Count} ({step.ShortAxis})";
        TxtActiveStepSummary.Text =
            $"Шаг {step.StepNumber} вдоль оси {step.FormattedAxis}:\n" +
            $"{step.FormattedStartPoint} → {step.FormattedEndPoint}\n" +
            $"f: {step.FormattedStartF} → {step.FormattedEndF} (1D-итераций: {step.LineSearchIterations}).";
    }

    private void GridSteps_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingUI || !IsLoaded) return;
        if (_currentResult == null || GridSteps.SelectedIndex < 0) return;

        StopAutoStep();
        ApplyStepIndex(GridSteps.SelectedIndex);
    }

    private void SliderStep_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSyncingUI || !IsLoaded) return;
        if (_currentResult == null) return;

        StopAutoStep();
        ApplyStepIndex((int)Math.Round(e.NewValue));
    }

    private void BtnFirstStep_Click(object sender, RoutedEventArgs e)
    {
        StopAutoStep();
        ApplyStepIndex(0);
    }

    private void BtnPrevStep_Click(object sender, RoutedEventArgs e)
    {
        StopAutoStep();
        ApplyStepIndex(_currentStepIndex - 1);
    }

    private void BtnNextStep_Click(object sender, RoutedEventArgs e)
    {
        StopAutoStep();
        ApplyStepIndex(_currentStepIndex + 1);
    }

    private void BtnLastStep_Click(object sender, RoutedEventArgs e)
    {
        StopAutoStep();
        if (_currentResult != null && _currentResult.Steps.Count > 0)
        {
            ApplyStepIndex(_currentResult.Steps.Count - 1);
        }
    }

    private void BtnAutoStep_Click(object sender, RoutedEventArgs e)
    {
        if (_currentResult == null || _currentResult.Steps.Count == 0)
        {
            MessageBox.Show("Сначала нажмите «▶ Рассчитать», чтобы построить траекторию покоординатного спуска.",
                "Нет шагов для воспроизведения", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (_autoTimer.IsEnabled)
        {
            StopAutoStep();
            StatusMessage.Text = $"Пошаговая анимация приостановлена на шаге {_currentStepIndex + 1} из {_currentResult.Steps.Count}.";
            return;
        }

        if (_currentStepIndex >= _currentResult.Steps.Count - 1)
        {
            ApplyStepIndex(0);
        }

        _autoTimer.Start();
        BtnAutoStep.Content = "⏸ Пауза";
        BtnAutoStep.Background = new SolidColorBrush(Color.FromRgb(217, 119, 6));
        StatusMessage.Text = "Воспроизводится пошаговое движение точки вдоль координатных осей...";
    }

    private void AutoTimer_Tick(object? sender, EventArgs e)
    {
        if (_currentResult == null || _currentResult.Steps.Count == 0)
        {
            StopAutoStep();
            return;
        }

        if (_currentStepIndex < _currentResult.Steps.Count - 1)
        {
            ApplyStepIndex(_currentStepIndex + 1);
        }

        if (_currentStepIndex >= _currentResult.Steps.Count - 1)
        {
            StopAutoStep();
            StatusMessage.Text = $"Сходимость достигнута: {_currentResult.FormattedBestPoint}, f = {_currentResult.FormattedBestF}.";
        }
    }

    private void StopAutoStep()
    {
        if (_autoTimer.IsEnabled)
        {
            _autoTimer.Stop();
        }

        if (BtnAutoStep != null)
        {
            BtnAutoStep.Content = "⏯ Автошаг";
            BtnAutoStep.Background = new SolidColorBrush(Color.FromRgb(124, 58, 237));
        }
    }

    private void ResetSummaryUI()
    {
        _isSyncingUI = true;
        try
        {
            GridSteps.ItemsSource = null;
            SliderStep.Maximum = 0;
            SliderStep.Value = 0;
            SliderStep.IsEnabled = false;
            TxtStepStatus.Text = "Шаг: —";
            TxtStepsCount.Text = "Шагов: 0";

            TxtBestPoint.Text = "—";
            TxtBestF.Text = "—";
            TxtInitPoint.Text = "—";
            TxtInitF.Text = "—";
            TxtGradInfo.Text = "—";
            TxtUsedStrategy.Text = "—";
            TxtUsedLineMethod.Text = "—";
            TxtTotalSteps.Text = "—";
            TxtLineIters.Text = "—";
            TxtEvalsAndTime.Text = "—";
            TxtActiveStepSummary.Text = "Кликните ПКМ или дважды ЛКМ в любой точке карты линий уровня для выбора (x0; y0).";
        }
        finally
        {
            _isSyncingUI = false;
        }
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        StopAutoStep();
        _currentFunction = null;
        _currentResult = null;
        _currentStepIndex = 0;

        ResetSummaryUI();
        PlotControl.Clear();
        StatusMessage.Text = "Карта линий уровня и протокол покоординатного спуска очищены.";
    }

    private void ComboPresets_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSuppressingPresetEvent || !IsLoaded || TxtFormula == null) return;
        if (ComboPresets.SelectedItem is not ComboBoxItem item || item.Content is not string expr) return;

        switch (expr)
        {
            case "(x - 2)^2 + 2*(y + 1)^2":
                MenuExample1_Click(this, new RoutedEventArgs());
                break;
            case "(x - 1)^2 + (y - 2)^2 - 1.2*(x - 1)*(y - 2)":
                MenuExample2_Click(this, new RoutedEventArgs());
                break;
            case "(1 - x)^2 + 5*(y - x^2)^2":
                MenuExample3_Click(this, new RoutedEventArgs());
                break;
            case "(x^2 + y - 11)^2 + (x + y^2 - 7)^2":
                MenuExample4_Click(this, new RoutedEventArgs());
                break;
            case "exp(-0.35*((x - 1)^2 + 1.4*(y + 0.5)^2))":
                MenuExample5_Click(this, new RoutedEventArgs());
                break;
        }
    }

    private void ApplyPreset(string formula, string xMin, string xMax, string yMin, string yMax, string x0, string y0, string eps, bool maximize = false)
    {
        _isSuppressingPresetEvent = true;
        try
        {
            TxtFormula.Text = formula;
            TxtXMin.Text = xMin;
            TxtXMax.Text = xMax;
            TxtYMin.Text = yMin;
            TxtYMax.Text = yMax;
            TxtX0.Text = x0;
            TxtY0.Text = y0;
            TxtEpsilon.Text = eps;

            if (maximize)
                RadioGoalMax.IsChecked = true;
            else
                RadioGoalMin.IsChecked = true;

            ComboPresets.SelectedIndex = -1;
        }
        finally
        {
            _isSuppressingPresetEvent = false;
        }

        BtnCalculate_Click(this, new RoutedEventArgs());
    }

    private void MenuExample1_Click(object sender, RoutedEventArgs e) =>
        ApplyPreset("(x - 2)^2 + 2*(y + 1)^2", "-4", "5", "-5", "4", "-3.0", "3.0", "0.0001", maximize: false);

    private void MenuExample2_Click(object sender, RoutedEventArgs e) =>
        ApplyPreset("(x - 1)^2 + (y - 2)^2 - 1.2*(x - 1)*(y - 2)", "-4", "6", "-3", "7", "-3.0", "-2.0", "0.0001", maximize: false);

    private void MenuExample3_Click(object sender, RoutedEventArgs e) =>
        ApplyPreset("(1 - x)^2 + 5*(y - x^2)^2", "-2", "2.5", "-1", "3", "-1.4", "2.2", "0.0001", maximize: false);

    private void MenuExample4_Click(object sender, RoutedEventArgs e) =>
        ApplyPreset("(x^2 + y - 11)^2 + (x + y^2 - 7)^2", "-5", "5", "-5", "5", "-0.5", "-0.5", "0.0001", maximize: false);

    private void MenuExample5_Click(object sender, RoutedEventArgs e) =>
        ApplyPreset("exp(-0.35*((x - 1)^2 + 1.4*(y + 0.5)^2))", "-4", "5", "-4", "4", "-2.5", "2.5", "0.0001", maximize: true);

    private void MenuExportSteps_Click(object sender, RoutedEventArgs e)
    {
        if (_currentResult == null || _currentResult.Steps.Count == 0)
        {
            MessageBox.Show("Нет данных протокола для экспорта. Сначала выполните расчёт.",
                "Экспорт протокола", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dlg = new SaveFileDialog
        {
            Title = "Экспорт протокола метода покоординатного спуска",
            Filter = "CSV файл (*.csv)|*.csv|Текстовый файл (*.txt)|*.txt",
            FileName = $"CoordinateDescent_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        };

        if (dlg.ShowDialog() != true) return;

        try
        {
            var sb = new StringBuilder();
            sb.AppendLine($"# Функция f(x, y):;{_currentFormula}");
            sb.AppendLine($"# Область:;[{_xMin:G5}; {_xMax:G5}] x [{_yMin:G5}; {_yMax:G5}]");
            sb.AppendLine($"# Цель:;{_currentResult.FormattedGoal}");
            sb.AppendLine($"# Стратегия выбора оси:;{_currentResult.FormattedStrategy}");
            sb.AppendLine($"# Одномерный метод:;{_currentResult.FormattedLineMethod}");
            sb.AppendLine($"# Результат:;{_currentResult.FormattedBestPoint}; f = {_currentResult.FormattedBestF}");
            sb.AppendLine("Шаг k;Ось;Старт (x_k; y_k);Конец (x_{k+1}; y_{k+1});f(x_{k+1}, y_{k+1});|Δ|;|Δf|;1D-итераций;Статус");

            foreach (var s in _currentResult.Steps)
            {
                sb.AppendLine($"{s.StepNumber};{s.FormattedAxis};{s.FormattedStartPoint};{s.FormattedEndPoint};{s.FormattedEndF};{s.FormattedStepLength};{s.FormattedDeltaF};{s.LineSearchIterations};{s.FormattedStatus}");
            }

            File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            StatusMessage.Text = $"Протокол покоординатного спуска сохранён в файл: {dlg.FileName}";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось сохранить файл:\n{ex.Message}", "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MenuClose_Click(object sender, RoutedEventArgs e) => Close();

    private void MenuHelpTask_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            "Лабораторная работа №8 — Метод покоординатного спуска\n\n" +
            "Суть метода:\n" +
            "Из заданной стартовой точки (x0; y0) осуществляется поиск экстремума вдоль направления, параллельного одной из координатных осей (OX или OY), до точки экстремума в данном направлении.\n" +
            "Затем поиск производится в направлении, параллельном другой оси, образуя на карте линий уровня ортогональную «лесенку» шагов.\n\n" +
            "Многообразие методов группы определяется:\n" +
            "1. Стратегией выбора очередной оси поиска (циклический обход Гаусса — Зейделя, по максимальной частной производной Гаусса — Саусвелла, случайный выбор оси);\n" +
            "2. Методом одномерной оптимизации вдоль выбранной оси (Золотое сечение, Дихотомия, Метод Ньютона).",
            "Задание к ЛР №8",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void MenuHelpTheory_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            "Теория методов покоординатного спуска:\n\n" +
            "Пусть минимизируется функция f(x, y). На шаге k фиксируются все координаты, кроме выбранной оси e_i:\n" +
            "• Вдоль OX: φ(x) = f(x, y_k) → min;\n" +
            "• Вдоль OY: ψ(y) = f(x_k, y) → min.\n\n" +
            "Особенности:\n" +
            "• На сепарабельных функциях f(x, y) = g(x) + h(y) точный экстремум находится всего за один полный цикл по осям (2 шага в 2D).\n" +
            "• На «овражных» функциях с сильной связью переменных (например, слагаемым x·y или функцией Розенброка) траектория образует характерную прямоугольную зигзагообразную «лесенку», перпендикулярную изолиниям в точках поворота.\n" +
            "• Подсказка: кликните ПКМ (или дважды ЛКМ) в любом месте карты изолиний, чтобы задать новую точку старта (x0; y0).",
            "Теория — Покоординатный спуск",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}
