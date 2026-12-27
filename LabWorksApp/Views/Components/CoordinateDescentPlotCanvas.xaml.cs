using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using LabWorksApp.Models;

namespace LabWorksApp.Views.Components;

public partial class CoordinateDescentPlotCanvas : UserControl
{
    private static readonly SolidColorBrush AxisBrush = new(Color.FromRgb(148, 163, 184));        // #94A3B8
    private static readonly SolidColorBrush GridBrush = new(Color.FromArgb(95, 51, 65, 85));      // #334155
    private static readonly SolidColorBrush DomainBoxBrush = new(Color.FromRgb(56, 189, 248));    // #38BDF8
    private static readonly SolidColorBrush ContourBrush = new(Color.FromArgb(125, 226, 232, 240));
    private static readonly SolidColorBrush SearchAxisBrush = new(Color.FromRgb(232, 121, 249));  // #E879F9
    private static readonly SolidColorBrush StaircaseBrush = new(Color.FromRgb(245, 158, 11));    // #F59E0B
    private static readonly SolidColorBrush ActiveArrowBrush = new(Color.FromRgb(253, 224, 71));  // #FDE047
    private static readonly SolidColorBrush StartMarkerBrush = new(Color.FromRgb(56, 189, 248));  // #38BDF8
    private static readonly SolidColorBrush MinMarkerBrush = new(Color.FromRgb(16, 185, 129));    // #10B981
    private static readonly SolidColorBrush MaxMarkerBrush = new(Color.FromRgb(239, 68, 68));     // #EF4444
    private static readonly SolidColorBrush LabelTextBrush = new(Color.FromRgb(226, 232, 240));   // #E2E8F0
    private static readonly SolidColorBrush DarkBadgeBg = new(Color.FromArgb(228, 15, 23, 42));

    public event Action<double, double>? StartPointPicked;

    private Func<double, double, double>? _function;
    private double _domainXMin = -4.0;
    private double _domainXMax = 5.0;
    private double _domainYMin = -5.0;
    private double _domainYMax = 4.0;

    private double _minX = -4.8;
    private double _maxX = 5.8;
    private double _minY = -5.8;
    private double _maxY = 4.8;

    private CoordinateDescentResult? _result;
    private int _activeStepIndex;

    // Кэш поля значений f(x, y) для мгновенного переключения шагов без пересчёта тепловой карты
    private bool _fieldDirty = true;
    private double[,]? _cachedContourField;
    private double[]? _cachedContourLevels;

    public CoordinateDescentPlotCanvas()
    {
        InitializeComponent();
    }

    public void PlotSurfaceOnly(
        Func<double, double, double> func,
        double xMin,
        double xMax,
        double yMin,
        double yMax)
    {
        _function = func;
        _domainXMin = Math.Min(xMin, xMax);
        _domainXMax = Math.Max(xMin, xMax);
        _domainYMin = Math.Min(yMin, yMax);
        _domainYMax = Math.Max(yMin, yMax);
        _result = null;
        _activeStepIndex = 0;
        BorderStepOverlay.Visibility = Visibility.Collapsed;

        AutoFitView();
        Redraw();
    }

    public void PlotOptimization(
        Func<double, double, double> func,
        double xMin,
        double xMax,
        double yMin,
        double yMax,
        CoordinateDescentResult result,
        int activeStepIndex)
    {
        _function = func;
        _domainXMin = Math.Min(xMin, xMax);
        _domainXMax = Math.Max(xMin, xMax);
        _domainYMin = Math.Min(yMin, yMax);
        _domainYMax = Math.Max(yMin, yMax);
        _result = result;
        _activeStepIndex = activeStepIndex;

        AutoFitView();
        UpdateStepOverlay();
        Redraw();
    }

    public void SetActiveStep(int activeStepIndex)
    {
        _activeStepIndex = activeStepIndex;
        UpdateStepOverlay();
        Redraw();
    }

