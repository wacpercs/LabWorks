using System.Diagnostics;
using LabWorksApp.Models;

namespace LabWorksApp.Services.Mathematics;

/// <summary>
/// Сервис многомерной (2D) оптимизации функции f(x, y) методами покоординатного спуска / подъёма.
/// Поддерживает стратегии выбора оси (циклическая Гаусса—Зейделя, по макс. частной производной Гаусса—Саусвелла, случайная)
/// и методы одномерного поиска вдоль выбранной оси (Золотое сечение, Дихотомия, Метод Ньютона).
/// </summary>
public class CoordinateDescentService
{
    public const int MaxSteps = 500;

    private readonly GoldenSectionMinimizer _goldenMinimizer = new();
    private readonly DichotomyMinimizer _dichotomyMinimizer = new();

    private sealed class EvalContext2D
    {
        private readonly Func<double, double, double> _func;
        public int Count { get; private set; }

        public EvalContext2D(Func<double, double, double> func) => _func = func;

        public bool TryEval(double x, double y, out double val)
        {
            val = double.NaN;
            try
            {
                Count++;
                val = _func(x, y);
                return !double.IsNaN(val) && !double.IsInfinity(val);
            }
            catch
            {
                return false;
            }
        }

        public double EvalRequired(double x, double y)
        {
            Count++;
            double val;
            try
            {
                val = _func(x, y);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Функция не определена в точке ({x:G5}; {y:G5}): {ex.Message}", ex);
            }

            if (double.IsNaN(val) || double.IsInfinity(val))
                throw new InvalidOperationException($"Функция принимает недопустимое значение или имеет разрыв в точке ({x:G5}; {y:G5}).");

            return val;
        }
    }

