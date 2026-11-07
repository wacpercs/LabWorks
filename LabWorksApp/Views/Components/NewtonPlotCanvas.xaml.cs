using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using LabWorksApp.Models;

namespace LabWorksApp.Views.Components;

public partial class NewtonPlotCanvas : UserControl
{
    private static readonly SolidColorBrush AxisBrush = new(Color.FromRgb(148, 163, 184));        // #94A3B8
    private static readonly SolidColorBrush GridBrush = new(Color.FromRgb(30, 41, 59));          // #1E293B
    private static readonly SolidColorBrush CurveBrush = new(Color.FromRgb(56, 189, 248));       // #38BDF8
    private static readonly SolidColorBrush IntervalBrush = new(Color.FromArgb(48, 30, 58, 138));// #1E3A8A
    private static readonly SolidColorBrush ParabolaBrush = new(Color.FromRgb(192, 132, 252));   // #C084FC
    private static readonly SolidColorBrush TrajectoryBrush = new(Color.FromRgb(245, 158, 11));  // #F59E0B
    private static readonly SolidColorBrush NextStepBrush = new(Color.FromRgb(250, 204, 21));    // #FACC15
    private static readonly SolidColorBrush MinMarkerBrush = new(Color.FromRgb(16, 185, 129));   // #10B981
    private static readonly SolidColorBrush MaxMarkerBrush = new(Color.FromRgb(239, 68, 68));    // #EF4444
    private static readonly SolidColorBrush InflectionBrush = new(Color.FromRgb(168, 85, 247));  // #A855F7
    private static readonly SolidColorBrush LabelTextBrush = new(Color.FromRgb(203, 213, 225));  // #CBD5E1
    private static readonly SolidColorBrush DarkBadgeBg = new(Color.FromArgb(228, 15, 23, 42));

    private Func<double, double>? _function;
    private double _viewA = -3.0;
    private double _viewB = 3.0;
    private double _minX = -4.0;
    private double _maxX = 4.0;
    private double _minY = -5.0;
    private double _maxY = 5.0;

    private readonly List<NewtonExtremumResult> _allExtrema = new();
    private NewtonExtremumResult? _activeExtremum;
    private int _activeStepIndex;

    public NewtonPlotCanvas()
    {
        InitializeComponent();
    }

    public void PlotFunctionOnly(Func<double, double> func, double a, double b)
    {
        _function = func;
        _viewA = Math.Min(a, b);
        _viewB = Math.Max(a, b);
        _allExtrema.Clear();
        _activeExtremum = null;
        _activeStepIndex = 0;
        BorderStepOverlay.Visibility = Visibility.Collapsed;

        AutoFitView();
        Redraw();
    }

    public void PlotAnalysis(
        Func<double, double> func,
        double a,
        double b,
        IReadOnlyList<NewtonExtremumResult>? allExtrema,
        NewtonExtremumResult? activeExtremum,
        int activeStepIndex)
    {
        _function = func;
        _viewA = Math.Min(a, b);
        _viewB = Math.Max(a, b);
        _allExtrema.Clear();
        if (allExtrema != null)
        {
            _allExtrema.AddRange(allExtrema);
        }

        _activeExtremum = activeExtremum;
        _activeStepIndex = activeStepIndex;

        AutoFitView();
        UpdateStepOverlay();
        Redraw();
    }

    public void SetActiveStep(NewtonExtremumResult? activeExtremum, int activeStepIndex, bool autoFit = false)
    {
        _activeExtremum = activeExtremum;
        _activeStepIndex = activeStepIndex;

        if (autoFit)
        {
            AutoFitView();
        }

        UpdateStepOverlay();
        Redraw();
    }

    public void Clear()
    {
        _function = null;
        _allExtrema.Clear();
        _activeExtremum = null;
        _activeStepIndex = 0;
        BorderStepOverlay.Visibility = Visibility.Collapsed;
        PlotCanvas.Children.Clear();
    }

