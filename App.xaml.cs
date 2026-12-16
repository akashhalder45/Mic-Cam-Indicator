using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;
using Application = System.Windows.Application;

namespace WpfApp1
{
    public partial class App : Application
    {
        private const string MutexName = "MicAndCamIndicator_SingleInstance_Mutex";
        private const string ShowEventName = "MicAndCamIndicator_ShowWindow_Event";

        private Mutex? _instanceMutex;
        private EventWaitHandle? _showEvent;
        private CancellationTokenSource? _listenerCts;

        private NotifyIcon? _notifyIcon;
        private MainWindow? _mainWindow;
        private AppSettings _settings = new();
        private DispatcherTimer? _pollTimer;
        private DispatcherTimer? _animTimer;

        private bool _webcamInUse;
        private bool _micInUse;
        private int _saveTickCounter;
        private double _breathPhase;
        private double _rgbHue;

        // Menu items for updating checkmarks

        protected override void OnStartup(StartupEventArgs e)
        {
            _instanceMutex = new Mutex(true, MutexName, out bool createdNew);
            if (!createdNew)
            {
                try
                {
                    using var existingEvent = EventWaitHandle.OpenExisting(ShowEventName);
                    existingEvent.Set();
                }
                catch
                {
                    // Ignore if event isn't ready
                }

                Shutdown();
                return;
            }

            base.OnStartup(e);

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            _listenerCts = new CancellationTokenSource();
            StartShowWindowListener(_listenerCts.Token);

            _settings = AppSettings.Load();
            UsageHistoryStore.Load();

            InitializeTrayIcon();
            bool startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
            if (!startMinimized)
                InitializeMainWindow(showWindow: true);
            else
                TrimMemory();
            CheckDeviceUsage(showIslandAlert: false);

            _pollTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            _pollTimer.Tick += (_, _) => CheckDeviceUsage();
            _pollTimer.Start();

            _animTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(33) // ~30 fps breathing animation
            };
            _animTimer.Tick += (_, _) => UpdateAnimation();
            _animTimer.Start();
        }

        private void InitializeTrayIcon()
        {
            var contextMenu = new ContextMenuStrip();

            var settingItem = new ToolStripMenuItem("Setting");
            settingItem.Click += (_, _) => ShowMainWindow();
            contextMenu.Items.Add(settingItem);

            var aboutItem = new ToolStripMenuItem("About");
            aboutItem.Click += (_, _) => ShowAboutWindow();
            contextMenu.Items.Add(aboutItem);

            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (_, _) => Shutdown();
            contextMenu.Items.Add(exitItem);

            _notifyIcon = new NotifyIcon
            {
                ContextMenuStrip = contextMenu,
                Visible = true,
                Text = "Indicator: Idle"
            };
            _notifyIcon.DoubleClick += (_, _) => ShowMainWindow();

            RenderCurrentIcon();
        }

        private void InitializeMainWindow(bool showWindow)
        {
            _mainWindow = new MainWindow();
            _mainWindow.ColorChanged += SetColor;
            _mainWindow.ShapeChanged += SetShape;
            _mainWindow.DynamicIslandToggled += SetDynamicIsland;
            _mainWindow.StartupToggled += StartupManager.SetStartup;
            _mainWindow.SyncState(_settings.WebcamColor, _settings.Shape, _webcamInUse, _micInUse, _settings.ShowDynamicIsland, StartupManager.IsStartupEnabled());
            if (showWindow)
                _mainWindow.Show();
        }

        private void StartShowWindowListener(CancellationToken token)
        {
            Task.Run(() =>
            {
                while (!token.IsCancellationRequested)
                {
                    if (_showEvent != null && _showEvent.WaitOne(500))
                    {
                        Dispatcher.Invoke(ShowMainWindow);
                    }
                }
            }, token);
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr proc, int min, int max);

