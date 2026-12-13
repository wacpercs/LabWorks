namespace LabWorksApp.Models;

public enum SlaeMethodType
{
    Gauss,
    GaussJordan,
    Cramer
}

public enum SlaeEquationForm
{
    AXPlusBEqualsZero, // A * X + B = 0  =>  A * X = -B
    AXEqualsB          // A * X = B
}

public class SlaeMethodResult
{
    public SlaeMethodType MethodType { get; set; }
    public string MethodName { get; set; } = string.Empty;
    public double[] Solution { get; set; } = Array.Empty<double>();

    public int DeterminantSign { get; set; }
    public double DeterminantLogAbs { get; set; }
    public double Determinant { get; set; }

    public double MaxResidual { get; set; }
    public double ElapsedMilliseconds { get; set; }
    public double CpuMilliseconds { get; set; }
    public bool IsSuccess { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;

    public string FormattedTime => ElapsedMilliseconds < 1.0
        ? $"{ElapsedMilliseconds * 1000.0:F1} мкс"
        : $"{ElapsedMilliseconds:F3} мс";

    public string FormattedCpuTime => CpuMilliseconds <= 0.0
        ? "< 0.001 мс"
        : CpuMilliseconds < 1.0
            ? $"{CpuMilliseconds * 1000.0:F1} мкс"
            : $"{CpuMilliseconds:F3} мс";

    public string FormattedDeterminant
    {
        get
        {
            if (DeterminantSign == 0) return "0";
            if (double.IsInfinity(Determinant) || double.IsNaN(Determinant) || Math.Abs(Determinant) > 1e10)
            {
                double exp10 = DeterminantLogAbs / Math.Log(10.0);
                string sign = DeterminantSign < 0 ? "-" : "";
                return $"{sign}~10^{exp10:F2}";
            }
            return Determinant.ToString("G6");
        }
    }

    public string FormattedResidual => IsSuccess ? MaxResidual.ToString("E3") : "—";
    public string FormattedStatus => IsSuccess ? "Решено ✓" : ErrorMessage;

    public string EndpointsSummary
    {
        get
        {
            if (!IsSuccess || Solution.Length == 0) return "—";
            if (Solution.Length == 1) return $"X1 = {Solution[0]:F4}";
            if (Solution.Length == 2) return $"X1 = {Solution[0]:F4}; X2 = {Solution[1]:F4}";
            return $"X1 = {Solution[0]:F4}; ...; X{Solution.Length} = {Solution[^1]:F4}";
        }
    }
}

public class SlaeSolutionRow
{
    public int Index { get; set; }
    public string UnknownName { get; set; } = string.Empty;
    public string GaussValue { get; set; } = "—";
    public string GaussJordanValue { get; set; } = "—";
    public string CramerValue { get; set; } = "—";
}