    public void Clear()
    {
        _function = null;
        _result = null;
        _activeStepIndex = 0;
        _cachedContourField = null;
        _cachedContourLevels = null;
        HeatmapImage.Source = null;
        BorderStepOverlay.Visibility = Visibility.Collapsed;
        PlotCanvas.Children.Clear();
    }

    private void AutoFitView()
    {
        double spanX = Math.Max(1e-4, _domainXMax - _domainXMin);
        double spanY = Math.Max(1e-4, _domainYMax - _domainYMin);

        _minX = _domainXMin - spanX * 0.12;
        _maxX = _domainXMax + spanX * 0.12;
        _minY = _domainYMin - spanY * 0.12;
        _maxY = _domainYMax + spanY * 0.12;
        _fieldDirty = true;
    }

    private void UpdateStepOverlay()
    {
        if (_result == null || _result.Steps.Count == 0)
        {
            BorderStepOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        int idx = Math.Clamp(_activeStepIndex, 0, _result.Steps.Count - 1);
        var step = _result.Steps[idx];

        TxtStepOverlay.Text =
            $"Шаг {step.StepNumber}/{_result.Steps.Count} [{step.ShortAxis}]: ({step.StartX:F4}; {step.StartY:F4}) → ({step.EndX:F4}; {step.EndY:F4}) | f = {step.EndF:F5} | |Δ| = {step.StepLength:E2}";
        BorderStepOverlay.Visibility = Visibility.Visible;
    }

    private void Redraw()
    {
        PlotCanvas.Children.Clear();

        double w = PlotCanvas.ActualWidth;
        double h = PlotCanvas.ActualHeight;
        if (w <= 12 || h <= 12) return;

        if (_function != null)
        {
            if (_fieldDirty || HeatmapImage.Source == null || _cachedContourField == null)
            {
                RebuildHeatmapAndContourField();
                _fieldDirty = false;
            }

            DrawContourLines(w, h);
        }
        else
        {
            HeatmapImage.Source = null;
        }

        DrawGridAndAxes(w, h);
        DrawDomainBoundary(w, h);

        if (_result != null)
        {
            DrawStaircaseAndActiveStep(_result, w, h);
        }
    }

    private void RebuildHeatmapAndContourField()
    {
        if (_function == null) return;

        const int bmpW = 150;
        const int bmpH = 150;
        var raw = new double[bmpH, bmpW];

        double fMin = double.PositiveInfinity;
        double fMax = double.NegativeInfinity;

        for (int iy = 0; iy < bmpH; iy++)
        {
            // Экранный верх соответствует _maxY
            double mathY = _maxY - (_maxY - _minY) * iy / (bmpH - 1.0);
            for (int ix = 0; ix < bmpW; ix++)
            {
                double mathX = _minX + (_maxX - _minX) * ix / (bmpW - 1.0);
                double val = double.NaN;
                try
                {
                    val = _function(mathX, mathY);
                    if (!double.IsNaN(val) && !double.IsInfinity(val))
                    {
                        if (val < fMin) fMin = val;
                        if (val > fMax) fMax = val;
                    }
                    else
                    {
                        val = double.NaN;
                    }
                }
                catch
                {
                    val = double.NaN;
                }
                raw[iy, ix] = val;
            }
        }

        if (double.IsInfinity(fMin) || double.IsInfinity(fMax) || fMax <= fMin + 1e-14)
        {
            fMin = 0.0;
            fMax = 1.0;
        }

        double range = Math.Max(1e-12, fMax - fMin);
        var pixels = new byte[bmpW * bmpH * 4];

        for (int iy = 0; iy < bmpH; iy++)
        {
            for (int ix = 0; ix < bmpW; ix++)
            {
                int offset = (iy * bmpW + ix) * 4;
                double v = raw[iy, ix];

                if (double.IsNaN(v))
                {
                    pixels[offset + 0] = 32; // B
                    pixels[offset + 1] = 20; // G
                    pixels[offset + 2] = 15; // R
                    pixels[offset + 3] = 255;
                    continue;
                }

                // Нелинейное сжатие диапазона (sqrt), чтобы отчётливо проявить дно оврагов (Розенброк, Химмельблау)
                double norm = Math.Clamp((v - fMin) / range, 0.0, 1.0);
                double u = Math.Pow(norm, 0.42);
                Color c = EvaluateHeatmapGradient(u);

                pixels[offset + 0] = c.B;
                pixels[offset + 1] = c.G;
                pixels[offset + 2] = c.R;
                pixels[offset + 3] = 255;
            }
        }

        var wb = new WriteableBitmap(bmpW, bmpH, 96, 96, PixelFormats.Bgra32, null);
        wb.WritePixels(new Int32Rect(0, 0, bmpW, bmpH), pixels, bmpW * 4, 0);
        wb.Freeze();
        HeatmapImage.Source = wb;

        // Поле для изолиний (Marching Squares) 72 x 72
        const int cN = 72;
        var cField = new double[cN + 1, cN + 1];
        for (int iy = 0; iy <= cN; iy++)
        {
            double mathY = _minY + (_maxY - _minY) * iy / cN;
            for (int ix = 0; ix <= cN; ix++)
            {
                double mathX = _minX + (_maxX - _minX) * ix / cN;
                try
                {
                    double val = _function(mathX, mathY);
                    cField[iy, ix] = (double.IsNaN(val) || double.IsInfinity(val)) ? double.NaN : val;
                }
                catch
                {
                    cField[iy, ix] = double.NaN;
                }
            }
        }

        const int levelCount = 14;
        var levels = new double[levelCount];
        for (int k = 0; k < levelCount; k++)
        {
            double frac = (k + 0.65) / (levelCount + 0.5);
            // Квадратичное сгущение уровней ближе к минимуму для чёткой прорисовки впадин
            double mapped = Math.Pow(frac, 2.15);
            levels[k] = fMin + range * mapped;
        }

        _cachedContourField = cField;
        _cachedContourLevels = levels;
    }

    private static Color EvaluateHeatmapGradient(double u)
    {
        // 5 опорных точек тёмной научной палитры:
        // 0.00: #0B192E (глубокий индиго — минимум)
        // 0.28: #0E7490 (бирюзовый)
        // 0.55: #059669 (изумрудный)
        // 0.80: #D97706 (янтарный)
        // 1.00: #DC2626 (кораллово-красный — максимум)
        ReadOnlySpan<(double Pos, byte R, byte G, byte B)> stops =
        [
            (0.00, 11, 25, 46),
            (0.28, 14, 116, 144),
            (0.55, 5, 150, 105),
            (0.80, 217, 119, 6),
            (1.00, 220, 38, 38)
        ];

        for (int i = 0; i < stops.Length - 1; i++)
        {
            var a = stops[i];
            var b = stops[i + 1];
            if (u <= b.Pos || i == stops.Length - 2)
            {
                double t = Math.Clamp((u - a.Pos) / (b.Pos - a.Pos), 0.0, 1.0);
                byte r = (byte)Math.Round(a.R + (b.R - a.R) * t);
                byte g = (byte)Math.Round(a.G + (b.G - a.G) * t);
                byte bl = (byte)Math.Round(a.B + (b.B - a.B) * t);
                return Color.FromRgb(r, g, bl);
            }
        }

        return Color.FromRgb(11, 25, 46);
    }

    private void DrawContourLines(double w, double h)
    {
        if (_cachedContourField == null || _cachedContourLevels == null)
            return;

        int ny = _cachedContourField.GetLength(0) - 1;
        int nx = _cachedContourField.GetLength(1) - 1;
        if (nx <= 0 || ny <= 0) return;

        var stream = new StreamGeometry();
        using (var ctx = stream.Open())
        {
            foreach (double level in _cachedContourLevels)
            {
                for (int iy = 0; iy < ny; iy++)
                {
                    double y0 = _minY + (_maxY - _minY) * iy / ny;
                    double y1 = _minY + (_maxY - _minY) * (iy + 1) / ny;

                    for (int ix = 0; ix < nx; ix++)
                    {
                        double v00 = _cachedContourField[iy, ix];
                        double v10 = _cachedContourField[iy, ix + 1];
                        double v11 = _cachedContourField[iy + 1, ix + 1];
                        double v01 = _cachedContourField[iy + 1, ix];

                        if (double.IsNaN(v00) || double.IsNaN(v10) || double.IsNaN(v11) || double.IsNaN(v01))
                            continue;

                        int mask = 0;
                        if (v00 >= level) mask |= 1;
                        if (v10 >= level) mask |= 2;
                        if (v11 >= level) mask |= 4;
                        if (v01 >= level) mask |= 8;

                        if (mask is 0 or 15) continue;

                        double x0 = _minX + (_maxX - _minX) * ix / nx;
                        double x1 = _minX + (_maxX - _minX) * (ix + 1) / nx;

                        Point pBottom = new(ToScreenX(Interp(x0, x1, v00, v10, level), w), ToScreenY(y0, h));
                        Point pRight = new(ToScreenX(x1, w), ToScreenY(Interp(y0, y1, v10, v11, level), h));
                        Point pTop = new(ToScreenX(Interp(x0, x1, v01, v11, level), w), ToScreenY(y1, h));
                        Point pLeft = new(ToScreenX(x0, w), ToScreenY(Interp(y0, y1, v00, v01, level), h));

                        switch (mask)
                        {
                            case 1:
                            case 14:
                                AddSegment(ctx, pLeft, pBottom);
                                break;
                            case 2:
                            case 13:
                                AddSegment(ctx, pBottom, pRight);
                                break;
                            case 3:
                            case 12:
                                AddSegment(ctx, pLeft, pRight);
                                break;
                            case 4:
                            case 11:
                                AddSegment(ctx, pRight, pTop);
                                break;
                            case 5:
                                AddSegment(ctx, pLeft, pTop);
                                AddSegment(ctx, pBottom, pRight);
                                break;
                            case 6:
                            case 9:
                                AddSegment(ctx, pBottom, pTop);
                                break;
                            case 7:
                            case 8:
                                AddSegment(ctx, pLeft, pTop);
                                break;
                            case 10:
                                AddSegment(ctx, pLeft, pBottom);
                                AddSegment(ctx, pRight, pTop);
                                break;
                        }
                    }
                }
            }
        }

        stream.Freeze();
        PlotCanvas.Children.Add(new Path
        {
            Stroke = ContourBrush,
            StrokeThickness = 1.0,
            Data = stream,
            IsHitTestVisible = false
        });
    }

    private static double Interp(double c0, double c1, double v0, double v1, double level)
    {
        double denom = v1 - v0;
        if (Math.Abs(denom) < 1e-15) return 0.5 * (c0 + c1);
        double t = Math.Clamp((level - v0) / denom, 0.0, 1.0);
        return c0 + t * (c1 - c0);
    }

    private static void AddSegment(StreamGeometryContext ctx, Point a, Point b)
    {
        ctx.BeginFigure(a, false, false);
        ctx.LineTo(b, true, false);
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
                Stroke = GridBrush, StrokeThickness = 1, IsHitTestVisible = false
            });

