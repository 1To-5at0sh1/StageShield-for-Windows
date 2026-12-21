using System.Windows;
using System.Windows.Forms;
using System.Windows.Media;
using StageShield.Services;

namespace StageShield.Views;

public partial class TrayPopoverWindow : Window
{
    private readonly PresentationEngine _engine;
    private readonly Action _openSettings;
    private readonly Action _quit;

    public TrayPopoverWindow(PresentationEngine engine, Action openSettings, Action quit)
    {
        InitializeComponent();
        _engine = engine;
        _openSettings = openSettings;
        _quit = quit;
        RefreshLabels();
    }

    public void PositionNearTray()
    {
        var workArea = Screen.PrimaryScreen?.WorkingArea ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        Left = (workArea.Right / dpiX) - Width - 10;
        Top = (workArea.Bottom / dpiY) - (ActualHeight > 0 ? ActualHeight : 250) - 10;
    }

    public void RefreshLabels()
    {
        StateSubtitle.Text = _engine.StateLabel;
        StatusDot.Fill = new SolidColorBrush(_engine.IsPresenting
            ? Color.FromRgb(34, 197, 94)
            : Color.FromRgb(107, 114, 128));

        PresentBtnTitle.Text = L10n.Tr("演讲模式", "簡報模式", "Presentation Mode");
        PresentBtnSub.Text = _engine.IsPresenting
            ? L10n.Tr("点击恢复日常桌面与隐私设置", "點擊恢復日常桌面與隱私設定", "Click to restore desktop & apps")
            : L10n.Tr("一键净化桌面、封锁应用与勿扰", "一鍵淨化桌面、封鎖應用與勿擾", "Clean desktop, shield apps & DND");
        PresentBtnState.Text = _engine.IsPresenting ? "ON" : "OFF";
        PresentBtnState.Foreground = new SolidColorBrush(_engine.IsPresenting
            ? Color.FromRgb(134, 239, 172)
            : Color.FromRgb(156, 163, 175));
        PresentButton.Background = new SolidColorBrush(_engine.IsPresenting
            ? Color.FromRgb(20, 83, 45)
            : Color.FromRgb(35, 40, 52));
        PresentButton.BorderBrush = new SolidColorBrush(_engine.IsPresenting
            ? Color.FromRgb(34, 197, 94)
            : Color.FromRgb(51, 65, 85));

        SpeakerIcon.Text = _engine.IsSpeakerMuted ? "🔇" : "🔊";
        SpeakerLabel.Text = _engine.IsSpeakerMuted
            ? L10n.Tr("扬声器已静音", "揚聲器已靜音", "Muted")
            : L10n.Tr("扬声器静音", "揚聲器靜音", "Speaker");
        SpeakerBtn.Background = new SolidColorBrush(_engine.IsSpeakerMuted
            ? Color.FromRgb(127, 29, 29)
            : Color.FromRgb(32, 36, 46));

        MicIcon.Text = _engine.IsMicMuted ? "🚫" : "🎤";
        MicLabel.Text = _engine.IsMicMuted
            ? L10n.Tr("麦克风已闭麦", "麥克風已閉麥", "Mic Muted")
            : L10n.Tr("麦克风闭麦", "麥克風閉麥", "Microphone");
        MicBtn.Background = new SolidColorBrush(_engine.IsMicMuted
            ? Color.FromRgb(127, 29, 29)
            : Color.FromRgb(32, 36, 46));

        SettingsBtn.Content = "⚙ " + L10n.Tr("设置…", "設定…", "Settings…");
        QuitBtn.Content = L10n.Tr("退出", "結束", "Quit");
    }

    private void OnTogglePresentation(object sender, RoutedEventArgs e)
    {
        _engine.TogglePresentation();
        RefreshLabels();
    }

    private void OnToggleSpeaker(object sender, RoutedEventArgs e)
    {
        _engine.ToggleSpeakerMute();
        RefreshLabels();
    }

    private void OnToggleMic(object sender, RoutedEventArgs e)
    {
        _engine.ToggleMicMute();
        RefreshLabels();
    }

    private void OnOpenSettings(object sender, RoutedEventArgs e) => _openSettings();
    private void OnQuit(object sender, RoutedEventArgs e) => _quit();
    private void OnDeactivated(object? sender, EventArgs e) => Hide();
}
