using System;
using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace DesktopApp.Views;

/// <summary>
/// Native oscilloscope graticule.
/// Samples are already converted to volts and AC coupling, if selected,
/// is applied by MainViewModel. The vertical range is the positive half-span
/// about VerticalOffsetVolts. X-axis timing uses the packet's actual sample
/// interval, not the requested timebase slider value.
/// </summary>
public sealed class WaveformPlot : Control
{
    public static readonly StyledProperty<double[]?> SamplesProperty =
        AvaloniaProperty.Register<WaveformPlot, double[]?>(nameof(Samples));

    public static readonly StyledProperty<double> SampleIntervalNanosecondsProperty =
        AvaloniaProperty.Register<WaveformPlot, double>(nameof(SampleIntervalNanoseconds), 125000.0);

    public static readonly StyledProperty<double> VerticalRangeVoltsProperty =
        AvaloniaProperty.Register<WaveformPlot, double>(nameof(VerticalRangeVolts), 4.0);

    public static readonly StyledProperty<double> VerticalOffsetVoltsProperty =
        AvaloniaProperty.Register<WaveformPlot, double>(nameof(VerticalOffsetVolts), 0.0);

    public static readonly StyledProperty<double> RequestedTimeWindowSecondsProperty =
        AvaloniaProperty.Register<WaveformPlot, double>(nameof(RequestedTimeWindowSeconds), 0.060);

    private const int HorizontalMajorDivisions = 10;
    private const int VerticalMajorDivisions = 8;
    private const int MinorSubdivisionsPerMajor = 2;

    private static readonly IBrush BackgroundBrush = Brush("#0C0F13");
    private static readonly IBrush MinorGridBrush = Brush("#171C23");
    private static readonly IBrush MajorGridBrush = Brush("#262E38");
    private static readonly IBrush ZeroAxisBrush = Brush("#566474");
    private static readonly IBrush AxisTextBrush = Brush("#8794A2");
    private static readonly IBrush AxisTitleBrush = Brush("#A9B4C0");
    private static readonly IBrush TraceBrush = Brush("#F2C94C");
    private static readonly IBrush BorderBrush = Brush("#2F3844");
    private static readonly IBrush ClipBrush = Brush("#E5A04A");

