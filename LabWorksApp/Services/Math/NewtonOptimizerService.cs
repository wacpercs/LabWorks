using System.Diagnostics;
using LabWorksApp.Models;

namespace LabWorksApp.Services.Mathematics;

/// <summary>
/// Сервис поиска экстремумов (локальных минимумов и максимумов) функции одной переменной
/// методом Ньютона второго порядка: x_{k+1} = x_k - alpha * f'(x_k) / f''(x_k).
/// </summary>
public class NewtonOptimizerService
{
    public const int MaxIterations = 100;

    private sealed class EvalCounter
    {
        private readonly Func<double, double> _func;
        public int Count { get; private set; }

        public EvalCounter(Func<double, double> func) => _func = func;

        public bool TryEval(double x, out double y)
        {
            y = double.NaN;
            try
            {
                Count++;
                y = _func(x);
                return !double.IsNaN(y) && !double.IsInfinity(y);
            }
            catch
            {
                return false;
            }
        }

        public double EvalRequired(double x)
        {
            Count++;
            double y;
            try
            {
                y = _func(x);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Функция не определена в точке x = {x:G6}: {ex.Message}", ex);
            }

            if (double.IsNaN(y) || double.IsInfinity(y))
                throw new InvalidOperationException($"Функция принимает недопустимое значение или имеет разрыв в точке x = {x:G6}.");

            return y;
        }
    }

    public NewtonAnalysisResult Analyze(
        Func<double, double> f,
        double a,
        double b,
        double epsilon,
        NewtonSearchMode mode = NewtonSearchMode.AllExtrema,
        double? customX0 = null)
    {
        ArgumentNullException.ThrowIfNull(f);

        if (double.IsNaN(a) || double.IsInfinity(a) || double.IsNaN(b) || double.IsInfinity(b))
            throw new ArgumentException("Границы интервала [a; b] должны быть конечными вещественными числами.");

        if (double.IsNaN(epsilon) || double.IsInfinity(epsilon) || epsilon <= 0)
            throw new ArgumentException("Точность e должна быть строго положительным конечным числом.");

        if (Math.Abs(b - a) < 1e-12)
            throw new ArgumentException("Границы интервала [a; b] не должны совпадать.");

        double left = Math.Min(a, b);
        double right = Math.Max(a, b);

        var sw = Stopwatch.StartNew();
        var ctx = new EvalCounter(f);

        // Проверим, что на отрезке функция вычисляема хотя бы во внутренних узлах
        VerifyIntervalDomain(ctx, left, right);

        if (mode == NewtonSearchMode.FromInitialPoint)
        {
            double x0 = customX0 ?? 0.5 * (left + right);
            if (double.IsNaN(x0) || double.IsInfinity(x0) || x0 < left - 1e-12 || x0 > right + 1e-12)
                throw new ArgumentException($"Начальная точка x0 ({x0:G6}) должна принадлежать интервалу [{left:G6}; {right:G6}].");

            x0 = Math.Clamp(x0, left, right);
            var single = RunNewtonFromStart(ctx, left, right, x0, epsilon);
            sw.Stop();

            var list = new List<NewtonExtremumResult> { single };
            return new NewtonAnalysisResult
            {
                Extrema = list,
                FunctionEvaluationsCount = ctx.Count,
                ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                SummaryMessage = single.Message
            };
        }

        // Автоматический поиск экстремумов на [left; right]
        var candidates = FindBracketedExtrema(ctx, left, right, epsilon);

        IEnumerable<NewtonExtremumResult> filtered = mode switch
        {
            NewtonSearchMode.MinimumOnly => candidates
                .Where(c => c.IsConverged && c.Kind == ExtremumKind.Minimum)
                .OrderBy(c => c.Y),
            NewtonSearchMode.MaximumOnly => candidates
                .Where(c => c.IsConverged && c.Kind == ExtremumKind.Maximum)
                .OrderByDescending(c => c.Y),
            _ => candidates
                .Where(c => c.IsConverged && c.Kind is ExtremumKind.Minimum or ExtremumKind.Maximum)
                .OrderBy(c => c.X)
        };

        var resultList = filtered.ToList();
        sw.Stop();

        string summary;
        if (resultList.Count == 0)
        {
            summary = mode switch
            {
                NewtonSearchMode.MinimumOnly => "На заданном интервале внутренних точек локального минимума (f'(x) = 0, f''(x) > 0) не обнаружено.",
                NewtonSearchMode.MaximumOnly => "На заданном интервале внутренних точек локального максимума (f'(x) = 0, f''(x) < 0) не обнаружено.",
                _ => "На заданном интервале внутренних точек экстремума (f'(x) = 0) не обнаружено (функция монотонна или линейна)."
            };
        }
        else
        {
            int minCnt = resultList.Count(e => e.Kind == ExtremumKind.Minimum);
            int maxCnt = resultList.Count(e => e.Kind == ExtremumKind.Maximum);
            summary = $"Найдено экстремумов: {resultList.Count} (минимумов: {minCnt}, максимумов: {maxCnt}).";
        }

        return new NewtonAnalysisResult
        {
            Extrema = resultList,
            FunctionEvaluationsCount = ctx.Count,
            ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
            SummaryMessage = summary
        };
    }