    public CoordinateDescentResult Optimize(
        Func<double, double, double> f,
        double xMin,
        double xMax,
        double yMin,
        double yMax,
        double x0,
        double y0,
        double epsilon,
        CoordinateOptimizationGoal goal = CoordinateOptimizationGoal.Minimum,
        AxisSelectionStrategy strategy = AxisSelectionStrategy.Cyclic,
        OneDimensionalSearchMethod lineMethod = OneDimensionalSearchMethod.GoldenSection,
        int? randomSeed = null)
    {
        ArgumentNullException.ThrowIfNull(f);

        if (double.IsNaN(xMin) || double.IsInfinity(xMin) || double.IsNaN(xMax) || double.IsInfinity(xMax) ||
            double.IsNaN(yMin) || double.IsInfinity(yMin) || double.IsNaN(yMax) || double.IsInfinity(yMax))
        {
            throw new ArgumentException("Границы области поиска [xMin; xMax] × [yMin; yMax] должны быть конечными числами.");
        }

        if (double.IsNaN(x0) || double.IsInfinity(x0) || double.IsNaN(y0) || double.IsInfinity(y0))
            throw new ArgumentException("Координаты начальной точки (x0; y0) должны быть конечными числами.");

        if (double.IsNaN(epsilon) || double.IsInfinity(epsilon) || epsilon <= 0)
            throw new ArgumentException("Точность e должна быть строго положительным числом.");

        if (Math.Abs(xMax - xMin) < 1e-12 || Math.Abs(yMax - yMin) < 1e-12)
            throw new ArgumentException("Ширина и высота области поиска по осям X и Y не должны быть нулевыми.");

        if (xMin > xMax) (xMin, xMax) = (xMax, xMin);
        if (yMin > yMax) (yMin, yMax) = (yMax, yMin);

        if (x0 < xMin - 1e-12 || x0 > xMax + 1e-12 || y0 < yMin - 1e-12 || y0 > yMax + 1e-12)
        {
            throw new ArgumentException(
                $"Начальная точка ({x0:G5}; {y0:G5}) должна находиться внутри области [{xMin:G5}; {xMax:G5}] × [{yMin:G5}; {yMax:G5}].");
        }

        x0 = Math.Clamp(x0, xMin, xMax);
        y0 = Math.Clamp(y0, yMin, yMax);

        var sw = Stopwatch.StartNew();
        var ctx = new EvalContext2D(f);
        var rng = randomSeed.HasValue ? new Random(randomSeed.Value) : new Random(42);

        VerifyDomain2D(ctx, xMin, xMax, yMin, yMax, x0, y0);

        double sign = goal == CoordinateOptimizationGoal.Minimum ? 1.0 : -1.0;
        double lineEps = Math.Clamp(epsilon * 0.05, 1e-10, 1e-3);

        double curX = x0;
        double curY = y0;
        double initialF = ctx.EvalRequired(curX, curY);
        double curF = initialF;

        var steps = new List<CoordinateDescentStep>();
        int totalLineIters = 0;
        bool isConverged = false;

        bool smallMoveOnX = false;
        bool smallMoveOnY = false;
        double lastDeltaX = double.PositiveInfinity;
        double lastDeltaY = double.PositiveInfinity;

        CoordinateAxis nextCyclicAxis = CoordinateAxis.X;

        for (int stepNum = 1; stepNum <= MaxSteps; stepNum++)
        {
            double gx = ComputePartialX(ctx, curX, curY, xMin, xMax);
            double gy = ComputePartialY(ctx, curX, curY, yMin, yMax);

            // Выбираем очередную ось поиска в соответствии со стратегией
            CoordinateAxis axis = SelectNextAxis(
                strategy,
                nextCyclicAxis,
                gx,
                gy,
                smallMoveOnX,
                smallMoveOnY,
                rng);

            if (strategy == AxisSelectionStrategy.Cyclic)
            {
                nextCyclicAxis = axis == CoordinateAxis.X ? CoordinateAxis.Y : CoordinateAxis.X;
            }

            double startX = curX;
            double startY = curY;
            double startF = curF;

            double newCoord;
            int lineIters;

            if (axis == CoordinateAxis.X)
            {
                Func<double, double> slicePhi = tx => sign * ctx.EvalRequired(tx, curY);
                (newCoord, lineIters) = MinimizeAlongAxis(slicePhi, xMin, xMax, curX, sign * curF, lineEps, lineMethod);
                curX = Math.Clamp(newCoord, xMin, xMax);
            }
            else
            {
                Func<double, double> slicePhi = ty => sign * ctx.EvalRequired(curX, ty);
                (newCoord, lineIters) = MinimizeAlongAxis(slicePhi, yMin, yMax, curY, sign * curF, lineEps, lineMethod);
                curY = Math.Clamp(newCoord, yMin, yMax);
            }

            totalLineIters += lineIters;
            double candidateF = ctx.EvalRequired(curX, curY);

            // Гарантия монотонности: не принимаем ухудшение целевой функции из-за численной погрешности
            if (sign * candidateF > sign * startF + 1e-13)
            {
                curX = startX;
                curY = startY;
                candidateF = startF;
            }

            curF = candidateF;
            double stepMove = axis == CoordinateAxis.X ? Math.Abs(curX - startX) : Math.Abs(curY - startY);

            if (axis == CoordinateAxis.X)
            {
                lastDeltaX = stepMove;
                if (stepMove < epsilon)
                {
                    smallMoveOnX = true;
                }
                else
                {
                    smallMoveOnX = false;
                    smallMoveOnY = false;
                }
            }
            else
            {
                lastDeltaY = stepMove;
                if (stepMove < epsilon)
                {
                    smallMoveOnY = true;
                }
                else
                {
                    smallMoveOnY = false;
                    smallMoveOnX = false;
                }
            }

            // Проверяем, достигнут ли стационарный внутренний экстремум уже в новой точке
            double newGx = ComputePartialX(ctx, curX, curY, xMin, xMax);
            double newGy = ComputePartialY(ctx, curX, curY, yMin, yMax);
            double gradNorm = double.Hypot(newGx, newGy);

            bool interiorStationaryOptimum = false;
            bool strictlyInterior = curX > xMin + 1e-7 && curX < xMax - 1e-7 &&
                                    curY > yMin + 1e-7 && curY < yMax - 1e-7;

            if (strictlyInterior && gradNorm <= Math.Min(epsilon * 0.2, 1e-5))
            {
                double d2x = ComputeSecondPartialX(ctx, curX, curY, xMin, xMax);
                double d2y = ComputeSecondPartialY(ctx, curX, curY, yMin, yMax);
                if (sign * d2x > 1e-6 && sign * d2y > 1e-6)
                {
                    interiorStationaryOptimum = true;
                }
            }

            bool bothAxesConverged = smallMoveOnX && smallMoveOnY && double.Hypot(lastDeltaX, lastDeltaY) < epsilon;
            bool convergedNow = interiorStationaryOptimum || bothAxesConverged;

            steps.Add(new CoordinateDescentStep
            {
                StepNumber = stepNum,
                CycleNumber = (stepNum + 1) / 2,
                Axis = axis,
                StartX = startX,
                StartY = startY,
                StartF = startF,
                EndX = curX,
                EndY = curY,
                EndF = curF,
                PartialDerivativeX = gx,
                PartialDerivativeY = gy,
                LineSearchIterations = lineIters,
                IsConvergedStep = convergedNow
            });

            if (convergedNow)
            {
                isConverged = true;
                break;
            }
        }

        sw.Stop();

        double finalGx = ComputePartialX(ctx, curX, curY, xMin, xMax);
        double finalGy = ComputePartialY(ctx, curX, curY, yMin, yMax);

        string goalText = goal == CoordinateOptimizationGoal.Minimum ? "Локальный минимум" : "Локальный максимум";
        string summary = isConverged
            ? $"{goalText} найден за {steps.Count} шаг(ов): x* = {curX:F5}, y* = {curY:F5}, f(x*, y*) = {curF:F6}."
            : $"Достигнут лимит шагов ({MaxSteps}). Текущее приближение: ({curX:F5}; {curY:F5}), f = {curF:F6}.";

        return new CoordinateDescentResult
        {
            Goal = goal,
            Strategy = strategy,
            LineMethod = lineMethod,
            InitialX = x0,
            InitialY = y0,
            InitialF = initialF,
            BestX = curX,
            BestY = curY,
            BestF = curF,
            GradX = finalGx,
            GradY = finalGy,
            TotalSteps = steps.Count,
            LineSearchTotalIterations = totalLineIters,
            FunctionEvaluationsCount = ctx.Count,
            ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
            IsConverged = isConverged,
            SummaryMessage = summary,
            Steps = steps
        };
    }

