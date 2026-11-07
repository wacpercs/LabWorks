namespace LabWorksApp.Models;

public enum NewtonSearchMode
{
    AllExtrema,
    MinimumOnly,
    MaximumOnly,
    FromInitialPoint
}

public enum ExtremumKind
{
    Minimum,
    Maximum,
    Inflection
}

public class NewtonStep
{
    public int StepNumber { get; set; }
    public double X { get; set; }
    public double FX { get; set; }
    public double FirstDerivative { get; set; }
    public double SecondDerivative { get; set; }
    public double NextX { get; set; }
    public double NextFX { get; set; }
    public double StepDelta => Math.Abs(NextX - X);
    public double DampingAlpha { get; set; } = 1.0;
    public bool IsConvergedStep { get; set; }

    public string FormattedX => X.ToString("F6");
    public string FormattedFX => FX.ToString("F6");
    public string FormattedF1 => FirstDerivative.ToString("E4");
    public string FormattedF2 => SecondDerivative.ToString("F6");
    public string FormattedNextX => double.IsNaN(NextX) ? "—" : NextX.ToString("F6");
    public string FormattedDelta => double.IsNaN(NextX) ? "—" : StepDelta.ToString("E4");
    public string FormattedStatus => IsConvergedStep
        ? "Сходимость ✓"
        : DampingAlpha < 0.999
            ? $"Демпф. шаг (α={DampingAlpha:G3})"
            : "Шаг Ньютона";
}

public class NewtonExtremumResult
{
    public ExtremumKind Kind { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double FirstDerivative { get; set; }
    public double SecondDerivative { get; set; }
    public double InitialX { get; set; }
    public int IterationsCount { get; set; }
    public double AchievedDelta { get; set; }
    public bool IsConverged { get; set; }
    public string Message { get; set; } = string.Empty;
    public IReadOnlyList<NewtonStep> Steps { get; set; } = Array.Empty<NewtonStep>();

    public string FormattedKind => Kind switch
    {
        ExtremumKind.Minimum => "Локальный минимум",
        ExtremumKind.Maximum => "Локальный максимум",
        ExtremumKind.Inflection => "Точка перегиба (стац.)",
        _ => "Стационарная точка"
    };

    public string ShortKind => Kind switch
    {
        ExtremumKind.Minimum => "Min",
        ExtremumKind.Maximum => "Max",
        _ => "Стац."
    };

    public string FormattedX => X.ToString("F6");
    public string FormattedY => Math.Abs(Y) < 1e-12 ? "0.000000" : Y.ToString("F6");
    public string FormattedF1 => FirstDerivative.ToString("E3");
    public string FormattedF2 => SecondDerivative.ToString("F4");
    public string FormattedInitialX => InitialX.ToString("F4");
    public string FormattedDelta => AchievedDelta.ToString("E3");
    public string DisplayLabel => $"{ShortKind}: x* = {X:F5}, f(x*) = {Y:F5} (шагов: {IterationsCount})";
}

public class NewtonAnalysisResult
{
    public IReadOnlyList<NewtonExtremumResult> Extrema { get; set; } = Array.Empty<NewtonExtremumResult>();
    public int FunctionEvaluationsCount { get; set; }
    public double ElapsedMilliseconds { get; set; }
    public string SummaryMessage { get; set; } = string.Empty;

    public string FormattedTime => ElapsedMilliseconds < 1.0
        ? $"{ElapsedMilliseconds * 1000.0:F1} мкс"
        : $"{ElapsedMilliseconds:F3} мс";
}
