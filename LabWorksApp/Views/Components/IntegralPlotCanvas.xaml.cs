using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using LabWorksApp.Models;
using LabWorksApp.Services.Mathematics;

namespace LabWorksApp.Views.Components;

public partial class IntegralPlotCanvas : UserControl
{
    public const int MaxRenderedPartitions = 200;

    private static readonly SolidColorBrush AxisBrush = new(Color.FromRgb(148, 163, 184));        // #94A3B8
    private static readonly SolidColorBrush GridBrush = new(Color.FromRgb(30, 41, 59));          // #1E293B
    private static readonly SolidColorBrush CurveBrush = new(Color.FromRgb(56, 189, 248));       // #38BDF8
    private static readonly SolidColorBrush LabelTextBrush = new(Color.FromRgb(203, 213, 225));  // #CBD5E1
    private static readonly SolidColorBrush IntervalLineBrush = new(Color.FromRgb(125, 211, 252));

    private static readonly SolidColorBrush OptimalFillBrush = new(Color.FromArgb(85, 16, 185, 129));    // Emerald alpha
    private static readonly SolidColorBrush OptimalStrokeBrush = new(Color.FromRgb(16, 185, 129));       // #10B981
    private static readonly SolidColorBrush SuboptimalFillBrush = new(Color.FromArgb(85, 245, 158, 11)); // Amber alpha
    private static readonly SolidColorBrush SuboptimalStrokeBrush = new(Color.FromRgb(245, 158, 11));    // #F59E0B
    private static readonly SolidColorBrush PreviewFillBrush = new(Color.FromArgb(45, 56, 189, 248));

    private Func<double, double>? _function;
    private double _viewLeft = 0.0;
    private double _viewRight = 3.0;
    private double _minX = -1.0;
    private double _maxX = 4.0;
    private double _minY = -1.0;
    private double _maxY = 10.0;

    private IntegrationMethodType? _method;
    private RectangleVariant _rectVariant = RectangleVariant.Midpoint;
    private int _partitionCount;
    private bool _isOptimal;
    private double? _integralValue;
    private double? _rungeError;

    public IntegralPlotCanvas()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Рисует только кривую f(x) и интервал [a; b] без разбиения.
    /// </summary>
    public void PlotFunctionOnly(Func<double, double> func, double a, double b)
    {
        _function = func;
        _viewLeft = Math.Min(a, b);
        _viewRight = Math.Max(a, b);
        _method = null;
        _partitionCount = 0;
        _integralValue = null;
        _rungeError = null;

        TxtPlotInfo.Text = $"График функции f(x) на [{_viewLeft:G4}; {_viewRight:G4}]";
        BorderPlotInfo.BorderBrush = GridBrush;
        BorderPlotInfo.Visibility = Visibility.Visible;

        AutoFitView();
        Redraw();
    }

    /// <summary>
    /// Рисует кривую f(x) и выбранное разбиение (оптимальное или неоптимальное из истории).
    /// </summary>
    public void PlotPartition(
        Func<double, double> func,
        double a,
        double b,
        IntegrationMethodType method,
        RectangleVariant rectVariant,
        int partitionCount,
        bool isOptimal,
        double? integralValue = null,
        double? rungeError = null)
    {
        _function = func;
        _viewLeft = Math.Min(a, b);
        _viewRight = Math.Max(a, b);
        _method = method;
        _rectVariant = rectVariant;
        _partitionCount = partitionCount;
        _isOptimal = isOptimal;
        _integralValue = integralValue;
        _rungeError = rungeError;

        string methodName = DefiniteIntegralService.GetDisplayName(method, rectVariant);
        string statusBadge = isOptimal ? "ОПТИМАЛЬНОЕ" : "НЕОПТИМАЛЬНОЕ";
        string valStr = integralValue.HasValue ? $" | I = {integralValue.Value:F6}" : "";
        string errStr = rungeError.HasValue ? $" | Δ = {rungeError.Value:E2}" : "";
        string lodNote = partitionCount > MaxRenderedPartitions
            ? $" (сетка прорежена до {MaxRenderedPartitions} для чёткости)"
            : "";

        TxtPlotInfo.Text = $"{methodName}: n = {partitionCount:N0} [{statusBadge}]{valStr}{errStr}{lodNote}";
        BorderPlotInfo.BorderBrush = isOptimal ? OptimalStrokeBrush : SuboptimalStrokeBrush;
        BorderPlotInfo.Visibility = Visibility.Visible;

        AutoFitView();
        Redraw();
    }