            var lbl = new TextBlock
            {
                Text = x.ToString("G4"),
                FontSize = 9,
                Foreground = LabelTextBrush,
                Opacity = 0.8,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(lbl, sx + 2);
            Canvas.SetTop(lbl, h - 15);
            PlotCanvas.Children.Add(lbl);
        }

        double firstY = Math.Ceiling(_minY / yStep) * yStep;
        for (double y = firstY; y <= _maxY; y += yStep)
        {
            double sy = ToScreenY(y, h);
            PlotCanvas.Children.Add(new Line
            {
                X1 = 0, Y1 = sy, X2 = w, Y2 = sy,
                Stroke = GridBrush, StrokeThickness = 1, IsHitTestVisible = false
            });

            var lbl = new TextBlock
            {
                Text = y.ToString("G4"),
                FontSize = 9,
                Foreground = LabelTextBrush,
                Opacity = 0.8,
                IsHitTestVisible = false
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
                Stroke = AxisBrush, StrokeThickness = 1.4, Opacity = 0.8, IsHitTestVisible = false
            });
        }

        if (_minY <= 0 && _maxY >= 0)
        {
            double sy0 = ToScreenY(0, h);
            PlotCanvas.Children.Add(new Line
            {
                X1 = 0, Y1 = sy0, X2 = w, Y2 = sy0,
                Stroke = AxisBrush, StrokeThickness = 1.4, Opacity = 0.8, IsHitTestVisible = false
            });
        }
    }

    private void DrawDomainBoundary(double w, double h)
    {
        double sx1 = ToScreenX(_domainXMin, w);
        double sx2 = ToScreenX(_domainXMax, w);
        double sy1 = ToScreenY(_domainYMax, h);
        double sy2 = ToScreenY(_domainYMin, h);

        double left = Math.Min(sx1, sx2);
        double top = Math.Min(sy1, sy2);
        double rw = Math.Abs(sx2 - sx1);
        double rh = Math.Abs(sy2 - sy1);

        if (rw > 1 && rh > 1)
        {
            var box = new Rectangle
            {
                Width = rw,
                Height = rh,
                Stroke = DomainBoxBrush,
                StrokeThickness = 1.3,
                StrokeDashArray = new DoubleCollection { 5, 3 },
                Opacity = 0.82,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(box, left);
            Canvas.SetTop(box, top);
            PlotCanvas.Children.Add(box);
        }
    }

    private void DrawStaircaseAndActiveStep(CoordinateDescentResult res, double w, double h)
    {
        var steps = res.Steps;
        if (steps.Count == 0)
        {
            DrawPointMarker(res.InitialX, res.InitialY, w, h, StartMarkerBrush, $"Старт ({res.InitialX:F2}; {res.InitialY:F2})", 5.5);
            return;
        }

        int activeIdx = Math.Clamp(_activeStepIndex, 0, steps.Count - 1);
        var activeStep = steps[activeIdx];

        // 1. Пунктирная прямая текущего одномерного поиска (параллельно OX или OY)
        if (activeStep.Axis == CoordinateAxis.X)
        {
            double sy = ToScreenY(activeStep.StartY, h);
            double sxMin = ToScreenX(_domainXMin, w);
            double sxMax = ToScreenX(_domainXMax, w);

            PlotCanvas.Children.Add(new Line
            {
                X1 = sxMin, Y1 = sy,
                X2 = sxMax, Y2 = sy,
                Stroke = SearchAxisBrush,
                StrokeThickness = 1.6,
                StrokeDashArray = new DoubleCollection { 6, 3 },
                Opacity = 0.9,
                IsHitTestVisible = false
            });
        }
        else
        {
            double sx = ToScreenX(activeStep.StartX, w);
            double syMin = ToScreenY(_domainYMin, h);
            double syMax = ToScreenY(_domainYMax, h);

            PlotCanvas.Children.Add(new Line
            {
                X1 = sx, Y1 = syMin,
                X2 = sx, Y2 = syMax,
                Stroke = SearchAxisBrush,
                StrokeThickness = 1.6,
                StrokeDashArray = new DoubleCollection { 6, 3 },
                Opacity = 0.9,
                IsHitTestVisible = false
            });
        }

        // 2. Вся будущая траектория тонким пунктиром (чтобы виден был полный маршрут к экстремуму)
        if (activeIdx < steps.Count - 1)
        {
            var futurePoly = new Polyline
            {
                Stroke = StaircaseBrush,
                StrokeThickness = 1.2,
                StrokeDashArray = new DoubleCollection { 3, 3 },
                Opacity = 0.35,
                IsHitTestVisible = false
            };
            futurePoly.Points.Add(new Point(ToScreenX(steps[activeIdx].EndX, w), ToScreenY(steps[activeIdx].EndY, h)));
            for (int i = activeIdx + 1; i < steps.Count; i++)
            {
                futurePoly.Points.Add(new Point(ToScreenX(steps[i].EndX, w), ToScreenY(steps[i].EndY, h)));
            }
            PlotCanvas.Children.Add(futurePoly);
        }

        // 3. Уже пройденная ортогональная «лесенка» (x0, y0) -> ... -> (x_k, y_k)
        if (activeIdx > 0)
        {
            var pastPoly = new Polyline
            {
                Stroke = StaircaseBrush,
                StrokeThickness = 2.3,
                Opacity = 0.92,
                IsHitTestVisible = false
            };
            pastPoly.Points.Add(new Point(ToScreenX(steps[0].StartX, w), ToScreenY(steps[0].StartY, h)));
            for (int i = 0; i < activeIdx; i++)
            {
                pastPoly.Points.Add(new Point(ToScreenX(steps[i].EndX, w), ToScreenY(steps[i].EndY, h)));
            }
            PlotCanvas.Children.Add(pastPoly);

            // Узловые повороты 90° пройденной лесенки
            for (int i = 0; i < activeIdx; i++)
            {
                double nx = ToScreenX(steps[i].EndX, w);
                double ny = ToScreenY(steps[i].EndY, h);
                if (nx < -15 || nx > w + 15 || ny < -15 || ny > h + 15) continue;

                var corner = new Ellipse
                {
                    Width = 6, Height = 6,
                    Fill = StaircaseBrush,
                    Stroke = DarkBadgeBg,
                    StrokeThickness = 1,
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(corner, nx - 3);
                Canvas.SetTop(corner, ny - 3);
                PlotCanvas.Children.Add(corner);
            }
        }

        // 4. Активный шаг (StartX, StartY) -> (EndX, EndY) со стрелкой
        double curSx1 = ToScreenX(activeStep.StartX, w);
        double curSy1 = ToScreenY(activeStep.StartY, h);
        double curSx2 = ToScreenX(activeStep.EndX, w);
        double curSy2 = ToScreenY(activeStep.EndY, h);

        if (double.Hypot(curSx2 - curSx1, curSy2 - curSy1) > 2.0)
        {
            DrawArrow(curSx1, curSy1, curSx2, curSy2, ActiveArrowBrush);
        }

        // 5. Маркеры старта, текущего положения и финального экстремума
        DrawPointMarker(res.InitialX, res.InitialY, w, h, StartMarkerBrush,
            $"Старт ({res.InitialX:F2}; {res.InitialY:F2})", 5.0, badgeOffsetY: -24);

        Brush extremumBrush = res.Goal == CoordinateOptimizationGoal.Minimum ? MinMarkerBrush : MaxMarkerBrush;
        DrawPointMarker(res.BestX, res.BestY, w, h, extremumBrush,
            $"{res.ShortGoal} ({res.BestX:F3}; {res.BestY:F3})", 6.0, badgeOffsetY: 10);

        // Выделенное кольцо текущей точки конца шага k
        if (curSx2 >= -20 && curSx2 <= w + 20 && curSy2 >= -20 && curSy2 <= h + 20)
        {
            var activeDot = new Ellipse
            {
                Width = 11,
                Height = 11,
                Fill = ActiveArrowBrush,
                Stroke = Brushes.White,
                StrokeThickness = 2.0,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(activeDot, curSx2 - 5.5);
            Canvas.SetTop(activeDot, curSy2 - 5.5);
            PlotCanvas.Children.Add(activeDot);
        }
    }

    private void DrawArrow(double x1, double y1, double x2, double y2, Brush brush)
    {
        PlotCanvas.Children.Add(new Line
        {
            X1 = x1, Y1 = y1,
            X2 = x2, Y2 = y2,
            Stroke = brush,
            StrokeThickness = 2.8,
            IsHitTestVisible = false
        });

        double angle = Math.Atan2(y2 - y1, x2 - x1);
        const double headLen = 10.0;
        const double headAngle = 0.48;

        var head = new Polyline
        {
            Stroke = brush,
            StrokeThickness = 2.5,
            IsHitTestVisible = false,
            Points = new PointCollection
            {
                new(x2 - headLen * Math.Cos(angle - headAngle), y2 - headLen * Math.Sin(angle - headAngle)),
                new(x2, y2),
                new(x2 - headLen * Math.Cos(angle + headAngle), y2 - headLen * Math.Sin(angle + headAngle))
            }
        };
        PlotCanvas.Children.Add(head);
    }

    private void DrawPointMarker(
        double mathX,
        double mathY,
        double w,
        double h,
        Brush brush,
        string label,
        double radius,
        double badgeOffsetY = -22)
    {
        double sx = ToScreenX(mathX, w);
        double sy = ToScreenY(mathY, h);
        if (sx < -20 || sx > w + 20 || sy < -20 || sy > h + 20) return;

        var circle = new Ellipse
        {
            Width = radius * 2,
            Height = radius * 2,
            Fill = brush,
            Stroke = Brushes.White,
            StrokeThickness = 1.6,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(circle, sx - radius);
        Canvas.SetTop(circle, sy - radius);
        PlotCanvas.Children.Add(circle);

        var badge = new Border
        {
            Background = DarkBadgeBg,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(4, 1.5, 4, 1.5),
            BorderBrush = brush,
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = label,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            }
        };

        Canvas.SetLeft(badge, Math.Clamp(sx + 8, 4, Math.Max(4, w - 150)));
        Canvas.SetTop(badge, Math.Clamp(sy + badgeOffsetY, 4, Math.Max(4, h - 28)));
        PlotCanvas.Children.Add(badge);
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

        string fText = "";
        if (_function != null)
        {
            try
            {
                double val = _function(mathX, mathY);
                if (!double.IsNaN(val) && !double.IsInfinity(val))
                {
                    fText = $", f: {val:F4}";
                }
            }
            catch
            {
                // Вне ОДЗ
            }
        }

        TxtCursorCoord.Text = $"x: {mathX:F3}, y: {mathY:F3}{fText}";
        BorderCursorCoord.Visibility = Visibility.Visible;
    }

    private void PlotCanvas_MouseLeave(object sender, MouseEventArgs e)
    {
        BorderCursorCoord.Visibility = Visibility.Collapsed;
    }

    private void PlotCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            RaisePickedStartPoint(e.GetPosition(PlotCanvas));
        }
    }

    private void PlotCanvas_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        RaisePickedStartPoint(e.GetPosition(PlotCanvas));
    }

    private void RaisePickedStartPoint(Point pos)
    {
        if (PlotCanvas.ActualWidth <= 1 || PlotCanvas.ActualHeight <= 1) return;

        double mathX = Math.Clamp(ToMathX(pos.X, PlotCanvas.ActualWidth), _domainXMin, _domainXMax);
        double mathY = Math.Clamp(ToMathY(pos.Y, PlotCanvas.ActualHeight), _domainYMin, _domainYMax);
        StartPointPicked?.Invoke(Math.Round(mathX, 4), Math.Round(mathY, 4));
    }

    private void PlotCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Redraw();
    }

    private void BtnZoomIn_Click(object sender, RoutedEventArgs e) => Zoom(0.72);

    private void BtnZoomOut_Click(object sender, RoutedEventArgs e) => Zoom(1.38);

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
        if (halfW < 1e-7 || halfH < 1e-7) return;

        _minX = cx - halfW;
        _maxX = cx + halfW;
        _minY = cy - halfH;
        _maxY = cy + halfH;
        _fieldDirty = true;

        Redraw();
    }
}
