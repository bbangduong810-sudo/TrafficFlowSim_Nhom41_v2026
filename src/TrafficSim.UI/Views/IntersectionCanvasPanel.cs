using System.Drawing.Drawing2D;
using System.Drawing.Text;
using TrafficSim.Core.Common;
using TrafficSim.Core.Domain;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Interfaces;

namespace TrafficSim.UI.Views;

/// <summary>
/// Scientific 2D Cartesian Intersection Animation View (GDI+ DoubleBuffered).
/// Implements ISimulationObserver to decouple visualization from Core simulation logic.
/// Includes title, metric coordinate grid (m), scale bar, compass, stop-lines, 3-aspect signals, and Legend.
/// </summary>
public sealed class IntersectionCanvasPanel : Panel, ISimulationObserver
{
    private Intersection? _intersection;
    private StepMetricsSnapshot? _latestSnapshot;

    public IntersectionCanvasPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.FromArgb(244, 247, 250);
    }

    public void BindInitialState(Intersection intersection, StepMetricsSnapshot snapshot)
    {
        _intersection = intersection;
        _latestSnapshot = snapshot;
        Invalidate();
    }

    public void OnStepCompleted(Intersection intersection, StepMetricsSnapshot snapshot)
    {
        _intersection = intersection;
        _latestSnapshot = snapshot;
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
        BindInitialState(intersection, initialSnapshot);
    }

    public void OnSimulationError(TrafficSimulationException error)
    {
        // Handled centrally by Workbench controller dialog
    }

    public Bitmap RenderToBitmap(int width, int height)
    {
        var bmp = new Bitmap(width, height);
        using Graphics g = Graphics.FromImage(bmp);
        RenderScene(g, new Rectangle(0, 0, width, height));
        return bmp;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        RenderScene(e.Graphics, ClientRectangle);
    }

    private void RenderScene(Graphics g, Rectangle bounds)
    {
        if (bounds.Width < 80 || bounds.Height < 80)
        {
            return;
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        // Background
        using var bgBrush = new SolidBrush(Color.FromArgb(238, 243, 236));
        g.FillRectangle(bgBrush, bounds);

        int headerHeight = 32;
        Rectangle plotArea = new(
            bounds.X + 8,
            bounds.Y + headerHeight + 4,
            bounds.Width - 16,
            bounds.Height - headerHeight - 12);

        // Title bar
        using var headerBrush = new SolidBrush(Color.FromArgb(22, 41, 68));
        g.FillRectangle(headerBrush, bounds.X, bounds.Y, bounds.Width, headerHeight);
        using var titleFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        g.DrawString(
            "MÔ PHỎNG ĐỘNG HỌC 2D NÚT GIAO ĐÔ THỊ (HỆ TỌA ĐỘ ĐỀ-CÁC — ĐƠN VỊ: MÉT [m])",
            titleFont,
            Brushes.White,
            bounds.X + 10,
            bounds.Y + 7);

        if (_intersection is null)
        {
            return;
        }

        double halfSpanMeters = _intersection.LaneLengthMeters * 0.5;
        float cx = plotArea.Left + plotArea.Width * 0.5f;
        float cy = plotArea.Top + plotArea.Height * 0.5f;
        float pixelsPerMeter = Math.Min(plotArea.Width, plotArea.Height) / (float)(_intersection.LaneLengthMeters * 1.04);

        // 1. Metric Coordinate Grid (every 20 meters)
        DrawCoordinateGrid(g, plotArea, cx, cy, pixelsPerMeter, halfSpanMeters);

        // 2. Roadways, Crosswalks, Stop-Lines & Centerlines
        DrawIntersectionGeometry(g, plotArea, cx, cy, pixelsPerMeter, halfSpanMeters);

        // 3. 3-Aspect Traffic Signal Heads with Countdown
        DrawTrafficLightHeads(g, cx, cy, pixelsPerMeter);

        // 4. Polymorphic Vehicles (Car, Bus, Motorbike) scaled in meters
        DrawVehicles(g, cx, cy, pixelsPerMeter, halfSpanMeters);

        // 5. Overlays: HUD Status Card, Metric Scale Bar & Legend
        DrawHudOverlay(g, plotArea);
        DrawLegendAndScaleBar(g, plotArea, pixelsPerMeter);
    }

    private static void DrawCoordinateGrid(
        Graphics g,
        Rectangle plotArea,
        float cx,
        float cy,
        float ppm,
        double halfSpanMeters)
    {
        using var gridPen = new Pen(Color.FromArgb(212, 222, 214), 1f) { DashStyle = DashStyle.Dot };
        using var axisFont = new Font("Segoe UI", 7.2f, FontStyle.Regular);
        using var axisLabelBrush = new SolidBrush(Color.FromArgb(95, 110, 100));

        int maxGrid = (int)(Math.Floor(halfSpanMeters / 20.0) * 20);
        for (int m = -maxGrid; m <= maxGrid; m += 20)
        {
            float px = cx + m * ppm;
            float py = cy + m * ppm;

            if (px >= plotArea.Left && px <= plotArea.Right)
            {
                g.DrawLine(gridPen, px, plotArea.Top, px, plotArea.Bottom);
                if (m != 0 && m % 40 == 0)
                {
                    g.DrawString($"{m}m", axisFont, axisLabelBrush, px - 12, plotArea.Bottom - 15);
                }
            }

            if (py >= plotArea.Top && py <= plotArea.Bottom)
            {
                g.DrawLine(gridPen, plotArea.Left, py, plotArea.Right, py);
                if (m != 0 && m % 40 == 0)
                {
                    g.DrawString($"{-m}m", axisFont, axisLabelBrush, plotArea.Left + 3, py - 7);
                }
            }
        }
    }

    private void DrawIntersectionGeometry(
        Graphics g,
        Rectangle plotArea,
        float cx,
        float cy,
        float ppm,
        double halfSpanMeters)
    {
        double boxHalfMeters = Math.Max(7.0, halfSpanMeters - _intersection!.StopLinePositionMeters);
        float roadHalfPx = Math.Max(16f, (float)(boxHalfMeters * ppm));
        float spanPx = (float)(halfSpanMeters * ppm);

        using var shoulderBrush = new SolidBrush(Color.FromArgb(185, 192, 198));
        using var asphaltBrush = new SolidBrush(Color.FromArgb(56, 62, 70));
        using var boxBrush = new SolidBrush(Color.FromArgb(48, 54, 62));

        // Sidewalks / Curb shoulders
        float curb = 3f;
        g.FillRectangle(shoulderBrush, cx - roadHalfPx - curb, cy - spanPx, (roadHalfPx + curb) * 2f, spanPx * 2f);
        g.FillRectangle(shoulderBrush, cx - spanPx, cy - roadHalfPx - curb, spanPx * 2f, (roadHalfPx + curb) * 2f);

        // North-South and East-West Asphalt Corridors
        g.FillRectangle(asphaltBrush, cx - roadHalfPx, cy - spanPx, roadHalfPx * 2f, spanPx * 2f);
        g.FillRectangle(asphaltBrush, cx - spanPx, cy - roadHalfPx, spanPx * 2f, roadHalfPx * 2f);
        g.FillRectangle(boxBrush, cx - roadHalfPx, cy - roadHalfPx, roadHalfPx * 2f, roadHalfPx * 2f);

        // Yellow double centerlines
        using var centerYellowPen = new Pen(Color.FromArgb(238, 190, 44), 1.6f);
        g.DrawLine(centerYellowPen, cx, cy - spanPx, cx, cy - roadHalfPx - 4f);
        g.DrawLine(centerYellowPen, cx, cy + roadHalfPx + 4f, cx, cy + spanPx);
        g.DrawLine(centerYellowPen, cx - spanPx, cy, cx - roadHalfPx - 4f, cy);
        g.DrawLine(centerYellowPen, cx + roadHalfPx + 4f, cy, cx + spanPx, cy);

        // Zebra Crosswalks & White Stop-Lines on incoming lanes
        using var stopPen = new Pen(Color.White, 3.0f);
        // Northbound entering from North (left half of top arm, moving down)
        g.DrawLine(stopPen, cx - roadHalfPx, cy - roadHalfPx, cx - 1f, cy - roadHalfPx);
        // Southbound entering from South (right half of bottom arm, moving up)
        g.DrawLine(stopPen, cx + 1f, cy + roadHalfPx, cx + roadHalfPx, cy + roadHalfPx);
        // Westbound entering from West (bottom half of left arm, moving right)
        g.DrawLine(stopPen, cx - roadHalfPx, cy + 1f, cx - roadHalfPx, cy + roadHalfPx);
        // Eastbound entering from East (top half of right arm, moving left)
        g.DrawLine(stopPen, cx + roadHalfPx, cy - roadHalfPx, cx + roadHalfPx, cy - 1f);

        // Cardinal Direction Badges
        using var dirFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        using var badgeBrush = new SolidBrush(Color.FromArgb(210, 30, 48, 72));
        DrawBadge(g, "BẮC (N ↓)", cx + roadHalfPx + 6, cy - spanPx + 6, dirFont, badgeBrush);
        DrawBadge(g, "NAM (S ↑)", cx + roadHalfPx + 6, cy + spanPx - 24, dirFont, badgeBrush);
        DrawBadge(g, "TÂY (W →)", cx - spanPx + 6, cy + roadHalfPx + 6, dirFont, badgeBrush);
        DrawBadge(g, "ĐÔNG (E ←)", cx + spanPx - 82, cy - roadHalfPx - 24, dirFont, badgeBrush);
    }

    private void DrawTrafficLightHeads(Graphics g, float cx, float cy, float ppm)
    {
        if (_intersection is null)
        {
            return;
        }

        double halfSpan = _intersection.LaneLengthMeters * 0.5;
        double boxHalf = Math.Max(7.0, halfSpan - _intersection.StopLinePositionMeters);
        float offset = Math.Max(18f, (float)(boxHalf * ppm)) + 10f;

        LightColor ns = _intersection.NorthSouthLight.CurrentColor;
        LightColor ew = _intersection.EastWestLight.CurrentColor;
        double nsRem = _intersection.NorthSouthLight.RemainingPhaseSeconds;
        double ewRem = _intersection.EastWestLight.RemainingPhaseSeconds;

        // North & South Signal Heads
        DrawSingleSignalHousing(g, cx - offset - 16f, cy - offset - 36f, ns, nsRem, vertical: true);
        DrawSingleSignalHousing(g, cx + offset + 4f, cy + offset + 2f, ns, nsRem, vertical: true);

        // West & East Signal Heads
        DrawSingleSignalHousing(g, cx - offset - 42f, cy + offset + 4f, ew, ewRem, vertical: false);
        DrawSingleSignalHousing(g, cx + offset + 4f, cy - offset - 18f, ew, ewRem, vertical: false);
    }

    private static void DrawSingleSignalHousing(
        Graphics g,
        float x,
        float y,
        LightColor activeColor,
        double remainingSec,
        bool vertical)
    {
        float w = vertical ? 14f : 38f;
        float h = vertical ? 38f : 14f;

        using var bodyBrush = new SolidBrush(Color.FromArgb(25, 28, 32));
        using var borderPen = new Pen(Color.FromArgb(190, 200, 210), 1f);
        g.FillRectangle(bodyBrush, x, y, w, h);
        g.DrawRectangle(borderPen, x, y, w, h);

        Color redC = activeColor == LightColor.Red ? Color.FromArgb(255, 56, 56) : Color.FromArgb(70, 30, 30);
        Color yelC = activeColor == LightColor.Yellow ? Color.FromArgb(255, 208, 24) : Color.FromArgb(75, 65, 25);
        Color grnC = activeColor == LightColor.Green ? Color.FromArgb(36, 228, 96) : Color.FromArgb(25, 68, 38);

        Color[] bulbs = [redC, yelC, grnC];
        for (int i = 0; i < 3; i++)
        {
            float bx = vertical ? x + 2.5f : x + 3f + i * 11.5f;
            float by = vertical ? y + 3f + i * 11.5f : y + 2.5f;
            using var bBrush = new SolidBrush(bulbs[i]);
            g.FillEllipse(bBrush, bx, by, 9f, 9f);
        }

        using var timerFont = new Font("Consolas", 7.2f, FontStyle.Bold);
        g.DrawString($"{remainingSec:F0}s", timerFont, Brushes.Black, x, vertical ? y - 12f : y + h + 1f);
    }

    private void DrawVehicles(Graphics g, float cx, float cy, float ppm, double halfSpanMeters)
    {
        if (_intersection is null)
        {
            return;
        }

        double boxHalf = Math.Max(7.0, halfSpanMeters - _intersection.StopLinePositionMeters);
        double lateralOffsetMeters = boxHalf * 0.52;

        foreach (Vehicle v in _intersection.EnumerateAllVehicles())
        {
            Vector2D centerWorld = GetVehicleVisualCenter(v, halfSpanMeters, lateralOffsetMeters);
            float px = cx + (float)(centerWorld.X * ppm);
            float py = cy + (float)(centerWorld.Y * ppm);

            bool isVertical = v.Direction is ApproachDirection.North or ApproachDirection.South;
            float lenPx = Math.Max(5f, (float)(v.LengthMeters * ppm));
            float widPx = Math.Max(3.5f, (float)(v.WidthMeters * ppm * 1.35));

            float rw = isVertical ? widPx : lenPx;
            float rh = isVertical ? lenPx : widPx;

            Color bodyColor = v.Kind switch
            {
                VehicleKind.Car => Color.FromArgb(41, 128, 235),
                VehicleKind.Bus => Color.FromArgb(238, 136, 28),
                VehicleKind.Motorbike => Color.FromArgb(34, 197, 94),
                _ => Color.SteelBlue
            };

            using var fillBrush = new SolidBrush(bodyColor);
            Color outlineColor = v.State.SpeedV < Vehicle.QueueSpeedThresholdMps
                ? Color.FromArgb(255, 65, 65)
                : Color.White;
            using var borderPen = new Pen(outlineColor, 1.1f);

            g.FillRectangle(fillBrush, px - rw * 0.5f, py - rh * 0.5f, rw, rh);
            g.DrawRectangle(borderPen, px - rw * 0.5f, py - rh * 0.5f, rw, rh);
        }
    }

    private static Vector2D GetVehicleVisualCenter(Vehicle v, double centerS, double lateralMeters)
    {
        double midS = v.State.PositionS - 0.5 * v.LengthMeters;
        double offset = midS - centerS;
        return v.Direction switch
        {
            ApproachDirection.North => new Vector2D(-lateralMeters, offset),
            ApproachDirection.South => new Vector2D(lateralMeters, -offset),
            ApproachDirection.West => new Vector2D(offset, lateralMeters),
            ApproachDirection.East => new Vector2D(-offset, -lateralMeters),
            _ => Vector2D.Zero
        };
    }

    private void DrawHudOverlay(Graphics g, Rectangle plotArea)
    {
        if (_latestSnapshot is null)
        {
            return;
        }

        Rectangle card = new(plotArea.Left + 8, plotArea.Top + 8, 232, 102);
        using var cardBg = new SolidBrush(Color.FromArgb(228, 18, 30, 48));
        using var cardBorder = new Pen(Color.FromArgb(90, 145, 215), 1f);
        g.FillRectangle(cardBg, card);
        g.DrawRectangle(cardBorder, card);

        using var fBold = new Font("Segoe UI", 8.2f, FontStyle.Bold);
        using var fReg = new Font("Consolas", 8.0f, FontStyle.Regular);
        Brush cyan = Brushes.LightSkyBlue;

        int y = card.Top + 6;
        g.DrawString($"Chính sách: {_latestSnapshot.PolicyName}", fBold, cyan, card.Left + 7, y);
        y += 18;
        g.DrawString($"Bước k={_latestSnapshot.StepIndex,4} | t={_latestSnapshot.TimeSeconds,6:F1} s", fReg, Brushes.White, card.Left + 7, y);
        y += 16;
        g.DrawString($"Pha: {_latestSnapshot.ActivePhaseName,-12} ({_latestSnapshot.PhaseRemainingSeconds:F1}s)", fReg, Brushes.Khaki, card.Left + 7, y);
        y += 16;
        g.DrawString($"Hàng đợi NS/EW: {_latestSnapshot.NorthSouthQueueCount,2} / {_latestSnapshot.EastWestQueueCount,2} xe", fReg, Brushes.White, card.Left + 7, y);
        y += 16;
        g.DrawString($"Bảo toàn: {_latestSnapshot.TotalSpawnedCount} = {_latestSnapshot.ActiveVehicleCount}+{_latestSnapshot.TotalExitedCount}", fReg, Brushes.LightGreen, card.Left + 7, y);
    }

    private static void DrawLegendAndScaleBar(Graphics g, Rectangle plotArea, float ppm)
    {
        int w = 212;
        int h = 92;
        Rectangle leg = new(plotArea.Right - w - 8, plotArea.Bottom - h - 8, w, h);

        using var legBg = new SolidBrush(Color.FromArgb(232, 255, 255, 255));
        using var legBorder = new Pen(Color.FromArgb(150, 165, 180), 1f);
        g.FillRectangle(legBg, leg);
        g.DrawRectangle(legBorder, leg);

        using var fTitle = new Font("Segoe UI", 7.8f, FontStyle.Bold);
        using var fItem = new Font("Segoe UI", 7.5f, FontStyle.Regular);
        g.DrawString("CHÚ GIẢI (LEGEND) & TỶ LỆ XÍCH", fTitle, Brushes.DarkSlateGray, leg.Left + 7, leg.Top + 5);

        DrawLegendRow(g, leg.Left + 8, leg.Top + 23, Color.FromArgb(41, 128, 235), "Ô tô con (Car: 4.5m, 1.0 PCU)", fItem);
        DrawLegendRow(g, leg.Left + 8, leg.Top + 39, Color.FromArgb(238, 136, 28), "Xe buýt (Bus: 11.0m, 2.5 PCU)", fItem);
        DrawLegendRow(g, leg.Left + 8, leg.Top + 55, Color.FromArgb(34, 197, 94), "Xe máy (Moto: 2.0m, 0.3 PCU)", fItem);

        // Scale bar: 20 meters
        float barLen = Math.Clamp(20f * ppm, 24f, 80f);
        float sx = leg.Left + 8;
        float sy = leg.Top + 78;
        using var scalePen = new Pen(Color.Black, 2f);
        g.DrawLine(scalePen, sx, sy, sx + barLen, sy);
        g.DrawLine(scalePen, sx, sy - 3, sx, sy + 3);
        g.DrawLine(scalePen, sx + barLen, sy - 3, sx + barLen, sy + 3);
        g.DrawString("20 m | Viền đỏ = Đang chờ", fItem, Brushes.DimGray, sx + barLen + 6, sy - 7);
    }

    private static void DrawLegendRow(Graphics g, int x, int y, Color color, string text, Font font)
    {
        using var b = new SolidBrush(color);
        g.FillRectangle(b, x, y + 2, 12, 9);
        g.DrawRectangle(Pens.DimGray, x, y + 2, 12, 9);
        g.DrawString(text, font, Brushes.Black, x + 17, y - 1);
    }

    private static void DrawBadge(Graphics g, string text, float x, float y, Font font, Brush bg)
    {
        SizeF sz = g.MeasureString(text, font);
        g.FillRectangle(bg, x, y, sz.Width + 6, sz.Height + 2);
        g.DrawString(text, font, Brushes.White, x + 3, y + 1);
    }
}