    public void Clear()
    {
        _function = null;
        _method = null;
        _partitionCount = 0;
        _integralValue = null;
        _rungeError = null;
        BorderPlotInfo.Visibility = Visibility.Collapsed;
        PlotCanvas.Children.Clear();
    }

    private void AutoFitView()
    {
        if (_function == null) return;

        double span = Math.Abs(_viewRight - _viewLeft);
        if (span < 1e-6) span = 1.0;

        // Показываем чуть шире границ [a; b] для наглядности контекста функции
        _minX = _viewLeft - span * 0.18;
        _maxX = _viewRight + span * 0.18;

        int samples = 160;
        double step = (_maxX - _minX) / samples;
        double yMin = 0.0; // Ось y = 0 всегда включается, чтобы фигуры разбиения опирались на неё
        double yMax = 0.0;

        for (int i = 0; i <= samples; i++)
        {
            double x = _minX + i * step;
            if (TryEval(x, out double y))
            {
                if (y < yMin) yMin = y;
                if (y > yMax) yMax = y;
            }
        }

        // Также учтем значения в узлах разбиения (например, для высоких пиков парабол)
        if (_method.HasValue && _partitionCount > 0)
        {
            int checkN = Math.Min(_partitionCount, 100);
            double h = (_viewRight - _viewLeft) / checkN;
            for (int i = 0; i <= checkN; i++)
            {
                if (TryEval(_viewLeft + i * h, out double y))
                {
                    if (y < yMin) yMin = y;
                    if (y > yMax) yMax = y;
                }
            }
        }

        if (yMax - yMin < 1e-4)
        {
            yMin -= 1.0;
            yMax += 1.0;
        }

        double ySpan = yMax - yMin;
        _minY = yMin - ySpan * 0.15;
        _maxY = yMax + ySpan * 0.22;
    }

    private void Redraw()
    {
        PlotCanvas.Children.Clear();

        double w = PlotCanvas.ActualWidth;
        double h = PlotCanvas.ActualHeight;
        if (w <= 10 || h <= 10) return;

        DrawGridAndAxes(w, h);

        if (_function == null) return;

        if (_method.HasValue && _partitionCount > 0)
        {
            DrawPartitions(w, h);
        }
        else
        {
            DrawSimpleIntervalFill(w, h);
        }

        DrawIntervalBorders(w, h);
        DrawCurve(w, h);

        if (_method.HasValue && _partitionCount > 0 && _partitionCount <= 60)
        {
            DrawPartitionNodes(w, h);
        }
    }