    private static CoordinateAxis SelectNextAxis(
        AxisSelectionStrategy strategy,
        CoordinateAxis nextCyclicAxis,
        double gx,
        double gy,
        bool smallMoveOnX,
        bool smallMoveOnY,
        Random rng)
    {
        switch (strategy)
        {
            case AxisSelectionStrategy.SteepestPartialDerivative:
                if (smallMoveOnX && !smallMoveOnY) return CoordinateAxis.Y;
                if (smallMoveOnY && !smallMoveOnX) return CoordinateAxis.X;
                return Math.Abs(gx) >= Math.Abs(gy) ? CoordinateAxis.X : CoordinateAxis.Y;

            case AxisSelectionStrategy.RandomAxis:
                if (smallMoveOnX && !smallMoveOnY) return CoordinateAxis.Y;
                if (smallMoveOnY && !smallMoveOnX) return CoordinateAxis.X;
                return rng.Next(2) == 0 ? CoordinateAxis.X : CoordinateAxis.Y;

            default:
                return nextCyclicAxis;
        }
    }

    private (double BestCoord, int Iterations) MinimizeAlongAxis(
        Func<double, double> phi,
        double minBound,
        double maxBound,
        double currentCoord,
        double currentPhi,
        double lineEps,
        OneDimensionalSearchMethod method)
    {
        // Для метода Ньютона сначала пробуем прямой демпфированный поиск из текущей координаты,
        // что на квадратичных/выпуклых функциях даёт точный минимум за 1–3 шага Ньютона.
        if (method == OneDimensionalSearchMethod.Newton)
        {
            var (newtonCoord, newtonIters, newtonOk) = TryDirect1DNewton(phi, minBound, maxBound, currentCoord, currentPhi, lineEps);

            // Сверим с грубой сеткой по срезу, чтобы на многоэкстремальной функции не застрять на плато/седле
            var (bracketL, bracketR, bestSampleT, bestSamplePhi) = LocalizeBestUnimodalBracket(phi, minBound, maxBound, currentCoord, currentPhi);

            if (newtonOk && phi(newtonCoord) <= bestSamplePhi + 1e-8)
            {
                return (newtonCoord, newtonIters);
            }

            // Если срез невыпуклый в стартовой точке — запускаем Ньютона уже внутри локализованной ямы [bracketL; bracketR]
            double midStart = Math.Clamp(bestSampleT, bracketL, bracketR);
            var (localNewtonCoord, localNewtonIters, localOk) = TryDirect1DNewton(phi, bracketL, bracketR, midStart, bestSamplePhi, lineEps);
            if (localOk && phi(localNewtonCoord) <= bestSamplePhi + 1e-10)
            {
                return (localNewtonCoord, newtonIters + localNewtonIters);
            }

            // Резервное уточнение золотым сечением на локализованной скобке
            var fallback = _goldenMinimizer.FindMinimum(phi, bracketL, bracketR, lineEps);
            return PickBestCandidate(phi, currentCoord, currentPhi, minBound, maxBound, fallback.BestX, newtonIters + fallback.IterationsCount);
        }

        // Для Золотого сечения и Дихотомии локализуем лучшую унимодальную впадину на [minBound; maxBound]
        var (bLeft, bRight, _, _) = LocalizeBestUnimodalBracket(phi, minBound, maxBound, currentCoord, currentPhi);

        if (Math.Abs(bRight - bLeft) <= lineEps)
        {
            double mid = 0.5 * (bLeft + bRight);
            return PickBestCandidate(phi, currentCoord, currentPhi, minBound, maxBound, mid, 1);
        }

        if (method == OneDimensionalSearchMethod.Dichotomy)
        {
            var dichRes = _dichotomyMinimizer.FindMinimum(phi, bLeft, bRight, lineEps);
            return PickBestCandidate(phi, currentCoord, currentPhi, minBound, maxBound, dichRes.BestX, dichRes.IterationsCount);
        }
        else
        {
            var goldRes = _goldenMinimizer.FindMinimum(phi, bLeft, bRight, lineEps);
            return PickBestCandidate(phi, currentCoord, currentPhi, minBound, maxBound, goldRes.BestX, goldRes.IterationsCount);
        }
    }

