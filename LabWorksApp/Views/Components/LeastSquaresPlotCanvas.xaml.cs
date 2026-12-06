using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using LabWorksApp.Models;

namespace LabWorksApp.Views.Components;

public partial class LeastSquaresPlotCanvas : UserControl
{
    private static readonly SolidColorBrush AxisBrush = new(Color.FromRgb(148, 163, 184));       // #94A3B8
    private static readonly SolidColorBrush GridBrush = new(Color.FromRgb(30, 41, 59));         // #1E293B
    private static readonly SolidColorBrush LabelTextBrush = new(Color.FromRgb(203, 213, 225)); // #CBD5E1
    private static readonly SolidColorBrush PointFillBrush = new(Color.FromRgb(56, 189, 248));  // #38BDF8
    private static readonly SolidColorBrush LinearBrush = new(Color.FromRgb(16, 185, 129));     // #10B981
    private static readonly SolidColorBrush QuadraticBrush = new(Color.FromRgb(245, 158, 11));  // #F59E0B
    private static readonly SolidColorBrush ResidualBrush = new(Color.FromArgb(140, 148, 163, 184));
    private static readonly SolidColorBrush PredictBrush = new(Color.FromRgb(192, 132, 252));   // #C084FC

    private List<(double X, double Y)> _points = new();
    private LeastSquaresResult? _linear;
    private LeastSquaresResult? _quadratic;
    private bool _showResiduals;
    private double? _predictX;

    private double _minX = -10.0;
    private double _maxX = 10.0;
    private double _minY = -10.0;
    private double _maxY = 10.0;

    public LeastSquaresPlotCanvas()
    {
        InitializeComponent();
    }

    public void Plot(
        IReadOnlyList<(double X, double Y)> points,
        LeastSquaresResult? linearResult = null,
        LeastSquaresResult? quadraticResult = null,
        bool showResiduals = false,
        double? predictX = null)
    {
        _points = points.ToList();
        _linear = linearResult;
        _quadratic = quadraticResult;
        _showResiduals = showResiduals;
        _predictX = predictX;

        UpdateLegendAndHeader();
        AutoFitView();
        Redraw();
    }

    public void Clear()
    {
        _points.Clear();
        _linear = null;
        _quadratic = null;
        _predictX = null;
        BorderPlotInfo.Visibility = Visibility.Collapsed;
        LegendLinear.Visibility = Visibility.Collapsed;
        LegendQuadratic.Visibility = Visibility.Collapsed;
        LegendPredict.Visibility = Visibility.Collapsed;
        PlotCanvas.Children.Clear();
    }

