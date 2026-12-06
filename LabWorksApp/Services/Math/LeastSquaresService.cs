using System.Diagnostics;
using System.Globalization;
using System.Text;
using LabWorksApp.Models;

namespace LabWorksApp.Services.Mathematics;

/// <summary>
/// Сервис аппроксимации экспериментальных данных методом наименьших квадратов (МНК)
/// для линейной (n = 1) и квадратичной (n = 2) моделей.
/// </summary>
public class LeastSquaresService
{
    public LeastSquaresResult Fit(IReadOnlyList<DataPointItem> items, int degree)
    {
        ArgumentNullException.ThrowIfNull(items);
        var tuples = items.Select(p => (p.X, p.Y)).ToList();
        return Fit(tuples, degree);
    }

    public LeastSquaresResult Fit(IReadOnlyList<(double X, double Y)> points, int degree)
    {
        ArgumentNullException.ThrowIfNull(points);

        if (degree is not (1 or 2))
            throw new ArgumentOutOfRangeException(nameof(degree), "Поддерживаются только степени аппроксимации n = 1 (линейная) и n = 2 (квадратичная).");

        int minPoints = degree + 1;
        if (points.Count < minPoints)
            throw new InvalidOperationException($"Для аппроксимации степени n = {degree} требуется минимум {minPoints} точки (сейчас: {points.Count}).");

        for (int i = 0; i < points.Count; i++)
        {
            if (double.IsNaN(points[i].X) || double.IsInfinity(points[i].X) ||
                double.IsNaN(points[i].Y) || double.IsInfinity(points[i].Y))
            {
                throw new ArgumentException($"Точка №{i + 1} содержит некорректные (NaN/Infinity) координаты.");
            }
        }

        int distinctX = CountDistinctX(points);
        if (distinctX < minPoints)
        {
            throw new InvalidOperationException(
                $"Для аппроксимации степени n = {degree} необходимо не менее {minPoints} различных значений X (сейчас уникальных X: {distinctX}).");
        }

        var sw = Stopwatch.StartNew();

        int m = points.Count;
        double meanX = points.Average(p => p.X);
        double scaleX = points.Max(p => Math.Abs(p.X - meanX));
        if (scaleX < 1e-15) scaleX = 1.0;

        int size = degree + 1;
        var gram = new double[size, size];
        var rhs = new double[size];

        // Нормализация и сдвиг u = (x - meanX) / scaleX в [-1, 1] устраняют потерю точности как при малых, так и при больших X
        var powerSums = new double[2 * degree + 1];
        for (int i = 0; i < m; i++)
        {
            double u = (points[i].X - meanX) / scaleX;
            double y = points[i].Y;

            double uPow = 1.0;
            for (int k = 0; k <= 2 * degree; k++)
            {
                powerSums[k] += uPow;
                if (k <= degree)
                {
                    rhs[k] += y * uPow;
                }
                uPow *= u;
            }
        }

        for (int row = 0; row < size; row++)
        {
            for (int col = 0; col < size; col++)
            {
                gram[row, col] = powerSums[row + col];
            }
        }

        double[] centered = SolveLinearSystem(gram, rhs);
        double[] coeffs = ConvertFromCentered(centered, meanX, scaleX, degree);

        // Метрики качества модели
        double meanY = points.Average(p => p.Y);
        double sse = 0.0;
        double sst = 0.0;

        for (int i = 0; i < m; i++)
        {
            double predicted = EvaluatePolynomial(coeffs, points[i].X);
            double err = points[i].Y - predicted;
            sse += err * err;

            double diffMean = points[i].Y - meanY;
            sst += diffMean * diffMean;
        }

        double rmse = Math.Sqrt(sse / m);
        double r2 = sst < 1e-15
            ? (sse < 1e-12 ? 1.0 : 0.0)
            : Math.Max(0.0, 1.0 - sse / sst);

        sw.Stop();

        return new LeastSquaresResult
        {
            Degree = degree,
            Title = degree == 1 ? "Линейная аппроксимация (n = 1)" : "Квадратичная аппроксимация (n = 2)",
            Coefficients = coeffs,
            FormulaText = FormatFormula(coeffs),
            SumSquaredErrors = sse,
            RootMeanSquaredError = rmse,
            RSquared = r2,
            PointCount = m,
            ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds
        };
    }