    public static double ComputeFirstDerivative(Func<double, double> f, double x)
    {
        var ctx = new EvalCounter(f);
        return ComputeFirstDerivativeInternal(ctx, x);
    }

    public static double ComputeSecondDerivative(Func<double, double> f, double x)
    {
        var ctx = new EvalCounter(f);
        return ComputeSecondDerivativeInternal(ctx, x);
    }

    private static void VerifyIntervalDomain(EvalCounter ctx, double left, double right)
    {
        const int probeCount = 32;
        int validNodes = 0;
        Exception? firstError = null;

        for (int i = 1; i < probeCount; i++)
        {
            double x = left + (right - left) * i / probeCount;
            try
            {
                ctx.EvalRequired(x);
                validNodes++;
            }
            catch (Exception ex)
            {
                firstError ??= ex;
            }
        }

        if (validNodes == 0 && firstError != null)
            throw firstError;

        if (firstError != null)
            throw new InvalidOperationException($"Функция имеет разрыв или не определена внутри интервала [{left:G4}; {right:G4}]: {firstError.Message}", firstError);
    }

    private static List<NewtonExtremumResult> FindBracketedExtrema(
        EvalCounter ctx,
        double left,
        double right,
        double epsilon)
    {
        int sampleCount = Math.Clamp((int)((right - left) * 45), 120, 1400);
        double step = (right - left) / sampleCount;

        var xs = new double[sampleCount + 1];
        var dfs = new double[sampleCount + 1];
        var valid = new bool[sampleCount + 1];

        // Немного отступаем от точных краёв на 1e-9*(b-a), чтобы корректно брать производные на границе ОДЗ (например sqrt(x) при a=0)
        double margin = (right - left) * 1e-8;

        for (int i = 0; i <= sampleCount; i++)
        {
            double x = Math.Clamp(left + i * step, left + margin, right - margin);
            xs[i] = x;
            try
            {
                dfs[i] = ComputeFirstDerivativeInternal(ctx, x);
                valid[i] = !double.IsNaN(dfs[i]) && !double.IsInfinity(dfs[i]);
            }
            catch
            {
                valid[i] = false;
            }
        }

        // Находим индексы, где f'(x) меняет знак или почти касается 0 (например (x-1)^4)
        var brackets = new List<(int LeftIdx, int RightIdx)>();
        for (int i = 0; i < sampleCount; i++)
        {
            if (!valid[i] || !valid[i + 1]) continue;

            if (dfs[i] * dfs[i + 1] <= 0.0)
            {
                // Объединяем смежные микроскобки, если попали ровно в 0
                if (brackets.Count > 0 && brackets[^1].RightIdx >= i)
                    continue;
                brackets.Add((i, i + 1));
            }
        }

        var found = new List<NewtonExtremumResult>();
        double dedupTol = Math.Max(epsilon * 8.0, 1e-5);

        for (int bIdx = 0; bIdx < brackets.Count; bIdx++)
        {
            var (lIdx, rIdx) = brackets[bIdx];
            double tightMid = 0.5 * (xs[lIdx] + xs[rIdx]);

            // Выбираем информативную стартовую точку в пределах текущего бассейна монотонности f'(x),
            // чтобы на графике было наглядно видно пошаговое схождение за несколько шагов Ньютона.
            int basinLeft = bIdx > 0 ? (brackets[bIdx - 1].RightIdx + lIdx) / 2 : 2;
            int basinRight = bIdx + 1 < brackets.Count ? (rIdx + brackets[bIdx + 1].LeftIdx) / 2 : sampleCount - 2;

            double spanLeft = tightMid - xs[Math.Clamp(basinLeft, 0, lIdx)];
            double spanRight = xs[Math.Clamp(basinRight, rIdx, sampleCount)] - tightMid;

            double visualStart = spanRight >= spanLeft
                ? tightMid + 0.62 * spanRight
                : tightMid - 0.62 * spanLeft;
            visualStart = Math.Clamp(visualStart, left + margin, right - margin);

            var res = RunNewtonFromStart(ctx, left, right, visualStart, epsilon, xs[Math.Max(0, lIdx - 1)], xs[Math.Min(sampleCount, rIdx + 1)]);

            // Если дальний старт вышел из нужного бассейна или не сошёлся — запускаем строго из локализованной скобки
            if (!res.IsConverged || res.X < xs[Math.Max(0, lIdx - 2)] || res.X > xs[Math.Min(sampleCount, rIdx + 2)])
            {
                double fallbackStart = Math.Clamp(xs[lIdx] + 0.25 * (xs[rIdx] - xs[lIdx]), left + margin, right - margin);
                res = RunNewtonFromStart(ctx, left, right, fallbackStart, epsilon);
            }

            if (!res.IsConverged) continue;

            // Отсекаем граничные точки, которые не являются внутренними стационарными точками
            if (Math.Abs(res.FirstDerivative) > Math.Max(epsilon * 25.0, 1e-4))
                continue;

            if (!found.Any(existing => Math.Abs(existing.X - res.X) <= dedupTol))
            {
                found.Add(res);
            }
        }

        return found;
    }