    private static (double BestCoord, int Iterations) PickBestCandidate(
        Func<double, double> phi,
        double currentCoord,
        double currentPhi,
        double minBound,
        double maxBound,
        double candidateCoord,
        int iterations)
    {
        double bestT = currentCoord;
        double bestVal = currentPhi;

        double candVal = phi(candidateCoord);
        if (candVal < bestVal)
        {
            bestVal = candVal;
            bestT = candidateCoord;
        }

        double leftVal = phi(minBound);
        if (leftVal < bestVal)
        {
            bestVal = leftVal;
            bestT = minBound;
        }

        double rightVal = phi(maxBound);
        if (rightVal < bestVal)
        {
            bestT = maxBound;
        }

        return (bestT, Math.Max(1, iterations));
    }

    private static (double Left, double Right, double BestT, double BestPhi) LocalizeBestUnimodalBracket(
        Func<double, double> phi,
        double minBound,
        double maxBound,
        double currentCoord,
        double currentPhi)
    {
        const int segments = 36;
        var nodes = new List<double>(segments + 2);
        for (int i = 0; i <= segments; i++)
        {
            nodes.Add(minBound + (maxBound - minBound) * i / segments);
        }

        if (currentCoord > minBound && currentCoord < maxBound)
        {
            nodes.Add(currentCoord);
            nodes.Sort();
        }

        int bestIdx = 0;
        double bestVal = double.PositiveInfinity;

        for (int i = 0; i < nodes.Count; i++)
        {
            double v = Math.Abs(nodes[i] - currentCoord) < 1e-15 ? currentPhi : phi(nodes[i]);
            if (v < bestVal)
            {
                bestVal = v;
                bestIdx = i;
            }
        }

        int leftIdx = Math.Max(0, bestIdx - 1);
        int rightIdx = Math.Min(nodes.Count - 1, bestIdx + 1);
        return (nodes[leftIdx], nodes[rightIdx], nodes[bestIdx], bestVal);
    }

