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

public partial class Lab7Window : Window
{
    private readonly NewtonOptimizerService _newtonService = new();
    private readonly DispatcherTimer _autoTimer;

    private readonly List<NewtonExtremumResult> _extrema = new();
    private NewtonExtremumResult? _activeExtremum;
    private int _currentStepIndex;

    private Func<double, double>? _currentFunction;
    private string _currentFormula = string.Empty;
    private double _currentA;
    private double _currentB;

    private bool _isSyncingUI;
    private bool _isSuppressingPresetEvent;

    public Lab7Window()
    {
        InitializeComponent();

        _autoTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(650)
        };
        _autoTimer.Tick += AutoTimer_Tick;

        Loaded += (_, _) => BtnCalculate_Click(this, new RoutedEventArgs());
    }

    protected override void OnClosed(EventArgs e)
    {
        StopAutoStep();
        base.OnClosed(e);
    }

    private NewtonSearchMode GetSelectedSearchMode()
    {
        if (RadioMinOnly?.IsChecked == true) return NewtonSearchMode.MinimumOnly;
        if (RadioMaxOnly?.IsChecked == true) return NewtonSearchMode.MaximumOnly;
        if (RadioFromX0?.IsChecked == true) return NewtonSearchMode.FromInitialPoint;
        return NewtonSearchMode.AllExtrema;
    }

    private void SearchMode_Changed(object sender, RoutedEventArgs e)
    {
        if (TxtInitialX0 == null || LblInitialX0 == null || RadioFromX0 == null) return;

        bool fromX0 = RadioFromX0.IsChecked == true;
        TxtInitialX0.IsEnabled = fromX0;
        TxtInitialX0.Opacity = fromX0 ? 1.0 : 0.65;
        LblInitialX0.Foreground = fromX0
            ? new SolidColorBrush(Color.FromRgb(56, 189, 248))
            : new SolidColorBrush(Color.FromRgb(148, 163, 184));
    }

    private bool TryParseRealExpression(string rawText, string fieldName, out double value)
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
                // Стандартное сообщение ниже
            }
        }

        MessageBox.Show($"Поле «{fieldName}» должно быть корректным вещественным числом (или выражением с константами pi / e).",
            "Некорректный ввод", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private bool TryParseInputs(
        out Func<double, double>? func,
        out double a,
        out double b,
        out double epsilon,
        out double? customX0,
        out string formula)
    {
        func = null;
        a = 0;
        b = 0;
        epsilon = 0.0001;
        customX0 = null;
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
            MessageBox.Show($"Ошибка синтаксиса в формуле f(x):\n{ex.Message}", "Синтаксическая ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        if (!TryParseRealExpression(TxtA.Text, "a (левая граница)", out a))
            return false;

        if (!TryParseRealExpression(TxtB.Text, "b (правая граница)", out b))
            return false;

        if (Math.Abs(b - a) < 1e-12)
        {
            MessageBox.Show("Границы интервала [a; b] не должны совпадать.", "Некорректный интервал", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        string epsText = TxtEpsilon.Text.Trim().Replace(',', '.');
        if (!double.TryParse(epsText, NumberStyles.Float, CultureInfo.InvariantCulture, out epsilon) ||
            double.IsNaN(epsilon) || double.IsInfinity(epsilon) || epsilon <= 0)
        {
            MessageBox.Show("Точность e должна быть строго положительным вещественным числом (например, 0.0001).",
                "Некорректная точность", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (epsilon < 1e-11)
        {
            MessageBox.Show("Указана чрезмерно малая точность (< 1e-11), превышающая точность численного дифференцирования второго порядка. Укажите e >= 1e-9.",
                "Слишком малая точность", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        double left = Math.Min(a, b);
        double right = Math.Max(a, b);

        if (GetSelectedSearchMode() == NewtonSearchMode.FromInitialPoint)
        {
            if (!TryParseRealExpression(TxtInitialX0.Text, "x0 (начальное приближение)", out double parsedX0))
                return false;

            if (parsedX0 < left - 1e-12 || parsedX0 > right + 1e-12)
            {
                MessageBox.Show($"Начальная точка x0 = {parsedX0:G6} должна находиться внутри интервала [{left:G6}; {right:G6}].",
                    "Выход за границы интервала", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            customX0 = Math.Clamp(parsedX0, left, right);
        }

        return true;
    }

    private void BtnPlot_Click(object sender, RoutedEventArgs e)
    {
        StopAutoStep();

        if (!TryParseInputs(out var func, out double a, out double b, out _, out _, out string formula))
            return;

        _currentFunction = func;
        _currentFormula = formula;
        _currentA = Math.Min(a, b);
        _currentB = Math.Max(a, b);

        _extrema.Clear();
        _activeExtremum = null;
        _currentStepIndex = 0;

        RefreshBindingsAfterClearPlotOnly();
        PlotControl.PlotFunctionOnly(func!, _currentA, _currentB);
        StatusMessage.Text = $"Построен график f(x) = {formula} на интервале [{_currentA:G5}; {_currentB:G5}]. Нажмите «Рассчитать» для запуска метода Ньютона.";
    }

    private void BtnCalculate_Click(object sender, RoutedEventArgs e)
    {
        StopAutoStep();

        if (!TryParseInputs(out var func, out double a, out double b, out double epsilon, out double? customX0, out string formula))
            return;

        var mode = GetSelectedSearchMode();

        NewtonAnalysisResult analysis;
        try
        {
            analysis = _newtonService.Analyze(func!, a, b, epsilon, mode, customX0);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось выполнить поиск экстремума методом Ньютона:\n{ex.Message}",
                "Ошибка расчёта", MessageBoxButton.OK, MessageBoxImage.Warning);
            StatusMessage.Text = $"Ошибка: {ex.Message}";
            return;
        }

        _currentFunction = func;
        _currentFormula = formula;
        _currentA = Math.Min(a, b);
        _currentB = Math.Max(a, b);

        _extrema.Clear();
        _extrema.AddRange(analysis.Extrema);

        _isSyncingUI = true;
        try
        {
            GridExtrema.ItemsSource = null;
            GridExtrema.ItemsSource = _extrema;

            ComboActiveExtremum.ItemsSource = null;
            ComboActiveExtremum.ItemsSource = _extrema;

            TxtSummaryMetrics.Text = $"{analysis.FormattedTime} • выч. f(x): {analysis.FunctionEvaluationsCount}";

            if (_extrema.Count > 0)
            {
                _activeExtremum = _extrema[0];
                _currentStepIndex = 0;

                ComboActiveExtremum.SelectedIndex = 0;
                GridExtrema.SelectedIndex = 0;
            }
            else
            {
                _activeExtremum = null;
                _currentStepIndex = 0;
            }
        }
        finally
        {
            _isSyncingUI = false;
        }

        BindActiveExtremum(resetPlotZoom: true, initialStepIndex: 0);

        if (_extrema.Count == 0)
        {
            TxtDetailMessage.Text = analysis.SummaryMessage;
            StatusMessage.Text = $"{analysis.SummaryMessage} ({analysis.FormattedTime})";
        }
        else
        {
            StatusMessage.Text = $"{analysis.SummaryMessage} Используйте кнопки «◀ Шаг / Шаг ▶ / ⏯ Автошаг» или таблицу снизу для пошагового просмотра сходимости.";
        }
    }

    private void BindActiveExtremum(bool resetPlotZoom, int initialStepIndex = 0)
    {
        if (_currentFunction == null)
            return;

        _isSyncingUI = true;
        try
        {
            if (_activeExtremum == null)
            {
                GridSteps.ItemsSource = null;
                TxtStepsCount.Text = "Шагов: 0";
                SliderStep.Maximum = 0;
                SliderStep.Value = 0;
                SliderStep.IsEnabled = false;
                TxtStepStatus.Text = "Шаг: —";

                TxtActiveTitle.Text = "ЭКСТРЕМУМЫ НЕ НАЙДЕНЫ";
                TxtActiveTitle.Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                TxtDetailKind.Text = "—";
                TxtDetailCoords.Text = "—";
                TxtDetailDerivatives.Text = "—";
                TxtDetailConvergence.Text = "—";

                PlotControl.PlotFunctionOnly(_currentFunction, _currentA, _currentB);
                return;
            }

            var steps = _activeExtremum.Steps;
            GridSteps.ItemsSource = steps;
            TxtStepsCount.Text = $"Шагов Ньютона: {steps.Count}";

            int maxIndex = Math.Max(0, steps.Count - 1);
            _currentStepIndex = Math.Clamp(initialStepIndex, 0, maxIndex);

            SliderStep.IsEnabled = steps.Count > 1;
            SliderStep.Maximum = maxIndex;
            SliderStep.Value = _currentStepIndex;

            if (steps.Count > 0)
            {
                GridSteps.SelectedIndex = _currentStepIndex;
                GridSteps.ScrollIntoView(steps[_currentStepIndex]);
            }

            UpdateDetailCard(_activeExtremum);
            UpdateStepStatusLabel();

            if (resetPlotZoom)
            {
                PlotControl.PlotAnalysis(_currentFunction, _currentA, _currentB, _extrema, _activeExtremum, _currentStepIndex);
            }
            else
            {
                PlotControl.SetActiveStep(_activeExtremum, _currentStepIndex, autoFit: false);
            }
        }
        finally
        {
            _isSyncingUI = false;
        }
    }

    private void UpdateDetailCard(NewtonExtremumResult ext)
    {
        Color titleColor = ext.Kind switch
        {
            ExtremumKind.Minimum => Color.FromRgb(16, 185, 129),
            ExtremumKind.Maximum => Color.FromRgb(248, 113, 113),
            _ => Color.FromRgb(192, 132, 252)
        };

        TxtActiveTitle.Text = ext.IsConverged ? "ДЕТАЛИ ВЫБРАННОГО ЭКСТРЕМУМА" : "РЕЗУЛЬТАТ ИТЕРАЦИЙ ИЗ ТОЧКИ x0";
        TxtActiveTitle.Foreground = new SolidColorBrush(titleColor);

        TxtDetailKind.Text = ext.FormattedKind;
        TxtDetailKind.Foreground = new SolidColorBrush(titleColor);
        TxtDetailCoords.Text = $"x* = {ext.FormattedX};  f(x*) = {ext.FormattedY}";
        TxtDetailDerivatives.Text = $"f' = {ext.FormattedF1}  |  f'' = {ext.FormattedF2}";
        TxtDetailConvergence.Text = $"x0 = {ext.FormattedInitialX}  |  {ext.IterationsCount} шаг.  |  {ext.FormattedDelta}";
        TxtDetailMessage.Text = ext.Message;
    }

    private void ApplyStepIndex(int newIndex)
    {
        if (_activeExtremum == null || _activeExtremum.Steps.Count == 0)
            return;

        int clamped = Math.Clamp(newIndex, 0, _activeExtremum.Steps.Count - 1);
        _currentStepIndex = clamped;

        _isSyncingUI = true;
        try
        {
            SliderStep.Value = clamped;
            GridSteps.SelectedIndex = clamped;
            GridSteps.ScrollIntoView(_activeExtremum.Steps[clamped]);
            UpdateStepStatusLabel();
            PlotControl.SetActiveStep(_activeExtremum, clamped, autoFit: false);
        }
        finally
        {
            _isSyncingUI = false;
        }
    }

    private void UpdateStepStatusLabel()
    {
        if (_activeExtremum == null || _activeExtremum.Steps.Count == 0)
        {
            TxtStepStatus.Text = "Шаг: —";
            return;
        }

        var step = _activeExtremum.Steps[_currentStepIndex];
        TxtStepStatus.Text = $"Шаг {step.StepNumber} / {_activeExtremum.Steps.Count} (x = {step.X:F4})";
    }

    private void ComboActiveExtremum_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingUI) return;
        if (ComboActiveExtremum.SelectedItem is not NewtonExtremumResult selected) return;

        StopAutoStep();
        _activeExtremum = selected;

        _isSyncingUI = true;
        GridExtrema.SelectedItem = selected;
        _isSyncingUI = false;

        BindActiveExtremum(resetPlotZoom: false, initialStepIndex: 0);
    }

    private void GridExtrema_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingUI) return;
        if (GridExtrema.SelectedItem is not NewtonExtremumResult selected) return;

        StopAutoStep();
        _activeExtremum = selected;

        _isSyncingUI = true;
        ComboActiveExtremum.SelectedItem = selected;
        _isSyncingUI = false;

        BindActiveExtremum(resetPlotZoom: false, initialStepIndex: 0);
    }

    private void GridSteps_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingUI) return;
        if (_activeExtremum == null || GridSteps.SelectedIndex < 0) return;

        StopAutoStep();
        ApplyStepIndex(GridSteps.SelectedIndex);
    }

    private void SliderStep_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSyncingUI) return;
        if (_activeExtremum == null) return;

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
        if (_activeExtremum != null && _activeExtremum.Steps.Count > 0)
        {
            ApplyStepIndex(_activeExtremum.Steps.Count - 1);
        }
    }

    private void BtnAutoStep_Click(object sender, RoutedEventArgs e)
    {
        if (_activeExtremum == null || _activeExtremum.Steps.Count == 0)
        {
            MessageBox.Show("Сначала выполните расчёт («▶ Рассчитать»), чтобы получить траекторию шагов метода Ньютона.",
                "Нет шагов для воспроизведения", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (_autoTimer.IsEnabled)
        {
            StopAutoStep();
            StatusMessage.Text = $"Пошаговая анимация приостановлена на шаге {_currentStepIndex + 1} из {_activeExtremum.Steps.Count}.";
            return;
        }

        if (_currentStepIndex >= _activeExtremum.Steps.Count - 1)
        {
            ApplyStepIndex(0);
        }

        _autoTimer.Start();
        BtnAutoStep.Content = "⏸ Пауза";
        BtnAutoStep.Background = new SolidColorBrush(Color.FromRgb(217, 119, 6));
        StatusMessage.Text = "Запущен автоматический пошаговый просмотр сходимости точки к экстремуму...";
    }

    private void AutoTimer_Tick(object? sender, EventArgs e)
    {
        if (_activeExtremum == null || _activeExtremum.Steps.Count == 0)
        {
            StopAutoStep();
            return;
        }

        if (_currentStepIndex < _activeExtremum.Steps.Count - 1)
        {
            ApplyStepIndex(_currentStepIndex + 1);
        }

        if (_currentStepIndex >= _activeExtremum.Steps.Count - 1)
        {
            StopAutoStep();
            StatusMessage.Text = $"Сходимость достигнута: x* = {_activeExtremum.FormattedX}, f(x*) = {_activeExtremum.FormattedY} за {_activeExtremum.IterationsCount} шаг(ов).";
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

    private void RefreshBindingsAfterClearPlotOnly()
    {
        _isSyncingUI = true;
        try
        {
            GridExtrema.ItemsSource = null;
            ComboActiveExtremum.ItemsSource = null;
            GridSteps.ItemsSource = null;

            SliderStep.Maximum = 0;
            SliderStep.Value = 0;
            SliderStep.IsEnabled = false;
            TxtStepStatus.Text = "Шаг: —";
            TxtStepsCount.Text = "Шагов: 0";
            TxtSummaryMetrics.Text = "—";

            TxtActiveTitle.Text = "ДЕТАЛИ ВЫБРАННОГО ЭКСТРЕМУМА";
            TxtActiveTitle.Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129));
            TxtDetailKind.Text = "—";
            TxtDetailCoords.Text = "—";
            TxtDetailDerivatives.Text = "—";
            TxtDetailConvergence.Text = "—";
            TxtDetailMessage.Text = "Нажмите «Рассчитать» для поиска экстремумов методом Ньютона.";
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
        _extrema.Clear();
        _activeExtremum = null;
        _currentStepIndex = 0;

        RefreshBindingsAfterClearPlotOnly();
        PlotControl.Clear();
        StatusMessage.Text = "График, таблицы и протокол шагов очищены.";
    }

    private void ComboPresets_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSuppressingPresetEvent || TxtFormula == null) return;
        if (ComboPresets.SelectedItem is not ComboBoxItem item || item.Content is not string expr) return;

        switch (expr)
        {
            case "x^2 - 4*x + 3":
                ApplyExample("x^2 - 4*x + 3", "0", "5", "0.0001", "0.5");
                break;
            case "x^3 - 3*x":
                ApplyExample("x^3 - 3*x", "-2.5", "2.5", "0.0001", "2.0");
                break;
            case "sin(x) + 0.2*x":
                ApplyExample("sin(x) + 0.2*x", "-4", "4", "0.0001", "1.0");
                break;
            case "x^4 - 4*x^2 + x":
                ApplyExample("x^4 - 4*x^2 + x", "-2.3", "2.3", "0.0001", "2.0");
                break;
            case "exp(0.5*x) + exp(-x)":
                ApplyExample("exp(0.5*x) + exp(-x)", "-2", "3", "0.0001", "2.2");
                break;
        }
    }

    private void ApplyExample(string formula, string a, string b, string eps, string x0)
    {
        _isSuppressingPresetEvent = true;
        try
        {
            TxtFormula.Text = formula;
            TxtA.Text = a;
            TxtB.Text = b;
            TxtEpsilon.Text = eps;
            TxtInitialX0.Text = x0;
            ComboPresets.SelectedIndex = -1;
        }
        finally
        {
            _isSuppressingPresetEvent = false;
        }

        BtnCalculate_Click(this, new RoutedEventArgs());
    }

    private void MenuExample1_Click(object sender, RoutedEventArgs e) =>
        ApplyExample("x^2 - 4*x + 3", "0", "5", "0.0001", "0.5");

    private void MenuExample2_Click(object sender, RoutedEventArgs e) =>
        ApplyExample("x^3 - 3*x", "-2.5", "2.5", "0.0001", "2.0");

    private void MenuExample3_Click(object sender, RoutedEventArgs e) =>
        ApplyExample("sin(x) + 0.2*x", "-4", "4", "0.0001", "1.0");

    private void MenuExample4_Click(object sender, RoutedEventArgs e) =>
        ApplyExample("x^4 - 4*x^2 + x", "-2.3", "2.3", "0.0001", "2.0");

    private void MenuExample5_Click(object sender, RoutedEventArgs e) =>
        ApplyExample("exp(0.5*x) + exp(-x)", "-2", "3", "0.0001", "2.2");

    private void MenuExportSteps_Click(object sender, RoutedEventArgs e)
    {
        if (_activeExtremum == null || _activeExtremum.Steps.Count == 0)
        {
            MessageBox.Show("Нет данных протокола шагов для экспорта. Сначала выполните расчёт.",
                "Экспорт протокола", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dlg = new SaveFileDialog
        {
            Title = "Экспорт пошагового протокола метода Ньютона",
            Filter = "CSV файл (*.csv)|*.csv|Текстовый файл (*.txt)|*.txt",
            FileName = $"Newton_Steps_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        };

        if (dlg.ShowDialog() != true) return;

        try
        {
            var sb = new StringBuilder();
            sb.AppendLine($"# Функция f(x):;{_currentFormula}");
            sb.AppendLine($"# Интервал [a, b]:;[{_currentA:G6}; {_currentB:G6}]");
            sb.AppendLine($"# Найденная точка:;{_activeExtremum.FormattedKind} (x* = {_activeExtremum.FormattedX}; f(x*) = {_activeExtremum.FormattedY})");
            sb.AppendLine("Шаг k;x_k;f(x_k);f'(x_k);f''(x_k);x_{k+1};|x_{k+1}-x_k|;Статус");

            foreach (var s in _activeExtremum.Steps)
            {
                sb.AppendLine($"{s.StepNumber};{s.FormattedX};{s.FormattedFX};{s.FormattedF1};{s.FormattedF2};{s.FormattedNextX};{s.FormattedDelta};{s.FormattedStatus}");
            }

            File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            StatusMessage.Text = $"Протокол шагов сохранён в файл: {dlg.FileName}";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка при сохранении файла:\n{ex.Message}", "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MenuExportExtrema_Click(object sender, RoutedEventArgs e)
    {
        if (_extrema.Count == 0)
        {
            MessageBox.Show("Список найденных экстремумов пуст. Сначала выполните расчёт.",
                "Экспорт экстремумов", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dlg = new SaveFileDialog
        {
            Title = "Экспорт найденных экстремумов",
            Filter = "CSV файл (*.csv)|*.csv|Текстовый файл (*.txt)|*.txt",
            FileName = $"Newton_Extrema_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        };

        if (dlg.ShowDialog() != true) return;

        try
        {
            var sb = new StringBuilder();
            sb.AppendLine($"# Функция f(x):;{_currentFormula}");
            sb.AppendLine($"# Интервал [a, b]:;[{_currentA:G6}; {_currentB:G6}]");
            sb.AppendLine("Тип;x*;f(x*);f'(x*);f''(x*);Начальная x0;Шагов;Точность |Δx|");

            foreach (var ext in _extrema)
            {
                sb.AppendLine($"{ext.FormattedKind};{ext.FormattedX};{ext.FormattedY};{ext.FormattedF1};{ext.FormattedF2};{ext.FormattedInitialX};{ext.IterationsCount};{ext.FormattedDelta}");
            }

            File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            StatusMessage.Text = $"Таблица экстремумов сохранена в файл: {dlg.FileName}";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка при сохранении файла:\n{ex.Message}", "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MenuClose_Click(object sender, RoutedEventArgs e) => Close();

    private void MenuHelpTask_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            "Лабораторная работа №7 — Метод Ньютона (поиск экстремумов)\n\n" +
            "Задание:\n" +
            "1. Реализовать алгоритм поиска экстремумов (локальных минимумов и максимумов) функции f(x) на интервале [a; b] с заданной точностью e методом Ньютона.\n" +
            "2. Обеспечить ввод аналитической формулы f(x), границ a и b, точности e и (опционально) начального приближения x0.\n" +
            "3. Визуализировать график функции на координатной сетке и реализовать интерактивный «пошаговый» просмотр схождения точки к экстремуму на графике.\n" +
            "4. Реализовать верхнее меню (MenuStrip) и отказоустойчивую обработку некорректного ввода.",
            "Задание к ЛР №7",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void MenuHelpTheory_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            "Метод Ньютона второго порядка для поиска экстремума:\n\n" +
            "Необходимое условие локального экстремума дифференцируемой функции: f'(x*) = 0.\n" +
            "Применяя метод касательных Ньютона к уравнению f'(x) = 0, в точке x_k функция раскладывается в квадратичную параболу Тейлора:\n" +
            "   q_k(x) = f(x_k) + f'(x_k)·(x − x_k) + ½·f''(x_k)·(x − x_k)².\n\n" +
            "Вершина этой аппроксимирующей параболы даёт следующую точку:\n" +
            "   x_{k+1} = x_k − f'(x_k) / f''(x_k).\n\n" +
            "Достаточное условие второго порядка:\n" +
            "• f''(x*) > 0 — точка локального минимума;\n" +
            "• f''(x*) < 0 — точка локального максимума.\n\n" +
            "На квадратичных функциях метод Ньютона находит точный экстремум за 1 шаг, а вблизи невырожденного экстремума обладает квадратичной скоростью сходимости.",
            "Теория — Метод Ньютона",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}
