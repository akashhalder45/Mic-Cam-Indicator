using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Button = System.Windows.Controls.Button;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;

namespace WpfApp1
{
    public class ChartBarItem
    {
        public string AppName { get; set; } = string.Empty;
        public string DurationLabel { get; set; } = string.Empty;
        public double BarWidth { get; set; }
        public SolidColorBrush BarColor { get; set; } = Brushes.ForestGreen;
        public ImageSource? AppIcon { get; set; }
    }

    public partial class MainWindow : Window
    {
        private bool _isSyncing;
        private bool _allowClose;
        private DateTime _currentMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        private DateTime _selectedDate = DateTime.Today;
        private readonly System.Windows.Threading.DispatcherTimer _breathTimer;
        private readonly System.Windows.Threading.DispatcherTimer _liveChartTimer;
        private double _breathPhase;
        private IndicatorColor _currentColor;
        private bool _webcamInUse;
        private bool _micInUse;

        public event Action<IndicatorColor>? ColorChanged;
        public event Action<IndicatorShape>? ShapeChanged;
        public event Action<bool>? DynamicIslandToggled;
        public event Action<bool>? StartupToggled;

        public MainWindow()
        {
            InitializeComponent();
            _breathTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(50)
            };
            _breathTimer.Tick += BreathTimer_Tick;

            _liveChartTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _liveChartTimer.Tick += (_, _) =>
            {
                if (IsVisible && ChartView.Visibility == Visibility.Visible && _selectedDate.Date == DateTime.Today && (_webcamInUse || _micInUse))
                    ShowDayChart(_selectedDate);
            };
            _liveChartTimer.Start();
        }

        private void BreathTimer_Tick(object? sender, EventArgs e)
        {
            _breathPhase += 0.12;
            if (_breathPhase > Math.PI * 2)
                _breathPhase -= Math.PI * 2;

            double opacity = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(_breathPhase));
            var activeBrush = GetActiveIndicatorBrush();