    private static NewtonExtremumResult RunNewtonFromStart(
        EvalCounter ctx,
        double left,
        double right,
        double x0,
        double epsilon,
        double? preferredMin = null,
        double? preferredMax = null)
    {
        var steps = new List<NewtonStep>();
        double x = x0;
        bool converged = false;
        string message = string.Empty;

        double boundL = preferredMin.HasValue ? Math.Max(left, Math.Min(x0, preferredMin.Value) - 0.2 * (right - left)) : left;
        double boundR = preferredMax.HasValue ? Math.Min(right, Math.Max(x0, preferredMax.Value) + 0.2 * (right - left)) : right;
        boundL = Math.Max(left, boundL);
        boundR = Math.Min(right, boundR);

        for (int iter = 1; iter <= MaxIterations; iter++)
        {
            double fx = ctx.EvalRequired(x);
            double df = ComputeFirstDerivativeInternal(ctx, x);
            double d2f = ComputeSecondDerivativeInternal(ctx, x);

            // Если производная уже практически нулевая в текущей точке
            if (Math.Abs(df) <= Math.Min(epsilon * 0.05, 1e-11))
            {
                steps.Add(new NewtonStep
                {
                    StepNumber = iter,
                    X = x,
                    FX = fx,
                    FirstDerivative = df,
                    SecondDerivative = d2f,
                    NextX = x,
                    NextFX = fx,
                    DampingAlpha = 1.0,
                    IsConvergedStep = true
                });
                converged = true;
                break;
            }

            if (Math.Abs(d2f) < 1e-12)
            {
                steps.Add(new NewtonStep
                {
                    StepNumber = iter,
                    X = x,
                    FX = fx,
                    FirstDerivative = df,
                    SecondDerivative = d2f,
                    NextX = double.NaN,
                    NextFX = double.NaN,
                    DampingAlpha = 0.0,
                    IsConvergedStep = false
                });
                message = $"В точке x = {x:F5} вторая производная f''(x) ≈ 0 при f'(x) ≠ 0 (функция линейна или попала в точку перегиба).";
                break;
            }

            double rawStep = -df / d2f;
            double alpha = 1.0;
            double nextX = x + rawStep;

            // Демпфирование шага, если чистый шаг Ньютона вылетает за пределы интервала или увеличивает |f'(x)|
            while ((nextX < boundL || nextX > boundR) && alpha > 1.0 / 128.0)
            {
                alpha *= 0.5;
                nextX = x + alpha * rawStep;
            }
            nextX = Math.Clamp(nextX, boundL, boundR);

            // Если шаг уменьшает невязку |f'(x)| плохо из-за сильной нелинейности — мягкое демпфирование Армихо по |f'|
            double nextDf = ComputeFirstDerivativeInternal(ctx, nextX);
            int backtrack = 0;
            while (Math.Abs(nextDf) > Math.Abs(df) * 1.5 && alpha > 1.0 / 64.0 && backtrack < 6)
            {
                alpha *= 0.5;
                nextX = Math.Clamp(x + alpha * rawStep, boundL, boundR);
                nextDf = ComputeFirstDerivativeInternal(ctx, nextX);
                backtrack++;
            }

            double nextFX = ctx.EvalRequired(nextX);
            double delta = Math.Abs(nextX - x);

            // Если точка упёрлась в границу интервала, а производная не стремится к нулю
            bool hitBoundary = (Math.Abs(nextX - left) < 1e-11 || Math.Abs(nextX - right) < 1e-11);
            if (hitBoundary && delta < 1e-11 && Math.Abs(nextDf) > Math.Max(epsilon * 10.0, 1e-4))
            {
                steps.Add(new NewtonStep
                {
                    StepNumber = iter,
                    X = x,
                    FX = fx,
                    FirstDerivative = df,
                    SecondDerivative = d2f,
                    NextX = nextX,
                    NextFX = nextFX,
                    DampingAlpha = alpha,
                    IsConvergedStep = false
                });
                message = $"Итерации упёрлись в границу интервала ({nextX:G5}), где f'(x) ≠ 0 — внутренний экстремум не найден.";
                break;
            }

            bool isConvergedNow = delta < epsilon && Math.Abs(nextDf) <= Math.Max(epsilon * 15.0, 1e-5);

            steps.Add(new NewtonStep
            {
                StepNumber = iter,
                X = x,
                FX = fx,
                FirstDerivative = df,
                SecondDerivative = d2f,
                NextX = nextX,
                NextFX = nextFX,
                DampingAlpha = alpha,
                IsConvergedStep = isConvergedNow
            });

            x = nextX;

            if (isConvergedNow)
            {
                converged = true;
                break;
            }
        }

        double finalY = ctx.EvalRequired(x);
        double finalDf = ComputeFirstDerivativeInternal(ctx, x);
        double finalD2f = ComputeSecondDerivativeInternal(ctx, x);
        ExtremumKind kind = ClassifyStationaryPoint(ctx, x, finalY, finalD2f, left, right, epsilon);

        if (converged && string.IsNullOrEmpty(message))
        {
            string kindText = kind switch
            {
                ExtremumKind.Minimum => "Локальный минимум",
                ExtremumKind.Maximum => "Локальный максимум",
                _ => "Стационарная точка перегиба"
            };
            message = $"{kindText} найден за {steps.Count} шаг(ов) из x0 = {x0:F4}.";
        }
        else if (!converged && string.IsNullOrEmpty(message))
        {
            message = $"За {MaxIterations} шагов требуемая точность не достигнута (|f'(x)| = {Math.Abs(finalDf):E3}).";
        }

        double lastDelta = steps.Count > 0 && !double.IsNaN(steps[^1].StepDelta)
            ? steps[^1].StepDelta
            : double.NaN;

        return new NewtonExtremumResult
        {
            Kind = kind,
            X = x,
            Y = finalY,
            FirstDerivative = finalDf,
            SecondDerivative = finalD2f,
            InitialX = x0,
            IterationsCount = steps.Count,
            AchievedDelta = lastDelta,
            IsConverged = converged,
            Message = message,
            Steps = steps
        };
    }

