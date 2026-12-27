using System.Threading;
using System.Windows;
using Xunit;
using LabWorksApp.Models;
using LabWorksApp.Services.Mathematics;
using LabWorksApp.Views;
using LabWorksApp.Views.Components;

namespace LabWorksApp.Tests;

public class Lab8CoordinateDescentTests
{
    private readonly CoordinateDescentService _service = new();

    [Fact]
    public void ParseTwoVariables_SupportsXY_And_X1X2_Notations()
    {
        var fXY = MathExpressionParser.ParseTwoVariables("2x + 3y + xy");
        Assert.Equal(2 * 3.0 + 3 * 4.0 + 3.0 * 4.0, fXY(3.0, 4.0), 9);

        var fX1X2 = MathExpressionParser.ParseTwoVariables("(x1 - 2)^2 + 4*(x2 + 1)^2");
        Assert.Equal(0.0, fX1X2(2.0, -1.0), 9);
        Assert.Equal(1.0 + 16.0, fX1X2(3.0, 1.0), 9);

        // В одномерном парсере переменная y по-прежнему отклоняется
        Assert.Throws<ArgumentException>(() => MathExpressionParser.Parse("x + y"));
    }

    [Fact]
    public void SeparableParaboloid_ConvergesInTwoOrthogonalSteps()
    {
        var f = MathExpressionParser.ParseTwoVariables("(x - 2)^2 + 3*(y + 1)^2");
        var res = _service.Optimize(
            f, -5, 5, -5, 5,
            x0: -3.0, y0: 4.0, epsilon: 1e-5,
            CoordinateOptimizationGoal.Minimum,
            AxisSelectionStrategy.Cyclic,
            OneDimensionalSearchMethod.GoldenSection);

        Assert.True(res.IsConverged);
        Assert.Equal(2.0, res.BestX, 4);
        Assert.Equal(-1.0, res.BestY, 4);
        Assert.Equal(0.0, res.BestF, 6);
        Assert.Equal(2, res.Steps.Count);
        Assert.Equal(CoordinateAxis.X, res.Steps[0].Axis);
        Assert.Equal(CoordinateAxis.Y, res.Steps[1].Axis);
    }

    [Theory]
    [InlineData(OneDimensionalSearchMethod.GoldenSection)]
    [InlineData(OneDimensionalSearchMethod.Dichotomy)]
    [InlineData(OneDimensionalSearchMethod.Newton)]
    public void RotatedEllipticalRavine_AllLineMethods_ConvergeWithStrictAxisParallelSteps(OneDimensionalSearchMethod lineMethod)
    {
        var f = MathExpressionParser.ParseTwoVariables("(x - 1)^2 + (y - 2)^2 - 1.2*(x - 1)*(y - 2)");
        var res = _service.Optimize(
            f, -4, 6, -3, 7,
            x0: -3.0, y0: -2.0, epsilon: 1e-5,
            CoordinateOptimizationGoal.Minimum,
            AxisSelectionStrategy.Cyclic,
            lineMethod);

        Assert.True(res.IsConverged);
        Assert.Equal(1.0, res.BestX, 3);
        Assert.Equal(2.0, res.BestY, 3);
        Assert.Equal(0.0, res.BestF, 5);

        // Каждый шаг обязан идти строго параллельно выбранной оси координат
        foreach (var step in res.Steps)
        {
            if (step.Axis == CoordinateAxis.X)
                Assert.Equal(step.StartY, step.EndY, 12);
            else
                Assert.Equal(step.StartX, step.EndX, 12);
        }
    }

    [Theory]
    [InlineData(AxisSelectionStrategy.Cyclic)]
    [InlineData(AxisSelectionStrategy.SteepestPartialDerivative)]
    [InlineData(AxisSelectionStrategy.RandomAxis)]
    public void AllAxisSelectionStrategies_ConvergeToTrueMinimum(AxisSelectionStrategy strategy)
    {
        var f = MathExpressionParser.ParseTwoVariables("(x - 1)^2 + (y - 2)^2 - 1.0*(x - 1)*(y - 2)");
        var res = _service.Optimize(
            f, -4, 6, -3, 7,
            x0: -2.5, y0: 4.5, epsilon: 1e-5,
            CoordinateOptimizationGoal.Minimum,
            strategy,
            OneDimensionalSearchMethod.GoldenSection,
            randomSeed: 777);

        Assert.True(res.IsConverged);
        Assert.Equal(1.0, res.BestX, 3);
        Assert.Equal(2.0, res.BestY, 3);
    }

