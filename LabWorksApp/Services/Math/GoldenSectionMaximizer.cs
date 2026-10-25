using System.Diagnostics;
using LabWorksApp.Models;

namespace LabWorksApp.Services.Mathematics;

public class GoldenSectionMaximizer
{
    public const int MaxIterations = 1000;
    public static readonly double Phi = (Math.Sqrt(5.0) - 1.0) / 2.0; // ~0.6180339887498949
    public static readonly double OneMinusPhi = 1.0 - Phi;             // ~0.3819660112501051

    /// <summary>
    /// Поиск локального максимума функции f(x) на интервале [a, b] методом золотого сечения.
    /// </summary>
    public GoldenSectionResult FindMaximum(Func<double, double> f, double a, double b, double epsilon)
    {
        if (epsilon <= 0)
            throw new ArgumentException("Погрешность epsilon должна быть строго больше нуля.");

        if (a > b)
            (a, b) = (b, a);

        var sw = Stopwatch.StartNew();
        var steps = new List<GoldenSectionStep>();

        double x1 = a + OneMinusPhi * (b - a);
        double x2 = a + Phi * (b - a);
        double f1 = f(x1);
        double f2 = f(x2);
        int funcEvals = 2;

        int stepIndex = 0;
        steps.Add(new GoldenSectionStep
        {
            StepNumber = stepIndex,
            A = a,
            B = b,
            X1 = x1,
            X2 = x2,
            F1 = f1,
            F2 = f2
        });

        while (Math.Abs(b - a) >= epsilon && stepIndex < MaxIterations)
        {
            stepIndex++;

            if (f1 >= f2)
            {
                // Максимум лежит в [a, x2]
                b = x2;
                x2 = x1;
                f2 = f1;

                x1 = a + OneMinusPhi * (b - a);
                f1 = f(x1);
                funcEvals++;
            }
            else
            {
                // Максимум лежит в [x1, b]
                a = x1;
                x1 = x2;
                f1 = f2;

                x2 = a + Phi * (b - a);
                f2 = f(x2);
                funcEvals++;
            }

            steps.Add(new GoldenSectionStep
            {
                StepNumber = stepIndex,
                A = a,
                B = b,
                X1 = x1,
                X2 = x2,
                F1 = f1,
                F2 = f2
            });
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
            IsSuccess = Math.Abs(b - a) < epsilon || stepIndex < MaxIterations,
            Message = Math.Abs(b - a) < epsilon
                ? "Максимум успешно найден с заданной точностью."
                : "Достигнуто максимальное число итераций.",
            Steps = steps,
            ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds
        };
    }
}
