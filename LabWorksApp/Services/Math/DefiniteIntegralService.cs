using System.Diagnostics;
using LabWorksApp.Models;

namespace LabWorksApp.Services.Mathematics;

/// <summary>
/// Сервис численного вычисления определенных интегралов методами прямоугольников, трапеций и парабол (Симпсона)
/// с автоматическим подбором оптимального числа разбиений по правилу Рунге.
/// </summary>
public class DefiniteIntegralService
{
    public const int InitialPartitions = 2;
    public const int MaxPartitions = 131_072; // 2^17

    /// <summary>
    /// Вычисляет определенный интеграл на [a, b] с точностью epsilon, сохраняя историю всех разбиений.
    /// </summary>
    public IntegrationResult Calculate(
        Func<double, double> f,
        double a,
        double b,
        double epsilon,
        IntegrationMethodType method,
        RectangleVariant rectVariant = RectangleVariant.Midpoint)
    {
        ArgumentNullException.ThrowIfNull(f);

        if (double.IsNaN(a) || double.IsInfinity(a) || double.IsNaN(b) || double.IsInfinity(b))
            throw new ArgumentException("Границы интервала [a; b] должны быть конечными вещественными числами.");

        if (double.IsNaN(epsilon) || double.IsInfinity(epsilon) || epsilon <= 0)
            throw new ArgumentException("Точность epsilon должна быть конечным строго положительным числом.");

        if (Math.Abs(b - a) < 1e-12)
            throw new ArgumentException("Границы интервала [a; b] не должны совпадать.");

        var sw = Stopwatch.StartNew();

        double left = Math.Min(a, b);
        double right = Math.Max(a, b);
        double sign = a <= b ? 1.0 : -1.0;

        int orderP = GetMethodOrder(method, rectVariant);
        double rungeDivisor = Math.Pow(2.0, orderP) - 1.0;

        var history = new List<IntegrationStep>();
        int totalEvals = 0;

        int n = InitialPartitions;
        (double prevValue, int evals0) = EvaluateOnOrderedInterval(f, left, right, n, method, rectVariant);
        prevValue *= sign;
        totalEvals += evals0;

        int stepNumber = 1;
        history.Add(new IntegrationStep
        {
            StepNumber = stepNumber,
            PartitionCount = n,
            StepSizeH = (right - left) / n,
            IntegralValue = prevValue,
            DeltaFromPrevious = null,
            RungeErrorEstimate = null,
            IsOptimal = false
        });

        double finalValue = prevValue;
        double finalRungeError = double.NaN;
        bool isConverged = false;

        while (n < MaxPartitions)
        {
            n *= 2;
            stepNumber++;

            (double currentValue, int stepEvals) = EvaluateOnOrderedInterval(f, left, right, n, method, rectVariant);
            currentValue *= sign;
            totalEvals += stepEvals;

            double delta = Math.Abs(currentValue - prevValue);
            double rungeError = delta / rungeDivisor;
            bool stepConverged = rungeError <= epsilon;

            history.Add(new IntegrationStep
            {
                StepNumber = stepNumber,
                PartitionCount = n,
                StepSizeH = (right - left) / n,
                IntegralValue = currentValue,
                DeltaFromPrevious = delta,
                RungeErrorEstimate = rungeError,
                IsOptimal = stepConverged
            });

            prevValue = currentValue;
            finalValue = currentValue;
            finalRungeError = rungeError;

            if (stepConverged)
            {
                isConverged = true;
                break;
            }
        }

        sw.Stop();

        string methodName = GetDisplayName(method, rectVariant);
        string message = isConverged
            ? $"Оптимальное разбиение найдено при n = {n:N0} (h = {(right - left) / n:G5})."
            : $"Достигнут лимит разбиений n = {MaxPartitions:N0}; оценка погрешности {finalRungeError:E3} превышает {epsilon:E3}.";

        return new IntegrationResult
        {
            MethodType = method,
            RectVariant = method == IntegrationMethodType.Rectangles ? rectVariant : null,
            MethodName = methodName,
            A = a,
            B = b,
            Epsilon = epsilon,
            IntegralValue = finalValue,
            OptimalPartitions = n,
            OptimalStepH = (right - left) / n,
            AchievedError = finalRungeError,
            FunctionEvaluationsCount = totalEvals,
            ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
            IsConverged = isConverged,
            Message = message,
            History = history
        };
    }

