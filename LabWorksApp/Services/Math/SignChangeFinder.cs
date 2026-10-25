using System.Diagnostics;
using LabWorksApp.Models;

namespace LabWorksApp.Services.Mathematics;

public class SignChangeFinder
{
    public const int MaxIterations = 1000;
    public static readonly double Phi = (Math.Sqrt(5.0) - 1.0) / 2.0;
    public static readonly double OneMinusPhi = 1.0 - Phi;

    /// <summary>
    /// Поиск всех точек смены знака функции (корней f(x) = 0) на отрезке [a, b].
    /// </summary>
    public List<FunctionPoint> FindSignChanges(Func<double, double> f, double a, double b, double epsilon, out GoldenSectionResult? firstRootResult)
    {
        firstRootResult = null;
        if (epsilon <= 0)
            throw new ArgumentException("Погрешность epsilon должна быть строго больше нуля.");

        if (a > b)
            (a, b) = (b, a);

        var roots = new List<FunctionPoint>();

        // Дискретизация отрезка для локализации смен знака
        int sampleCount = Math.Clamp((int)((b - a) * 50), 100, 2000);
        double step = (b - a) / sampleCount;

        double prevX = a;
        double prevY = f(prevX);

        if (Math.Abs(prevY) < 1e-12)
        {
            roots.Add(new FunctionPoint
            {
                Type = FunctionPointType.Root,
                X = prevX,
                Y = 0,
                Interval = $"[{prevX:F3}; {prevX:F3}]",
                Iterations = 0
            });

            firstRootResult ??= new GoldenSectionResult
            {
                BestX = prevX,
                BestY = 0,
                IterationsCount = 0,
                FunctionEvaluationsCount = 1,
                AchievedPrecision = 0,
                IsSuccess = true,
                Message = "Точный корень найден в узле сетки."
            };
        }

        for (int i = 1; i <= sampleCount; i++)
        {
            double currX = a + i * step;
            double currY = f(currX);

            if (double.IsNaN(currY) || double.IsInfinity(currY) ||
                double.IsNaN(prevY) || double.IsInfinity(prevY))
            {
                prevX = currX;
                prevY = currY;
                continue;
            }

            if (Math.Abs(currY) < 1e-12)
            {
                if (!roots.Any(r => Math.Abs(r.X - currX) < epsilon * 2))
                {
                    roots.Add(new FunctionPoint
                    {
                        Type = FunctionPointType.Root,
                        X = currX,
                        Y = 0,
                        Interval = $"[{currX:F3}; {currX:F3}]",
                        Iterations = 0
                    });

                    firstRootResult ??= new GoldenSectionResult
                    {
                        BestX = currX,
                        BestY = 0,
                        IterationsCount = 0,
                        FunctionEvaluationsCount = 1,
                        AchievedPrecision = 0,
                        IsSuccess = true,
                        Message = "Точный корень найден в узле сетки."
                    };
                }
            }
            else if (prevY * currY < 0)
            {
                // Смена знака обнаружена на подотрезке [prevX, currX]
                var rootResult = RefineRoot(f, prevX, currX, epsilon);
                firstRootResult ??= rootResult;

                if (!roots.Any(r => Math.Abs(r.X - rootResult.BestX) < epsilon * 2))
                {
                    roots.Add(new FunctionPoint
                    {
                        Type = FunctionPointType.Root,
                        X = rootResult.BestX,
                        Y = rootResult.BestY,
                        Interval = $"[{prevX:F3}; {currX:F3}]",
                        Iterations = rootResult.IterationsCount
                    });
                }
            }

            prevX = currX;
            prevY = currY;
        }

        return roots;
    }

    /// <summary>
    /// Уточнение корня на отрезке [u, v], где функция меняет знак, с фиксацией шагов сужения отрезка.
    /// </summary>
    public GoldenSectionResult RefineRoot(Func<double, double> f, double u, double v, double epsilon)
    {
        var sw = Stopwatch.StartNew();
        var steps = new List<GoldenSectionStep>();

        double a = u;
        double b = v;

        double fa = f(a);
        double fb = f(b);

        int stepIndex = 0;
        int funcEvals = 2;

        while (Math.Abs(b - a) >= epsilon && stepIndex < MaxIterations)
        {
            stepIndex++;

            // Золотое сечение для локализации корня в интервале перемены знака
            double mid = a + OneMinusPhi * (b - a);
            double fMid = f(mid);
            funcEvals++;

            steps.Add(new GoldenSectionStep
            {
                StepNumber = stepIndex,
                A = a,
                B = b,
                X1 = mid,
                X2 = a + Phi * (b - a),
                F1 = fMid,
                F2 = f(a + Phi * (b - a))
            });
            funcEvals++;

            if (Math.Abs(fMid) < 1e-12)
            {
                a = mid;
                b = mid;
                break;
            }

            if (fa * fMid <= 0)
            {
                b = mid;
                fb = fMid;
            }
            else
            {
                a = mid;
                fa = fMid;
            }
        }

        sw.Stop();
        double bestX = (a + b) / 2.0;
        double bestY = f(bestX);

        return new GoldenSectionResult
        {
            BestX = bestX,
            BestY = bestY,
            IterationsCount = stepIndex,
            FunctionEvaluationsCount = funcEvals,
            AchievedPrecision = Math.Abs(b - a),
            IsSuccess = Math.Abs(b - a) < epsilon || Math.Abs(bestY) < epsilon,
            Message = "Корень (смена знака) успешно найден.",
            Steps = steps,
            ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds
        };
    }
}
