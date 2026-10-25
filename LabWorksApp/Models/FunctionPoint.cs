namespace LabWorksApp.Models;

public enum FunctionPointType
{
    Minimum,
    Maximum,
    Root
}

public class FunctionPoint
{
    public FunctionPointType Type { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public string Interval { get; set; } = string.Empty;
    public int Iterations { get; set; }

    public string FormattedType => Type switch
    {
        FunctionPointType.Minimum => "Локальный минимум",
        FunctionPointType.Maximum => "Локальный максимум",
        FunctionPointType.Root => "Смена знака (корень f(x)=0)",
        _ => "Точка"
    };

    public string FormattedX => X.ToString("F6");
    public string FormattedY => Math.Abs(Y) < 1e-12 ? "0.000000" : Y.ToString("F6");

    public string BadgeColorHex => Type switch
    {
        FunctionPointType.Minimum => "#0284C7", // Голубой/синий
        FunctionPointType.Maximum => "#DC2626", // Красный
        FunctionPointType.Root => "#16A34A",    // Зеленый
        _ => "#64748B"
    };
}