            if (_webcamInUse)
            {
                StatusText.Foreground = activeBrush;
                StatusText.Opacity = opacity;
            }
            if (_micInUse)
            {
                MicStatusText.Foreground = activeBrush;
                MicStatusText.Opacity = opacity;
            }
        }

        private SolidColorBrush GetActiveIndicatorBrush()
        {
            if (_currentColor == IndicatorColor.RGB)
            {
                double r = 0.5 + 0.5 * Math.Sin(_breathPhase);
                double g = 0.5 + 0.5 * Math.Sin(_breathPhase + 2.094);
                double b = 0.5 + 0.5 * Math.Sin(_breathPhase + 4.188);
                return new SolidColorBrush(Color.FromRgb((byte)(r * 220), (byte)(g * 220), (byte)(b * 220)));
            }

            return _currentColor switch
            {
                IndicatorColor.Red => new SolidColorBrush(Color.FromRgb(220, 38, 38)),
                IndicatorColor.Green => new SolidColorBrush(Color.FromRgb(22, 163, 74)),
                IndicatorColor.Blue => new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                IndicatorColor.Yellow => new SolidColorBrush(Color.FromRgb(202, 138, 4)),
                _ => new SolidColorBrush(Color.FromRgb(22, 163, 74))
            };
        }

        public void SyncState(IndicatorColor color, IndicatorShape shape, bool webcamInUse, bool micInUse, bool showDynamicIsland, bool startOnStartup)
        {
            _isSyncing = true;
            try
            {
                ColorCombo.SelectedIndex = (int)color;
                ShapeCombo.SelectedIndex = (int)shape;

                DynamicIslandToggle.IsChecked = showDynamicIsland;
                StartupToggle.IsChecked = startOnStartup;
                _currentColor = color;
                _webcamInUse = webcamInUse;
                _micInUse = micInUse;

                StatusText.Text = webcamInUse ? "Camera: In Use" : "Camera: Idle";
                MicStatusText.Text = micInUse ? "Mic: In Use" : "Mic: Idle";

                var idleBrush = new SolidColorBrush(Color.FromRgb(26, 26, 31));
                if (!webcamInUse)
                {
                    StatusText.Foreground = idleBrush;
                    StatusText.Opacity = 1.0;
                }
                if (!micInUse)
                {
                    MicStatusText.Foreground = idleBrush;
                    MicStatusText.Opacity = 1.0;
                }

                if (webcamInUse || micInUse)
                {
                    if (!_breathTimer.IsEnabled)
                        _breathTimer.Start();
                }
                else
                {
                    _breathTimer.Stop();
                }
            }
            finally
            {
                _isSyncing = false;
            }
        }

        public void ForceClose()
        {
            _allowClose = true;
            Close();
        }

        private void ExpandButton_Click(object sender, RoutedEventArgs e)
        {
            bool expanding = RightPanel.Visibility != Visibility.Visible;
            RightPanel.Visibility = expanding ? Visibility.Visible : Visibility.Collapsed;
            ExpandButton.Content = expanding ? "‹" : "›";

            if (expanding)
            {
                ShowCalendarView();
            }
        }

        private void PrevMonth_Click(object sender, RoutedEventArgs e)
        {
            _currentMonth = _currentMonth.AddMonths(-1);
            UsageHistoryStore.SaveIfDirty();
            RenderCalendar();
        }

        private void NextMonth_Click(object sender, RoutedEventArgs e)
        {
            _currentMonth = _currentMonth.AddMonths(1);
            UsageHistoryStore.SaveIfDirty();
            RenderCalendar();
        }

        private void BackToCalendar_Click(object sender, RoutedEventArgs e)
        {
            ShowCalendarView();
        }

        private void ShowCalendarView()
        {
            UsageHistoryStore.SaveIfDirty();
            ChartView.Visibility = Visibility.Collapsed;
            CalendarView.Visibility = Visibility.Visible;
            RenderCalendar();
        }

        private void RenderCalendar()
        {
            MonthTitle.Text = _currentMonth.ToString("MMMM yyyy");
            CalendarGrid.Children.Clear();

            int daysInMonth = DateTime.DaysInMonth(_currentMonth.Year, _currentMonth.Month);
            int startDayOfWeek = (int)_currentMonth.DayOfWeek;

            for (int i = 0; i < startDayOfWeek; i++)
            {
                CalendarGrid.Children.Add(new Border());
            }

            for (int day = 1; day <= daysInMonth; day++)
            {
                var date = new DateTime(_currentMonth.Year, _currentMonth.Month, day);
                var data = UsageHistoryStore.GetDay(date);
                bool hasData = data != null && data.TotalSeconds > 0;

                var dayText = new TextBlock
                {
                    Text = day.ToString(),
                    FontSize = 11.5,
                    FontWeight = (hasData || date == DateTime.Today) ? FontWeights.Bold : FontWeights.SemiBold,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = hasData
                        ? Brushes.White
                        : date == DateTime.Today
                            ? new SolidColorBrush(Color.FromRgb(26, 115, 232))
                            : new SolidColorBrush(Color.FromRgb(26, 26, 31))
                };

                var btn = new Button
                {
                    Content = dayText,
                    Margin = new Thickness(1.5),
                    Padding = new Thickness(0, 3, 0, 3),
                    Height = 28,
                    Background = hasData
                        ? new SolidColorBrush(Color.FromRgb(16, 185, 129))
                        : new SolidColorBrush(Color.FromRgb(248, 248, 250)),
                    BorderBrush = date == DateTime.Today
                        ? new SolidColorBrush(Color.FromRgb(26, 115, 232))
                        : hasData
                            ? new SolidColorBrush(Color.FromRgb(5, 150, 105))
                            : new SolidColorBrush(Color.FromRgb(230, 230, 236)),
                    BorderThickness = new Thickness(date == DateTime.Today ? 1.5 : 1),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Tag = date
                };
                btn.Click += DateButton_Click;
                CalendarGrid.Children.Add(btn);
            }
        }

        private void DateButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is DateTime date)
            {
                ShowDayChart(date);
            }
        }

        private void ShowDayChart(DateTime date)
        {
            _selectedDate = date;
            CalendarView.Visibility = Visibility.Collapsed;
            ChartView.Visibility = Visibility.Visible;
            ChartDateTitle.Text = date.ToString("MMM dd, yyyy");

            var data = UsageHistoryStore.GetDay(date);
            if (data == null || data.Apps.Count == 0)
            {
                ChartSummaryText.Text = "No record found.";
                ChartItems.ItemsSource = null;
                return;
            }

            ChartSummaryText.Text = $"Total: {UsageHistoryStore.FormatDuration(data.TotalSeconds)}  •  {data.AppCount} app(s)";

            double maxSeconds = data.Apps.Values.Max(a => Math.Max(a.CameraSeconds, a.MicSeconds));
            if (maxSeconds <= 0) maxSeconds = 1;

            var palette = new[]
            {
                Color.FromRgb(40, 180, 99),   // Green
                Color.FromRgb(52, 152, 219),  // Blue
                Color.FromRgb(155, 89, 182),  // Purple
                Color.FromRgb(230, 126, 34),  // Orange
                Color.FromRgb(231, 76, 60),   // Red
                Color.FromRgb(26, 188, 156),  // Teal
                Color.FromRgb(241, 196, 15),  // Yellow
                Color.FromRgb(52, 73, 94)     // Slate
            };

            var items = new List<ChartBarItem>();
            int colorIndex = 0;
            foreach (var app in data.Apps.Values.OrderByDescending(a => Math.Max(a.CameraSeconds, a.MicSeconds)))
            {
                double secs = Math.Max(app.CameraSeconds, app.MicSeconds);
                var barColor = palette[colorIndex % palette.Length];
                colorIndex++;

                items.Add(new ChartBarItem
                {
                    AppName = UsageHistoryStore.FormatAppName(app.AppName),
                    DurationLabel = UsageHistoryStore.FormatDuration(secs),
                    BarWidth = Math.Max(12, (secs / maxSeconds) * 340.0),
                    BarColor = new SolidColorBrush(barColor),
                    AppIcon = AppIconHelper.GetAppIcon(app.ExePath, app.AppName)
                });
            }

            ChartItems.ItemsSource = items;
        }

        private void ColorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncing)
                return;

            if (ColorCombo.SelectedItem is ComboBoxItem item && item.Tag is string tag && Enum.TryParse<IndicatorColor>(tag, out var color))
                ColorChanged?.Invoke(color);
        }

        private void ShapeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncing)
                return;

            if (ShapeCombo.SelectedItem is ComboBoxItem item && item.Tag is string tag && Enum.TryParse<IndicatorShape>(tag, out var shape))
                ShapeChanged?.Invoke(shape);
        }

        private void DynamicIslandToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_isSyncing)
                return;

            DynamicIslandToggled?.Invoke(DynamicIslandToggle.IsChecked == true);
        }

        private void StartupToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_isSyncing)
                return;

            StartupToggled?.Invoke(StartupToggle.IsChecked == true);
        }

        private void AboutButton_Click(object sender, RoutedEventArgs e)
        {
            var about = new AboutWindow { Owner = this };
            about.ShowDialog();
        }

        private void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            var result = System.Windows.MessageBox.Show(
                this,
                "Are you sure you want to reset all settings to default and delete all usage history?",
                "Reset Application Data",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes)
                return;

            var defaults = new AppSettings();
            defaults.Save();
            UsageHistoryStore.ClearAll();

            _isSyncing = true;
            ColorCombo.SelectedIndex = (int)defaults.WebcamColor;
            ShapeCombo.SelectedIndex = (int)defaults.Shape;
            DynamicIslandToggle.IsChecked = defaults.ShowDynamicIsland;
            StartupToggle.IsChecked = false;
            _isSyncing = false;

            ColorChanged?.Invoke(defaults.WebcamColor);
            ShapeChanged?.Invoke(defaults.Shape);
            DynamicIslandToggled?.Invoke(defaults.ShowDynamicIsland);
            StartupToggled?.Invoke(false);

            ShowCalendarView();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            base.OnClosing(e);
        }
    }
}
