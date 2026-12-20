using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>
/// 桌面通知小視窗:多開器在背景或縮小時,在螢幕右下角跳出來(不搶焦點、不會出現在工作列),
/// 點一下就回到多開器,約 9 秒後自動消失。同時最多顯示 4 則,新的在最下面。
/// </summary>
internal sealed class NotifyPopup : Window
{
    private const double W = 340;
    private static readonly List<NotifyPopup> Open = new();

    private readonly DispatcherTimer _life = new() { Interval = TimeSpan.FromSeconds(9) };
    private readonly Action? _onClick;
    private bool _closing;

    public static void Pop(string title, string body, string kind, Action? onClick)
    {
        while (Open.Count >= 4) Open[0].Dismiss();
        var p = new NotifyPopup(title, body, kind, onClick);
        Open.Add(p);
        p.Show();
        Reflow();
    }

    public static void CloseAll()
    {
        foreach (var p in Open.ToList()) p.Dismiss();
    }

    private NotifyPopup(string title, string body, string kind, Action? onClick)
    {
        _onClick = onClick;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        Width = W;
        SizeToContent = SizeToContent.Height;
        FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI, Microsoft JhengHei UI");

        string accentKey = kind switch { "ok" => "Good", "warn" => "Warn", "err" => "Danger", _ => "Accent" };
        string glyph = kind switch { "ok" => "\uE73E", "warn" => "\uE7BA", "err" => "\uE711", _ => "\uE946" };
        var accent = PresetUi.Res(accentKey);

        var icon = new TextBlock
        {
            Text = glyph, FontFamily = PresetUi.IconFont, FontSize = 18, Foreground = accent,
            Margin = new Thickness(0, 2, 12, 0), VerticalAlignment = VerticalAlignment.Top,
        };
        var texts = new StackPanel();
        texts.Children.Add(new TextBlock
        {
            Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = Th.Brush("TextMain"),
        });
        texts.Children.Add(new TextBlock
        {
            Text = body, FontSize = 12.5, LineHeight = 18, TextWrapping = TextWrapping.Wrap, MaxHeight = 72,
            Margin = new Thickness(0, 4, 0, 0), Foreground = Th.Brush("TextDim"),
        });
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(icon);
        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);

        var card = new Border
        {
            Margin = new Thickness(8), CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 14, 16, 14),
            Background = Th.Brush("Card"), BorderBrush = accent, BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand, Child = row,
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.45, Color = Colors.Black },
        };
        card.MouseLeftButtonUp += (_, _) =>
        {
            var cb = _onClick;
            Dismiss();
            try { cb?.Invoke(); } catch { }
        };
        card.MouseEnter += (_, _) => _life.Stop();
        card.MouseLeave += (_, _) => { if (!_closing) _life.Start(); };
        Content = card;

        _life.Tick += (_, _) => Dismiss();
        _life.Start();
        SizeChanged += (_, _) => Reflow();

        Opacity = 0;
        Loaded += (_, _) => BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
    }

    private void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        _life.Stop();
        Open.Remove(this);
        Reflow();
        try { Close(); } catch { }
    }

    /// <summary>從工作區右下角往上疊,最新的在最下面。</summary>
    private static void Reflow()
    {
        var wa = SystemParameters.WorkArea;
        double y = wa.Bottom;
        for (int i = Open.Count - 1; i >= 0; i--)
        {
            var p = Open[i];
            double h = p.ActualHeight > 0 ? p.ActualHeight : 88;
            y -= h;
            p.Left = wa.Right - W;
            p.Top = y;
        }
    }
}
