using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

using GuildWarsCompanion.Services;

namespace GuildWarsCompanion.Ava.Controls;

/// <summary>
/// A currency's history: the balance as a stepped brass line over a faint wash, the highest and
/// lowest balance at its left, and under it one bar a day, gold above the line for a gain and
/// ember below it for a loss, each day labelled.
///
/// Steps rather than a slope: the balance does not drift between two readings, it jumps at some
/// moment between them, and a slope would claim a gradual change nobody saw.
/// </summary>
public sealed class CurrencyChartView : Control
{
    public static readonly StyledProperty<CurrencyChart?> ChartProperty =
        AvaloniaProperty.Register<CurrencyChartView, CurrencyChart?>(nameof(Chart));

    /// <summary>The currency, so the axis says coin as coin.</summary>
    public static readonly StyledProperty<int> CurrencyIdProperty =
        AvaloniaProperty.Register<CurrencyChartView, int>(nameof(CurrencyId));

    private const double LineShare = 0.62;
    private const double Gap = 18;
    private const double LabelHeight = 18;
    private const double AxisWidth = 4;

    private static readonly IBrush Line = new SolidColorBrush(Color.Parse("#C8A34E"));
    private static readonly IBrush Wash = new SolidColorBrush(Color.Parse("#C8A34E"), 0.12);
    private static readonly IBrush Gain = new SolidColorBrush(Color.Parse("#D9A441"));
    private static readonly IBrush Loss = new SolidColorBrush(Color.Parse("#C0453B"));
    private static readonly IBrush Mist = new SolidColorBrush(Color.Parse("#7E8B9B"));
    private static readonly IPen Hairline = new Pen(new SolidColorBrush(Color.Parse("#2C3946")), 1);
    private static readonly IPen LinePen = new Pen(Line, 2, lineJoin: PenLineJoin.Round);

    static CurrencyChartView() => AffectsRender<CurrencyChartView>(ChartProperty, CurrencyIdProperty);

    public CurrencyChart? Chart
    {
        get => GetValue(ChartProperty);
        set => SetValue(ChartProperty, value);
    }

    public int CurrencyId
    {
        get => GetValue(CurrencyIdProperty);
        set => SetValue(CurrencyIdProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Chart is not { IsEmpty: false } chart || Bounds.Width <= 0 || Bounds.Height <= 0) return;

        var width = Bounds.Width;
        var lineHeight = Math.Round((Bounds.Height - Gap) * LineShare);
        var barsTop = lineHeight + Gap;
        var barsHeight = Bounds.Height - barsTop - LabelHeight;

        DrawLine(context, chart, new Rect(0, 0, width, lineHeight));
        DrawBars(context, chart, new Rect(0, barsTop, width, barsHeight));
    }

    private void DrawLine(DrawingContext context, CurrencyChart chart, Rect area)
    {
        var low = chart.Min;
        var high = chart.Max;

        // A flat line sits in the middle rather than on the floor.
        if (high == low)
        {
            low -= 1;
            high += 1;
        }

        var top = area.Top + 16;
        var bottom = area.Bottom - 16;
        var span = (chart.To - chart.From).TotalSeconds;

        double X(DateTimeOffset at) =>
            span <= 0 ? area.Right : area.Left + AxisWidth + (area.Width - AxisWidth) * Math.Clamp((at - chart.From).TotalSeconds / span, 0, 1);

        double Y(long value) => bottom - (bottom - top) * (value - low) / (double)(high - low);

        var steps = chart.Steps;
        var outline = new StreamGeometry();
        var fill = new StreamGeometry();

        using (var line = outline.Open())
        using (var wash = fill.Open())
        {
            var start = new Point(X(steps[0].At), Y(steps[0].Value));
            line.BeginFigure(start, false);
            wash.BeginFigure(new Point(start.X, area.Bottom), true);
            wash.LineTo(start);

            var y = start.Y;
            for (var i = 1; i < steps.Count; i++)
            {
                var x = X(steps[i].At);
                var next = Y(steps[i].Value);
                line.LineTo(new Point(x, y));
                line.LineTo(new Point(x, next));
                wash.LineTo(new Point(x, y));
                wash.LineTo(new Point(x, next));
                y = next;
            }

            // The last reading holds until now.
            var end = X(chart.Now);
            line.LineTo(new Point(end, y));
            wash.LineTo(new Point(end, y));
            wash.LineTo(new Point(end, area.Bottom));
            line.EndFigure(false);
            wash.EndFigure(true);
        }

        context.DrawLine(Hairline, new Point(area.Left, area.Bottom), new Point(area.Right, area.Bottom));
        context.DrawGeometry(Wash, null, fill);
        context.DrawGeometry(null, LinePen, outline);

        DrawText(context, Coin.FormatAmount(CurrencyId, chart.Max), new Point(area.Left + AxisWidth + 2, area.Top), Mist);
        if (chart.Max != chart.Min)
            DrawText(context, Coin.FormatAmount(CurrencyId, chart.Min), new Point(area.Left + AxisWidth + 2, bottom + 2), Mist);
    }

    private static void DrawBars(DrawingContext context, CurrencyChart chart, Rect area)
    {
        var days = chart.Days;
        if (days.Count == 0) return;

        // The zero line sits where gains and losses share the height between them: at the
        // bottom of a run of gains, the top of a run of losses, between the two for a mix.
        var up = Math.Max(0, days.Max(day => day.Change));
        var down = Math.Max(0, -days.Min(day => day.Change));
        var largest = Math.Max(1, up + down);
        var middle = up + down == 0 ? area.Bottom : area.Top + area.Height * up / largest;
        var slot = area.Width / days.Count;
        var bar = Math.Max(2, slot * 0.56);

        context.DrawLine(Hairline, new Point(area.Left, middle), new Point(area.Right, middle));

        for (var i = 0; i < days.Count; i++)
        {
            var day = days[i];
            var centre = area.Left + slot * (i + 0.5);

            if (day.Change != 0)
            {
                // Even a small change shows: a day that moved is never drawn as one that did not.
                var height = Math.Max(2, area.Height * Math.Abs(day.Change) / largest);
                var rect = day.Change > 0
                    ? new Rect(centre - bar / 2, middle - height, bar, height)
                    : new Rect(centre - bar / 2, middle, bar, height);
                context.FillRectangle(day.Change > 0 ? Gain : Loss, rect);
            }

            var label = Text(day.Label, Mist);
            context.DrawText(label, new Point(centre - label.Width / 2, area.Bottom + 3));
        }
    }

    private static void DrawText(DrawingContext context, string text, Point at, IBrush brush) =>
        context.DrawText(Text(text, brush), at);

    private static FormattedText Text(string text, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, brush);
}