    /// <summary>
    /// Вычисляет интеграл на [a, b] при заданном фиксированном числе разбиений n.
    /// </summary>
    public double EvaluateForPartitions(
        Func<double, double> f,
        double a,
        double b,
        int n,
        IntegrationMethodType method,
        RectangleVariant rectVariant = RectangleVariant.Midpoint)
    {
        ArgumentNullException.ThrowIfNull(f);

        if (n < 1)
            throw new ArgumentOutOfRangeException(nameof(n), "Число разбиений должно быть не менее 1.");

        if (method == IntegrationMethodType.Simpson && n % 2 != 0)
            throw new ArgumentException("Метод парабол (Симпсона) требует чётного числа разбиений n.");

        if (Math.Abs(b - a) < 1e-12)
            return 0.0;

        double left = Math.Min(a, b);
        double right = Math.Max(a, b);
        double sign = a <= b ? 1.0 : -1.0;

        (double val, _) = EvaluateOnOrderedInterval(f, left, right, n, method, rectVariant);
        return val * sign;
    }

    public static string GetDisplayName(IntegrationMethodType method, RectangleVariant rectVariant) => method switch
    {
        IntegrationMethodType.Rectangles => rectVariant switch
        {
            RectangleVariant.Left => "Прямоугольники (левые)",
            RectangleVariant.Right => "Прямоугольники (правые)",
            RectangleVariant.Midpoint => "Прямоугольники (средние)",
            _ => "Прямоугольники"
        },
        IntegrationMethodType.Trapezoid => "Метод трапеций",
        IntegrationMethodType.Simpson => "Метод парабол (Симпсона)",
        _ => method.ToString()
    };

    private static int GetMethodOrder(IntegrationMethodType method, RectangleVariant rectVariant) => method switch
    {
        IntegrationMethodType.Rectangles => rectVariant == RectangleVariant.Midpoint ? 2 : 1,
        IntegrationMethodType.Trapezoid => 2,
        IntegrationMethodType.Simpson => 4,
        _ => 2
    };

    private static (double Value, int Evals) EvaluateOnOrderedInterval(
        Func<double, double> f,
        double left,
        double right,
        int n,
        IntegrationMethodType method,
        RectangleVariant rectVariant)
    {
        double h = (right - left) / n;

        switch (method)
        {
            case IntegrationMethodType.Rectangles:
            {
                double sum = 0.0;
                double offset = rectVariant switch
                {
                    RectangleVariant.Left => 0.0,
                    RectangleVariant.Right => 1.0,
                    RectangleVariant.Midpoint => 0.5,
                    _ => 0.5
                };

                for (int i = 0; i < n; i++)
                {
                    double x = left + (i + offset) * h;
                    sum += EvaluateSafe(f, x);
                }

                return (sum * h, n);
            }

            case IntegrationMethodType.Trapezoid:
            {
                double sum = 0.5 * (EvaluateSafe(f, left) + EvaluateSafe(f, right));
                for (int i = 1; i < n; i++)
                {
                    double x = left + i * h;
                    sum += EvaluateSafe(f, x);
                }

                return (sum * h, n + 1);
            }

            case IntegrationMethodType.Simpson:
            {
                double sum = EvaluateSafe(f, left) + EvaluateSafe(f, right);
                for (int i = 1; i < n; i++)
                {
                    double x = left + i * h;
                    double fx = EvaluateSafe(f, x);
                    sum += (i % 2 != 0) ? 4.0 * fx : 2.0 * fx;
                }

                return (sum * (h / 3.0), n + 1);
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(method));
        }
    }

    private static double EvaluateSafe(Func<double, double> f, double x)
    {
        double y;
        try
        {
            y = f(x);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"Функция не определена на данном отрезке в точке x = {x:G6}: {ex.Message}", ex);
        }

        if (double.IsNaN(y) || double.IsInfinity(y))
        {
            throw new InvalidOperationException(
                $"Функция принимает недопустимое значение ({y}) или имеет разрыв в точке x = {x:G6}.");
        }

        return y;
    }
}
