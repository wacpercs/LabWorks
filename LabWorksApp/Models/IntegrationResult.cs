namespace LabWorksApp.Models;

public class IntegrationResult
{
    public IntegrationMethodType MethodType { get; set; }
    public RectangleVariant? RectVariant { get; set; }
    public string MethodName { get; set; } = string.Empty;

    public double A { get; set; }
    public double B { get; set; }
    public double Epsilon { get; set; }

    public double IntegralValue { get; set; }
    public int OptimalPartitions { get; set; }
    public double OptimalStepH { get; set; }
    public double AchievedError { get; set; }
    public int FunctionEvaluationsCount { get; set; }
    public double ElapsedMilliseconds { get; set; }
    public bool IsConverged { get; set; }
    public string Message { get; set; } = string.Empty;

    public IReadOnlyList<IntegrationStep> History { get; set; } = Array.Empty<IntegrationStep>();

    public string FormattedValue => IntegralValue.ToString("F6");
    public string FormattedPartitions => OptimalPartitions.ToString("N0");
    public string FormattedStepH => OptimalStepH.ToString("F6");
    public string FormattedError => double.IsNaN(AchievedError) ? "—" : AchievedError.ToString("E4");
    public string FormattedTime => ElapsedMilliseconds < 1.0
        ? $"{ElapsedMilliseconds * 1000.0:F1} мкс"
        : $"{ElapsedMilliseconds:F3} мс";
    public string FormattedStatus => IsConverged ? "Точность достигнута" : "Лимит разбиений";
}
