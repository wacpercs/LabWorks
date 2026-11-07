using System.Threading;
using Xunit;
using LabWorksApp.Models;
using LabWorksApp.Services.Mathematics;
using LabWorksApp.Views;
using LabWorksApp.Views.Components;

namespace LabWorksApp.Tests;

public class Lab7NewtonTests
{
    private readonly NewtonOptimizerService _service = new();

    [Fact]
    public void QuadraticFunction_ConvergesInSingleNewtonJump()
    {
        var f = MathExpressionParser.Parse("x^2 - 4*x + 3");
        var res = _service.Analyze(f, 0.0, 5.0, 1e-6, NewtonSearchMode.FromInitialPoint, customX0: 0.5);

        Assert.Single(res.Extrema);
        var ext = res.Extrema[0];
        Assert.True(ext.IsConverged);
        Assert.Equal(ExtremumKind.Minimum, ext.Kind);
        Assert.Equal(2.0, ext.X, 5);
        Assert.Equal(-1.0, ext.Y, 5);
        Assert.NotEmpty(ext.Steps);
        // На квадратичной параболе уже первый шаг Ньютона попадает точно в вершину x = 2
        Assert.Equal(2.0, ext.Steps[0].NextX, 4);
    }

    [Fact]
    public void CubicFunction_AllExtrema_FindsBothMaxAndMinWithSteps()
    {
        var f = MathExpressionParser.Parse("x^3 - 3*x");
        var res = _service.Analyze(f, -2.5, 2.5, 1e-6, NewtonSearchMode.AllExtrema);

        Assert.Equal(2, res.Extrema.Count);

        var maxExt = res.Extrema[0];
        Assert.Equal(ExtremumKind.Maximum, maxExt.Kind);
        Assert.Equal(-1.0, maxExt.X, 5);
        Assert.Equal(2.0, maxExt.Y, 5);
        Assert.True(maxExt.SecondDerivative < 0);
        Assert.NotEmpty(maxExt.Steps);

        var minExt = res.Extrema[1];
        Assert.Equal(ExtremumKind.Minimum, minExt.Kind);
        Assert.Equal(1.0, minExt.X, 5);
        Assert.Equal(-2.0, minExt.Y, 5);
        Assert.True(minExt.SecondDerivative > 0);
        Assert.NotEmpty(minExt.Steps);
    }

    [Fact]
    public void SearchModeFiltering_MinimumOnlyAndMaximumOnly()
    {
        var f = MathExpressionParser.Parse("x^3 - 3*x");

        var minOnly = _service.Analyze(f, -2.5, 2.5, 1e-6, NewtonSearchMode.MinimumOnly);
        Assert.Single(minOnly.Extrema);
        Assert.Equal(ExtremumKind.Minimum, minOnly.Extrema[0].Kind);
        Assert.Equal(1.0, minOnly.Extrema[0].X, 5);

        var maxOnly = _service.Analyze(f, -2.5, 2.5, 1e-6, NewtonSearchMode.MaximumOnly);
        Assert.Single(maxOnly.Extrema);
        Assert.Equal(ExtremumKind.Maximum, maxOnly.Extrema[0].Kind);
        Assert.Equal(-1.0, maxOnly.Extrema[0].X, 5);
    }

    [Fact]
    public void QuarticDoubleWell_FindsThreeExtrema()
    {
        var f = MathExpressionParser.Parse("x^4 - 4*x^2");
        var res = _service.Analyze(f, -2.3, 2.3, 1e-6, NewtonSearchMode.AllExtrema);

        Assert.Equal(3, res.Extrema.Count);

        Assert.Equal(ExtremumKind.Minimum, res.Extrema[0].Kind);
        Assert.Equal(-Math.Sqrt(2.0), res.Extrema[0].X, 4);
        Assert.Equal(-4.0, res.Extrema[0].Y, 4);

        Assert.Equal(ExtremumKind.Maximum, res.Extrema[1].Kind);
        Assert.Equal(0.0, res.Extrema[1].X, 4);
        Assert.Equal(0.0, res.Extrema[1].Y, 4);

        Assert.Equal(ExtremumKind.Minimum, res.Extrema[2].Kind);
        Assert.Equal(Math.Sqrt(2.0), res.Extrema[2].X, 4);
        Assert.Equal(-4.0, res.Extrema[2].Y, 4);
    }

