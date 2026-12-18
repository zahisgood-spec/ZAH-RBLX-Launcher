using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>在真正的主畫面上做教學:切到該頁、把重點框起來、旁邊放說明。</summary>
public partial class MainWindow
{
    private void HookTour()
    {
        Loaded += (_, _) =>
        {
            if (!WelcomeWindow.TourRequested) return;
            var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            wait.Tick += (_, _) =>
            {
                if (Intro.Visibility == Visibility.Visible) return;   // 等開場動畫播完
                wait.Stop();
                StartTour();
            };
            wait.Start();
        };
    }

    private void StartTour()
    {
        var steps = new (string Page, Func<FrameworkElement> Target, string Zh, string ZhText, string En, string EnText)[]
        {
            ("accounts", () => PageHost, "帳號清單", "按「新增帳號」登入 Roblox,帳號會列在這裡。\n請只新增你自己的帳號。", "Your accounts", "Press Add account to sign in. Accounts appear here.\nOnly add your own."),
            ("accounts", () => SideBar, "啟動設定", "先關閉所有 Roblox,等連線狀態變綠色。\n在這裡選遊戲、進入方式,再全部啟動。", "Launch panel", "Close Roblox and wait for green status.\nPick a game and join mode, then launch."),
            ("accounts", () => (FrameworkElement)NavHost.Parent, "底部導覽列", "所有頁面都從這裡切換。", "Navigation Dock", "Switch between every page here."),
            ("games", () => PageHost, "探索遊戲", "瀏覽熱門、最近遊玩和收藏,也可以搜尋。", "Discover games", "Popular, recent and favorites, plus search."),
            ("tools", () => PageHost, "工具箱", "連點器、按鍵連按、效能調整與檔案清理。", "Tools", "Auto clicker, key repeat, performance and cleanup."),
            ("log", () => PageHost, "啟動紀錄", "啟動失敗時,來這裡看原因。", "Launch log", "If a launch fails, the reason is here."),
            ("settings", () => PageHost, "設定", "語言、音效、開場動畫和冷卻秒數。", "Settings", "Language, sound, intro and cooldown."),
        };

        var shade = new System.Windows.Shapes.Path { Fill = new SolidColorBrush(Color.FromArgb(190, 0, 0, 0)) };
        var frame = new Border { BorderThickness = new Thickness(3), BorderBrush = Flow.Brush("aFF"), CornerRadius = new CornerRadius(22),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        var card = new Border { Width = 380, Padding = new Thickness(26), CornerRadius = new CornerRadius(24),
            Background = new SolidColorBrush(Color.FromRgb(21, 19, 43)), BorderBrush = Flow.Brush("a99"), BorderThickness = new Thickness(1.5),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var layer = new Grid();
        layer.Children.Add(shade); layer.Children.Add(frame); layer.Children.Add(card);
        Grid.SetRowSpan(layer, Math.Max(1, RootGrid.RowDefinitions.Count));
        Panel.SetZIndex(layer, 999);
        RootGrid.Children.Add(layer);

        int i = 0;
        void Finish()
        {
            RootGrid.Children.Remove(layer);
            WelcomeWindow.TourRequested = false;
            ShowPage("accounts");
        }

        void Place()
        {
            if (!RootGrid.Children.Contains(layer)) return;
            var el = steps[i].Target();
            var r = el.TransformToVisual(RootGrid).TransformBounds(new Rect(el.RenderSize));
            r.Inflate(3, 3);
            double w = RootGrid.ActualWidth, h = RootGrid.ActualHeight;
            shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, w, h)), new RectangleGeometry(r, 22, 22));
            frame.Margin = new Thickness(r.X, r.Y, 0, 0); frame.Width = r.Width; frame.Height = r.Height;

            card.Measure(new Size(card.Width, h));
            double ch = card.DesiredSize.Height, x, y;
            if (r.Width > w / 2 && r.Height > h / 2) { x = w - card.Width - 40; y = h - ch - 130; }   // 整頁:放右下
            else if (r.Height < 140) { x = (w - card.Width) / 2; y = r.Y - ch - 20; }                  // Dock:放上方
            else { x = r.Right + 24; y = (h - ch) / 2; }                                               // 側欄:放右邊
            card.Margin = new Thickness(x, Math.Max(20, y), 0, 0);
        }

        void Show()
        {
            var s = steps[i];
            bool en = Loc.IsEn, last = i == steps.Length - 1;
            ShowPage(s.Page);

            var body = new StackPanel();
            body.Children.Add(new TextBlock { Text = $"{i + 1} / {steps.Length}", Foreground = Flow.Brush("aFF"), FontSize = 13 });
            body.Children.Add(new TextBlock { Text = en ? s.En : s.Zh, Foreground = Brushes.White, FontSize = 26, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 8) });
            body.Children.Add(new TextBlock { Text = en ? s.EnText : s.ZhText, Foreground = Brushes.White, Opacity = 0.75, FontSize = 14, LineHeight = 23, TextWrapping = TextWrapping.Wrap });
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
            void Add(string label, string style, Action act)
            {
                var b = new Button { Content = label, Style = (Style)FindResource(style), Margin = new Thickness(8, 0, 0, 0) };
                b.Click += (_, _) => act();
                row.Children.Add(b);
            }
            if (!last) Add(en ? "Skip" : "跳過", "BtnBase", Finish);
            if (i > 0) Add(en ? "Back" : "上一步", "BtnBase", () => { i--; Show(); });
            Add(last ? (en ? "Done" : "完成") : (en ? "Next" : "下一步"), "BtnPrimary", () => { if (last) Finish(); else { i++; Show(); } });
            body.Children.Add(row);
            card.Child = body;

            // 等換頁排版完成再量位置
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Place);
            card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400)));
        }

        RootGrid.SizeChanged += (_, _) => Place();
        Show();
    }
}