        private static void TrimMemory()
        {
            try
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                SetProcessWorkingSetSize(System.Diagnostics.Process.GetCurrentProcess().Handle, -1, -1);
            }
            catch
            {
                // Ignore trim errors
            }
        }

        private void ShowMainWindow()
        {
            if (_mainWindow == null)
                InitializeMainWindow(showWindow: false);

            _mainWindow!.SyncState(_settings.WebcamColor, _settings.Shape, _webcamInUse, _micInUse, _settings.ShowDynamicIsland, StartupManager.IsStartupEnabled());
            if (!_mainWindow.IsVisible)
                _mainWindow.Show();
            if (_mainWindow.WindowState == WindowState.Minimized)
                _mainWindow.WindowState = WindowState.Normal;
            _mainWindow.Activate();
        }

        private void ShowAboutWindow()
        {
            var about = new AboutWindow();
            about.Show();
            about.Activate();
        }

        private void SetColor(IndicatorColor color)
        {
            _settings.WebcamColor = color;
            _settings.Save();
            _mainWindow?.SyncState(_settings.WebcamColor, _settings.Shape, _webcamInUse, _micInUse, _settings.ShowDynamicIsland, StartupManager.IsStartupEnabled());
            RenderCurrentIcon();
        }

        private void SetShape(IndicatorShape shape)
        {
            _settings.Shape = shape;
            _settings.Save();
            _mainWindow?.SyncState(_settings.WebcamColor, _settings.Shape, _webcamInUse, _micInUse, _settings.ShowDynamicIsland, StartupManager.IsStartupEnabled());
            RenderCurrentIcon();
        }

        private void SetDynamicIsland(bool enabled)
        {
            _settings.ShowDynamicIsland = enabled;
            _settings.Save();
        }

        private void CheckDeviceUsage(bool showIslandAlert = true)
        {
            var (webcam, camExe) = DeviceUsageDetector.GetWebcamUsage();
            var (mic, micExe) = DeviceUsageDetector.GetMicUsage();

            if (webcam || mic)
            {
                UsageHistoryStore.RecordTick(DateTime.Today, camExe ?? micExe, webcam, mic, 0.5);
                if (++_saveTickCounter >= 20)
                {
                    _saveTickCounter = 0;
                    UsageHistoryStore.SaveIfDirty();
                }
            }

            bool camJustTurnedOn = !_webcamInUse && webcam;
            bool micJustTurnedOn = !_micInUse && mic;

            if (webcam != _webcamInUse || mic != _micInUse)
            {
                _webcamInUse = webcam;
                _micInUse = mic;
                UpdateTooltip();
                _mainWindow?.SyncState(_settings.WebcamColor, _settings.Shape, _webcamInUse, _micInUse, _settings.ShowDynamicIsland, StartupManager.IsStartupEnabled());
                RenderCurrentIcon();

                if (showIslandAlert && _settings.ShowDynamicIsland && (camJustTurnedOn || micJustTurnedOn))
                {
                    string message = (_webcamInUse && _micInUse)
                        ? "Camera and Mic are in use"
                        : camJustTurnedOn
                            ? "Camera is in use"
                            : "Mic is in use";

                    string? exePath = camJustTurnedOn ? (camExe ?? micExe) : (micExe ?? camExe);
                    var island = new DynamicIslandWindow(_settings.WebcamColor, message, exePath);
                    island.Show();
                }
            }
        }

        private void UpdateTooltip()
        {
            if (_notifyIcon == null)
                return;

            _notifyIcon.Text = (_webcamInUse, _micInUse) switch
            {
                (true, true) => "Camera and Mic: In Use",
                (true, false) => "Camera: In Use",
                (false, true) => "Mic: In Use",
                (false, false) => "Camera and Mic: Idle"
            };
        }

        private void UpdateAnimation()
        {
            if (!_webcamInUse && !_micInUse)
                return;

            _breathPhase += 0.10; // ~2.1s per breath cycle at 30fps
            if (_breathPhase >= Math.PI * 2)
                _breathPhase -= Math.PI * 2;

            _rgbHue = (_rgbHue + 3.0) % 360.0;

            RenderCurrentIcon();
        }

        private void RenderCurrentIcon()
        {
            if (_notifyIcon == null)
                return;

            bool isActive = _webcamInUse || _micInUse;
            double breathFactor = 0.5 + 0.5 * Math.Sin(_breathPhase);

            Icon newIcon = TrayIconRenderer.CreateIcon(
                _settings.Shape,
                _settings.WebcamColor,
                isActive,
                breathFactor,
                _rgbHue);

            var oldIcon = _notifyIcon.Icon;
            _notifyIcon.Icon = newIcon;
            oldIcon?.Dispose();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _listenerCts?.Cancel();
            _showEvent?.Dispose();
            _instanceMutex?.ReleaseMutex();
            _instanceMutex?.Dispose();

            _pollTimer?.Stop();
            _animTimer?.Stop();
            UsageHistoryStore.SaveIfDirty();
            _mainWindow?.ForceClose();

            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Icon?.Dispose();
                _notifyIcon.Dispose();
            }

            base.OnExit(e);
        }
    }
}