    private void UpdateStepOverlay()
    {
        if (_activeExtremum == null || _activeExtremum.Steps.Count == 0)
        {
            BorderStepOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        int idx = Math.Clamp(_activeStepIndex, 0, _activeExtremum.Steps.Count - 1);
        var step = _activeExtremum.Steps[idx];
        string nextStr = double.IsNaN(step.NextX) ? "—" : step.NextX.ToString("F5");
        string deltaStr = double.IsNaN(step.NextX) ? "—" : step.StepDelta.ToString("E2");

        TxtStepOverlay.Text =
            $"Шаг {step.StepNumber}/{_activeExtremum.Steps.Count}: x_{idx} = {step.X:F5} → x_{idx + 1} = {nextStr} | |Δx| = {deltaStr} | f' = {step.FirstDerivative:E2}";
        BorderStepOverlay.Visibility = Visibility.Visible;
    }

    private void AutoFitView()
    {
        if (_function == null) return;

        double span = Math.Abs(_viewB - _viewA);
        if (span < 1e-6) span = 1.0;

        _minX = _viewA - span * 0.25;
        _maxX = _viewB + span * 0.25;

        int samples = 140;
        double step = (_maxX - _minX) / samples;
        double yMin = double.MaxValue;
        double yMax = double.MinValue;

        for (int i = 0; i <= samples; i++)
        {
            double x = _minX + i * step;
            try
            {
                double y = _function(x);
                if (!double.IsNaN(y) && !double.IsInfinity(y))
                {
                    if (y < yMin) yMin = y;
                    if (y > yMax) yMax = y;
                }
            }
            catch
            {
                // Игнорируем точки вне ОДЗ на расширенных полях графика
            }
        }

        foreach (var ext in _allExtrema)
        {
            if (!double.IsNaN(ext.Y) && !double.IsInfinity(ext.Y))
            {
                yMin = Math.Min(yMin, ext.Y);
                yMax = Math.Max(yMax, ext.Y);
            }

            foreach (var s in ext.Steps)
            {
                if (!double.IsNaN(s.FX) && !double.IsInfinity(s.FX))
                {
                    yMin = Math.Min(yMin, s.FX);
                    yMax = Math.Max(yMax, s.FX);
                }
            }
        }

        if (yMin >= yMax || double.IsInfinity(yMin) || double.IsInfinity(yMax))
        {
            yMin = -5.0;
            yMax = 5.0;
        }

        double ySpan = yMax - yMin;
        if (ySpan < 1e-4) ySpan = 2.0;

        _minY = yMin - ySpan * 0.22;
        _maxY = yMax + ySpan * 0.24;
    }

    private void Redraw()
    {
        PlotCanvas.Children.Clear();

        double w = PlotCanvas.ActualWidth;
        double h = PlotCanvas.ActualHeight;
        if (w <= 10 || h <= 10) return;

        DrawGridAndAxes(w, h);
        DrawInterval(w, h);

        if (_function != null)
        {
            DrawCurve(w, h);
        }

        if (_activeExtremum != null && _activeExtremum.Steps.Count > 0)
        {
            int idx = Math.Clamp(_activeStepIndex, 0, _activeExtremum.Steps.Count - 1);
            var activeStep = _activeExtremum.Steps[idx];

            DrawTaylorParabola(activeStep, w, h);
            DrawStepTrajectory(_activeExtremum, idx, w, h);
        }

        DrawExtremaMarkers(w, h);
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
                X1 = sx, Y1 = 0,
                X2 = sx, Y2 = h,
                Stroke = GridBrush,
                StrokeThickness = 1
            });

