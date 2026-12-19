using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>自動更新時的下載進度視窗(深色風格,跟提示視窗一致)。</summary>
internal sealed class UpdateProgressWindow : Window
{
    private readonly ProgressBar _bar;
    private readonly TextBlock _status;
    private readonly Button _cancel;
    private bool _closing;

    public CancellationTokenSource Cts { get; } = new();

    public UpdateProgressWindow()
    {
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        Title = Loc.T("正在下載更新");
        Width = 420;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        Owner = owner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        FontFamily = new FontFamily("Microsoft JhengHei UI");
        Foreground = new SolidColorBrush(Color.FromRgb(245, 245, 247));
        Topmost = true;

        var panel = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(21, 19, 43)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(58, 58, 60)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(22),
            Margin = new Thickness(14),
            Effect = new DropShadowEffect { Color = Color.FromRgb(0, 0, 0), BlurRadius = 24, ShadowDepth = 5, Opacity = .42 }
        };
        var layout = new StackPanel();

        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
        header.Children.Add(new Border { Width = 4, Height = 24, Background = new SolidColorBrush(Color.FromRgb(180, 92, 255)), CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 10, 0) });
        header.Children.Add(new TextBlock { Text = Loc.T("正在下載更新"), FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White });
        layout.Children.Add(header);

        _bar = new ProgressBar
        {
            Height = 8, Minimum = 0, Maximum = 100, IsIndeterminate = true,
            BorderThickness = new Thickness(0),
            Foreground = new SolidColorBrush(Color.FromRgb(180, 92, 255)),
            Background = new SolidColorBrush(Color.FromRgb(36, 33, 63))
        };
        layout.Children.Add(_bar);

        _status = new TextBlock { Text = Loc.T("連線中…"), FontSize = 13, Margin = new Thickness(0, 12, 0, 18), Foreground = new SolidColorBrush(Color.FromRgb(200, 200, 210)) };
        layout.Children.Add(_status);

        _cancel = new Button
        {
            Content = Loc.T("取消"), MinWidth = 94, Height = 34, Padding = new Thickness(14, 5, 14, 5),
            HorizontalAlignment = HorizontalAlignment.Right, Cursor = Cursors.Hand, FontSize = 13,
            Background = new SolidColorBrush(Color.FromRgb(36, 33, 63)), Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(72, 72, 74)), BorderThickness = new Thickness(1)
        };
        _cancel.Click += (_, _) => { try { Cts.Cancel(); } catch { } };
        layout.Children.Add(_cancel);

        panel.Child = layout;
        Content = panel;
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) { try { DragMove(); } catch { } } };
    }

    /// <summary>更新下載進度(UI 執行緒呼叫)。</summary>
    public void Report(long done, long total)
    {
        if (total > 0)
        {
            _bar.IsIndeterminate = false;
            double pct = Math.Min(100, done * 100.0 / total);
            _bar.Value = pct;
            _status.Text = $"{done / 1048576.0:0.0} / {total / 1048576.0:0.0} MB  ({pct:0}%)";
        }
        else
        {
            _bar.IsIndeterminate = true;
            _status.Text = $"{done / 1048576.0:0.0} MB";
        }
    }

    /// <summary>下載完成、進入安裝階段:進度條改成跑馬燈、不能再取消。</summary>
    public void SetBusy(string text)
    {
        _bar.IsIndeterminate = true;
        _status.Text = text;
        _cancel.IsEnabled = false;
    }

    /// <summary>關閉視窗但不要把它當成「使用者取消」。</summary>
    public void CloseQuietly()
    {
        _closing = true;
        try { Close(); } catch { }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (!_closing) { try { Cts.Cancel(); } catch { } }   // 使用者直接關掉視窗 = 取消下載
    }
}
