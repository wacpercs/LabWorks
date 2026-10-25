using LabWorksApp.Models;

namespace LabWorksApp.Services.Mathematics;

public class ExtremaAnalyzer
{
    private readonly GoldenSectionMinimizer _minimizer = new();
    private readonly GoldenSectionMaximizer _maximizer = new();
    private readonly SignChangeFinder _signChangeFinder = new();

    /// <summary>
    /// Комплексный поиск всех экстремумов (минимумов, максимумов) и корней смены знака на отрезке [a, b].
    /// </summary>
    public List<FunctionPoint> AnalyzeAll(Func<double, double> f, double a, double b, double epsilon)
    {
        if (epsilon <= 0)
            throw new ArgumentException("Погрешность epsilon должна быть строго больше нуля.");

        if (a > b)
            (a, b) = (b, a);

        var points = new List<FunctionPoint>();

        // 1. Поиск точек смены знака (корней f(x) = 0)
        var roots = _signChangeFinder.FindSignChanges(f, a, b, epsilon, out _);
        points.AddRange(roots);

        // 2. Сканирование для локализации минимумов и максимумов
        int sampleCount = Math.Clamp((int)((b - a) * 50), 100, 2000);
        double step = (b - a) / sampleCount;

        var xs = new double[sampleCount + 1];
        var ys = new double[sampleCount + 1];

        for (int i = 0; i <= sampleCount; i++)
        {
            xs[i] = a + i * step;
            try
            {
                ys[i] = f(xs[i]);
            }
            catch
            {
                ys[i] = double.NaN;
            }
        }

        // Поиск локальных минимумов и максимумов по внутренним узлам
        for (int i = 1; i < sampleCount; i++)
        {
            if (double.IsNaN(ys[i - 1]) || double.IsNaN(ys[i]) || double.IsNaN(ys[i + 1]))
                continue;

            // Локальный минимум
            if (ys[i] <= ys[i - 1] && ys[i] <= ys[i + 1])
            {
                try
                {
                    var res = _minimizer.FindMinimum(f, xs[i - 1], xs[i + 1], epsilon);
                    if (!points.Any(p => p.Type == FunctionPointType.Minimum && Math.Abs(p.X - res.BestX) < epsilon * 5))
                    {
                        points.Add(new FunctionPoint
                        {
                            Type = FunctionPointType.Minimum,
                            X = res.BestX,
                            Y = res.BestY,
                            Interval = $"[{xs[i - 1]:F3}; {xs[i + 1]:F3}]",
                            Iterations = res.IterationsCount
                        });
                    }
                }
                catch
                {
                    // Игнорируем вырожденные точки разрыва
                }
            }

            // Локальный максимум
            if (ys[i] >= ys[i - 1] && ys[i] >= ys[i + 1])
            {
                try
                {
                    var res = _maximizer.FindMaximum(f, xs[i - 1], xs[i + 1], epsilon);
                    if (!points.Any(p => p.Type == FunctionPointType.Maximum && Math.Abs(p.X - res.BestX) < epsilon * 5))
                    {
                        points.Add(new FunctionPoint
                        {
                            Type = FunctionPointType.Maximum,
                            X = res.BestX,
                            Y = res.BestY,
                            Interval = $"[{xs[i - 1]:F3}; {xs[i + 1]:F3}]",
                            Iterations = res.IterationsCount
                        });
                    }
                }
                catch
                {
                    // Игнорируем вырожденные точки разрыва
                }
            }
        }

        // Сортировка по возрастанию X
        return points.OrderBy(p => p.X).ToList();
    }
}