    private static readonly Pen MinorPen = new(MinorGridBrush, 0.6);
    private static readonly Pen MajorPen = new(MajorGridBrush, 0.9);
    private static readonly Pen ZeroPen = new(ZeroAxisBrush, 1.2);
    private static readonly Pen TracePen = new(
        TraceBrush, 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly Pen BorderPen = new(BorderBrush, 1.0);

    // Monospaced axis labels keep digits aligned like an instrument display.
    private static readonly Typeface PlotTypeface = new(
        new FontFamily("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace"));

    static WaveformPlot()
    {
        AffectsRender<WaveformPlot>(
            SamplesProperty,
            SampleIntervalNanosecondsProperty,
            VerticalRangeVoltsProperty,
            VerticalOffsetVoltsProperty,
            RequestedTimeWindowSecondsProperty);
    }

    public double[]? Samples
    {
        get => GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    public double SampleIntervalNanoseconds
    {
        get => GetValue(SampleIntervalNanosecondsProperty);
        set => SetValue(SampleIntervalNanosecondsProperty, value);
    }

    /// <summary>Positive half-range in volts. The full graph range is ± this value about the offset.</summary>
    public double VerticalRangeVolts
    {
        get => GetValue(VerticalRangeVoltsProperty);
        set => SetValue(VerticalRangeVoltsProperty, value);
    }

    /// <summary>The actual voltage displayed at the centre horizontal division.</summary>
    public double VerticalOffsetVolts
    {
        get => GetValue(VerticalOffsetVoltsProperty);
        set => SetValue(VerticalOffsetVoltsProperty, value);
    }

    /// <summary>Requested window used only before the first capture arrives.</summary>
    public double RequestedTimeWindowSeconds
    {
        get => GetValue(RequestedTimeWindowSecondsProperty);
        set => SetValue(RequestedTimeWindowSecondsProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double width = Bounds.Width;
        double height = Bounds.Height;
        if (width < 260 || height < 150)
            return;

        context.FillRectangle(BackgroundBrush, new Rect(0, 0, width, height));

        // Axis margins reserve enough room for readable voltage labels and
        // horizontal tick labels while keeping most of the control as graph.
        double left = Math.Clamp(width * 0.082, 70, 94);
        double right = 14;
        double top = 18;
        double bottom = 42;
        var plotRect = new Rect(left, top, width - left - right, height - top - bottom);

        if (plotRect.Width < 100 || plotRect.Height < 80)
            return;

        double range = VerticalRangeVolts;
        if (!double.IsFinite(range) || range <= 0.000001)
            range = 4.0;

        double offset = double.IsFinite(VerticalOffsetVolts) ? VerticalOffsetVolts : 0.0;
        double topVoltage = offset + range;
        double bottomVoltage = offset - range;

        double[]? samples = Samples;
        double intervalNs = SampleIntervalNanoseconds;
        double windowMilliseconds = RequestedTimeWindowSeconds * 1000.0;
        if (samples is { Length: >= 2 } && double.IsFinite(intervalNs) && intervalNs > 0.0)
            windowMilliseconds = samples.Length * intervalNs / 1_000_000.0;
        if (!double.IsFinite(windowMilliseconds) || windowMilliseconds <= 0.0)
            windowMilliseconds = 60.0;

        DrawGraticule(context, plotRect, topVoltage, bottomVoltage);
        DrawAxes(context, plotRect, topVoltage, bottomVoltage, windowMilliseconds);
        DrawWaveform(context, plotRect, topVoltage, bottomVoltage);
    }

    private static void DrawGraticule(
        DrawingContext context,
        Rect plotRect,
        double topVoltage,
        double bottomVoltage)
    {
        int horizontalMinorCount = HorizontalMajorDivisions * MinorSubdivisionsPerMajor;
        for (int tick = 0; tick <= horizontalMinorCount; tick++)
        {
            double x = plotRect.Left + plotRect.Width * tick / horizontalMinorCount;
            bool major = tick % MinorSubdivisionsPerMajor == 0;
            context.DrawLine(major ? MajorPen : MinorPen,
                new Point(x, plotRect.Top), new Point(x, plotRect.Bottom));
        }

        int verticalMinorCount = VerticalMajorDivisions * MinorSubdivisionsPerMajor;
        for (int tick = 0; tick <= verticalMinorCount; tick++)
        {
            double y = plotRect.Top + plotRect.Height * tick / verticalMinorCount;
            bool major = tick % MinorSubdivisionsPerMajor == 0;
            context.DrawLine(major ? MajorPen : MinorPen,
                new Point(plotRect.Left, y), new Point(plotRect.Right, y));
        }

        // The zero-volt reference is drawn at its true location. With vertical
        // position shifted, it may sit away from the centre or outside the view.
        if (topVoltage >= 0.0 && bottomVoltage <= 0.0)
        {
            double zeroY = MapVoltageToY(0.0, topVoltage, bottomVoltage, plotRect);
            context.DrawLine(ZeroPen,
                new Point(plotRect.Left, zeroY), new Point(plotRect.Right, zeroY));
        }

        context.DrawRectangle(null, BorderPen, plotRect);
    }

    private static void DrawAxes(
        DrawingContext context,
        Rect plotRect,
        double topVoltage,
        double bottomVoltage,
        double windowMilliseconds)
    {
        // Label alternating horizontal major divisions: 0, 2, 4, 6, 8, 10.
        for (int division = 0; division <= HorizontalMajorDivisions; division += 2)
        {
            double fraction = (double)division / HorizontalMajorDivisions;
            double x = plotRect.Left + fraction * plotRect.Width;
            double timeMs = fraction * windowMilliseconds;
            string label = $"{timeMs:0.#} ms";
            double labelY = plotRect.Bottom + 5;
            if (division == 0)
                DrawCenteredText(context, label, x, labelY, 10, AxisTextBrush);
            else if (division == HorizontalMajorDivisions)
                DrawRightAlignedText(context, label, x, labelY, 10, AxisTextBrush);
            else
                DrawCenteredText(context, label, x, labelY, 10, AxisTextBrush);
        }

        // Label every second vertical major division for clarity without crowding.
        for (int division = 0; division <= VerticalMajorDivisions; division += 2)
        {
            double fraction = (double)division / VerticalMajorDivisions;
            double y = plotRect.Top + fraction * plotRect.Height;
            double value = topVoltage - fraction * (topVoltage - bottomVoltage);
            string label = FormatVoltage(value);
            DrawRightAlignedText(context, label, plotRect.Left - 7,
                y - 6.5, 10, AxisTextBrush);
        }

        DrawCenteredText(context, "TIME", plotRect.Left + plotRect.Width / 2.0,
            plotRect.Bottom + 25, 9.5, AxisTitleBrush);
        DrawText(context, "VOLTAGE", 8, 3, 9.5, AxisTitleBrush);
    }

    private void DrawWaveform(
        DrawingContext context,
        Rect plotRect,
        double topVoltage,
        double bottomVoltage)
    {
        double[]? samples = Samples;
        double intervalNs = SampleIntervalNanoseconds;

        if (samples is null || samples.Length < 2 ||
            !double.IsFinite(intervalNs) || intervalNs <= 0.0)
            return;

        double totalWindowNs = samples.Length * intervalNs;
        if (!double.IsFinite(totalWindowNs) || totalWindowNs <= 0.0)
            return;

        bool clippedHigh = false;
        bool clippedLow = false;

        // One polyline geometry: round joins, no gaps between segments.
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            bool figureOpen = false;

            for (int index = 0; index < samples.Length; index++)
            {
                double voltage = samples[index];
                if (voltage > topVoltage) clippedHigh = true;
                if (voltage < bottomVoltage) clippedLow = true;

                double y = MapVoltageToY(voltage, topVoltage, bottomVoltage, plotRect);
                if (!double.IsFinite(y))
                {
                    if (figureOpen)
                    {
                        g.EndFigure(false);
                        figureOpen = false;
                    }
                    continue;
                }

                double x = plotRect.Left +
                    (index * intervalNs / totalWindowNs) * plotRect.Width;
                var point = new Point(x, y);

                if (!figureOpen)
                {
                    g.BeginFigure(point, false);
                    figureOpen = true;
                }
                else
                {
                    g.LineTo(point);
                }
            }

            if (figureOpen)
                g.EndFigure(false);
        }

        using (context.PushClip(plotRect))
        {
            context.DrawGeometry(null, TracePen, geometry);
        }

        if (clippedHigh || clippedLow)
        {
            string clipText = clippedHigh && clippedLow
                ? "DISPLAY CLIPPED ↑ ↓"
                : clippedHigh ? "DISPLAY CLIPPED ↑" : "DISPLAY CLIPPED ↓";
            DrawRightAlignedText(context, clipText, plotRect.Right - 6,
                plotRect.Top + 5, 10.5, ClipBrush);
        }
    }

    private static double MapVoltageToY(
        double voltage,
        double topVoltage,
        double bottomVoltage,
        Rect plotRect)
    {
        if (!double.IsFinite(voltage))
            return double.NaN;

        double normalized = (topVoltage - voltage) / (topVoltage - bottomVoltage);
        return plotRect.Top + normalized * plotRect.Height;
    }

    private static string FormatVoltage(double voltage)
    {
        if (Math.Abs(voltage) < 0.0005)
            voltage = 0.0;

        return $"{voltage:+0.###;-0.###;0.###} V";
    }

    private static void DrawText(
        DrawingContext context,
        string text,
        double x,
        double y,
        double fontSize,
        IBrush brush)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            PlotTypeface,
            fontSize,
            brush);
        context.DrawText(formatted, new Point(x, y));
    }

    private static void DrawCenteredText(
        DrawingContext context,
        string text,
        double centerX,
        double y,
        double fontSize,
        IBrush brush)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            PlotTypeface,
            fontSize,
            brush);
        context.DrawText(formatted, new Point(centerX - formatted.Width / 2.0, y));
    }

    private static void DrawRightAlignedText(
        DrawingContext context,
        string text,
        double rightX,
        double y,
        double fontSize,
        IBrush brush)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            PlotTypeface,
            fontSize,
            brush);
        context.DrawText(formatted, new Point(rightX - formatted.Width, y));
    }

    private static IBrush Brush(string color) => new SolidColorBrush(Color.Parse(color));
}
