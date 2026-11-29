using LabWorksApp.Models;
using LabWorksApp.Services.Mathematics;

namespace LabWorksApp.Tests;

public class Lab5IntegrationTests
{
    [Theory]
    [InlineData(IntegrationMethodType.Rectangles, RectangleVariant.Midpoint)]
    [InlineData(IntegrationMethodType.Rectangles, RectangleVariant.Left)]
    [InlineData(IntegrationMethodType.Rectangles, RectangleVariant.Right)]
    [InlineData(IntegrationMethodType.Trapezoid, RectangleVariant.Midpoint)]
    [InlineData(IntegrationMethodType.Simpson, RectangleVariant.Midpoint)]
    public void AllMethods_ComputeQuadraticIntegral_Accurately(IntegrationMethodType method, RectangleVariant rectVariant)
    {
        var service = new DefiniteIntegralService();
        // integral_0^3 x^2 dx = 9.0
        var f = MathExpressionParser.Parse("x^2");
        double eps = 1e-3;

        var res = service.Calculate(f, 0.0, 3.0, eps, method, rectVariant);

        Assert.True(res.IsConverged);
        Assert.InRange(res.IntegralValue, 9.0 - 0.01, 9.0 + 0.01);
        Assert.True(res.OptimalPartitions >= DefiniteIntegralService.InitialPartitions);
        Assert.NotEmpty(res.History);
        Assert.True(res.History[^1].IsOptimal);
    }

    [Theory]
    [InlineData(IntegrationMethodType.Rectangles, RectangleVariant.Midpoint)]
    [InlineData(IntegrationMethodType.Trapezoid, RectangleVariant.Midpoint)]
    [InlineData(IntegrationMethodType.Simpson, RectangleVariant.Midpoint)]
    public void AllMethods_ComputeSineAndPiIntegrals_Correctly(IntegrationMethodType method, RectangleVariant rectVariant)
    {
        var service = new DefiniteIntegralService();

        // integral_0^pi sin(x) dx = 2.0
        var resSin = service.Calculate(MathExpressionParser.Parse("sin(x)"), 0.0, Math.PI, 1e-4, method, rectVariant);
        Assert.True(resSin.IsConverged);
        Assert.InRange(resSin.IntegralValue, 2.0 - 1e-3, 2.0 + 1e-3);

        // integral_0^1 4 / (1 + x^2) dx = pi
        var resPi = service.Calculate(MathExpressionParser.Parse("4 / (1 + x^2)"), 0.0, 1.0, 1e-4, method, rectVariant);
        Assert.True(resPi.IsConverged);
        Assert.InRange(resPi.IntegralValue, Math.PI - 1e-3, Math.PI + 1e-3);
    }

    [Fact]
    public void ExponentialAndSignChangingIntegrals_EvaluateAccurately()
    {
        var service = new DefiniteIntegralService();

        // integral_0^2 exp(-x) dx = 1 - e^-2
        double expectedExp = 1.0 - Math.Exp(-2.0);
        var resExp = service.Calculate(MathExpressionParser.Parse("exp(-x)"), 0.0, 2.0, 1e-5, IntegrationMethodType.Simpson);
        Assert.True(resExp.IsConverged);
        Assert.InRange(resExp.IntegralValue, expectedExp - 1e-4, expectedExp + 1e-4);

        // integral_-1^2 x^3 dx = 16/4 - 1/4 = 3.75 (знакопеременная функция)
        var resCubic = service.Calculate(MathExpressionParser.Parse("x^3"), -1.0, 2.0, 1e-4, IntegrationMethodType.Simpson);
        Assert.True(resCubic.IsConverged);
        Assert.InRange(resCubic.IntegralValue, 3.749, 3.751);
    }

    [Fact]
    public void InvertedBounds_ReturnNegatedIntegral()
    {
        var service = new DefiniteIntegralService();
        var f = MathExpressionParser.Parse("x^2");

        var forward = service.Calculate(f, 0.0, 3.0, 1e-4, IntegrationMethodType.Simpson);
        var reversed = service.Calculate(f, 3.0, 0.0, 1e-4, IntegrationMethodType.Simpson);

        Assert.InRange(reversed.IntegralValue, -forward.IntegralValue - 1e-6, -forward.IntegralValue + 1e-6);
    }