    private static (double Coord, int Iterations, bool Success) TryDirect1DNewton(
        Func<double, double> phi,
        double minBound,
        double maxBound,
        double startT,
        double startPhi,
        double lineEps)
    {
        const int maxNewtonIters = 30;
        double t = Math.Clamp(startT, minBound, maxBound);
        double curVal = startPhi;
        int iters = 0;

        for (int k = 1; k <= maxNewtonIters; k++)
        {
            iters = k;
            double d1 = Compute1DFirstDerivative(phi, t, minBound, maxBound);
            double d2 = Compute1DSecondDerivative(phi, t, minBound, maxBound);

            if (Math.Abs(d1) <= Math.Max(lineEps * 0.5, 1e-9) && d2 > 0)
            {
                return (t, iters, true);
            }

            if (d2 <= 1e-11 || double.IsNaN(d1) || double.IsNaN(d2))
            {
                return (t, iters, false);
            }

            double step = -d1 / d2;
            double alpha = 1.0;
            double nextT = Math.Clamp(t + step, minBound, maxBound);
            double nextVal = phi(nextT);

            int backtrack = 0;
            while (nextVal > curVal + 1e-12 && backtrack < 8)
            {
                alpha *= 0.5;
                nextT = Math.Clamp(t + alpha * step, minBound, maxBound);
                nextVal = phi(nextT);
                backtrack++;
            }

            if (nextVal > curVal + 1e-12)
            {
                return (t, iters, false);
            }

            double delta = Math.Abs(nextT - t);
            t = nextT;
            curVal = nextVal;

            if (delta < lineEps)
            {
                return (t, iters, true);
            }
        }

        return (t, iters, curVal <= startPhi);
    }

    private static void VerifyDomain2D(
        EvalContext2D ctx,
        double xMin,
        double xMax,
        double yMin,
        double yMax,
        double x0,
        double y0)
    {
        // Начальная точка обязана принадлежать ОДЗ функции
        ctx.EvalRequired(x0, y0);

        const int gridProbe = 8;
        for (int ix = 1; ix < gridProbe; ix++)
        {
            double px = xMin + (xMax - xMin) * ix / gridProbe;
            for (int iy = 1; iy < gridProbe; iy++)
            {
                double py = yMin + (yMax - yMin) * iy / gridProbe;
                ctx.EvalRequired(px, py);
            }
        }
    }

    private static double Compute1DFirstDerivative(Func<double, double> phi, double t, double minB, double maxB)
    {
        double h = 1e-5 * Math.Max(1.0, Math.Abs(t));
        if (t - 2 * h >= minB && t + 2 * h <= maxB)
        {
            return (-phi(t + 2 * h) + 8.0 * phi(t + h) - 8.0 * phi(t - h) + phi(t - 2 * h)) / (12.0 * h);
        }
        if (t + 2 * h <= maxB)
        {
            return (-3.0 * phi(t) + 4.0 * phi(t + h) - phi(t + 2 * h)) / (2.0 * h);
        }
        if (t - 2 * h >= minB)
        {
            return (3.0 * phi(t) - 4.0 * phi(t - h) + phi(t - 2 * h)) / (2.0 * h);
        }
        return (phi(maxB) - phi(minB)) / Math.Max(1e-12, maxB - minB);
    }

    private static double Compute1DSecondDerivative(Func<double, double> phi, double t, double minB, double maxB)
    {
        double h = 1e-4 * Math.Max(1.0, Math.Abs(t));
        double f0 = phi(t);
        if (t - 2 * h >= minB && t + 2 * h <= maxB)
        {
            return (-phi(t + 2 * h) + 16.0 * phi(t + h) - 30.0 * f0 + 16.0 * phi(t - h) - phi(t - 2 * h)) / (12.0 * h * h);
        }
        if (t - h >= minB && t + h <= maxB)
        {
            return (phi(t + h) - 2.0 * f0 + phi(t - h)) / (h * h);
        }
        if (t + 2 * h <= maxB)
        {
            return (f0 - 2.0 * phi(t + h) + phi(t + 2 * h)) / (h * h);
        }
        if (t - 2 * h >= minB)
        {
            return (f0 - 2.0 * phi(t - h) + phi(t - 2 * h)) / (h * h);
        }
        return 0.0;
    }