    private void UpdateLegendAndHeader()
    {
        if (_points.Count == 0)
        {
            BorderPlotInfo.Visibility = Visibility.Collapsed;
        }
        else
        {
            string modes = (_linear != null, _quadratic != null) switch
            {
                (true, true) => "МНК: линейная (n=1) и квадратичная (n=2)",
                (true, false) => "МНК: линейная (n=1)",
                (false, true) => "МНК: квадратичная (n=2)",
                _ => "Множество точек (X, Y)"
            };
            TxtPlotInfo.Text = $"{modes} | Точек: {_points.Count:N0}";
            BorderPlotInfo.Visibility = Visibility.Visible;
        }

        if (_linear != null)
        {
            TxtLegendLinear.Text = $"n=1: {_linear.FormulaText}";
            LegendLinear.Visibility = Visibility.Visible;
        }
        else
        {
            LegendLinear.Visibility = Visibility.Collapsed;
        }

        if (_quadratic != null)
        {
            TxtLegendQuadratic.Text = $"n=2: {_quadratic.FormulaText}";
            LegendQuadratic.Visibility = Visibility.Visible;
        }
        else
        {
            LegendQuadratic.Visibility = Visibility.Collapsed;
        }

        LegendPredict.Visibility = (_predictX.HasValue && (_linear != null || _quadratic != null))
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void AutoFitView()
    {
        if (_points.Count == 0)
        {
            _minX = -5; _maxX = 5;
            _minY = -5; _maxY = 5;
            return;
        }

        double xMin = _points.Min(p => p.X);
        double xMax = _points.Max(p => p.X);
        double yMin = _points.Min(p => p.Y);
        double yMax = _points.Max(p => p.Y);

        if (_predictX.HasValue && (_linear != null || _quadratic != null))
        {
            double px = _predictX.Value;
            xMin = Math.Min(xMin, px);
            xMax = Math.Max(xMax, px);

            if (_linear != null)
            {
                double py = _linear.Evaluate(px);
                yMin = Math.Min(yMin, py);
                yMax = Math.Max(yMax, py);
            }
            if (_quadratic != null)
            {
                double py = _quadratic.Evaluate(px);
                yMin = Math.Min(yMin, py);
                yMax = Math.Max(yMax, py);
            }
        }

        double xSpan = xMax - xMin;
        if (xSpan < 1e-4) xSpan = 4.0;
        _minX = xMin - xSpan * 0.16;
        _maxX = xMax + xSpan * 0.16;

        // Учитываем значения кривых на всей ширине графика, чтобы вершины параболы не обрезались
        if (_linear != null || _quadratic != null)
        {
            int samples = 60;
            double dx = (_maxX - _minX) / samples;
            for (int i = 0; i <= samples; i++)
            {
                double sx = _minX + i * dx;
                if (_linear != null)
                {
                    double ly = _linear.Evaluate(sx);
                    if (!double.IsNaN(ly) && !double.IsInfinity(ly))
                    {
                        yMin = Math.Min(yMin, ly);
                        yMax = Math.Max(yMax, ly);
                    }
                }
                if (_quadratic != null)
                {
                    double qy = _quadratic.Evaluate(sx);
                    if (!double.IsNaN(qy) && !double.IsInfinity(qy))
                    {
                        yMin = Math.Min(yMin, qy);
                        yMax = Math.Max(yMax, qy);
                    }
                }
            }
        }

        double ySpan = yMax - yMin;
        if (ySpan < 1e-4) ySpan = 4.0;
        _minY = yMin - ySpan * 0.18;
        _maxY = yMax + ySpan * 0.18;
    }

    private void Redraw()
    {
        PlotCanvas.Children.Clear();

        double w = PlotCanvas.ActualWidth;
        double h = PlotCanvas.ActualHeight;
        if (w <= 10 || h <= 10) return;

        DrawGridAndAxes(w, h);

        if (_points.Count == 0) return;

        if (_showResiduals && _points.Count <= 250)
        {
            DrawResiduals(w, h);
        }

        if (_linear != null)
        {
            DrawPolynomialCurve(_linear, LinearBrush, 2.2, w, h);
        }

        if (_quadratic != null)
        {
            DrawPolynomialCurve(_quadratic, QuadraticBrush, 2.4, w, h);
        }

        DrawPoints(w, h);

        if (_predictX.HasValue && (_linear != null || _quadratic != null))
        {
            DrawPredictionMarkers(_predictX.Value, w, h);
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

        if (_minX <= 0 && _maxX >= 0)
        {
            double sx0 = ToScreenX(0, w);
            PlotCanvas.Children.Add(new Line
            {
                X1 = sx0, Y1 = 0, X2 = sx0, Y2 = h,
                Stroke = AxisBrush, StrokeThickness = 1.5
            });
        }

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

    private void DrawResiduals(double w, double h)
    {
        LeastSquaresResult? target = _quadratic ?? _linear;
        if (target == null) return;

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            foreach (var p in _points)
            {
                double predY = target.Evaluate(p.X);
                double sx = ToScreenX(p.X, w);
                double sy1 = Math.Clamp(ToScreenY(p.Y, h), -h, h * 2);
                double sy2 = Math.Clamp(ToScreenY(predY, h), -h, h * 2);

                ctx.BeginFigure(new Point(sx, sy1), false, false);
                ctx.LineTo(new Point(sx, sy2), true, false);
            }
        }
        geom.Freeze();

        PlotCanvas.Children.Add(new Path
        {
            Data = geom,
            Stroke = ResidualBrush,
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 3, 2 }
        });
    }

    private void DrawPolynomialCurve(LeastSquaresResult model, Brush brush, double thickness, double w, double h)
    {
        var pathFigure = new PathFigure();
        var pathGeometry = new PathGeometry();
        bool isFirst = true;

        int pixelSteps = model.Degree == 1 ? 2 : (int)Math.Max(140, w / 2);
        double dx = (_maxX - _minX) / pixelSteps;

        for (int i = 0; i <= pixelSteps; i++)
        {
            double x = _minX + i * dx;
            double y = model.Evaluate(x);
            if (double.IsNaN(y) || double.IsInfinity(y))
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
            Stroke = brush,
            StrokeThickness = thickness,
            Data = pathGeometry
        });
    }