    [Fact]
    public void SteepestPartialDerivative_ChoosesAxisWithLargestGradientComponentFirst()
    {
        // В точке (0, 0): ∂f/∂x = -2, ∂f/∂y = -40 => первым шагом должна выбираться ось OY
        var f = MathExpressionParser.ParseTwoVariables("(x - 1)^2 + 10*(y - 2)^2");
        var res = _service.Optimize(
            f, -4, 5, -4, 5,
            x0: 0.0, y0: 0.0, epsilon: 1e-5,
            CoordinateOptimizationGoal.Minimum,
            AxisSelectionStrategy.SteepestPartialDerivative,
            OneDimensionalSearchMethod.Newton);

        Assert.True(res.IsConverged);
        Assert.Equal(CoordinateAxis.Y, res.Steps[0].Axis);
        Assert.Equal(1.0, res.BestX, 4);
        Assert.Equal(2.0, res.BestY, 4);
    }

    [Fact]
    public void RosenbrockFunction_ConvergesToGlobalValleyMinimum()
    {
        var f = MathExpressionParser.ParseTwoVariables("(1 - x)^2 + 5*(y - x^2)^2");
        var res = _service.Optimize(
            f, -2.0, 2.5, -1.0, 3.0,
            x0: -1.2, y0: 1.8, epsilon: 1e-5,
            CoordinateOptimizationGoal.Minimum,
            AxisSelectionStrategy.Cyclic,
            OneDimensionalSearchMethod.GoldenSection);

        Assert.Equal(1.0, res.BestX, 2);
        Assert.Equal(1.0, res.BestY, 2);
        Assert.True(res.BestF < 1e-4);
    }

    [Fact]
    public void MaximumGoal_FindsPeakByCoordinateAscent()
    {
        var f = MathExpressionParser.ParseTwoVariables("-(x - 1.5)^2 - 2*(y + 0.5)^2 + 10");
        var res = _service.Optimize(
            f, -4, 4, -4, 4,
            x0: -2.0, y0: 2.0, epsilon: 1e-5,
            CoordinateOptimizationGoal.Maximum,
            AxisSelectionStrategy.Cyclic,
            OneDimensionalSearchMethod.GoldenSection);

        Assert.True(res.IsConverged);
        Assert.Equal(1.5, res.BestX, 4);
        Assert.Equal(-0.5, res.BestY, 4);
        Assert.Equal(10.0, res.BestF, 5);
    }

    [Fact]
    public void StartPointAlreadyOptimalOnFirstAxis_DoesNotStopBeforeOptimizingSecondAxis()
    {
        var f = MathExpressionParser.ParseTwoVariables("(x - 2)^2 + (y + 3)^2");
        // x0 = 2 уже оптимален по X, но по Y нужно спуститься из 1 в -3
        var res = _service.Optimize(
            f, -5, 5, -5, 5,
            x0: 2.0, y0: 1.0, epsilon: 1e-5,
            CoordinateOptimizationGoal.Minimum,
            AxisSelectionStrategy.Cyclic,
            OneDimensionalSearchMethod.GoldenSection);

        Assert.True(res.IsConverged);
        Assert.Equal(2.0, res.BestX, 4);
        Assert.Equal(-3.0, res.BestY, 4);
    }

    [Fact]
    public void InvalidArguments_And_Discontinuities_ThrowExceptions()
    {
        var f = MathExpressionParser.ParseTwoVariables("x^2 + y^2");

        Assert.Throws<ArgumentException>(() => _service.Optimize(f, 2, 2, -1, 1, 2, 0, 1e-4));
        Assert.Throws<ArgumentException>(() => _service.Optimize(f, -2, 2, -2, 2, 5.0, 0.0, 1e-4));
        Assert.Throws<ArgumentException>(() => _service.Optimize(f, -2, 2, -2, 2, 0.0, 0.0, 0.0));

        var discontinuous = MathExpressionParser.ParseTwoVariables("1 / (x * y)");
        Assert.Throws<InvalidOperationException>(() => _service.Optimize(discontinuous, -1, 1, -1, 1, 0.5, 0.5, 1e-4));
    }

    [Fact]
    public void Lab8Window_And_CoordinateDescentPlotCanvas_InitializeAndRenderWithoutException()
    {
        Exception? caught = null;

        var staThread = new Thread(() =>
        {
            try
            {
                var window = new Lab8Window();
                var canvas = new CoordinateDescentPlotCanvas { Width = 640, Height = 380 };
                canvas.Measure(new Size(640, 380));
                canvas.Arrange(new Rect(0, 0, 640, 380));
                canvas.UpdateLayout();

                var f = MathExpressionParser.ParseTwoVariables("(x - 1)^2 + (y - 2)^2 - 1.2*(x - 1)*(y - 2)");
                var res = _service.Optimize(f, -4, 6, -3, 7, -3, -2, 1e-4);
                canvas.PlotOptimization(f, -4, 6, -3, 7, res, res.Steps.Count - 1);
                canvas.SetActiveStep(0);
                window.Close();
            }
            catch (Exception ex)
            {
                caught = ex;
            }
        });

        staThread.SetApartmentState(ApartmentState.STA);
        staThread.Start();
        staThread.Join();

        Assert.Null(caught);
    }
}
