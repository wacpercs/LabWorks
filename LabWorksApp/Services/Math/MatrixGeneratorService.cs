namespace LabWorksApp.Services.Mathematics;

/// <summary>
/// Генератор случайных квадратных матриц A (N x N, 2 <= N <= 50) и векторов B
/// с проверкой невырожденности (det(A) != 0).
/// </summary>
public class MatrixGeneratorService
{
    public (double[,] A, double[] B) Generate(int n, double minVal, double maxVal, bool integersOnly = true)
    {
        if (n < SlaeSolverService.MinDimension || n > SlaeSolverService.MaxDimension)
            throw new ArgumentOutOfRangeException(nameof(n), $"Размер матрицы N должен быть от {SlaeSolverService.MinDimension} до {SlaeSolverService.MaxDimension}.");

        if (double.IsNaN(minVal) || double.IsInfinity(minVal) || double.IsNaN(maxVal) || double.IsInfinity(maxVal))
            throw new ArgumentException("Границы генерации коэффициентов должны быть конечными числами.");

        if (minVal > maxVal)
            (minVal, maxVal) = (maxVal, minVal);

        if (Math.Abs(minVal) < 1e-12 && Math.Abs(maxVal) < 1e-12)
            throw new ArgumentException("Диапазон значений не может состоять только из одного нуля.");

        var rng = Random.Shared;
        var a = new double[n, n];
        var b = new double[n];

        for (int attempt = 0; attempt < 8; attempt++)
        {
            for (int i = 0; i < n; i++)
            {
                b[i] = NextValue(rng, minVal, maxVal, integersOnly);
                for (int j = 0; j < n; j++)
                {
                    a[i, j] = NextValue(rng, minVal, maxVal, integersOnly);
                }
            }

            if (SlaeSolverService.ComputeDeterminantLog(a).Sign != 0)
            {
                return (a, b);
            }
        }

        // Резервный сдвиг диагонали, если за 8 попыток случайно выпали линейно зависимые строки
        double boost = Math.Max(1.0, Math.Abs(maxVal - minVal) * 0.5);
        for (int i = 0; i < n; i++)
        {
            a[i, i] += (a[i, i] >= 0 ? boost : -boost);
        }

        return (a, b);
    }

    private static double NextValue(Random rng, double minVal, double maxVal, bool integersOnly)
    {
        if (integersOnly)
        {
            int lo = (int)Math.Ceiling(minVal);
            int hi = (int)Math.Floor(maxVal);
            if (lo <= hi)
            {
                return rng.Next(lo, hi + 1);
            }
        }

        return Math.Round(minVal + rng.NextDouble() * (maxVal - minVal), 2);
    }
}