    private static ExtremumKind ClassifyStationaryPoint(
        EvalCounter ctx,
        double x,
        double y,
        double d2f,
        double left,
        double right,
        double epsilon)
    {
        double span = right - left;
        double probe = Math.Clamp(Math.Max(epsilon * 25.0, 5e-3), 1e-5, 0.05 * span);
        double xl = Math.Max(left + 1e-8 * span, x - probe);
        double xr = Math.Min(right - 1e-8 * span, x + probe);

        // Проверяем смену знака f'(x) слева и справа от стационарной точки:
        // это надёжно отличает истинные экстремумы (включая вырожденные вроде (x-1)^4)
        // от точек перегиба (вроде x^3, где численно вблизи 0 может быть f''(x_k) != 0).
        if (xl < x - 1e-9 && xr > x + 1e-9)
        {
            try
            {
                double dfl = ComputeFirstDerivativeInternal(ctx, xl);
                double dfr = ComputeFirstDerivativeInternal(ctx, xr);

                if (dfl < -1e-11 && dfr > 1e-11)
                    return ExtremumKind.Minimum;
                if (dfl > 1e-11 && dfr < -1e-11)
                    return ExtremumKind.Maximum;
                if (dfl * dfr > 1e-16)
                    return ExtremumKind.Inflection;
            }
            catch
            {
                // Переходим к проверке приращений функции и второй производной
            }

            if (ctx.TryEval(xl, out double yl) && ctx.TryEval(xr, out double yr))
            {
                if (yl > y + 1e-13 && yr > y + 1e-13)
                    return ExtremumKind.Minimum;
                if (yl < y - 1e-13 && yr < y - 1e-13)
                    return ExtremumKind.Maximum;
                if ((yl - y) * (yr - y) < -1e-18)
                    return ExtremumKind.Inflection;
            }
        }

        if (d2f > 1e-7)
            return ExtremumKind.Minimum;
        if (d2f < -1e-7)
            return ExtremumKind.Maximum;

        return ExtremumKind.Inflection;
    }

