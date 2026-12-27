namespace LabWorksApp.Models;

public enum CoordinateOptimizationGoal
{
    Minimum,
    Maximum
}

public enum AxisSelectionStrategy
{
    Cyclic,
    SteepestPartialDerivative,
    RandomAxis
}

public enum OneDimensionalSearchMethod
{
    GoldenSection,
    Dichotomy,
    Newton
}

public enum CoordinateAxis
{
    X,
    Y
}

public class CoordinateDescentStep
{
    public int StepNumber { get; set; }
    public int CycleNumber { get; set; }
    public CoordinateAxis Axis { get; set; }

    public double StartX { get; set; }
    public double StartY { get; set; }
    public double StartF { get; set; }

    public double EndX { get; set; }
    public double EndY { get; set; }
    public double EndF { get; set; }

    public double PartialDerivativeX { get; set; }
    public double PartialDerivativeY { get; set; }

    public double StepLength => double.Hypot(EndX - StartX, EndY - StartY);
    public double DeltaF => Math.Abs(EndF - StartF);
    public int LineSearchIterations { get; set; }
    public bool IsConvergedStep { get; set; }

    public string FormattedAxis => Axis == CoordinateAxis.X ? "OX (по x)" : "OY (по y)";
    public string ShortAxis => Axis == CoordinateAxis.X ? "OX" : "OY";
    public string FormattedStartPoint => $"({StartX:F5}; {StartY:F5})";
    public string FormattedEndPoint => $"({EndX:F5}; {EndY:F5})";
    public string FormattedStartF => Math.Abs(StartF) < 1e-12 ? "0.000000" : StartF.ToString("F6");
    public string FormattedEndF => Math.Abs(EndF) < 1e-12 ? "0.000000" : EndF.ToString("F6");
    public string FormattedStepLength => StepLength.ToString("E3");
    public string FormattedDeltaF => DeltaF.ToString("E3");
    public string FormattedGrad => $"({PartialDerivativeX:E2}; {PartialDerivativeY:E2})";
    public string FormattedStatus => IsConvergedStep
        ? "Сходимость ✓"
        : StepLength < 1e-12
            ? "Без сдвига по оси"
            : $"Шаг вдоль {ShortAxis}";
}

public class CoordinateDescentResult
{
    public CoordinateOptimizationGoal Goal { get; set; }
    public AxisSelectionStrategy Strategy { get; set; }
    public OneDimensionalSearchMethod LineMethod { get; set; }

    public double InitialX { get; set; }
    public double InitialY { get; set; }
    public double InitialF { get; set; }

    public double BestX { get; set; }
    public double BestY { get; set; }
    public double BestF { get; set; }

    public double GradX { get; set; }
    public double GradY { get; set; }
    public double GradientNorm => double.Hypot(GradX, GradY);

    public int TotalSteps { get; set; }
    public int LineSearchTotalIterations { get; set; }
    public int FunctionEvaluationsCount { get; set; }
    public double ElapsedMilliseconds { get; set; }
    public bool IsConverged { get; set; }
    public string SummaryMessage { get; set; } = string.Empty;

    public IReadOnlyList<CoordinateDescentStep> Steps { get; set; } = Array.Empty<CoordinateDescentStep>();

    public string FormattedGoal => Goal == CoordinateOptimizationGoal.Minimum
        ? "Локальный минимум (спуск)"
        : "Локальный максимум (подъём)";

    public string ShortGoal => Goal == CoordinateOptimizationGoal.Minimum ? "Min" : "Max";

    public string FormattedStrategy => Strategy switch
    {
        AxisSelectionStrategy.Cyclic => "Циклический (X → Y)",
        AxisSelectionStrategy.SteepestPartialDerivative => "Макс. |∂f/∂x_i| (Гаусс — Саусвелл)",
        AxisSelectionStrategy.RandomAxis => "Случайный выбор оси",
        _ => "Циклический"
    };

    public string FormattedLineMethod => LineMethod switch
    {
        OneDimensionalSearchMethod.GoldenSection => "Золотое сечение",
        OneDimensionalSearchMethod.Dichotomy => "Половинное деление (дихотомия)",
        OneDimensionalSearchMethod.Newton => "Метод Ньютона",
        _ => "Золотое сечение"
    };

    public string FormattedInitialPoint => $"({InitialX:F4}; {InitialY:F4})";
    public string FormattedInitialF => Math.Abs(InitialF) < 1e-12 ? "0.000000" : InitialF.ToString("F6");
    public string FormattedBestPoint => $"x* = {BestX:F6};  y* = {BestY:F6}";
    public string FormattedBestF => Math.Abs(BestF) < 1e-12 ? "0.000000" : BestF.ToString("F6");
    public string FormattedGrad => $"({GradX:E2}; {GradY:E2})  |  ‖∇f‖ = {GradientNorm:E2}";

    public string FormattedTime => ElapsedMilliseconds < 1.0
        ? $"{ElapsedMilliseconds * 1000.0:F1} мкс"
        : $"{ElapsedMilliseconds:F3} мс";
}
