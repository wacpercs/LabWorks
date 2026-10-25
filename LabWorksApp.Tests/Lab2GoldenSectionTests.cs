using LabWorksApp.Models;
using LabWorksApp.Services.Mathematics;

namespace LabWorksApp.Tests;

public class Lab2GoldenSectionTests
{
    private const double Epsilon = 1e-4;

    [Fact]
    public void Minimizer_FindsCorrectParabolaMinimum()
    {
        var minimizer = new GoldenSectionMinimizer();
        // f(x) = x^2 - 4x + 3 -> minimum at x = 2, f(2) = -1
        Func<double, double> f = x => x * x - 4 * x + 3;

        var result = minimizer.FindMinimum(f, 0, 5, Epsilon);

        Assert.True(result.IsSuccess);
        Assert.InRange(result.BestX, 2.0 - Epsilon, 2.0 + Epsilon);
        Assert.InRange(result.BestY, -1.0 - Epsilon, -1.0 + Epsilon);
        Assert.True(result.Steps.Count > 0);
        Assert.True(result.AchievedPrecision <= Epsilon);
    }

    [Fact]
    public void Minimizer_ThrowsOnNegativeOrZeroEpsilon()
    {
        var minimizer = new GoldenSectionMinimizer();
        Func<double, double> f = x => x * x;

        Assert.Throws<ArgumentException>(() => minimizer.FindMinimum(f, 0, 1, 0));
        Assert.Throws<ArgumentException>(() => minimizer.FindMinimum(f, 0, 1, -0.01));
    }

    [Fact]
    public void Maximizer_FindsCorrectParabolaMaximum()
    {
        var maximizer = new GoldenSectionMaximizer();
        // f(x) = -(x - 1)^2 + 4 -> maximum at x = 1, f(1) = 4
        Func<double, double> f = x => -(x - 1) * (x - 1) + 4;

        var result = maximizer.FindMaximum(f, -2, 4, Epsilon);

        Assert.True(result.IsSuccess);
        Assert.InRange(result.BestX, 1.0 - Epsilon, 1.0 + Epsilon);
        Assert.InRange(result.BestY, 4.0 - Epsilon, 4.0 + Epsilon);
        Assert.True(result.Steps.Count > 0);
    }

    [Fact]
    public void SignChangeFinder_FindsRootsOfQuadratic()
    {
        var finder = new SignChangeFinder();
        // f(x) = x^2 - 4 -> roots at x = -2 and x = 2
        Func<double, double> f = x => x * x - 4;

        var roots = finder.FindSignChanges(f, -3, 3, Epsilon, out var firstResult);

        Assert.NotNull(firstResult);
        Assert.Equal(2, roots.Count);
        Assert.Contains(roots, r => Math.Abs(r.X - (-2.0)) < 0.01);
        Assert.Contains(roots, r => Math.Abs(r.X - 2.0) < 0.01);
        Assert.All(roots, r => Assert.Equal(FunctionPointType.Root, r.Type));
    }

    [Fact]
    public void SignChangeFinder_FindsSineRoot()
    {
        var finder = new SignChangeFinder();
        // f(x) = sin(x) on [2, 4] -> root at pi ~ 3.14159
        Func<double, double> f = Math.Sin;

        var roots = finder.FindSignChanges(f, 2, 4, Epsilon, out _);

        Assert.Single(roots);
        Assert.InRange(roots[0].X, Math.PI - 0.01, Math.PI + 0.01);
    }

    [Fact]
    public void SignChangeFinder_ReturnsEmptyWhenNoSignChange()
    {
        var finder = new SignChangeFinder();
        // f(x) = x^2 + 1 > 0 everywhere
        Func<double, double> f = x => x * x + 1;

        var roots = finder.FindSignChanges(f, -5, 5, Epsilon, out var firstResult);

        Assert.Empty(roots);
        Assert.Null(firstResult);
    }

    [Fact]
    public void ExtremaAnalyzer_FindsBothExtremaAndRootsForCubic()
    {
        var analyzer = new ExtremaAnalyzer();
        // f(x) = x^3 - 3x^2 - 9x + 5 on [-3, 5]
        // f'(x) = 3x^2 - 6x - 9 = 3(x - 3)(x + 1)
        // Local max at x = -1, f(-1) = -1 - 3 + 9 + 5 = 10
        // Local min at x = 3, f(3) = 27 - 27 - 27 + 5 = -22
        Func<double, double> f = x => Math.Pow(x, 3) - 3 * x * x - 9 * x + 5;

        var points = analyzer.AnalyzeAll(f, -3, 5, Epsilon);

        Assert.NotEmpty(points);

        var minPoint = points.FirstOrDefault(p => p.Type == FunctionPointType.Minimum);
        Assert.NotNull(minPoint);
        Assert.InRange(minPoint.X, 3.0 - 0.05, 3.0 + 0.05);
        Assert.InRange(minPoint.Y, -22.0 - 0.1, -22.0 + 0.1);

        var maxPoint = points.FirstOrDefault(p => p.Type == FunctionPointType.Maximum);
        Assert.NotNull(maxPoint);
        Assert.InRange(maxPoint.X, -1.0 - 0.05, -1.0 + 0.05);
        Assert.InRange(maxPoint.Y, 10.0 - 0.1, 10.0 + 0.1);

        var roots = points.Where(p => p.Type == FunctionPointType.Root).ToList();
        Assert.NotEmpty(roots);
    }
}