    public static double EvaluatePolynomial(double[] coeffs, double x)
    {
        double res = 0.0;
        for (int i = coeffs.Length - 1; i >= 0; i--)
        {
            res = res * x + coeffs[i];
        }
        return res;
    }

    public static string FormatFormula(double[] coeffs)
    {
        var sb = new StringBuilder("y = ");
        bool hasTerms = false;

        for (int p = coeffs.Length - 1; p >= 0; p--)
        {
            double c = coeffs[p];
            if (Math.Abs(c) < 1e-9) continue;

            string absFormatted = FormatCoeff(Math.Abs(c));
            if (!hasTerms)
            {
                if (c < 0) sb.Append('-');
            }
            else
            {
                sb.Append(c >= 0 ? " + " : " - ");
            }

            if (p == 0)
            {
                sb.Append(absFormatted);
            }
            else if (p == 1)
            {
                if (Math.Abs(Math.Abs(c) - 1.0) > 1e-9)
                    sb.Append(absFormatted).Append('*');
                sb.Append('x');
            }
            else
            {
                if (Math.Abs(Math.Abs(c) - 1.0) > 1e-9)
                    sb.Append(absFormatted).Append('*');
                sb.Append("x^").Append(p);
            }

            hasTerms = true;
        }

        if (!hasTerms)
            sb.Append('0');

        return sb.ToString();
    }

    private static string FormatCoeff(double val)
    {
        if (val is >= 0.0001 and < 100_000)
            return val.ToString("0.####", CultureInfo.InvariantCulture);
        return val.ToString("G4", CultureInfo.InvariantCulture);
    }

    private static int CountDistinctX(IReadOnlyList<(double X, double Y)> points)
    {
        var sorted = points.Select(p => p.X).OrderBy(x => x).ToList();
        if (sorted.Count == 0) return 0;

        int distinct = 1;
        double last = sorted[0];
        for (int i = 1; i < sorted.Count; i++)
        {
            if (Math.Abs(sorted[i] - last) > 1e-12)
            {
                distinct++;
                last = sorted[i];
            }
        }
        return distinct;
    }

    private static double[] ConvertFromCentered(double[] c, double m, double scale, int degree)
    {
        double c1 = c[1] / scale;
        if (degree == 1)
        {
            return
            [
                c[0] - c1 * m,
                c1
            ];
        }

        double c2 = c[2] / (scale * scale);
        return
        [
            c[0] - c1 * m + c2 * m * m,
            c1 - 2.0 * c2 * m,
            c2
        ];
    }

    private static double[] SolveLinearSystem(double[,] matrix, double[] rhs)
    {
        int n = rhs.Length;
        var a = (double[,])matrix.Clone();
        var b = (double[])rhs.Clone();

        for (int col = 0; col < n; col++)
        {
            int pivotRow = col;
            double maxVal = Math.Abs(a[col, col]);
            for (int row = col + 1; row < n; row++)
            {
                double val = Math.Abs(a[row, col]);
                if (val > maxVal)
                {
                    maxVal = val;
                    pivotRow = row;
                }
            }

            if (maxVal < 1e-14)
                throw new InvalidOperationException("Система нормальных уравнений вырождена. Проверьте, что точки имеют достаточный разброс по X.");

            if (pivotRow != col)
            {
                for (int k = col; k < n; k++)
                {
                    (a[col, k], a[pivotRow, k]) = (a[pivotRow, k], a[col, k]);
                }
                (b[col], b[pivotRow]) = (b[pivotRow], b[col]);
            }

            for (int row = col + 1; row < n; row++)
            {
                double factor = a[row, col] / a[col, col];
                for (int k = col; k < n; k++)
                {
                    a[row, k] -= factor * a[col, k];
                }
                b[row] -= factor * b[col];
            }
        }

        var x = new double[n];
        for (int row = n - 1; row >= 0; row--)
        {
            double sum = b[row];
            for (int k = row + 1; k < n; k++)
            {
                sum -= a[row, k] * x[k];
            }
            x[row] = sum / a[row, row];
        }

        return x;
    }
}