    private void DrawPoints(double w, double h)
    {
        if (_points.Count <= 300)
        {
            double radius = _points.Count > 120 ? 3.2 : 4.5;
            foreach (var p in _points)
            {
                double sx = ToScreenX(p.X, w);
                double sy = ToScreenY(p.Y, h);
                if (sx < -15 || sx > w + 15 || sy < -15 || sy > h + 15) continue;

                var dot = new Ellipse
                {
                    Width = radius * 2,
                    Height = radius * 2,
                    Fill = PointFillBrush,
                    Stroke = Brushes.White,
                    StrokeThickness = 1.2,
                    ToolTip = $"x = {p.X:G5}, y = {p.Y:G5}"
                };
                Canvas.SetLeft(dot, sx - radius);
                Canvas.SetTop(dot, sy - radius);
                PlotCanvas.Children.Add(dot);
            }
        }
        else
        {
            // Для больших объемов N > 300 рисуем через облегченный StreamGeometry без просадки FPS
            var geom = new StreamGeometry();
            using (var ctx = geom.Open())
            {
                const double r = 2.0;
                foreach (var p in _points)
                {
                    double sx = ToScreenX(p.X, w);
                    double sy = ToScreenY(p.Y, h);
                    if (sx < -5 || sx > w + 5 || sy < -5 || sy > h + 5) continue;

                    ctx.BeginFigure(new Point(sx - r, sy - r), true, true);
                    ctx.LineTo(new Point(sx + r, sy - r), false, false);
                    ctx.LineTo(new Point(sx + r, sy + r), false, false);
                    ctx.LineTo(new Point(sx - r, sy + r), false, false);
                }
            }
            geom.Freeze();
            PlotCanvas.Children.Add(new Path { Data = geom, Fill = PointFillBrush });
        }
    }

    private void DrawPredictionMarkers(double px, double w, double h)
    {
        double sx = ToScreenX(px, w);
        if (sx >= 0 && sx <= w)
        {
            PlotCanvas.Children.Add(new Line
            {
                X1 = sx, Y1 = 0, X2 = sx, Y2 = h,
                Stroke = PredictBrush, StrokeThickness = 1.2,
                StrokeDashArray = new DoubleCollection { 4, 3 }
            });
        }

        if (_linear != null)
        {
            DrawSinglePredictDot(px, _linear.Evaluate(px), "f₁", LinearBrush, w, h);
        }

        if (_quadratic != null)
        {
            DrawSinglePredictDot(px, _quadratic.Evaluate(px), "f₂", QuadraticBrush, w, h);
        }
    }

    private void DrawSinglePredictDot(double px, double py, string prefix, Brush borderBrush, double w, double h)
    {
        double sx = ToScreenX(px, w);
        double sy = ToScreenY(py, h);
        if (sx < -20 || sx > w + 20 || sy < -20 || sy > h + 20) return;

        double r = 5.5;
        var dot = new Ellipse
        {
            Width = r * 2,
            Height = r * 2,
            Fill = PredictBrush,
            Stroke = Brushes.White,
            StrokeThickness = 1.5
        };
        Canvas.SetLeft(dot, sx - r);
        Canvas.SetTop(dot, sy - r);
        PlotCanvas.Children.Add(dot);

        var tag = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(225, 15, 23, 42)),
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(5, 2, 5, 2),
            Child = new TextBlock
            {
                Text = $"{prefix}({px:G4}) = {py:F3}",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            }
        };
        Canvas.SetLeft(tag, Math.Clamp(sx + 8, 4, w - 130));
        Canvas.SetTop(tag, Math.Clamp(sy - 20, 4, h - 26));
        PlotCanvas.Children.Add(tag);
    }

    private double ToScreenX(double mathX, double screenWidth) =>
        (mathX - _minX) / (_maxX - _minX) * screenWidth;

    private double ToScreenY(double mathY, double screenHeight) =>
        screenHeight - (mathY - _minY) / (_maxY - _minY) * screenHeight;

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
