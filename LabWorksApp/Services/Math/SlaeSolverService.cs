using System.Diagnostics;
using System.Runtime.InteropServices;
using LabWorksApp.Models;

namespace LabWorksApp.Services.Mathematics;

/// <summary>
/// Решатель квадратных СЛАУ размера от 2x2 до 50x50 методами Гаусса, Жордана — Гаусса и Крамера
/// с поддержкой форм A*X + B = 0 и A*X = B и измерением точного и процессорного времени.
/// </summary>
public class SlaeSolverService
{
    public const int MinDimension = 2;
    public const int MaxDimension = 50;

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetThreadTimes(
        IntPtr hThread,
        out long lpCreationTime,
        out long lpExitTime,
        out long lpKernelTime,
        out long lpUserTime);

    public Task<SlaeMethodResult> SolveAsync(
        double[,] a,
        double[] b,
        SlaeMethodType method,
        SlaeEquationForm form = SlaeEquationForm.AXPlusBEqualsZero)
    {
        ValidateInputs(a, b);
        var aCopy = (double[,])a.Clone();
        var bCopy = (double[])b.Clone();
        return Task.Run(() => Solve(aCopy, bCopy, method, form));
    }

    public SlaeMethodResult Solve(
        double[,] a,
        double[] b,
        SlaeMethodType method,
        SlaeEquationForm form = SlaeEquationForm.AXPlusBEqualsZero)
    {
        ValidateInputs(a, b);

        int n = b.Length;
        var rhs = new double[n];
        for (int i = 0; i < n; i++)
        {
            rhs[i] = form == SlaeEquationForm.AXPlusBEqualsZero ? -b[i] : b[i];
        }

        double cpuStart = GetThreadCpuMilliseconds();
        var sw = Stopwatch.StartNew();

        try
        {
            var detInfo = ComputeDeterminantLog(a);
            if (detInfo.Sign == 0)
            {
                sw.Stop();
                double cpuElapsedZero = Math.Max(0.0, GetThreadCpuMilliseconds() - cpuStart);
                return new SlaeMethodResult
                {
                    MethodType = method,
                    MethodName = GetMethodName(method),
                    DeterminantSign = 0,
                    DeterminantLogAbs = double.NegativeInfinity,
                    Determinant = 0.0,
                    ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                    CpuMilliseconds = cpuElapsedZero,
                    IsSuccess = false,
                    ErrorMessage = "Матрица A вырождена (det(A) = 0): система не имеет единственного решения."
                };
            }

            double[] solution = method switch
            {
                SlaeMethodType.Gauss => SolveGaussCore(a, rhs),
                SlaeMethodType.GaussJordan => SolveGaussJordanCore(a, rhs),
                SlaeMethodType.Cramer => SolveCramerCore(a, rhs, detInfo),
                _ => throw new ArgumentOutOfRangeException(nameof(method))
            };

            sw.Stop();
            double cpuElapsed = Math.Max(0.0, GetThreadCpuMilliseconds() - cpuStart);

            double maxResidual = ComputeMaxResidual(a, b, solution, form);
            double rawDet = detInfo.LogAbs > 709.0
                ? detInfo.Sign * double.PositiveInfinity
                : detInfo.Sign * Math.Exp(detInfo.LogAbs);

            return new SlaeMethodResult
            {
                MethodType = method,
                MethodName = GetMethodName(method),
                Solution = solution,
                DeterminantSign = detInfo.Sign,
                DeterminantLogAbs = detInfo.LogAbs,
                Determinant = rawDet,
                MaxResidual = maxResidual,
                ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                CpuMilliseconds = cpuElapsed,
                IsSuccess = true,
                ErrorMessage = string.Empty
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            double cpuElapsed = Math.Max(0.0, GetThreadCpuMilliseconds() - cpuStart);
            return new SlaeMethodResult
            {
                MethodType = method,
                MethodName = GetMethodName(method),
                ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                CpuMilliseconds = cpuElapsed,
                IsSuccess = false,
                ErrorMessage = ex.Message
            };
        }
    }

    public static string GetMethodName(SlaeMethodType method) => method switch
    {
        SlaeMethodType.Gauss => "Метод Гаусса",
        SlaeMethodType.GaussJordan => "Метод Жордана — Гаусса",
        SlaeMethodType.Cramer => "Метод Крамера",
        _ => method.ToString()
    };

    public static (int Sign, double LogAbs) ComputeDeterminantLog(double[,] matrix)
    {
        int n = matrix.GetLength(0);
        var u = (double[,])matrix.Clone();
        double scale = GetMaxAbsElement(u);
        if (scale <= 0.0)
            return (0, double.NegativeInfinity);

        double tol = 1e-12 * scale;
        int sign = 1;
        double logAbs = 0.0;

        for (int col = 0; col < n; col++)
        {
            int pivotRow = col;
            double maxVal = Math.Abs(u[col, col]);
            for (int row = col + 1; row < n; row++)
            {
                double val = Math.Abs(u[row, col]);
                if (val > maxVal)
                {
                    maxVal = val;
                    pivotRow = row;
                }
            }

            if (maxVal <= tol)
                return (0, double.NegativeInfinity);

            if (pivotRow != col)
            {
                for (int k = col; k < n; k++)
                {
                    (u[col, k], u[pivotRow, k]) = (u[pivotRow, k], u[col, k]);
                }
                sign = -sign;
            }

            double pivot = u[col, col];
            if (pivot < 0) sign = -sign;
            logAbs += Math.Log(Math.Abs(pivot));

            for (int row = col + 1; row < n; row++)
            {
                double factor = u[row, col] / pivot;
                for (int k = col + 1; k < n; k++)
                {
                    u[row, k] -= factor * u[col, k];
                }
            }
        }

        return (sign, logAbs);
    }

    private static double[] SolveGaussCore(double[,] aSource, double[] rhsSource)
    {
        int n = rhsSource.Length;
        var a = (double[,])aSource.Clone();
        var b = (double[])rhsSource.Clone();
        double tol = 1e-12 * GetMaxAbsElement(a);
        if (tol <= 0.0)
            throw new InvalidOperationException("Матрица A вырождена (det(A) = 0).");

        // Прямой ход с выбором главного элемента по столбцу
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

            if (maxVal <= tol)
                throw new InvalidOperationException("Матрица A вырождена (det(A) = 0).");

            if (pivotRow != col)
            {
                for (int k = col; k < n; k++)
                {
                    (a[col, k], a[pivotRow, k]) = (a[pivotRow, k], a[col, k]);
                }
                (b[col], b[pivotRow]) = (b[pivotRow], b[col]);
            }

            double pivot = a[col, col];
            for (int row = col + 1; row < n; row++)
            {
                double factor = a[row, col] / pivot;
                for (int k = col + 1; k < n; k++)
                {
                    a[row, k] -= factor * a[col, k];
                }
                b[row] -= factor * b[col];
            }
        }

        // Обратный ход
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

    private static double[] SolveGaussJordanCore(double[,] aSource, double[] rhsSource)
    {
        int n = rhsSource.Length;
        var aug = new double[n, n + 1];
        for (int r = 0; r < n; r++)
        {
            for (int c = 0; c < n; c++)
                aug[r, c] = aSource[r, c];
            aug[r, n] = rhsSource[r];
        }

        double tol = 1e-12 * GetMaxAbsElement(aSource);
        if (tol <= 0.0)
            throw new InvalidOperationException("Матрица A вырождена (det(A) = 0).");

        for (int col = 0; col < n; col++)
        {
            int pivotRow = col;
            double maxVal = Math.Abs(aug[col, col]);
            for (int row = col + 1; row < n; row++)
            {
                double val = Math.Abs(aug[row, col]);
                if (val > maxVal)
                {
                    maxVal = val;
                    pivotRow = row;
                }
            }

            if (maxVal <= tol)
                throw new InvalidOperationException("Матрица A вырождена (det(A) = 0).");

            if (pivotRow != col)
            {
                for (int k = col; k <= n; k++)
                {
                    (aug[col, k], aug[pivotRow, k]) = (aug[pivotRow, k], aug[col, k]);
                }
            }

            double pivot = aug[col, col];
            for (int k = col; k <= n; k++)
            {
                aug[col, k] /= pivot;
            }

            // Исключаем и выше, и ниже главной диагонали
            for (int row = 0; row < n; row++)
            {
                if (row == col) continue;
                double factor = aug[row, col];
                if (factor == 0.0) continue;

                aug[row, col] = 0.0;
                for (int k = col + 1; k <= n; k++)
                {
                    aug[row, k] -= factor * aug[col, k];
                }
            }
        }

        var x = new double[n];
        for (int i = 0; i < n; i++)
        {
            x[i] = aug[i, n];
        }
        return x;
    }

    private static double[] SolveCramerCore(double[,] aSource, double[] rhs, (int Sign, double LogAbs) detA)
    {
        int n = rhs.Length;
        var x = new double[n];
        var work = new double[n, n];

        for (int targetCol = 0; targetCol < n; targetCol++)
        {
            Array.Copy(aSource, work, aSource.Length);
            for (int row = 0; row < n; row++)
            {
                work[row, targetCol] = rhs[row];
            }

            var detK = ComputeDeterminantLog(work);
            if (detK.Sign == 0)
            {
                x[targetCol] = 0.0;
            }
            else
            {
                double magnitude = Math.Exp(detK.LogAbs - detA.LogAbs);
                x[targetCol] = detK.Sign * detA.Sign * magnitude;
            }
        }

        return x;
    }

    private static void ValidateInputs(double[,] a, double[] b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        int rows = a.GetLength(0);
        int cols = a.GetLength(1);

        if (rows != cols)
            throw new ArgumentException($"Матрица A должна быть квадратной (сейчас: {rows}x{cols}).");

        if (rows < MinDimension || rows > MaxDimension)
            throw new ArgumentException($"Размерность матрицы N должна находиться в диапазоне от {MinDimension} до {MaxDimension} (сейчас: {rows}).");

        if (b.Length != rows)
            throw new ArgumentException($"Длина вектора B ({b.Length}) должна совпадать с размерностью матрицы A ({rows}).");

        for (int i = 0; i < rows; i++)
        {
            if (double.IsNaN(b[i]) || double.IsInfinity(b[i]))
                throw new ArgumentException($"Элемент B[{i + 1}] не является корректным конечным числом.");

            for (int j = 0; j < cols; j++)
            {
                if (double.IsNaN(a[i, j]) || double.IsInfinity(a[i, j]))
                    throw new ArgumentException($"Элемент A[{i + 1},{j + 1}] не является корректным конечным числом.");
            }
        }
    }

    private static double ComputeMaxResidual(double[,] a, double[] b, double[] x, SlaeEquationForm form)
    {
        int n = b.Length;
        double maxErr = 0.0;
        for (int i = 0; i < n; i++)
        {
            double ax = 0.0;
            for (int j = 0; j < n; j++)
            {
                ax += a[i, j] * x[j];
            }

            double err = form == SlaeEquationForm.AXPlusBEqualsZero
                ? Math.Abs(ax + b[i])
                : Math.Abs(ax - b[i]);

            if (err > maxErr) maxErr = err;
        }
        return maxErr;
    }

    private static double GetMaxAbsElement(double[,] matrix)
    {
        double max = 0.0;
        foreach (double v in matrix)
        {
            double abs = Math.Abs(v);
            if (abs > max) max = abs;
        }
        return max;
    }

    private static double GetThreadCpuMilliseconds()
    {
        try
        {
            if (GetThreadTimes(GetCurrentThread(), out _, out _, out long kernelTime, out long userTime))
            {
                return (kernelTime + userTime) * 1e-4; // 100-нс интервалы -> миллисекунды
            }
        }
        catch
        {
            // Fallback на неподдерживаемых платформах
        }
        return 0.0;
    }
}
