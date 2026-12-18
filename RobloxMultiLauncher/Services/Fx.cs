using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace RobloxMultiLauncher.Services;

/// <summary>全域特效:點擊波紋 + 火花、滑過掃光、視窗淡入。畫在 Adorner 層,不影響原本版面與動畫。</summary>
public static class Fx
{
    public static void Hook()
    {
        EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.PreviewMouseLeftButtonDownEvent,
            new MouseButtonEventHandler((o, e) => Play((UIElement)o, e.GetPosition((UIElement)o), false)));
        EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.MouseEnterEvent,
            new MouseEventHandler((o, _) => Play((UIElement)o, default, true)));
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((o, _) =>
            {
                if (!SystemParameters.ClientAreaAnimation || ((Window)o).Content is not UIElement root) return;
                if (o != Application.Current.MainWindow && o.GetType().Name != "LoginWindow"
                    && root is FrameworkElement box && box.RenderTransform == Transform.Identity)
                {
                    var pop = new ScaleTransform(1, 1);
                    box.RenderTransformOrigin = new Point(0.5, 0.55);
                    box.RenderTransform = pop;
                    var grow = new DoubleAnimation(0.88, 1, TimeSpan.FromMilliseconds(460))
                        { EasingFunction = new QuinticEase(), FillBehavior = FillBehavior.Stop };
                    pop.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
                    pop.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
                }
                root.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(380)) { FillBehavior = FillBehavior.Stop });
            }));
    }

    private static void Play(UIElement el, Point at, bool sweep)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var layer = AdornerLayer.GetAdornerLayer(el);
        if (layer == null) return;
        var fx = new Burst(el, at, sweep);
        layer.Add(fx);
        var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(sweep ? 450 : 520))
        { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        anim.Completed += (_, _) => layer.Remove(fx);
        fx.BeginAnimation(Burst.TProperty, anim);
    }

    private sealed class Burst : Adorner
    {
        public static readonly DependencyProperty TProperty = DependencyProperty.Register(
            "T", typeof(double), typeof(Burst), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        private readonly Point _at;
        private readonly bool _sweep;

        public Burst(UIElement el, Point at, bool sweep) : base(el)
        {
            _at = at; _sweep = sweep; IsHitTestVisible = false;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double t = (double)GetValue(TProperty), fade = 1 - t;
            var size = AdornedElement.RenderSize;
            var clip = new RectangleGeometry(new Rect(size), 10, 10);
            if (_sweep)
            {
                double x = -60 + (size.Width + 120) * t;
                var shine = new LinearGradientBrush(new GradientStopCollection
                {
                    new(Color.FromArgb(0, 255, 255, 255), 0),
                    new(Color.FromArgb((byte)(55 * fade), 255, 255, 255), 0.5),
                    new(Color.FromArgb(0, 255, 255, 255), 1),
                }, 0);
                dc.PushClip(clip);
                dc.DrawRectangle(shine, null, new Rect(x - 45, 0, 90, size.Height));
                dc.Pop();
                return;
            }
            double r = 8 + Math.Max(size.Width, size.Height) * 0.8 * t;
            dc.PushClip(clip);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(90 * fade), 180, 92, 255)), null, _at, r, r);
            dc.Pop();
            var spark = new SolidColorBrush(Color.FromArgb((byte)(255 * fade), 120, 220, 255));
            for (int i = 0; i < 8; i++)   // 火花可以飛出按鈕外
            {
                double a = i * Math.PI / 4 + 0.3, d = 6 + 34 * t;
                dc.DrawEllipse(spark, null, new Point(_at.X + Math.Cos(a) * d, _at.Y + Math.Sin(a) * d), 2.6 * fade, 2.6 * fade);
            }
        }
    }
}
