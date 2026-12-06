using System.Drawing.Drawing2D;
using System.Drawing.Text;
using TrafficSim.Core.Common;
using TrafficSim.Core.Domain;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Interfaces;

namespace TrafficSim.UI.Views;

/// <summary>
/// Publication-grade Scientific KPI Time-Series Chart Control (GDI+ DoubleBuffered).
/// Renders two synchronized sub-charts with full Titles, Axis Labels, SI Units, Gridlines, Scales, and Legends (Criterion 2.1).
/// </summary>
public sealed class ScientificChartPanel : Panel, ISimulationObserver
{
    private const int MaxVisiblePoints = 450;
    private readonly List<StepMetricsSnapshot> _series = new();

    public ScientificChartPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.White;
    }

    public void LoadSeries(IReadOnlyList<StepMetricsSnapshot> snapshots)
    {
        _series.Clear();
        int start = Math.Max(0, snapshots.Count - MaxVisiblePoints);
        for (int i = start; i < snapshots.Count; i++)
        {
            _series.Add(snapshots[i]);
        }
        Invalidate();
    }

    public void OnStepCompleted(Intersection intersection, StepMetricsSnapshot snapshot)
    {
        _series.Add(snapshot);
        if (_series.Count > MaxVisiblePoints)
        {
            _series.RemoveAt(0);
        }

        if (InvokeRequired)
        {
            BeginInvoke(Invalidate);
        }
        else
        {
            Invalidate();
        }
    }

    public void OnSimulationReset(Intersection intersection, StepMetricsSnapshot initialSnapshot)
    {
        _series.Clear();
        _series.Add(initialSnapshot);
        if (InvokeRequired)
        {
            BeginInvoke(Invalidate);
        }
        else
        {
            Invalidate();
        }
    }

    public void OnSimulationError(TrafficSimulationException error)
    {
    }

    public Bitmap RenderToBitmap(int width, int height)
    {
        var bmp = new Bitmap(width, height);
        using Graphics g = Graphics.FromImage(bmp);
        RenderCharts(g, new Rectangle(0, 0, width, height));
        return bmp;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        RenderCharts(e.Graphics, ClientRectangle);
    }

    private void RenderCharts(Graphics g, Rectangle bounds)
    {
        if (bounds.Width < 120 || bounds.Height < 140)
        {
            return;
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Color.White);

        int halfHeight = bounds.Height / 2;
        Rectangle topChartRect = new(bounds.X + 4, bounds.Y + 4, bounds.Width - 8, halfHeight - 6);
        Rectangle bottomChartRect = new(bounds.X + 4, bounds.Y + halfHeight + 2, bounds.Width - 8, bounds.Height - halfHeight - 6);

        DrawSingleSubChart(
            g,
            topChartRect,
            title: "ĐỒ THỊ 1: DIỄN BIẾN ĐỘ DÀI HÀNG ĐỢI THEO THỜI GIAN",
            xAxisLabel: "Thời gian t (s)",
            yAxisLabel: "Số xe chờ Q (xe)",
            seriesAName: "Hàng đợi Bắc-Nam (xe)",
            seriesAColor: Color.FromArgb(30, 108, 220),
            selectorA: s => s.NorthSouthQueueCount,
            seriesBName: "Hàng đợi Đông-Tây (xe)",
            seriesBColor: Color.FromArgb(220, 52, 68),
            selectorB: s => s.EastWestQueueCount);

        DrawSingleSubChart(
            g,
            bottomChartRect,
            title: "ĐỒ THỊ 2: THỜI GIAN CHỜ TRUNG BÌNH & THÔNG LƯỢNG NÚT GIAO",
            xAxisLabel: "Thời gian t (s)",
            yAxisLabel: "Giá trị KPI (s | xe/phút)",
            seriesAName: "Thời gian chờ TB W̄ (s)",
            seriesAColor: Color.FromArgb(230, 118, 18),
            selectorA: s => s.AverageWaitTimeSeconds,
            seriesBName: "Thông lượng Q_out (xe/phút)",
            seriesBColor: Color.FromArgb(16, 158, 130),
            selectorB: s => s.ThroughputVehiclesPerMin);
    }

    private void DrawSingleSubChart(
        Graphics g,
        Rectangle box,
        string title,
        string xAxisLabel,
        string yAxisLabel,
        string seriesAName,
        Color seriesAColor,
        Func<StepMetricsSnapshot, double> selectorA,
        string seriesBName,
        Color seriesBColor,
        Func<StepMetricsSnapshot, double> selectorB)
    {
        using var borderPen = new Pen(Color.FromArgb(215, 222, 230), 1f);
        g.DrawRectangle(borderPen, box);

        using var titleFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        using var labelFont = new Font("Segoe UI", 7.6f, FontStyle.Bold);
        using var tickFont = new Font("Consolas", 7.2f, FontStyle.Regular);

        g.DrawString(title, titleFont, Brushes.MidnightBlue, box.Left + 8, box.Top + 3);

        bool compactHeader = box.Width < 800;
        int legendX = compactHeader ? box.Left + 52 : box.Right - 365;
        int legendY = compactHeader ? box.Top + 19 : box.Top + 4;
        DrawLegendInline(g, legendX, legendY, seriesAName, seriesAColor, seriesBName, seriesBColor, tickFont);

        int marginLeft = 52;
        int marginRight = 16;
        int marginTop = compactHeader ? 36 : 26;
        int marginBottom = 30;

        Rectangle plot = new(
            box.Left + marginLeft,
            box.Top + marginTop,
            Math.Max(40, box.Width - marginLeft - marginRight),
            Math.Max(30, box.Height - marginTop - marginBottom));

        using var plotBg = new SolidBrush(Color.FromArgb(250, 252, 255));
        g.FillRectangle(plotBg, plot);

        double tMin = _series.Count > 0 ? _series[0].TimeSeconds : 0.0;
        double tMax = _series.Count > 1 ? Math.Max(tMin + 10.0, _series[^1].TimeSeconds) : 10.0;

        double yMax = 10.0;
        for (int i = 0; i < _series.Count; i++)
        {
            yMax = Math.Max(yMax, Math.Max(selectorA(_series[i]), selectorB(_series[i])) * 1.15);
        }
        yMax = Math.Ceiling(yMax / 5.0) * 5.0;

        // Gridlines & Y ticks
        using var gridPen = new Pen(Color.FromArgb(228, 234, 242), 1f) { DashStyle = DashStyle.Dash };
        int yTicks = 4;
        for (int i = 0; i <= yTicks; i++)
        {
            double val = yMax * i / yTicks;
            float py = plot.Bottom - (float)(plot.Height * (i / (double)yTicks));
            g.DrawLine(gridPen, plot.Left, py, plot.Right, py);
            g.DrawString($"{val,5:F1}", tickFont, Brushes.DimGray, box.Left + 14, py - 6);
        }

        // X ticks
        int xTicks = 5;
        for (int i = 0; i <= xTicks; i++)
        {
            double tVal = tMin + (tMax - tMin) * i / xTicks;
            float px = plot.Left + (float)(plot.Width * (i / (double)xTicks));
            g.DrawLine(gridPen, px, plot.Top, px, plot.Bottom);
            g.DrawString($"{tVal:F0}s", tickFont, Brushes.DimGray, px - 12, plot.Bottom + 3);
        }

        // Axes
        using var axisPen = new Pen(Color.FromArgb(75, 85, 100), 1.3f);
        g.DrawLine(axisPen, plot.Left, plot.Top, plot.Left, plot.Bottom);
        g.DrawLine(axisPen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);

        // X Axis Label
        SizeF xLabelSz = g.MeasureString(xAxisLabel, labelFont);
        g.DrawString(xAxisLabel, labelFont, Brushes.DarkSlateGray, plot.Left + (plot.Width - xLabelSz.Width) * 0.5f, box.Bottom - 15);

        // Y Axis Label (rotated -90 deg)
        GraphicsState state = g.Save();
        g.TranslateTransform(box.Left + 3, plot.Top + plot.Height * 0.5f);
        g.RotateTransform(-90f);
        SizeF yLabelSz = g.MeasureString(yAxisLabel, labelFont);
        g.DrawString(yAxisLabel, labelFont, Brushes.DarkSlateGray, -yLabelSz.Width * 0.5f, 0);
        g.Restore(state);

        // Plot polylines
        if (_series.Count >= 2)
        {
            DrawPolylineSeries(g, plot, tMin, tMax, yMax, selectorA, seriesAColor);
            DrawPolylineSeries(g, plot, tMin, tMax, yMax, selectorB, seriesBColor);
        }
    }

    private void DrawPolylineSeries(
        Graphics g,
        Rectangle plot,
        double tMin,
        double tMax,
        double yMax,
        Func<StepMetricsSnapshot, double> selector,
        Color color)
    {
        var pts = new PointF[_series.Count];
        double tSpan = Math.Max(1e-6, tMax - tMin);

        for (int i = 0; i < _series.Count; i++)
        {
            double t = _series[i].TimeSeconds;
            double v = Math.Clamp(selector(_series[i]), 0.0, yMax);
            float px = plot.Left + (float)(((t - tMin) / tSpan) * plot.Width);
            float py = plot.Bottom - (float)((v / yMax) * plot.Height);
            pts[i] = new PointF(px, py);
        }

        using var linePen = new Pen(color, 1.9f);
        g.DrawLines(linePen, pts);
    }

    private static void DrawLegendInline(
        Graphics g,
        int x,
        int y,
        string nameA,
        Color colorA,
        string nameB,
        Color colorB,
        Font font)
    {
        int safeX = Math.Max(8, x);
        using var penA = new Pen(colorA, 2.5f);
        using var penB = new Pen(colorB, 2.5f);

        g.DrawLine(penA, safeX, y + 6, safeX + 14, y + 6);
        g.DrawString(nameA, font, Brushes.Black, safeX + 17, y);

        int secondX = safeX + 172;
        g.DrawLine(penB, secondX, y + 6, secondX + 14, y + 6);
        g.DrawString(nameB, font, Brushes.Black, secondX + 17, y);
    }
}
