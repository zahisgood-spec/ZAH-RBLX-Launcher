using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace RobloxMultiLauncher.Services;

/// <summary>Ctrl+K 指令面板:輸入關鍵字,用 ↑↓ 與 Enter 直接換頁或執行功能,Esc 關閉。</summary>
public static class Palette
{
    private static Grid? _scrim;

    private static Brush Res(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;

    public static void Toggle(Grid root, IReadOnlyList<(string Title, string Hint, Action Run)> items, string? heading = null)
    {
        if (_scrim != null) { Close(root); return; }

        var scrim = new Grid { Background = new SolidColorBrush(Color.FromArgb(150, 6, 6, 9)), Opacity = 0 };
        Panel.SetZIndex(scrim, 1000);
        Grid.SetRowSpan(scrim, Math.Max(1, root.RowDefinitions.Count));
        Grid.SetColumnSpan(scrim, Math.Max(1, root.ColumnDefinitions.Count));

        var box = new TextBox
        {
            FontSize = 17, Padding = new Thickness(6, 8, 6, 8), BorderThickness = new Thickness(0), Background = Brushes.Transparent,
            Foreground = Res("TextMain", Brushes.White), CaretBrush = Res("Accent", Brushes.White),
        };
        var hint = new TextBlock
        {
            Text = heading ?? "輸入指令…(↑↓ 選擇 · Enter 執行 · Esc 關閉)", FontSize = 11, Margin = new Thickness(8, 0, 0, 8),
            Foreground = Res("TextDim", Brushes.Gray), IsHitTestVisible = false,
        };
        var rows = new StackPanel();
        var stack = new StackPanel();
        stack.Children.Add(box);
        stack.Children.Add(hint);
        stack.Children.Add(new Border { Height = 1, Background = Res("Line", Brushes.DimGray), Margin = new Thickness(0, 0, 0, 8) });
        stack.Children.Add(rows);

        var pop = new ScaleTransform(.96, .96);
        var card = new Border
        {
            Width = 540, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 110, 0, 0), Padding = new Thickness(14), CornerRadius = new CornerRadius(18),
            Background = Res("Card", Brushes.Black), BorderBrush = Res("Line", Brushes.DimGray), BorderThickness = new Thickness(1),
            RenderTransformOrigin = new Point(.5, 0), RenderTransform = pop, Child = stack,
            Effect = new DropShadowEffect { BlurRadius = 50, ShadowDepth = 12, Opacity = .55, Color = Colors.Black },
        };
        scrim.Children.Add(card);

        int selected = 0;
        var shown = new List<(string Title, string Hint, Action Run)>();
        var rowBorders = new List<Border>();

        void Paint()
        {
            var sp = Themes.Current.Cols[K.Spark];   // 選取列的底色跟著主題
            for (int i = 0; i < rowBorders.Count; i++)
                rowBorders[i].Background = i == selected ? new SolidColorBrush(Color.FromArgb(46, sp.R, sp.G, sp.B)) : Brushes.Transparent;
        }
        void Run(int index)
        {
            if (index < 0 || index >= shown.Count) return;
            var action = shown[index].Run;
            Close(root);
            action();
        }
        void Rebuild()
        {
            string q = box.Text.Trim();
            shown.Clear(); rows.Children.Clear(); rowBorders.Clear();
            foreach (var it in items)
                if (q.Length == 0 || it.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || it.Hint.Contains(q, StringComparison.OrdinalIgnoreCase))
                    shown.Add(it);
            selected = 0;
            for (int i = 0; i < shown.Count; i++)
            {
                int index = i;
                var line = new Grid();
                line.Children.Add(new TextBlock { Text = Loc.T(shown[i].Title), FontSize = 14, Foreground = Res("TextMain", Brushes.White) });
                line.Children.Add(new TextBlock
                {
                    Text = shown[i].Hint.Split(' ').LastOrDefault(w => w.StartsWith("Ctrl")) ?? "", FontSize = 11,
                    HorizontalAlignment = HorizontalAlignment.Right, Foreground = Res("TextDim", Brushes.Gray),
                });
                var row = new Border { Padding = new Thickness(10, 9, 10, 9), CornerRadius = new CornerRadius(9), Child = line, Cursor = Cursors.Hand };
                row.MouseEnter += (_, _) => { selected = index; Paint(); };
                row.MouseLeftButtonUp += (_, _) => Run(index);
                rowBorders.Add(row);
                rows.Children.Add(row);
            }
            if (shown.Count == 0)
                rows.Children.Add(new TextBlock { Text = "找不到符合的指令", Margin = new Thickness(10, 8, 0, 8), Foreground = Res("TextDim", Brushes.Gray) });
            Paint();
        }

        box.TextChanged += (_, _) => Rebuild();
        box.PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Down: if (shown.Count > 0) { selected = (selected + 1) % shown.Count; Paint(); } e.Handled = true; break;
                case Key.Up: if (shown.Count > 0) { selected = (selected + shown.Count - 1) % shown.Count; Paint(); } e.Handled = true; break;
                case Key.Enter: Run(selected); e.Handled = true; break;
                case Key.Escape: Close(root); e.Handled = true; break;
            }
        };
        scrim.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == scrim) Close(root); };

        Rebuild();
        root.Children.Add(scrim);
        _scrim = scrim;
        scrim.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        var spring = new DoubleAnimation(.96, 1, TimeSpan.FromMilliseconds(380)) { EasingFunction = new BackEase { Amplitude = .5, EasingMode = EasingMode.EaseOut } };
        pop.BeginAnimation(ScaleTransform.ScaleXProperty, spring);
        pop.BeginAnimation(ScaleTransform.ScaleYProperty, spring);
        scrim.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() => Keyboard.Focus(box)));
    }

    private static void Close(Grid root)
    {
        var scrim = _scrim;
        if (scrim == null) return;
        _scrim = null;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120));
        fade.Completed += (_, _) => root.Children.Remove(scrim);
        scrim.IsHitTestVisible = false;
        scrim.BeginAnimation(UIElement.OpacityProperty, fade);
    }
}