    private static double ComputeFirstDerivativeInternal(EvalCounter ctx, double x)
    {
        double h = 1e-5 * Math.Max(1.0, Math.Abs(x));

        if (ctx.TryEval(x + 2 * h, out double fp2) &&
            ctx.TryEval(x + h, out double fp1) &&
            ctx.TryEval(x - h, out double fm1) &&
            ctx.TryEval(x - 2 * h, out double fm2))
        {
            return (-fp2 + 8.0 * fp1 - 8.0 * fm1 + fm2) / (12.0 * h);
        }

        // Односторонние разности O(h^2) вблизи границ ОДЗ
        if (ctx.TryEval(x, out double f0) &&
            ctx.TryEval(x + h, out double fFwd1) &&
            ctx.TryEval(x + 2 * h, out double fFwd2))
        {
            return (-3.0 * f0 + 4.0 * fFwd1 - fFwd2) / (2.0 * h);
        }

        if (ctx.TryEval(x, out double f0b) &&
            ctx.TryEval(x - h, out double fBwd1) &&
            ctx.TryEval(x - 2 * h, out double fBwd2))
        {
            return (3.0 * f0b - 4.0 * fBwd1 + fBwd2) / (2.0 * h);
        }

        throw new InvalidOperationException($"Невозможно вычислить первую производную f'(x) в точке x = {x:G6}.");
    }

    private static double ComputeSecondDerivativeInternal(EvalCounter ctx, double x)
    {
        double h = 1e-4 * Math.Max(1.0, Math.Abs(x));

        if (ctx.TryEval(x, out double f0) &&
            ctx.TryEval(x + 2 * h, out double fp2) &&
            ctx.TryEval(x + h, out double fp1) &&
            ctx.TryEval(x - h, out double fm1) &&
            ctx.TryEval(x - 2 * h, out double fm2))
        {
            return (-fp2 + 16.0 * fp1 - 30.0 * f0 + 16.0 * fm1 - fm2) / (12.0 * h * h);
        }

        if (ctx.TryEval(x, out double f0f) &&
            ctx.TryEval(x + h, out double ff1) &&
            ctx.TryEval(x + 2 * h, out double ff2) &&
            ctx.TryEval(x + 3 * h, out double ff3))
        {
            return (2.0 * f0f - 5.0 * ff1 + 4.0 * ff2 - ff3) / (h * h);
        }

        if (ctx.TryEval(x, out double f0b) &&
            ctx.TryEval(x - h, out double fb1) &&
            ctx.TryEval(x - 2 * h, out double fb2) &&
            ctx.TryEval(x - 3 * h, out double fb3))
        {
            return (2.0 * f0b - 5.0 * fb1 + 4.0 * fb2 - fb3) / (h * h);
        }

        throw new InvalidOperationException($"Невозможно вычислить вторую производную f''(x) в точке x = {x:G6}.");
    }
}
