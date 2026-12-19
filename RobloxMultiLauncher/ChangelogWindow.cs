using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>更新日誌視窗:列出每個版本更新了什麼。更新後第一次開啟會自動跳出新內容。</summary>
public sealed class ChangelogWindow : Window
{
    /// <param name="whatsNew">true = 更新後的「這次更新了什麼」(只列沒看過的);false = 完整日誌。</param>
    public static void Open(Window? owner, bool whatsNew)
    {
        var list = whatsNew ? Changelog.Unseen() : Changelog.All.ToList();
        if (list.Count == 0) list = Changelog.All.Take(1).ToList();
        Changelog.MarkSeen();
        new ChangelogWindow(list, whatsNew)
        {
            Owner = owner,
            Topmost = owner?.Topmost ?? true,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
        }.ShowDialog();
    }

    private static string L(string zh, string en) => Loc.IsEn ? en : zh;

    private static (Color Fg, string Zh, string En) KindStyle(ChangeKind k) => k switch
    {
        ChangeKind.New => (Color.FromRgb(0x3D, 0xDC, 0x97), "新增", "New"),
        ChangeKind.Fix => (Color.FromRgb(0xFF, 0x8A, 0x3D), "修正", "Fixed"),
        _ => (Color.FromRgb(0x5F, 0xD0, 0xF0), "改進", "Improved"),
    };

    private ChangelogWindow(List<Release> releases, bool whatsNew)
    {
        Title = L("更新日誌", "Changelog");
        Width = 640; Height = 660;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI, Microsoft JhengHei UI");
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        // ── 標題列 ──
        var head = new Grid { Margin = new Thickness(26, 22, 20, 12), Background = Brushes.Transparent };
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock
        {
            Text = whatsNew ? L("✨ 更新內容", "✨ What's New") : L("📜 更新日誌", "📜 Changelog"),
            FontSize = 26, FontWeight = FontWeights.Bold, Foreground = Th.Brush("TextMain"),
        });
        titles.Children.Add(new TextBlock
        {
            Text = (whatsNew ? L("已更新到 v", "Updated to v") : L("目前版本 v", "Current version v")) + AppConfig.VersionText,
            FontSize = 13, Margin = new Thickness(0, 4, 0, 0), Foreground = Th.Brush("TextDim"),
        });
        head.Children.Add(titles);
        var x = new Button
        {
            Content = "\uE711", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Width = 34, Height = 34,
            Foreground = Th.Brush("TextDim"), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Top,
        };
        x.Click += (_, _) => Close();
        Grid.SetColumn(x, 1);
        head.Children.Add(x);
        head.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is not Button) { try { DragMove(); } catch { } } };

        // ── 內容 ──
        var list = new StackPanel { Margin = new Thickness(26, 6, 26, 14) };
        int i = 0;
        foreach (var r in releases) list.Children.Add(Card(r, i++));
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list };

        // ── 底部 ──
        var ok = new Button
        {
            Content = L("太棒了,關閉", "Got it"), Style = (Style)Application.Current.FindResource("BtnPrimary"),
            Width = 200, Height = 46, FontSize = 15, IsDefault = true, Cursor = Cursors.Hand,
            Margin = new Thickness(0, 6, 0, 22), HorizontalAlignment = HorizontalAlignment.Center,
        };
        ok.Click += (_, _) => Close();

        var rows = new Grid();
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rows.RowDefinitions.Add(new RowDefinition());
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rows.Children.Add(head);
        Grid.SetRow(scroll, 1); rows.Children.Add(scroll);
        Grid.SetRow(ok, 2); rows.Children.Add(ok);

        Content = new Border
        {
            CornerRadius = new CornerRadius(24), Background = Th.Brush("Bg"), Child = rows, Margin = new Thickness(0),
            BorderThickness = new Thickness(1.5), BorderBrush = Flow.Brush("a66"), ClipToBounds = true,
        };
    }

    private static Border Card(Release r, int index)
    {
        var tr = new TranslateTransform(0, 16);
        var card = new Border
        {
            CornerRadius = new CornerRadius(16), Background = Th.Brush("Card"), Padding = new Thickness(18, 16, 18, 14),
            Margin = new Thickness(0, 0, 0, 12), Opacity = 0, RenderTransform = tr,
        };
        var col = new StackPanel();

        var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        top.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(10), Background = Th.Brush("Card2"), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 10, 0),
            Child = new TextBlock { Text = "v" + r.Version, FontWeight = FontWeights.Bold, FontSize = 14, Foreground = Th.Brush("Cream") },
        });
        top.Children.Add(new TextBlock { Text = r.Date, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Foreground = Th.Brush("TextDim") });
        col.Children.Add(top);
        col.Children.Add(new TextBlock
        {
            Text = L(r.TitleZh, r.TitleEn), FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
            Foreground = Th.Brush("TextMain"), Margin = new Thickness(0, 4, 0, 10),
        });

        foreach (var c in r.Items)
        {
            var (fg, zh, en) = KindStyle(c.Kind);
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8), Height = 22, Width = 54, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(46, fg.R, fg.G, fg.B)), Margin = new Thickness(0, 1, 0, 0),
                Child = new TextBlock { Text = L(zh, en), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(fg), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            });
            var text = new TextBlock { Text = L(c.Zh, c.En), FontSize = 13.5, TextWrapping = TextWrapping.Wrap, LineHeight = 20, Foreground = Th.Brush("TextMain"), Opacity = .92 };
            Grid.SetColumn(text, 1); row.Children.Add(text);
            col.Children.Add(row);
        }
        card.Child = col;

        var begin = TimeSpan.FromMilliseconds(120 + index * 110);
        card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(380)) { BeginTime = begin });
        tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(520)) { BeginTime = begin, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        return card;
    }
}