            var lbl = new TextBlock
            {
                Text = x.ToString("G4"),
                FontSize = 9,
                Foreground = LabelTextBrush,
                Opacity = 0.72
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
                X1 = 0, Y1 = sy,
                X2 = w, Y2 = sy,
                Stroke = GridBrush,
                StrokeThickness = 1
            });

            var lbl = new TextBlock
            {
                Text = y.ToString("G4"),
                FontSize = 9,
                Foreground = LabelTextBrush,
                Opacity = 0.72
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
                X1 = sx0, Y1 = 0,
                X2 = sx0, Y2 = h,
                Stroke = AxisBrush,
                StrokeThickness = 1.5
            });
        }

        if (_minY <= 0 && _maxY >= 0)
        {
            double sy0 = ToScreenY(0, h);
            PlotCanvas.Children.Add(new Line
            {
                X1 = 0, Y1 = sy0,
                X2 = w, Y2 = sy0,
                Stroke = AxisBrush,
                StrokeThickness = 1.5
            });
        }
    }

    private void DrawInterval(double w, double h)
    {
        double sx1 = Math.Clamp(ToScreenX(_viewA, w), 0, w);
        double sx2 = Math.Clamp(ToScreenX(_viewB, w), 0, w);

        double left = Math.Min(sx1, sx2);
        double width = Math.Abs(sx2 - sx1);

        if (width > 0)
        {
            var rect = new Rectangle
            {
                Width = width,
                Height = h,
                Fill = IntervalBrush
            };
            Canvas.SetLeft(rect, left);
            Canvas.SetTop(rect, 0);
            PlotCanvas.Children.Add(rect);

            PlotCanvas.Children.Add(new Line
            {
                X1 = sx1, Y1 = 0, X2 = sx1, Y2 = h,
                Stroke = CurveBrush, StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 4, 2 },
                Opacity = 0.75
            });
            PlotCanvas.Children.Add(new Line
            {
                X1 = sx2, Y1 = 0, X2 = sx2, Y2 = h,
                Stroke = CurveBrush, StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 4, 2 },
                Opacity = 0.75
            });
        }
    }

    private void DrawCurve(double w, double h)
    {
        if (_function == null) return;

        var pathGeometry = new PathGeometry();
        PathFigure? currentFigure = null;

        int pixelSteps = (int)Math.Max(140, w / 2);
        double dx = (_maxX - _minX) / pixelSteps;

        for (int i = 0; i <= pixelSteps; i++)
        {
            double x = _minX + i * dx;
            try
            {
                double y = _function(x);
                if (double.IsNaN(y) || double.IsInfinity(y))
                {
                    currentFigure = null;
                    continue;
                }

                double sx = ToScreenX(x, w);
                double sy = Math.Clamp(ToScreenY(y, h), -h * 2, h * 3);

                if (currentFigure == null)
                {
                    currentFigure = new PathFigure { StartPoint = new Point(sx, sy) };
                    pathGeometry.Figures.Add(currentFigure);
                }
                else
                {
                    currentFigure.Segments.Add(new LineSegment(new Point(sx, sy), true));
                }
            }
            catch
            {
                currentFigure = null;
            }
        }

        PlotCanvas.Children.Add(new Path
        {
            Stroke = CurveBrush,
            StrokeThickness = 2.2,
            Data = pathGeometry
        });
    }

    /// <summary>
    /// Рисует квадратичную аппроксимацию Тейлора q_k(x) = f(x_k) + f'(x_k)(x - x_k) + 0.5*f''(x_k)(x - x_k)^2,
    /// вершина которой определяет следующий шаг метода Ньютона.
    /// </summary>
    private void DrawTaylorParabola(NewtonStep step, double w, double h)
    {
        if (Math.Abs(step.SecondDerivative) < 1e-12)
            return;

        double span = Math.Max(Math.Abs(_viewB - _viewA), 1e-3);
        double stepReach = !double.IsNaN(step.NextX) ? Math.Abs(step.NextX - step.X) : 0.0;
        double halfRange = Math.Max(span * 0.28, stepReach * 1.45);

        double xStart = Math.Max(_minX, Math.Min(step.X, double.IsNaN(step.NextX) ? step.X : step.NextX) - halfRange * 0.65);
        double xEnd = Math.Min(_maxX, Math.Max(step.X, double.IsNaN(step.NextX) ? step.X : step.NextX) + halfRange * 0.65);
        if (xEnd <= xStart) return;

        var geometry = new PathGeometry();
        PathFigure? figure = null;
        const int segments = 90;
        double dx = (xEnd - xStart) / segments;

        for (int i = 0; i <= segments; i++)
        {
            double x = xStart + i * dx;
            double diff = x - step.X;
            double qy = step.FX + step.FirstDerivative * diff + 0.5 * step.SecondDerivative * diff * diff;

            double sx = ToScreenX(x, w);
            double sy = ToScreenY(qy, h);

            if (sy < -h * 0.5 || sy > h * 1.5)
            {
                figure = null;
                continue;
            }

            if (figure == null)
            {
                figure = new PathFigure { StartPoint = new Point(sx, sy) };
                geometry.Figures.Add(figure);
            }
            else
            {
                figure.Segments.Add(new LineSegment(new Point(sx, sy), true));
            }
        }

        PlotCanvas.Children.Add(new Path
        {
            Stroke = ParabolaBrush,
            StrokeThickness = 1.8,
            StrokeDashArray = new DoubleCollection { 5, 3 },
            Opacity = 0.92,
            Data = geometry
        });

        // Вертикальная проекция от вершины/точки на параболе Тейлора к реальному значению f(x_{k+1})
        if (!double.IsNaN(step.NextX) && !double.IsNaN(step.NextFX))
        {
            double dNext = step.NextX - step.X;
            double qNext = step.FX + step.FirstDerivative * dNext + 0.5 * step.SecondDerivative * dNext * dNext;
            double sxNext = ToScreenX(step.NextX, w);
            double syQ = Math.Clamp(ToScreenY(qNext, h), -40, h + 40);
            double syF = Math.Clamp(ToScreenY(step.NextFX, h), -40, h + 40);

            if (sxNext >= -10 && sxNext <= w + 10)
            {
                PlotCanvas.Children.Add(new Line
                {
                    X1 = sxNext, Y1 = syQ,
                    X2 = sxNext, Y2 = syF,
                    Stroke = ParabolaBrush,
                    StrokeThickness = 1.2,
                    StrokeDashArray = new DoubleCollection { 2, 2 },
                    Opacity = 0.8
                });
            }
        }
    }

    private void DrawStepTrajectory(NewtonExtremumResult extremum, int activeIdx, double w, double h)
    {
        var steps = extremum.Steps;
        if (steps.Count == 0) return;

        // 1. Ломаная пройденных шагов x_0 -> x_1 -> ... -> x_k
        if (activeIdx > 0)
        {
            var poly = new Polyline
            {
                Stroke = TrajectoryBrush,
                StrokeThickness = 1.8,
                Opacity = 0.82
            };

            for (int i = 0; i <= activeIdx; i++)
            {
                double sx = ToScreenX(steps[i].X, w);
                double sy = Math.Clamp(ToScreenY(steps[i].FX, h), -60, h + 60);
                poly.Points.Add(new Point(sx, sy));
            }
            PlotCanvas.Children.Add(poly);
        }

        // Узлы пройденных точек x_0 .. x_{k-1}
        for (int i = 0; i < activeIdx; i++)
        {
            double sx = ToScreenX(steps[i].X, w);
            double sy = ToScreenY(steps[i].FX, h);
            if (sx < -15 || sx > w + 15 || sy < -15 || sy > h + 15) continue;

            var node = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = TrajectoryBrush,
                Stroke = DarkBadgeBg,
                StrokeThickness = 1
            };
            Canvas.SetLeft(node, sx - 3.5);
            Canvas.SetTop(node, sy - 3.5);
            PlotCanvas.Children.Add(node);
        }

        // 2. Текущий шаг x_k -> x_{k+1}
        var cur = steps[activeIdx];
        double curSx = ToScreenX(cur.X, w);
        double curSy = ToScreenY(cur.FX, h);

        if (!double.IsNaN(cur.NextX) && !double.IsNaN(cur.NextFX))
        {
            double nextSx = ToScreenX(cur.NextX, w);
            double nextSy = ToScreenY(cur.NextFX, h);

            if (double.Hypot(nextSx - curSx, nextSy - curSy) > 2.0)
            {
                DrawArrowLine(curSx, curSy, nextSx, nextSy, NextStepBrush);
            }

            // Маркер следующей точки x_{k+1} (если она заметно отличается от x_k)
            if (Math.Abs(cur.NextX - cur.X) > 1e-9 &&
                nextSx >= -20 && nextSx <= w + 20 && nextSy >= -20 && nextSy <= h + 20)
            {
                var nextCircle = new Ellipse
                {
                    Width = 10,
                    Height = 10,
                    Fill = NextStepBrush,
                    Stroke = Brushes.White,
                    StrokeThickness = 1.5
                };
                Canvas.SetLeft(nextCircle, nextSx - 5);
                Canvas.SetTop(nextCircle, nextSy - 5);
                PlotCanvas.Children.Add(nextCircle);

                DrawSmallBadge(nextSx + 8, nextSy + 6, w, h, NextStepBrush, $"x{activeIdx + 1} = {cur.NextX:F4}");
            }
        }

        // Маркер активной точки x_k
        if (curSx >= -20 && curSx <= w + 20 && curSy >= -20 && curSy <= h + 20)
        {
            var outerRing = new Ellipse
            {
                Width = 14,
                Height = 14,
                Fill = TrajectoryBrush,
                Stroke = Brushes.White,
                StrokeThickness = 2
            };
            Canvas.SetLeft(outerRing, curSx - 7);
            Canvas.SetTop(outerRing, curSy - 7);
            PlotCanvas.Children.Add(outerRing);

            DrawSmallBadge(curSx + 9, curSy - 24, w, h, TrajectoryBrush, $"x{activeIdx} = {cur.X:F4}");
        }
    }

    private void DrawArrowLine(double x1, double y1, double x2, double y2, Brush brush)
    {
        PlotCanvas.Children.Add(new Line
        {
            X1 = x1, Y1 = y1,
            X2 = x2, Y2 = y2,
            Stroke = brush,
            StrokeThickness = 2.1,
            StrokeDashArray = new DoubleCollection { 4, 2 }
        });

        double angle = Math.Atan2(y2 - y1, x2 - x1);
        const double headLen = 9.0;
        const double headAngle = 0.48;

        var arrowHead = new Polyline
        {
            Stroke = brush,
            StrokeThickness = 2.0,
            Points = new PointCollection
            {
                new(x2 - headLen * Math.Cos(angle - headAngle), y2 - headLen * Math.Sin(angle - headAngle)),
                new(x2, y2),
                new(x2 - headLen * Math.Cos(angle + headAngle), y2 - headLen * Math.Sin(angle + headAngle))
            }
        };
        PlotCanvas.Children.Add(arrowHead);
    }

    private void DrawExtremaMarkers(double w, double h)
    {
        foreach (var ext in _allExtrema)
        {
            Brush brush = ext.Kind switch
            {
                ExtremumKind.Minimum => MinMarkerBrush,
                ExtremumKind.Maximum => MaxMarkerBrush,
                _ => InflectionBrush
            };

            bool isSelected = ReferenceEquals(ext, _activeExtremum);
            string tag = $"{ext.ShortKind} ({ext.X:F3}; {ext.Y:F3})";

            DrawExtremumMarker(ext.X, ext.Y, w, h, brush, tag, isSelected);
        }
    }

    private void DrawExtremumMarker(double mathX, double mathY, double w, double h, Brush brush, string label, bool isSelected)
    {
        double sx = ToScreenX(mathX, w);
        double sy = ToScreenY(mathY, h);

        if (sx < -20 || sx > w + 20 || sy < -20 || sy > h + 20) return;

        if (isSelected)
        {
            var halo = new Ellipse
            {
                Width = 18,
                Height = 18,
                Stroke = brush,
                StrokeThickness = 1.5,
                Opacity = 0.65
            };
            Canvas.SetLeft(halo, sx - 9);
            Canvas.SetTop(halo, sy - 9);
            PlotCanvas.Children.Add(halo);
        }

        double radius = isSelected ? 5.5 : 4.5;
        var circle = new Ellipse
        {
            Width = radius * 2,
            Height = radius * 2,
            Fill = brush,
            Stroke = Brushes.White,
            StrokeThickness = 1.5
        };
        Canvas.SetLeft(circle, sx - radius);
        Canvas.SetTop(circle, sy - radius);
        PlotCanvas.Children.Add(circle);

        DrawSmallBadge(sx - 55, sy + 9, w, h, brush, label);
    }

    private void DrawSmallBadge(double rawLeft, double rawTop, double w, double h, Brush borderBrush, string text)
    {
        var textBorder = new Border
        {
            Background = DarkBadgeBg,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(4, 1.5, 4, 1.5),
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = text,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            }
        };

        Canvas.SetLeft(textBorder, Math.Clamp(rawLeft, 4, Math.Max(4, w - 135)));
        Canvas.SetTop(textBorder, Math.Clamp(rawTop, 4, Math.Max(4, h - 28)));
        PlotCanvas.Children.Add(textBorder);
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
        if (roughStep <= 0 || double.IsNaN(roughStep) || double.IsInfinity(roughStep))
            return 1.0;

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
        if (PlotCanvas.ActualWidth <= 1 || PlotCanvas.ActualHeight <= 1) return;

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