    [Fact]
    public void TrigonometricFunction_FindsSineExtrema()
    {
        var f = MathExpressionParser.Parse("sin(x)");
        var res = _service.Analyze(f, -3.0, 3.0, 1e-6, NewtonSearchMode.AllExtrema);

        Assert.Equal(2, res.Extrema.Count);
        Assert.Equal(-Math.PI / 2.0, res.Extrema[0].X, 5);
        Assert.Equal(-1.0, res.Extrema[0].Y, 5);
        Assert.Equal(ExtremumKind.Minimum, res.Extrema[0].Kind);

        Assert.Equal(Math.PI / 2.0, res.Extrema[1].X, 5);
        Assert.Equal(1.0, res.Extrema[1].Y, 5);
        Assert.Equal(ExtremumKind.Maximum, res.Extrema[1].Kind);
    }

    [Fact]
    public void HigherOrderMinimum_And_InflectionPoint_AreDistinguished()
    {
        // (x - 1)^4 имеет вырожденный минимум (f''(1) = 0), но это истинный минимум
        var fQuartic = MathExpressionParser.Parse("(x - 1)^4");
        var resMin = _service.Analyze(fQuartic, 0.0, 2.5, 1e-5, NewtonSearchMode.FromInitialPoint, customX0: 2.0);
        Assert.True(resMin.Extrema[0].IsConverged);
        Assert.Equal(ExtremumKind.Minimum, resMin.Extrema[0].Kind);
        Assert.Equal(1.0, resMin.Extrema[0].X, 3);

        // x^3 имеет стационарную точку перегиба в x = 0 (не экстремум)
        var fCubicInflection = MathExpressionParser.Parse("x^3");
        var resInflection = _service.Analyze(fCubicInflection, -2.0, 2.0, 1e-5, NewtonSearchMode.FromInitialPoint, customX0: 1.0);
        Assert.Equal(ExtremumKind.Inflection, resInflection.Extrema[0].Kind);
        Assert.Equal(0.0, resInflection.Extrema[0].X, 3);

        // В автоматическом поиске экстремумов точка перегиба x^3 отфильтровывается
        var resAuto = _service.Analyze(fCubicInflection, -2.0, 2.0, 1e-5, NewtonSearchMode.AllExtrema);
        Assert.Empty(resAuto.Extrema);
    }

    [Fact]
    public void MonotonicLinearFunction_HandlesZeroSecondDerivativeGracefully()
    {
        var f = MathExpressionParser.Parse("2*x + 5");

        var autoRes = _service.Analyze(f, -3.0, 3.0, 1e-4, NewtonSearchMode.AllExtrema);
        Assert.Empty(autoRes.Extrema);

        var fromX0Res = _service.Analyze(f, -3.0, 3.0, 1e-4, NewtonSearchMode.FromInitialPoint, customX0: 0.0);
        Assert.Single(fromX0Res.Extrema);
        Assert.False(fromX0Res.Extrema[0].IsConverged);
        Assert.NotEmpty(fromX0Res.Extrema[0].Steps);
    }

    [Fact]
    public void NumericalDerivatives_AreHighPrecision()
    {
        double d1 = NewtonOptimizerService.ComputeFirstDerivative(Math.Sin, 1.0);
        double d2 = NewtonOptimizerService.ComputeSecondDerivative(Math.Sin, 1.0);

        Assert.Equal(Math.Cos(1.0), d1, 8);
        Assert.Equal(-Math.Sin(1.0), d2, 6);
    }

    [Fact]
    public void InvalidArguments_And_Discontinuity_ThrowExceptions()
    {
        var f = MathExpressionParser.Parse("x^2");

        Assert.Throws<ArgumentException>(() => _service.Analyze(f, 1.0, 1.0, 1e-4));
        Assert.Throws<ArgumentException>(() => _service.Analyze(f, -2.0, 2.0, 0.0));
        Assert.Throws<ArgumentException>(() => _service.Analyze(f, -2.0, 2.0, -0.01));
        Assert.Throws<ArgumentException>(() => _service.Analyze(f, -2.0, 2.0, 1e-4, NewtonSearchMode.FromInitialPoint, customX0: 5.0));

        var discontinuous = MathExpressionParser.Parse("1 / x");
        Assert.Throws<InvalidOperationException>(() => _service.Analyze(discontinuous, -1.0, 1.0, 1e-4));
    }

    [Fact]
    public void Lab7Window_And_NewtonPlotCanvas_InitializeWithoutXamlException()
    {
        Exception? caught = null;

        var staThread = new Thread(() =>
        {
            try
            {
                var window = new Lab7Window();
                var canvas = new NewtonPlotCanvas { Width = 640, Height = 360 };
                var f = MathExpressionParser.Parse("x^3 - 3*x");
                var analysis = _service.Analyze(f, -2.5, 2.5, 1e-4);
                canvas.PlotAnalysis(f, -2.5, 2.5, analysis.Extrema, analysis.Extrema[0], 0);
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