    private void DrawGridAndAxes(double w, double h)
    {
        double xSpan = _maxX - _minX;
        double ySpan = _maxY - _minY;
        if (xSpan <= 0 || ySpan <= 0) return;

        double xStep = CalculateNiceStep(xSpan / 8.0);
        double yStep = CalculateNiceStep(ySpan / 8.0);

        double firstX = Math.Ceiling(_minX / xStep) * xStep;
        for (double x = firstX; x <= _maxX; x += xStep)
        {
            double sx = ToScreenX(x, w);
            PlotCanvas.Children.Add(new Line
            {
                X1 = sx, Y1 = 0, X2 = sx, Y2 = h,
                Stroke = GridBrush, StrokeThickness = 1
            });

            var lbl = new TextBlock
            {
                Text = Math.Abs(x) < 1e-12 ? "0" : x.ToString("G4"),
                FontSize = 9,
                Foreground = LabelTextBrush,
                Opacity = 0.7
            };
            Canvas.SetLeft(lbl, sx + 2);
            Canvas.SetTop(lbl, h - 14);
            PlotCanvas.Children.Add(lbl);
        }

        double firstY = Math.Ceiling(_minY / yStep) * yStep;
        for (double y = firstY; y <= _maxY; y += yStep)
        {
            double sy = ToScreenY(y, h);
            PlotCanvas.Children.Add(new Line
            {
                X1 = 0, Y1 = sy, X2 = w, Y2 = sy,
                Stroke = GridBrush, StrokeThickness = 1
            });

            var lbl = new TextBlock
            {
                Text = Math.Abs(y) < 1e-12 ? "0" : y.ToString("G4"),
                FontSize = 9,
                Foreground = LabelTextBrush,
                Opacity = 0.7
            };
            Canvas.SetLeft(lbl, 4);
            Canvas.SetTop(lbl, sy - 12);
            PlotCanvas.Children.Add(lbl);
        }

        // Ось Y (x = 0)
        if (_minX <= 0 && _maxX >= 0)
        {
            double sx0 = ToScreenX(0, w);
            PlotCanvas.Children.Add(new Line
            {
                X1 = sx0, Y1 = 0, X2 = sx0, Y2 = h,
                Stroke = AxisBrush, StrokeThickness = 1.5
            });
        }

        // Ось X (y = 0)
        if (_minY <= 0 && _maxY >= 0)
        {
            double sy0 = ToScreenY(0, h);
            PlotCanvas.Children.Add(new Line
            {
                X1 = 0, Y1 = sy0, X2 = w, Y2 = sy0,
                Stroke = AxisBrush, StrokeThickness = 1.5
            });
        }
    }

    private void DrawSimpleIntervalFill(double w, double h)
    {
        double sy0 = ClampScreenY(ToScreenY(0, h), h);
        int samples = 120;
        double dx = (_viewRight - _viewLeft) / samples;

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            bool started = false;
            for (int i = 0; i <= samples; i++)
            {
                double x = _viewLeft + i * dx;
                if (!TryEval(x, out double y)) continue;
                double sx = ToScreenX(x, w);
                double sy = ClampScreenY(ToScreenY(y, h), h);

                if (!started)
                {
                    ctx.BeginFigure(new Point(sx, sy0), true, true);
                    ctx.LineTo(new Point(sx, sy), false, false);
                    started = true;
                }
                else
                {
                    ctx.LineTo(new Point(sx, sy), false, false);
                }
            }

            if (started)
            {
                ctx.LineTo(new Point(ToScreenX(_viewRight, w), sy0), false, false);
            }
        }
        geom.Freeze();

