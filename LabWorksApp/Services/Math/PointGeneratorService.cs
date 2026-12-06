namespace LabWorksApp.Services.Mathematics;

/// <summary>
/// Генератор независимых случайных координат (X, Y) в заданных пользователем границах [от; до] размером n.
/// </summary>
public class PointGeneratorService
{
    public const int MinPoints = 2;
    public const int MaxPoints = 10_000;

    public List<(double X, double Y)> GenerateRandomPoints(
        double xMin,
        double xMax,
        double yMin,
        double yMax,
        int count)
    {
        if (double.IsNaN(xMin) || double.IsInfinity(xMin) ||
            double.IsNaN(xMax) || double.IsInfinity(xMax) ||
            double.IsNaN(yMin) || double.IsInfinity(yMin) ||
            double.IsNaN(yMax) || double.IsInfinity(yMax))
        {
            throw new ArgumentException("Границы диапазонов X и Y должны быть конечными вещественными числами.");
        }

        if (count < MinPoints || count > MaxPoints)
            throw new ArgumentOutOfRangeException(nameof(count), $"Количество точек n должно быть от {MinPoints} до {MaxPoints:N0}.");

        if (xMin > xMax) (xMin, xMax) = (xMax, xMin);
        if (yMin > yMax) (yMin, yMax) = (yMax, yMin);

        if (Math.Abs(xMax - xMin) < 1e-9)
            throw new ArgumentException("Диапазон X [от; до] не должен вырождаться в одно значение (для расчёта МНК нужен разброс по X).");

        var rng = Random.Shared;
        var points = new List<(double X, double Y)>(count);

        for (int i = 0; i < count; i++)
        {
            double x = Math.Round(xMin + rng.NextDouble() * (xMax - xMin), 2);
            double y = Math.Round(yMin + rng.NextDouble() * (yMax - yMin), 2);
            points.Add((x, y));
        }

        return points;
    }
}
