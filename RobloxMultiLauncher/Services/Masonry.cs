using System.Windows;
using System.Windows.Controls;

namespace RobloxMultiLauncher.Services;

/// <summary>寬螢幕自動分兩欄,每張卡放進目前較矮的那欄;窄視窗維持單欄。</summary>
public sealed class Masonry : Panel
{
    public double MinColumn { get; set; } = 500;
    private const double Gap = 16;

    private (int cols, double width) Columns(double total)
    {
        int cols = !double.IsInfinity(total) && total >= MinColumn * 2 + Gap ? 2 : 1;
        return (cols, cols == 2 ? (total - Gap) / 2 : total);
    }

    protected override Size MeasureOverride(Size available)
    {
        var (cols, width) = Columns(available.Width);
        var heights = new double[cols];
        double widest = 0;
        foreach (UIElement c in InternalChildren)
        {
            c.Measure(new Size(width, double.PositiveInfinity));
            heights[Shortest(heights)] += c.DesiredSize.Height;
            widest = Math.Max(widest, c.DesiredSize.Width);
        }
        return new Size(double.IsInfinity(available.Width) ? widest : available.Width, heights.Max());
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (cols, width) = Columns(final.Width);
        var heights = new double[cols];
        foreach (UIElement c in InternalChildren)
        {
            int i = Shortest(heights);
            c.Arrange(new Rect(i * (width + Gap), heights[i], width, c.DesiredSize.Height));
            heights[i] += c.DesiredSize.Height;
        }
        return final;
    }

    private static int Shortest(double[] h) => h.Length == 2 && h[1] < h[0] ? 1 : 0;
}
