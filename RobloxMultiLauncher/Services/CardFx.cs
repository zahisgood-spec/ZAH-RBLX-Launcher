using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace RobloxMultiLauncher.Services;

/// <summary>遊戲卡片:縮圖推近 + 跟著滑鼠的視差 + 掃光;熱門榜另外加上名次大字。</summary>
public static class CardFx
{
    private static readonly DependencyProperty DoneProperty =
        DependencyProperty.RegisterAttached("Done", typeof(bool), typeof(CardFx));

    public static void Attach(FrameworkElement card)
    {
        if ((bool)card.GetValue(DoneProperty) || Find(card) is not { } thumb || thumb.Parent is not Grid frame) return;
        card.SetValue(DoneProperty, true);
        var brush = (ImageBrush)thumb.Background;
        AddRank(card, frame);
        if (brush.IsFrozen || !SystemParameters.ClientAreaAnimation) return;

        var zoom = new ScaleTransform(1, 1, .5, .5);
        var pan = new TranslateTransform();
        brush.RelativeTransform = new TransformGroup { Children = { zoom, pan } };

        var shift = new TranslateTransform(-400, 0);
        var glint = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, .35), Transform = shift };
        foreach (var (a, at) in new[] { (0, .35), (70, .5), (0, .65) })
            glint.GradientStops.Add(new GradientStop(Color.FromArgb((byte)a, 255, 244, 220), at));
        frame.Children.Add(new Border { Background = glint, CornerRadius = new(17, 17, 0, 0), IsHitTestVisible = false });

        static void Go(Animatable t, DependencyProperty p, double to, int ms) =>
            t.BeginAnimation(p, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new QuinticEase() });
        void Scale(double s, int ms) { Go(zoom, ScaleTransform.ScaleXProperty, s, ms); Go(zoom, ScaleTransform.ScaleYProperty, s, ms); }

        card.MouseEnter += (_, _) =>
        {
            Scale(1.14, 900);
            shift.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(-card.ActualWidth, card.ActualWidth, TimeSpan.FromMilliseconds(750)));
        };
        card.MouseMove += (_, e) =>
        {
            var p = e.GetPosition(card);
            Go(pan, TranslateTransform.XProperty, (.5 - p.X / card.ActualWidth) * .07, 300);
            Go(pan, TranslateTransform.YProperty, (.5 - p.Y / card.ActualHeight) * .05, 300);
        };
        card.MouseLeave += (_, _) =>
        {
            Scale(1, 500);
            Go(pan, TranslateTransform.XProperty, 0, 500);
            Go(pan, TranslateTransform.YProperty, 0, 500);
        };
    }

    private static void AddRank(FrameworkElement card, Grid frame)
    {
        DependencyObject? node = card;
        while (node != null && node is not ItemsControl) node = VisualTreeHelper.GetParent(node);
        if (node is not ItemsControl { Name: "PopList" }) return;
        var rank = new TextBlock
        {
            FontSize = 46, FontWeight = FontWeights.Black, FontStyle = FontStyles.Italic, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 12, -6),
            Foreground = new SolidColorBrush(Color.FromRgb(233, 205, 145)),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = .9 },
        };
        rank.SetBinding(TextBlock.TextProperty, new Binding
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ContentPresenter), 2),
            Path = new PropertyPath("(0)", ItemsControl.AlternationIndexProperty),
            Converter = new PlusOne(),
        });
        frame.Children.Add(rank);
    }

    /// <summary>找出縮圖那層(第一個 Tag="thumb" 的 Border)。</summary>
    private static Border? Find(DependencyObject node)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is Border { Tag: "thumb", Background: ImageBrush } b) return b;
            if (Find(child) is { } found) return found;
        }
        return null;
    }

    private sealed class PlusOne : IValueConverter
    {
        public object Convert(object value, Type t, object p, CultureInfo c) => value is int i ? (i + 1).ToString() : "";
        public object ConvertBack(object value, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }
}