    [Fact]
    public void SuboptimalHistory_DoublesPartitionsAndMarksStepsCorrectly()
    {
        var service = new DefiniteIntegralService();
        var f = MathExpressionParser.Parse("sin(x)");

        var res = service.Calculate(f, 0.0, Math.PI, 1e-4, IntegrationMethodType.Rectangles, RectangleVariant.Left);

        Assert.True(res.IsConverged);
        Assert.True(res.History.Count >= 4);

        // Проверяем удвоение n = 2, 4, 8, ...
        int expectedN = DefiniteIntegralService.InitialPartitions;
        for (int i = 0; i < res.History.Count; i++)
        {
            var step = res.History[i];
            Assert.Equal(expectedN, step.PartitionCount);
            if (i < res.History.Count - 1)
            {
                Assert.False(step.IsOptimal);
            }
            else
            {
                Assert.True(step.IsOptimal);
                Assert.NotNull(step.RungeErrorEstimate);
                Assert.True(step.RungeErrorEstimate <= 1e-4);
            }
            expectedN *= 2;
        }
    }

    [Fact]
    public void EvaluateForPartitions_RectangleVariantsMatchExactHandCalculation()
    {
        var service = new DefiniteIntegralService();
        Func<double, double> f = x => x; // f(x) = x на [0; 2], n = 2 => h = 1

        double left = service.EvaluateForPartitions(f, 0, 2, 2, IntegrationMethodType.Rectangles, RectangleVariant.Left);
        double right = service.EvaluateForPartitions(f, 0, 2, 2, IntegrationMethodType.Rectangles, RectangleVariant.Right);
        double mid = service.EvaluateForPartitions(f, 0, 2, 2, IntegrationMethodType.Rectangles, RectangleVariant.Midpoint);

        Assert.Equal(1.0, left, 6);  // 1 * (0 + 1)
        Assert.Equal(3.0, right, 6); // 1 * (1 + 2)
        Assert.Equal(2.0, mid, 6);   // 1 * (0.5 + 1.5)
    }

    [Fact]
    public void ValidationAndDomainErrors_ThrowExpectedExceptions()
    {
        var service = new DefiniteIntegralService();
        Func<double, double> f = x => x * x;

        Assert.Throws<ArgumentException>(() => service.Calculate(f, 0, 1, 0, IntegrationMethodType.Trapezoid));
        Assert.Throws<ArgumentException>(() => service.Calculate(f, 0, 1, -0.01, IntegrationMethodType.Trapezoid));
        Assert.Throws<ArgumentException>(() => service.Calculate(f, 2, 2, 0.001, IntegrationMethodType.Trapezoid));
        Assert.Throws<ArgumentException>(() => service.EvaluateForPartitions(f, 0, 2, 3, IntegrationMethodType.Simpson));

        // Разрыв 1/x в точке x = 0 на отрезке [-1; 1] при n = 2 (x_1 = 0)
        var invX = MathExpressionParser.Parse("1 / x");
        Assert.Throws<InvalidOperationException>(() => service.Calculate(invX, -1, 1, 0.01, IntegrationMethodType.Trapezoid));

        // Корень из отрицательного числа на [-1; 2]
        var sqrtX = MathExpressionParser.Parse("sqrt(x)");
        Assert.Throws<InvalidOperationException>(() => service.Calculate(sqrtX, -1, 2, 0.01, IntegrationMethodType.Trapezoid));
    }

    [Fact]
    public void UnreachableEpsilon_HitsMaxPartitionsGracefullyWithoutConvergenceFlag()
    {
        var service = new DefiniteIntegralService();
        var f = MathExpressionParser.Parse("4 / (1 + x^2)");

        // Для левых прямоугольников с порядком O(h) точность 1e-10 недостижима за 131072 разбиения
        var res = service.Calculate(f, 0.0, 1.0, 1e-10, IntegrationMethodType.Rectangles, RectangleVariant.Left);

        Assert.False(res.IsConverged);
        Assert.Equal(DefiniteIntegralService.MaxPartitions, res.OptimalPartitions);
    }

    [Fact]
    public void DataGenerator_ProducesValidComputableInputs()
    {
        var generator = new IntegralDataGeneratorService();
        var integrator = new DefiniteIntegralService();

        for (int i = 0; i < 20; i++)
        {
            var data = generator.GenerateRandom();
            Assert.False(string.IsNullOrWhiteSpace(data.Formula));
            Assert.True(data.A < data.B);
            Assert.True(data.Epsilon > 0);

            var func = MathExpressionParser.Parse(data.Formula);
            var res = integrator.Calculate(func, data.A, data.B, data.Epsilon, IntegrationMethodType.Simpson);

            Assert.True(res.IsConverged);
            Assert.False(double.IsNaN(res.IntegralValue));
            Assert.False(double.IsInfinity(res.IntegralValue));
        }
    }
}
