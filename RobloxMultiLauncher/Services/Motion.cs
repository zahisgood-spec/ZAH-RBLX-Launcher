using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace RobloxMultiLauncher.Services;

/// <summary>Apple 風格的彈性動畫:按壓回彈、Dock 放大、分層進場、極光背景。</summary>
public static class Motion
{
    private static readonly IEasingFunction Spring = new BackEase { Amplitude = 0.45, EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction Out = new QuinticEase { EasingMode = EasingMode.EaseOut };
    private static readonly DependencyProperty ScaleProperty =
        DependencyProperty.RegisterAttached("Scale", typeof(ScaleTransform), typeof(Motion));

    private static DoubleAnimation To(double v, int ms, IEasingFunction e) =>
        new(v, TimeSpan.FromMilliseconds(ms)) { EasingFunction = e };

    private static void Zoom(FrameworkElement el, double v, int ms, double originY = 0.5)
    {
        if (el.GetValue(ScaleProperty) is not ScaleTransform s)
        {
            if (el.RenderTransform != Transform.Identity) return;   // 不蓋掉原本就有的動畫
            s = new ScaleTransform(1, 1);
            el.RenderTransformOrigin = new Point(0.5, originY);
            el.RenderTransform = s;
            el.SetValue(ScaleProperty, s);
        }
        s.BeginAnimation(ScaleTransform.ScaleXProperty, To(v, ms, Spring));
        s.BeginAnimation(ScaleTransform.ScaleYProperty, To(v, ms, Spring));
    }

    public static void HookButtons()
    {
        EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.PreviewMouseLeftButtonDownEvent,
            new MouseButtonEventHandler((o, _) => Zoom((FrameworkElement)o, 0.94, 120)));
        EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.PreviewMouseLeftButtonUpEvent,
            new MouseButtonEventHandler((o, _) => Zoom((FrameworkElement)o, 1, 420)));
        EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.MouseLeaveEvent,
            new MouseEventHandler((o, _) => { if (((FrameworkElement)o).GetValue(ScaleProperty) != null) Zoom((FrameworkElement)o, 1, 320); }));
    }

    /// <summary>卡片上跟著滑鼠走的柔光(樣式裡要有名為 Spot 的 Border)。</summary>
    public static void HookSpotlight()
    {
        EventManager.RegisterClassHandler(typeof(ListBoxItem), UIElement.MouseMoveEvent, new MouseEventHandler((o, e) =>
        {
            var item = (ListBoxItem)o;
            if (item.Template?.FindName("Spot", item) is not Border spot) return;
            if (spot.Background is not RadialGradientBrush glow || glow.IsFrozen)
            {
                var c = (Application.Current.TryFindResource("Accent") as SolidColorBrush)?.Color ?? Colors.MediumPurple;
                glow = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, RadiusX = 260, RadiusY = 200 };
                glow.GradientStops.Add(new GradientStop(Color.FromArgb(70, c.R, c.G, c.B), 0));
                glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
                spot.Background = glow;
                spot.BeginAnimation(UIElement.OpacityProperty, To(1, 220, Out));
            }
            glow.Center = glow.GradientOrigin = e.GetPosition(spot);
        }));
        EventManager.RegisterClassHandler(typeof(ListBoxItem), UIElement.MouseLeaveEvent, new MouseEventHandler((o, _) =>
        {
            var item = (ListBoxItem)o;
            if (item.Template?.FindName("Spot", item) is not Border spot) return;
            spot.Background = null;   // 下次進來重建,主題色換了也跟得上
            spot.BeginAnimation(UIElement.OpacityProperty, null);
        }));
    }

    /// <summary>像 macOS Dock:越靠近滑鼠的圖示越大。</summary>
    public static void Dock(Panel host)
    {
        host.MouseMove += (_, e) =>
        {
            foreach (FrameworkElement c in host.Children)
            {
                double d = Math.Abs(e.GetPosition(host).X - c.TranslatePoint(new Point(c.ActualWidth / 2, 0), host).X);
                Zoom(c, 1 + 0.2 * Math.Max(0, 1 - d / 110), 160, 1);
            }
        };
        host.MouseLeave += (_, _) => { foreach (FrameworkElement c in host.Children) Zoom(c, 1, 450, 1); };
    }

    /// <summary>頁面裡的區塊一個接一個滑上來。</summary>
    public static void Enter(FrameworkElement page)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        page.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => { int n = 0; Cascade(page, ref n); }));
        var panel = page as Panel ?? (page as UserControl)?.Content as Panel;
        if (panel == null) return;
        int i = 0;
        foreach (FrameworkElement c in panel.Children)
        {
            if (c.Visibility != Visibility.Visible || c.RenderTransform != Transform.Identity && c.RenderTransform is not TranslateTransform { X: 0, Y: 0 }) continue;
            var t = new TranslateTransform();
            c.RenderTransform = t;
            var delay = TimeSpan.FromMilliseconds(70 * i++);
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(36, 0, TimeSpan.FromMilliseconds(650))
                { BeginTime = delay, EasingFunction = Out });
        }
    }

    /// <summary>清單卡片與捲動頁面裡的區塊,依序飛入。</summary>
    private static void Cascade(DependencyObject node, ref int i)
    {
        for (int n = 0; n < VisualTreeHelper.GetChildrenCount(node) && i < 16; n++)
        {
            var child = VisualTreeHelper.GetChild(node, n);
            if (child is UIElement { IsVisible: false }) continue;
            if (child is ListBox { Name: "AccountList" }) continue;   // 帳號列自己有進場動畫,不重複套
            if (child is ListBoxItem item) Rise(item, i++);
            else if (child is ScrollViewer { Content: Panel p } && p.Children.Count > 1)
                foreach (UIElement c in p.Children) { if (c is FrameworkElement { IsVisible: true } fe && i < 16) Rise(fe, i++); }
            else Cascade(child, ref i);
        }
    }

    private static TranslateTransform? Mover(FrameworkElement el)
    {
        if (el.RenderTransform is TranslateTransform t && !t.IsFrozen) return t;
        if (el.RenderTransform != Transform.Identity) return null;   // 已有別的動畫,不覆蓋
        var made = new TranslateTransform();
        el.RenderTransform = made;
        return made;
    }

    private static void Rise(FrameworkElement el, int i)
    {
        if (el.Opacity <= 0 || Mover(el) is not { } move) return;
        var delay = TimeSpan.FromMilliseconds(120 + 55 * i);
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(44, 0, TimeSpan.FromMilliseconds(700))
            { BeginTime = delay, EasingFunction = Spring });
    }

    /// <summary>滑過清單卡片時輕輕浮起。</summary>
    public static void HookLift()
    {
        static void Lift(object o, double y)
        {
            if (SystemParameters.ClientAreaAnimation && Mover((FrameworkElement)o) is { } m)
                m.BeginAnimation(TranslateTransform.YProperty, To(y, 260, Out));
        }
        EventManager.RegisterClassHandler(typeof(ListBoxItem), UIElement.MouseEnterEvent, new MouseEventHandler((o, _) => Lift(o, -4)));
        EventManager.RegisterClassHandler(typeof(ListBoxItem), UIElement.MouseLeaveEvent, new MouseEventHandler((o, _) => Lift(o, 0)));
    }

    /// <summary>背景幾團緩緩飄動的彩色光。</summary>
    public static void Aurora(Grid root)
    {
        var layer = new Grid { IsHitTestVisible = false, ClipToBounds = true };
        Grid.SetRowSpan(layer, Math.Max(1, root.RowDefinitions.Count));
        Grid.SetColumnSpan(layer, Math.Max(1, root.ColumnDefinitions.Count));
        var spots = new[] { ("a", HorizontalAlignment.Left, VerticalAlignment.Top, 17), ("b", HorizontalAlignment.Right, VerticalAlignment.Center, 23), ("a", HorizontalAlignment.Center, VerticalAlignment.Bottom, 29) };
        foreach (var (key, h, v, sec) in spots)
        {
            var fill = new RadialGradientBrush();
            foreach (var (alpha, at) in new[] { ("1E", 0.0), ("0A", 0.55), ("00", 1.0) })
            {
                var stop = new GradientStop { Offset = at };
                BindingOperations.SetBinding(stop, GradientStop.ColorProperty, Flow.Bind(key + alpha));
                fill.GradientStops.Add(stop);
            }
            var move = new TranslateTransform();
            layer.Children.Add(new Ellipse { Width = 820, Height = 820, Margin = new Thickness(-260), Fill = fill,
                HorizontalAlignment = h, VerticalAlignment = v, RenderTransform = move });
            foreach (var (prop, dist, s) in new[] { (TranslateTransform.XProperty, 180.0, sec), (TranslateTransform.YProperty, 120.0, sec - 6) })
            {
                var a = new DoubleAnimation(-dist, dist, TimeSpan.FromSeconds(s))
                    { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                Timeline.SetDesiredFrameRate(a, 30);
                move.BeginAnimation(prop, a);
            }
        }
        root.Children.Insert(0, layer);
    }
}
