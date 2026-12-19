using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>開場動畫的風格變體:換配色、換標題進場方式(特效層在 Services/IntroFxLayer.cs)。</summary>
public partial class MainWindow
{
    /// <summary>把光暈、閃光、震波、logo 與標題的光換成這個風格的顏色。經典風格不會呼叫。</summary>
    private void ApplyIntroPalette(IntroLook st)
    {
        static Color A(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
        IntroGlow.Fill = new RadialGradientBrush(new GradientStopCollection
        {
            new GradientStop(A(st.Accent, 0x55), 0), new GradientStop(A(st.Accent, 0x22), 0.5), new GradientStop(A(st.Accent, 0x00), 1),
        });
        IntroFlash.Fill = new RadialGradientBrush(new GradientStopCollection
        {
            new GradientStop(Colors.White, 0), new GradientStop(A(st.Accent2, 0x99), 0.3), new GradientStop(A(st.Accent, 0x00), 1),
        });
        IntroShock1.Stroke = new SolidColorBrush(st.Accent2);
        IntroShock2.Stroke = new SolidColorBrush(st.Accent);
        IntroRing.Stroke = new LinearGradientBrush(st.Accent, st.Accent2, 45);
        IntroRing2.Stroke = new SolidColorBrush(st.Accent2);
        IntroLogo.Effect = new DropShadowEffect { Color = st.Accent, BlurRadius = 38, ShadowDepth = 0, Opacity = 0.6 };
        IntroTitle.Effect = new DropShadowEffect { Color = st.Accent, BlurRadius = 22, ShadowDepth = 0, Opacity = 0.45 };
    }

    /// <summary>標題單一字元的進場動畫。drop 就是原本的「從上方落下」。</summary>
    private static void AnimateLetter(string mode, TextBlock tb, ScaleTransform sc, TranslateTransform tt, TimeSpan begin, int i, Random rnd)
    {
        static TimeSpan Ms(double v) => TimeSpan.FromMilliseconds(v);
        static KeyTime K(double ms) => KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms));

        switch (mode)
        {
            case "zoom":   // 從放大的狀態縮回,像迎面衝來
                tb.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Ms(260)) { BeginTime = begin });
                foreach (var prop in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                    sc.BeginAnimation(prop, new DoubleAnimation(3.2, 1, Ms(520))
                    { BeginTime = begin, EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut } });
                break;

            case "rise":   // 從下方升起
                tb.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Ms(300)) { BeginTime = begin });
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(34, 0, Ms(620))
                { BeginTime = begin, EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 } });
                break;

            case "type":   // 打字機:瞬間出現、閃一下、小幅放大回彈
            {
                var op = new DoubleAnimationUsingKeyFrames { BeginTime = begin };
                op.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, K(0)));
                op.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.3, K(70)));
                op.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, K(140)));
                tb.BeginAnimation(UIElement.OpacityProperty, op);
                foreach (var prop in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                    sc.BeginAnimation(prop, new DoubleAnimation(1.25, 1, Ms(160)) { BeginTime = begin });
                break;
            }

            case "glitch": // 閃爍 + 左右抖動,最後定位
            {
                var op = new DoubleAnimationUsingKeyFrames { BeginTime = begin };
                double[] ov = { 1, 0.2, 1, 0.5, 1 };
                for (int k = 0; k < ov.Length; k++) op.KeyFrames.Add(new DiscreteDoubleKeyFrame(ov[k], K(k * 40)));
                tb.BeginAnimation(UIElement.OpacityProperty, op);
                var x = new DoubleAnimationUsingKeyFrames { BeginTime = begin };
                for (int k = 0; k < 4; k++) x.KeyFrames.Add(new DiscreteDoubleKeyFrame(rnd.Next(-16, 17) * (4 - k) / 4.0, K(k * 45)));
                x.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, K(180)));
                tt.BeginAnimation(TranslateTransform.XProperty, x);
                break;
            }

            default:       // drop:原本的樣子
                tb.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Ms(240)) { BeginTime = begin });
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-30, 0, Ms(560))
                { BeginTime = begin, EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 } });
                break;
        }
    }
}
