namespace LabWorksApp.Models;

public class LeastSquaresResult
{
    public int Degree { get; set; }
    public string Title { get; set; } = string.Empty;
    public double[] Coefficients { get; set; } = Array.Empty<double>();
    public string FormulaText { get; set; } = string.Empty;

    public double SumSquaredErrors { get; set; }
    public double RootMeanSquaredError { get; set; }
    public double RSquared { get; set; }
    public int PointCount { get; set; }
    public double ElapsedMilliseconds { get; set; }

    public double A0 => Coefficients.Length > 0 ? Coefficients[0] : 0.0;
    public double A1 => Coefficients.Length > 1 ? Coefficients[1] : 0.0;
    public double A2 => Coefficients.Length > 2 ? Coefficients[2] : 0.0;

    public double Evaluate(double x)
    {
        double result = 0.0;
        for (int i = Coefficients.Length - 1; i >= 0; i--)
        {
            result = result * x + Coefficients[i];
        }
        return result;
    }

    public string FormattedA0 => A0.ToString("F4");
    public string FormattedA1 => A1.ToString("F4");
    public string FormattedA2 => Degree >= 2 ? A2.ToString("F4") : "—";
    public string FormattedSSE => SumSquaredErrors.ToString("F4");
    public string FormattedRMSE => RootMeanSquaredError.ToString("F4");
    public string FormattedR2 => RSquared.ToString("F4");
    public string FormattedTime => ElapsedMilliseconds < 1.0
        ? $"{ElapsedMilliseconds * 1000.0:F1} мкс"
        : $"{ElapsedMilliseconds:F3} мс";
}
