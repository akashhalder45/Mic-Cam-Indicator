using System;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Color = System.Windows.Media.Color;

namespace WpfApp1
{
    public partial class DynamicIslandWindow : Window
    {
        private readonly DispatcherTimer _hideTimer;

        public DynamicIslandWindow(IndicatorColor colorChoice, string message = "Camera is in use", string? exePath = null)
        {
            InitializeComponent();

            // Position at top-center of primary screen
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
            Top = 12;

            AlertText.Text = message;
            IndicatorDot.Fill = new SolidColorBrush(GetMediaColor(colorChoice));
            LoadAppLogo(exePath);

            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.0) };
            _hideTimer.Tick += (_, _) =>
            {
                _hideTimer.Stop();
                AnimateOut();
            };

            Loaded += (_, _) => AnimateIn();
        }

        private void AnimateIn()
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var duration = TimeSpan.FromMilliseconds(320);

            PillScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.4, 1.0, duration) { EasingFunction = ease });
            PillScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.4, 1.0, duration) { EasingFunction = ease });
            PillTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-30, 0, duration) { EasingFunction = ease });
            PillBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, duration) { EasingFunction = ease });

            // Subtle flash on the indicator dot
            var flashAnim = new DoubleAnimation(1.0, 0.25, TimeSpan.FromMilliseconds(350))
            {
                AutoReverse = true,
                RepeatBehavior = new RepeatBehavior(3)
            };
            IndicatorDot.BeginAnimation(OpacityProperty, flashAnim);

            _hideTimer.Start();
        }

        private void AnimateOut()
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            var duration = TimeSpan.FromMilliseconds(260);

            var fadeOut = new DoubleAnimation(1.0, 0.0, duration) { EasingFunction = ease };
            fadeOut.Completed += (_, _) => Close();

            PillScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.4, duration) { EasingFunction = ease });
            PillScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.4, duration) { EasingFunction = ease });
            PillTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -30, duration) { EasingFunction = ease });
            PillBorder.BeginAnimation(OpacityProperty, fadeOut);
        }

        private void LoadAppLogo(string? exePath)
        {
            var icon = AppIconHelper.GetAppIcon(exePath);
            if (icon != null)
            {
                AppLogo.Source = icon;
                AppLogo.Visibility = Visibility.Visible;
            }
        }

        private static Color GetMediaColor(IndicatorColor colorChoice)
        {
            return colorChoice switch
            {
                IndicatorColor.Red => Color.FromRgb(255, 48, 48),
                IndicatorColor.Green => Color.FromRgb(40, 220, 80),
                IndicatorColor.Blue => Color.FromRgb(50, 140, 255),
                IndicatorColor.Yellow => Color.FromRgb(255, 215, 30),
                IndicatorColor.RGB => Color.FromRgb(90, 200, 255),
                _ => Color.FromRgb(40, 220, 80)
            };
        }
    }
}