    private static double ComputePartialX(EvalContext2D ctx, double x, double y, double xMin, double xMax)
    {
        double h = 1e-5 * Math.Max(1.0, Math.Abs(x));
        if (x - 2 * h >= xMin && x + 2 * h <= xMax &&
            ctx.TryEval(x + 2 * h, y, out double fp2) &&
            ctx.TryEval(x + h, y, out double fp1) &&
            ctx.TryEval(x - h, y, out double fm1) &&
            ctx.TryEval(x - 2 * h, y, out double fm2))
        {
            return (-fp2 + 8.0 * fp1 - 8.0 * fm1 + fm2) / (12.0 * h);
        }

        if (x + 2 * h <= xMax &&
            ctx.TryEval(x, y, out double f0) &&
            ctx.TryEval(x + h, y, out double ff1) &&
            ctx.TryEval(x + 2 * h, y, out double ff2))
        {
            return (-3.0 * f0 + 4.0 * ff1 - ff2) / (2.0 * h);
        }

        if (x - 2 * h >= xMin &&
            ctx.TryEval(x, y, out double f0b) &&
            ctx.TryEval(x - h, y, out double fb1) &&
            ctx.TryEval(x - 2 * h, y, out double fb2))
        {
            return (3.0 * f0b - 4.0 * fb1 + fb2) / (2.0 * h);
        }

        return 0.0;
    }

    private static double ComputePartialY(EvalContext2D ctx, double x, double y, double yMin, double yMax)
    {
        double h = 1e-5 * Math.Max(1.0, Math.Abs(y));
        if (y - 2 * h >= yMin && y + 2 * h <= yMax &&
            ctx.TryEval(x, y + 2 * h, out double fp2) &&
            ctx.TryEval(x, y + h, out double fp1) &&
            ctx.TryEval(x, y - h, out double fm1) &&
            ctx.TryEval(x, y - 2 * h, out double fm2))
        {
            return (-fp2 + 8.0 * fp1 - 8.0 * fm1 + fm2) / (12.0 * h);
        }

        if (y + 2 * h <= yMax &&
            ctx.TryEval(x, y, out double f0) &&
            ctx.TryEval(x, y + h, out double ff1) &&
            ctx.TryEval(x, y + 2 * h, out double ff2))
        {
            return (-3.0 * f0 + 4.0 * ff1 - ff2) / (2.0 * h);
        }

        if (y - 2 * h >= yMin &&
            ctx.TryEval(x, y, out double f0b) &&
            ctx.TryEval(x, y - h, out double fb1) &&
            ctx.TryEval(x, y - 2 * h, out double fb2))
        {
            return (3.0 * f0b - 4.0 * fb1 + fb2) / (2.0 * h);
        }

        return 0.0;
    }

    private static double ComputeSecondPartialX(EvalContext2D ctx, double x, double y, double xMin, double xMax)
    {
        double h = 1e-4 * Math.Max(1.0, Math.Abs(x));
        if (x - h >= xMin && x + h <= xMax &&
            ctx.TryEval(x, y, out double f0) &&
            ctx.TryEval(x + h, y, out double fp) &&
            ctx.TryEval(x - h, y, out double fm))
        {
            return (fp - 2.0 * f0 + fm) / (h * h);
        }
        return 0.0;
    }

    private static double ComputeSecondPartialY(EvalContext2D ctx, double x, double y, double yMin, double yMax)
    {
        double h = 1e-4 * Math.Max(1.0, Math.Abs(y));
        if (y - h >= yMin && y + h <= yMax &&
            ctx.TryEval(x, y, out double f0) &&
            ctx.TryEval(x, y + h, out double fp) &&
            ctx.TryEval(x, y - h, out double fm))
        {
            return (fp - 2.0 * f0 + fm) / (h * h);
        }
        return 0.0;
    }
}
