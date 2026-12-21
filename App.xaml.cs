using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using StageShield.Services;
using StageShield.Views;
using Application = System.Windows.Application;

namespace StageShield;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private NotifyIcon? _trayIcon;
    private PresentationEngine? _engine;
    private TrayPopoverWindow? _popover;
    private SettingsWindow? _settingsWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "StageShield_Windows_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        _engine = new PresentationEngine();
        _engine.OpenSettingsRequested += () => Dispatcher.Invoke(OpenSettings);
        _engine.StateChanged += UpdateTrayIcon;
        _engine.BlockedAppIntercepted += msg => Dispatcher.Invoke(() =>
            _trayIcon?.ShowBalloonTip(2500, "StageShield", msg, ToolTipIcon.Warning));

        _trayIcon = new NotifyIcon
        {
            Visible = true,
            Text = "StageShield",
            Icon = CreateShieldIcon(active: false)
        };
        _trayIcon.MouseClick += OnTrayMouseClick;

        var menu = new ContextMenuStrip();
        menu.Items.Add(L10n.Tr("切换演讲模式", "切換簡報模式", "Toggle Presentation Mode"), null, (_, _) => _engine.TogglePresentation());
        menu.Items.Add(L10n.Tr("设置…", "設定…", "Settings…"), null, (_, _) => OpenSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(L10n.Tr("退出 StageShield", "結束 StageShield", "Quit StageShield"), null, (_, _) => ExitApp());
        _trayIcon.ContextMenuStrip = menu;

        AppDomain.CurrentDomain.UnhandledException += (_, _) => _engine?.Dispose();
        DispatcherUnhandledException += (_, args) =>
        {
            _engine?.Dispose();
            args.Handled = false;
        };

        bool openOnStart = !_engine.Settings.HasCompletedFirstRun
            || e.Args.Any(a => a.Equals("--open-settings", StringComparison.OrdinalIgnoreCase));

        if (openOnStart)
        {
            if (!_engine.Settings.HasCompletedFirstRun)
            {
                _engine.Settings.HasCompletedFirstRun = true;
                _engine.SaveSettings();
            }
            OpenSettings();
        }
    }

    private void OnTrayMouseClick(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || _engine == null) return;

        // Alt+Click toggles Presentation Mode immediately
        if ((NativeWin32.GetAsyncKeyState(0x12) & 0x8000) != 0)
        {
            _engine.TogglePresentation();
            return;
        }

        TogglePopover();
    }

    private void TogglePopover()
    {
        if (_engine == null) return;
        if (_popover is { IsVisible: true })
        {
            _popover.Hide();
            return;
        }

        _engine.SyncAudioStates();
        _popover ??= new TrayPopoverWindow(_engine, OpenSettings, ExitApp);
        _popover.RefreshLabels();
        _popover.PositionNearTray();
        _popover.Show();
        _popover.Activate();
    }

    public void OpenSettings()
    {
        if (_engine == null) return;
        _popover?.Hide();
        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(_engine);
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            if (_engine != null && !_engine.Settings.HasShownTrayMinimizeTip && _trayIcon != null)
            {
                _engine.Settings.HasShownTrayMinimizeTip = true;
                _engine.SaveSettings();
                _trayIcon.ShowBalloonTip(
                    4500,
                    "StageShield",
                    L10n.Tr(
                        "StageShield 已隐藏到右下角系统托盘，点击盾牌图标即可随时打开。",
                        "StageShield 已隱藏至右下角系統匣，點擊盾牌圖示即可隨時開啟。",
                        "StageShield is still running in the system tray. Click the shield icon anytime to open it."),
                    ToolTipIcon.Info);
            }
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void UpdateTrayIcon()
    {
        if (_trayIcon == null || _engine == null) return;
        Dispatcher.Invoke(() =>
        {
            var old = _trayIcon.Icon;
            _trayIcon.Icon = CreateShieldIcon(_engine.IsPresenting);
            _trayIcon.Text = _engine.IsPresenting
                ? "StageShield — " + L10n.Tr("演讲模式已开启", "簡報模式已開啟", "Presentation Active")
                : "StageShield";
            old?.Dispose();
            _popover?.RefreshLabels();
        });
    }

    private static Icon CreateShieldIcon(bool active)
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var path = new GraphicsPath();
        path.AddLines(new[]
        {
            new PointF(16, 2),
            new PointF(28, 7),
            new PointF(26, 20),
            new PointF(16, 30),
            new PointF(6, 20),
            new PointF(4, 7)
        });
        path.CloseFigure();

        using var fill = new SolidBrush(active ? Color.FromArgb(34, 197, 94) : Color.FromArgb(24, 34, 58));
        using var border = new Pen(active ? Color.FromArgb(134, 239, 172) : Color.FromArgb(96, 165, 250), 2f);
        g.FillPath(fill, path);
        g.DrawPath(border, path);

        using var checkPen = new Pen(Color.White, 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(checkPen, new[] { new PointF(10, 16), new PointF(14.5f, 20.5f), new PointF(22, 11.5f) });

        return Icon.FromHandle(bmp.GetHicon());
    }

    private void ExitApp()
    {
        _popover?.Close();
        _settingsWindow?.Close();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _engine?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Shutdown();
    }
}