        PlotCanvas.Children.Add(new Path { Data = geom, Fill = PreviewFillBrush });
    }

    private void DrawPartitions(double w, double h)
    {
        if (_method == null || _partitionCount <= 0) return;

        int drawN = Math.Min(_partitionCount, MaxRenderedPartitions);
        if (_method == IntegrationMethodType.Simpson && drawN % 2 != 0)
        {
            drawN = Math.Max(2, drawN - 1);
        }

        double step = (_viewRight - _viewLeft) / drawN;
        double sy0 = ClampScreenY(ToScreenY(0, h), h);

        var fillGeom = new StreamGeometry();
        var strokeGeom = new StreamGeometry();

        using (var fillCtx = fillGeom.Open())
        using (var strokeCtx = strokeGeom.Open())
        {
            switch (_method.Value)
            {
                case IntegrationMethodType.Rectangles:
                    BuildRectangleGeometries(fillCtx, strokeCtx, drawN, step, sy0, w, h);
                    break;
                case IntegrationMethodType.Trapezoid:
                    BuildTrapezoidGeometries(fillCtx, strokeCtx, drawN, step, sy0, w, h);
                    break;
                case IntegrationMethodType.Simpson:
                    BuildSimpsonParabolaGeometries(fillCtx, strokeCtx, drawN, step, sy0, w, h);
                    break;
            }
        }

        fillGeom.Freeze();
        strokeGeom.Freeze();

        Brush fillBrush = _isOptimal ? OptimalFillBrush : SuboptimalFillBrush;
        Brush strokeBrush = _isOptimal ? OptimalStrokeBrush : SuboptimalStrokeBrush;

        PlotCanvas.Children.Add(new Path { Data = fillGeom, Fill = fillBrush });
        PlotCanvas.Children.Add(new Path
        {
            Data = strokeGeom,
            Stroke = strokeBrush,
            StrokeThickness = drawN > 80 ? 0.8 : 1.5
        });
    }

    private void BuildRectangleGeometries(
        StreamGeometryContext fillCtx,
        StreamGeometryContext strokeCtx,
        int drawN,
        double step,
        double sy0,
        double w,
        double h)
    {
        double offset = _rectVariant switch
        {
            RectangleVariant.Left => 0.0,
            RectangleVariant.Right => 1.0,
            _ => 0.5
        };

        for (int i = 0; i < drawN; i++)
        {
            double xL = _viewLeft + i * step;
            double xR = xL + step;
            double xSample = xL + offset * step;

            if (!TryEval(xSample, out double y)) continue;

            double sxL = ToScreenX(xL, w);
            double sxR = ToScreenX(xR, w);
            double sy = ClampScreenY(ToScreenY(y, h), h);

            var p0 = new Point(sxL, sy0);
            var p1 = new Point(sxL, sy);
            var p2 = new Point(sxR, sy);
            var p3 = new Point(sxR, sy0);

            fillCtx.BeginFigure(p0, true, true);
            fillCtx.LineTo(p1, true, false);
            fillCtx.LineTo(p2, true, false);
            fillCtx.LineTo(p3, true, false);

            strokeCtx.BeginFigure(p0, false, true);
            strokeCtx.LineTo(p1, true, false);
            strokeCtx.LineTo(p2, true, false);
            strokeCtx.LineTo(p3, true, false);
        }
    }

    private void BuildTrapezoidGeometries(
        StreamGeometryContext fillCtx,
        StreamGeometryContext strokeCtx,
        int drawN,
        double step,
        double sy0,
        double w,
        double h)
    {
        for (int i = 0; i < drawN; i++)
        {
            double xL = _viewLeft + i * step;
            double xR = xL + step;

            if (!TryEval(xL, out double yL) || !TryEval(xR, out double yR)) continue;

            double sxL = ToScreenX(xL, w);
            double sxR = ToScreenX(xR, w);
            double syL = ClampScreenY(ToScreenY(yL, h), h);
            double syR = ClampScreenY(ToScreenY(yR, h), h);

            var p0 = new Point(sxL, sy0);
            var p1 = new Point(sxL, syL);
            var p2 = new Point(sxR, syR);
            var p3 = new Point(sxR, sy0);

            fillCtx.BeginFigure(p0, true, true);
            fillCtx.LineTo(p1, true, false);
            fillCtx.LineTo(p2, true, false);
            fillCtx.LineTo(p3, true, false);

            strokeCtx.BeginFigure(p0, false, true);
            strokeCtx.LineTo(p1, true, false);
            strokeCtx.LineTo(p2, true, false);
            strokeCtx.LineTo(p3, true, false);
        }
    }

    private void BuildSimpsonParabolaGeometries(
        StreamGeometryContext fillCtx,
        StreamGeometryContext strokeCtx,
        int drawN,
        double step,
        double sy0,
        double w,
        double h)
    {
        const int arcSegments = 16;

        for (int j = 0; j < drawN; j += 2)
        {
            double x0 = _viewLeft + j * step;
            double x1 = x0 + step;
            double x2 = x0 + 2.0 * step;

            if (!TryEval(x0, out double y0) ||
                !TryEval(x1, out double y1) ||
                !TryEval(x2, out double y2))
                continue;

            double sx0 = ToScreenX(x0, w);
            double sx2 = ToScreenX(x2, w);
            double syStart = ClampScreenY(ToScreenY(y0, h), h);

            var baseLeft = new Point(sx0, sy0);
            var arcStart = new Point(sx0, syStart);
            var baseRight = new Point(sx2, sy0);

            fillCtx.BeginFigure(baseLeft, true, true);
            fillCtx.LineTo(arcStart, true, false);

            strokeCtx.BeginFigure(baseLeft, false, true);
            strokeCtx.LineTo(arcStart, true, false);

            // Квадратичная интерполяция P(t) = y1 + ((y2-y0)/2)*t + ((y0-2y1+y2)/2)*t^2, t in [-1, 1]
            double bCoeff = 0.5 * (y2 - y0);
            double aCoeff = 0.5 * (y0 - 2.0 * y1 + y2);

            for (int k = 1; k <= arcSegments; k++)
            {
                double t = -1.0 + 2.0 * k / arcSegments;
                double px = x1 + t * step;
                double py = y1 + bCoeff * t + aCoeff * t * t;

                var pt = new Point(ToScreenX(px, w), ClampScreenY(ToScreenY(py, h), h));
                fillCtx.LineTo(pt, true, false);
                strokeCtx.LineTo(pt, true, false);
            }

            fillCtx.LineTo(baseRight, true, false);
            strokeCtx.LineTo(baseRight, true, false);

            // Тонкая разделительная вертикаль в среднем узле пары (x1) для наглядности шага h
            if (drawN <= 80 && TryEval(x1, out _))
            {
                double sx1 = ToScreenX(x1, w);
                double sy1 = ClampScreenY(ToScreenY(y1, h), h);
                strokeCtx.BeginFigure(new Point(sx1, sy0), false, false);
                strokeCtx.LineTo(new Point(sx1, sy1), true, false);
            }
        }
    }

    private void DrawPartitionNodes(double w, double h)
    {
        if (_method == null || _partitionCount <= 0) return;

        double step = (_viewRight - _viewLeft) / _partitionCount;
        Brush nodeStroke = _isOptimal ? OptimalStrokeBrush : SuboptimalStrokeBrush;

        if (_method == IntegrationMethodType.Rectangles)
        {
            double offset = _rectVariant switch
            {
                RectangleVariant.Left => 0.0,
                RectangleVariant.Right => 1.0,
                _ => 0.5
            };

            for (int i = 0; i < _partitionCount; i++)
            {
                double x = _viewLeft + (i + offset) * step;
                AddNodeDot(x, w, h, nodeStroke);
            }
        }
        else
        {
            for (int i = 0; i <= _partitionCount; i++)
            {
                double x = _viewLeft + i * step;
                AddNodeDot(x, w, h, nodeStroke);
            }
        }
    }

    private void AddNodeDot(double x, double w, double h, Brush stroke)
    {
        if (!TryEval(x, out double y)) return;

        double sx = ToScreenX(x, w);
        double sy = ToScreenY(y, h);
        if (sx < -10 || sx > w + 10 || sy < -10 || sy > h + 10) return;

        double r = 3.0;
        var dot = new Ellipse
        {
            Width = r * 2,
            Height = r * 2,
            Fill = Brushes.White,
            Stroke = stroke,
            StrokeThickness = 1.4
        };
        Canvas.SetLeft(dot, sx - r);
        Canvas.SetTop(dot, sy - r);
        PlotCanvas.Children.Add(dot);
    }

    private void DrawIntervalBorders(double w, double h)
    {
        double sxA = ToScreenX(_viewLeft, w);
        double sxB = ToScreenX(_viewRight, w);

        if (sxA >= 0 && sxA <= w)
        {
            PlotCanvas.Children.Add(new Line
            {
                X1 = sxA, Y1 = 0, X2 = sxA, Y2 = h,
                Stroke = IntervalLineBrush, StrokeThickness = 1.3,
                StrokeDashArray = new DoubleCollection { 4, 3 }
            });
        }

        if (sxB >= 0 && sxB <= w)
        {
            PlotCanvas.Children.Add(new Line
            {
                X1 = sxB, Y1 = 0, X2 = sxB, Y2 = h,
                Stroke = IntervalLineBrush, StrokeThickness = 1.3,
                StrokeDashArray = new DoubleCollection { 4, 3 }
            });
        }
    }

    private void DrawCurve(double w, double h)
    {
        if (_function == null) return;

        var pathFigure = new PathFigure();
        var pathGeometry = new PathGeometry();
        bool isFirst = true;

        int pixelSteps = (int)Math.Max(140, w / 2);
        double dx = (_maxX - _minX) / pixelSteps;

        for (int i = 0; i <= pixelSteps; i++)
        {
            double x = _minX + i * dx;
            if (!TryEval(x, out double y))
            {
                isFirst = true;
                continue;
            }

            double sx = ToScreenX(x, w);
            double sy = Math.Clamp(ToScreenY(y, h), -h * 2, h * 3);

            if (isFirst)
            {
                pathFigure.StartPoint = new Point(sx, sy);
                isFirst = false;
            }
            else
            {
                pathFigure.Segments.Add(new LineSegment(new Point(sx, sy), true));
            }
        }

        pathGeometry.Figures.Add(pathFigure);
        PlotCanvas.Children.Add(new Path
        {
            Stroke = CurveBrush,
            StrokeThickness = 2.4,
            Data = pathGeometry
        });
    }

    private bool TryEval(double x, out double y)
    {
        y = 0;
        if (_function == null) return false;
        try
        {
            y = _function(x);
            return !double.IsNaN(y) && !double.IsInfinity(y);
        }
        catch
        {
            return false;
        }
    }

    private double ToScreenX(double mathX, double screenWidth) =>
        (mathX - _minX) / (_maxX - _minX) * screenWidth;

    private double ToScreenY(double mathY, double screenHeight) =>
        screenHeight - (mathY - _minY) / (_maxY - _minY) * screenHeight;

    private static double ClampScreenY(double sy, double screenHeight) =>
        Math.Clamp(sy, -screenHeight * 2, screenHeight * 3);

    private double ToMathX(double screenX, double screenWidth) =>
        _minX + screenX / screenWidth * (_maxX - _minX);

    private double ToMathY(double screenY, double screenHeight) =>
        _minY + (screenHeight - screenY) / screenHeight * (_maxY - _minY);

    private static double CalculateNiceStep(double roughStep)
    {
        if (roughStep <= 0) return 1.0;
        double power = Math.Pow(10, Math.Floor(Math.Log10(roughStep)));
        double fraction = roughStep / power;

        double niceFraction = fraction switch
        {
            < 1.5 => 1.0,
            < 3.0 => 2.0,
            < 7.0 => 5.0,
            _ => 10.0
        };

        return niceFraction * power;
    }

    private void PlotCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (PlotCanvas.ActualWidth <= 0 || PlotCanvas.ActualHeight <= 0) return;

        var pos = e.GetPosition(PlotCanvas);
        double mathX = ToMathX(pos.X, PlotCanvas.ActualWidth);
        double mathY = ToMathY(pos.Y, PlotCanvas.ActualHeight);

        TxtCursorCoord.Text = $"x: {mathX:F3}, y: {mathY:F3}";
        BorderCursorCoord.Visibility = Visibility.Visible;
    }

    private void PlotCanvas_MouseLeave(object sender, MouseEventArgs e)
    {
        BorderCursorCoord.Visibility = Visibility.Collapsed;
    }

    private void PlotCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Redraw();
    }

    private void BtnZoomIn_Click(object sender, RoutedEventArgs e) => Zoom(0.7);
    private void BtnZoomOut_Click(object sender, RoutedEventArgs e) => Zoom(1.4);

    private void BtnFitView_Click(object sender, RoutedEventArgs e)
    {
        AutoFitView();
        Redraw();
    }

    private void Zoom(double factor)
    {
        double cx = (_minX + _maxX) / 2.0;
        double cy = (_minY + _maxY) / 2.0;
        double halfW = (_maxX - _minX) * factor / 2.0;
        double halfH = (_maxY - _minY) * factor / 2.0;

        _minX = cx - halfW;
        _maxX = cx + halfW;
        _minY = cy - halfH;
        _maxY = cy + halfH;

        Redraw();
    }
}
