using System.Windows.Media;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using StageShield.Models;
using StageShield.Services;

namespace StageShield.Views;

public partial class SettingsWindow : Window
{
    private readonly PresentationEngine _engine;
    private bool _loading;
    private string? _recordingTarget;

    public SettingsWindow(PresentationEngine engine)
    {
        InitializeComponent();
        _engine = engine;
        PreviewKeyDown += OnPreviewKeyDown;
        _engine.StateChanged += RefreshPresentationBanner;
        Closed += (_, _) => _engine.StateChanged -= RefreshPresentationBanner;
        PopulateUi();
        ApplyLocalization();
        RefreshPresentationBanner();
    }

    private void PopulateUi()
    {
        _loading = true;
        var s = _engine.Settings;

        LangCombo.ItemsSource = new[]
        {
            new KeyValuePair<AppLanguage, string>(AppLanguage.System, L10n.Tr("跟随系统", "跟隨系統", "Follow System")),
            new KeyValuePair<AppLanguage, string>(AppLanguage.ZhHans, "简体中文"),
            new KeyValuePair<AppLanguage, string>(AppLanguage.ZhHant, "繁體中文"),
            new KeyValuePair<AppLanguage, string>(AppLanguage.English, "English")
        };
        LangCombo.DisplayMemberPath = "Value";
        LangCombo.SelectedValuePath = "Key";
        LangCombo.SelectedValue = s.Language;

        ScopeCombo.ItemsSource = new[]
        {
            new KeyValuePair<DisplayScope, string>(DisplayScope.AllDisplays, L10n.Tr("所有显示器", "所有顯示器", "All Displays")),
            new KeyValuePair<DisplayScope, string>(DisplayScope.SingleDisplay, L10n.Tr("仅选定的演示屏幕", "僅選定的簡報螢幕", "Selected Display Only"))
        };
        ScopeCombo.DisplayMemberPath = "Value";
        ScopeCombo.SelectedValuePath = "Key";
        ScopeCombo.SelectedValue = s.Scope;

        StrategyCombo.ItemsSource = new[]
        {
            new KeyValuePair<BlockStrategy, string>(BlockStrategy.StrictClean, L10n.Tr("彻底清洁（静默退出 + 误启动时自动退出）", "徹底清潔（靜默退出 + 誤啟動時自動退出）", "Strict Clean (Silent Quit + Auto-Close Accidental Launch)")),
            new KeyValuePair<BlockStrategy, string>(BlockStrategy.KeepRunning, L10n.Tr("保持后台静默运行（拦截窗口不显示，Alt+点击临时放行）", "保持背景靜默執行（攔截視窗不顯示，Alt+點擊暫時放行）", "Silent Background (Hide Windows & Taskbar, Alt+Click Bypass)"))
        };
        StrategyCombo.DisplayMemberPath = "Value";
        StrategyCombo.SelectedValuePath = "Key";
        StrategyCombo.SelectedValue = s.Strategy;

        DisplayCombo.ItemsSource = _engine.Displays;
        DisplayCombo.SelectedItem = _engine.Displays.FirstOrDefault(d => d.DeviceName == s.TargetDisplayName) ?? _engine.Displays.FirstOrDefault();

        OutputDeviceCombo.ItemsSource = _engine.OutputDevices;
        OutputDeviceCombo.SelectedItem = _engine.OutputDevices.FirstOrDefault(d => d.Id == s.LockedOutputDeviceId) ?? _engine.OutputDevices.FirstOrDefault(d => d.IsDefault);

        InputDeviceCombo.ItemsSource = _engine.InputDevices;
        InputDeviceCombo.SelectedItem = _engine.InputDevices.FirstOrDefault(d => d.Id == s.LockedInputDeviceId) ?? _engine.InputDevices.FirstOrDefault(d => d.IsDefault);

        AppRulesList.ItemsSource = _engine.AppRules;

        ChkStartup.IsChecked = s.LaunchAtStartup;
        ChkAutoUpdate.IsChecked = s.AutoCheckUpdates;
        TxtRepo.Text = string.IsNullOrEmpty(s.GitHubRepo) ? UpdateChecker.BundledRepoSlug : s.GitHubRepo;

        ChkHideIcons.IsChecked = s.HideDesktopIcons;
        ChkSolidCurtain.IsChecked = s.SolidPresentationWallpaper;
        ChkShowAllowedDesktop.IsChecked = s.ShowAllowedDesktopIcons;
        ChkFilterTaskbar.IsChecked = s.FilterTaskbarToAllowedApps;
        ChkCleanTaskbarWidgets.IsChecked = s.CleanTaskbarWidgets;
        ChkAutoHideTaskbar.IsChecked = s.AutoHideTaskbar;

        ChkMuteSpeaker.IsChecked = s.MuteSpeakersOnPresent;
        ChkMuteMic.IsChecked = s.MuteMicOnPresent;
        ChkPresetVol.IsChecked = s.ApplyPresetVolume;
        SliderVolume.Value = s.PresetVolumePercent;
        TxtVolumePct.Text = $"{(int)s.PresetVolumePercent}%";
        ChkLockOutput.IsChecked = s.LockOutputDevice;
        ChkLockInput.IsChecked = s.LockInputDevice;

        ChkHideRecents.IsChecked = s.HideExplorerRecents;
        ChkClearJump.IsChecked = s.ClearRecentJumpList;
        ChkCleanContextMenus.IsChecked = s.CleanContextMenus;
        ChkFocusDnd.IsChecked = s.EnableFocusDnd;

        RefreshHotKeyLabels();
        TxtUpdateStatus.Text = _engine.UpdateStatus;
        TxtVersionFooter.Text = $"StageShield for Windows v{UpdateChecker.CurrentVersion}";
        _loading = false;
    }

    private void ApplyLocalization()
    {
        Title = L10n.Tr("StageShield 设置", "StageShield 設定", "StageShield Settings");
        TabGeneral.Header = L10n.Tr("常规", "一般", "General");
        TabDisplays.Header = L10n.Tr("屏幕", "顯示器", "Displays");
        TabApps.Header = L10n.Tr("应用与任务栏", "應用與工作列", "Apps & Taskbar");
        TabAudio.Header = L10n.Tr("音频", "音訊", "Audio");
        TabShortcuts.Header = L10n.Tr("快捷键", "快捷鍵", "Shortcuts");
        TabExplorer.Header = L10n.Tr("资源管理器与勿扰", "檔案總管與勿擾", "Explorer & Focus");

        LblGenLang.Text = L10n.Tr("界面语言", "介面語言", "Language");
        ChkStartup.Content = L10n.Tr("开机自动启动到系统托盘", "開機自動啟動至系統匣", "Launch at Windows startup");
        LblGenUpdates.Text = L10n.Tr("软件更新", "軟體更新", "Software Updates");
        ChkAutoUpdate.Content = L10n.Tr("每 24 小时自动检查 GitHub Releases 更新", "每 24 小時自動檢查 GitHub Releases 更新", "Automatically check GitHub Releases every 24 hours");
        LblRepoPath.Text = L10n.Tr("GitHub 仓库（Release 安装包已内置，无需手填）", "GitHub 儲存庫（Release 安裝包已內建，無需手填）", "GitHub Repository (pre-filled for Release builds)");
        BtnCheckUpdate.Content = L10n.Tr("立即检查", "立即檢查", "Check Now");
        BtnOtaUpdate.Content = L10n.Tr("立即更新并重启", "立即更新並重新啟動", "Update & Restart");
        BtnOpenRelease.Content = L10n.Tr("打开发布页", "打開發佈頁", "Open Releases");

        LblDispScope.Text = L10n.Tr("演讲作用范围", "簡報作用範圍", "Presentation Display Scope");
        LblTargetDisp.Text = L10n.Tr("目标演示屏幕", "目標簡報螢幕", "Target Presentation Display");
        BtnRefreshDisp.Content = L10n.Tr("刷新", "重新整理", "Refresh");
        LblDispClean.Text = L10n.Tr("桌面净化", "桌面淨化", "Desktop Cleanup");
        ChkHideIcons.Content = L10n.Tr("隐藏桌面图标", "隱藏桌面圖示", "Hide desktop icons");
        ChkSolidCurtain.Content = L10n.Tr("在目标屏幕窗口后铺设纯净深色幕布", "在目標螢幕視窗後鋪設純淨深色幕布", "Show clean dark backdrop behind apps on target screen(s)");
        ChkShowAllowedDesktop.Content = L10n.Tr("在纯净幕布桌面上仅展示“放行”应用的图标", "在純淨幕布桌面上僅展示「放行」應用的圖示", "Show only Allowed app icons on the clean presentation desktop");

        LblStrategy.Text = L10n.Tr("封锁执行策略（对所有红色已封锁应用统一生效）", "封鎖執行策略（對所有紅色已封鎖應用統一生效）", "Shield Execution Strategy (Applies to ALL Red Blocked Apps)");
        ChkFilterTaskbar.Content = L10n.Tr("保留任务栏，仅隐藏已封锁应用的图标按钮", "保留工作列，僅隱藏已封鎖應用的圖示按鈕", "Keep taskbar visible and hide only blocked app buttons");
        ChkCleanTaskbarWidgets.Content = L10n.Tr("隐藏任务栏搜索框、多任务视图、Copilot、聊天及右下角天气/小组件", "隱藏工作列搜尋框、多工檢視、Copilot、聊天及右下角天氣/小工具", "Hide taskbar Search, Task View, Copilot, Chat & Weather/Widgets");
        ChkAutoHideTaskbar.Content = L10n.Tr("演讲时自动隐藏整个任务栏（可选）", "簡報時自動隱藏整個工作列（選用）", "Auto-hide entire Windows taskbar during presentations (optional)");
        LblAppRules.Text = L10n.Tr("应用防护列表（绿色 = 放行，红色 = 已封锁）", "應用防護列表（綠色 = 放行，紅色 = 已封鎖）", "App Shield Rules (Green = Allowed, Red = Blocked)");
        BtnAddProcess.Content = L10n.Tr("+ 添加封锁", "+ 新增封鎖", "+ Block App");
        BtnRescanApps.Content = L10n.Tr("重新扫描本机", "重新掃描本機", "Rescan");

        LblAudioBehavior.Text = L10n.Tr("演讲音频行为（零权限原生 CoreAudio）", "簡報音訊行為（零權限原生 CoreAudio）", "Presentation Audio Behavior (Zero-Permission CoreAudio)");
        ChkMuteSpeaker.Content = L10n.Tr("开启演讲模式时自动静音扬声器", "開啟簡報模式時自動靜音揚聲器", "Mute speakers automatically on presentation start");
        ChkMuteMic.Content = L10n.Tr("开启演讲模式时自动闭麦麦克风", "開啟簡報模式時自動閉麥麥克風", "Mute microphone automatically on presentation start");
        ChkPresetVol.Content = L10n.Tr("套用安全预设音量：", "套用安全預設音量：", "Apply safe preset speaker volume:");
        LblAudioLock.Text = L10n.Tr("硬件设备锁定", "硬體裝置鎖定", "Hardware Device Lock");
        ChkLockOutput.Content = L10n.Tr("演讲期间锁定默认扬声器输出设备", "簡報期間鎖定預設揚聲器輸出裝置", "Lock default output (speaker) device during presentations");
        ChkLockInput.Content = L10n.Tr("演讲期间锁定默认麦克风输入设备", "簡報期間鎖定預設麥克風輸入裝置", "Lock default input (microphone) device during presentations");
        BtnRefreshAudio.Content = L10n.Tr("刷新音频设备", "重新整理音訊裝置", "Refresh Audio Devices");

        LblHotkeys.Text = L10n.Tr("全局快捷键", "全域快捷鍵", "Global Keyboard Shortcuts");
        LblHotkeyHint.Text = L10n.Tr("点击“录制”，然后按下修饰键 + 按键组合（例如 Ctrl+Shift+P）。", "點擊「錄製」，然後按下修飾鍵 + 按鍵組合（例如 Ctrl+Shift+P）。", "Click Record, then press any modifier + key combination (e.g., Ctrl+Shift+P).");
        LblHkPresent.Text = L10n.Tr("切换演讲模式", "切換簡報模式", "Toggle Presentation Mode");
        LblHkMic.Text = L10n.Tr("切换麦克风闭麦", "切換麥克風閉麥", "Toggle Microphone Mute");
        LblHkSpeaker.Text = L10n.Tr("切换扬声器静音", "切換揚聲器靜音", "Toggle Speaker Mute");
        BtnRecPresent.Content = BtnRecMic.Content = BtnRecSpeaker.Content = L10n.Tr("录制", "錄製", "Record");

        LblExplorer.Text = L10n.Tr("文件资源管理器隐私防护", "檔案總管隱私防護", "File Explorer Privacy Shield");
        ChkHideRecents.Content = L10n.Tr("在快速访问中隐藏“最近使用的文件”和“常用文件夹”", "在快速存取中隱藏「最近使用的檔案」和「常用資料夾」", "Hide Recent Files & Frequent Folders in Quick Access");
        ChkClearJump.Content = L10n.Tr("进入演讲模式时清理最近跳转列表记录", "進入簡報模式時清理最近跳轉清單紀錄", "Clear recent Jump List history when entering presentation mode");
        ChkCleanContextMenus.Content = L10n.Tr("清理右键菜单（精简纯净桌面菜单并临时屏蔽文件右键第三方杂项）", "清理右鍵選單（精簡純淨桌面選單並暫時屏蔽檔案右鍵第三方雜項）", "Clean right-click menus (minimal desktop menu & hide 3rd-party file menu clutter)");
        LblFocus.Text = L10n.Tr("通知与勿扰", "通知與勿擾", "Notifications & Do Not Disturb");
        ChkFocusDnd.Content = L10n.Tr("自动屏蔽 Windows 弹窗通知", "自動屏蔽 Windows 彈出通知", "Suppress Windows toast notifications automatically");

        
        // Localize ALL inspector footer hover hints dynamically
        ChkStartup.Tag = L10n.Tr("登录 Windows 后静默启动到右下角系统托盘。", "登入 Windows 後靜默啟動至右下角系統匣。", "Starts StageShield silently in the system tray when you sign in.");
        ChkAutoUpdate.Tag = L10n.Tr("每 24 小时检查一次 GitHub Releases，不发送任何隐私或遥测数据。", "每 24 小時檢查一次 GitHub Releases，不傳送任何隱私或遙測資料。", "Checks GitHub Releases with zero telemetry or personal data sent.");
        ChkHideIcons.Tag = L10n.Tr("无需重启资源管理器即可隐藏真实桌面图标，退出演讲模式后自动恢复。", "無需重啟檔案總管即可隱藏真實桌面圖示，退出簡報模式後自動恢復。", "Hides all desktop icons without restarting explorer.exe and restores them on exit.");
        ChkSolidCurtain.Tag = L10n.Tr("在目标屏幕窗口后铺设纯净深色幕布，保护个人壁纸且不影响副屏讲稿。", "在目標螢幕視窗後鋪設純淨深色幕布，保護個人桌布且不影響副螢幕講稿。", "Places a solid presentation curtain behind open windows so personal wallpapers stay hidden while secondary speaker notes stay untouched.");
        ChkShowAllowedDesktop.Tag = L10n.Tr("在纯净幕布桌面上始终保留“文件资源管理器”及已安装的绿色放行应用图标，绝不移动真实桌面文件。", "在純淨幕布桌面上始終保留「檔案總管」及已安裝的綠色放行應用圖示，絕不移動真實桌面檔案。", "Keeps File Explorer and all installed Allowed app icons on the clean presentation desktop without moving real desktop files.");
        StrategyCombo.Tag = L10n.Tr("彻底清洁会关闭已封锁应用并在误启动时立即退出；保持后台静默运行会拦截窗口不显示在屏幕和任务栏上，后台不断连。", "徹底清潔會關閉已封鎖應用並在誤啟動時立即退出；保持背景靜默執行會攔截視窗不顯示在螢幕和工作列上，背景不斷連。", "Strict Clean quits blocked apps and auto-closes accidental launches; Silent Background hides blocked windows completely while keeping apps alive.");
        ChkFilterTaskbar.Tag = L10n.Tr("保留开始菜单、时钟与放行应用图标，仅把红色已封锁应用从任务栏藏起来。", "保留開始功能表、時鐘與放行應用圖示，僅把紅色已封鎖應用從工作列藏起來。", "Uses native ITaskbarList so allowed apps, Start menu, and clock stay accessible while blocked apps disappear from the taskbar.");
        ChkLockOutput.Tag = L10n.Tr("防止接入无扬声器的 HDMI 投影仪时自动抢走声音输出。", "防止接入無揚聲器的 HDMI 投影機時自動搶走聲音輸出。", "Prevents HDMI projectors without speakers from hijacking your audio output.");
        ChkHideRecents.Tag = L10n.Tr("备份 ShowRecent / ShowFrequent 注册表状态，退出演讲模式后自动恢复。", "備份 ShowRecent / ShowFrequent 登錄檔狀態，退出簡報模式後自動恢復。", "Backs up ShowRecent / ShowFrequent registry flags and restores them automatically after exiting.");
        ChkCleanTaskbarWidgets.Tag = L10n.Tr("演讲期间隐藏任务栏搜索、多任务视图、Copilot 及天气/资讯小组件，退出后原样恢复。", "簡報期間隱藏工作列搜尋、多工檢視、Copilot 及天氣/資訊小工具，退出後原樣恢復。", "Hides Search, Task View, Copilot, Chat, and Weather/Widgets on the taskbar during presentations and restores them on exit.");
        ChkCleanContextMenus.Tag = L10n.Tr("完整保留打开、复制、粘贴、新建、属性及本机原有的压缩/解压软件菜单（如 7-Zip/WinRAR/好压等），仅屏蔽其余第三方杂项。", "完整保留開啟、複製、貼上、新增、內容及本機原有的壓縮/解壓軟體選單（如 7-Zip/WinRAR 等），僅屏蔽其餘第三方雜項。", "Preserves Open, Copy, Paste, New, Properties, and your installed archiver menus (7-Zip, WinRAR, Bandizip, etc.) while hiding other 3rd-party clutter.");
        ChkFocusDnd.Tag = L10n.Tr("演讲期间临时关闭 Windows 弹窗通知，退出后自动恢复原状。", "簡報期間暫時關閉 Windows 彈出通知，退出後自動恢復原狀。", "Temporarily disables Windows PushNotifications ToastEnabled during presentations and restores it on exit.");

        TxtInspector.Text = L10n.Tr("将鼠标悬停在选项上可在此查看说明。", "將滑鼠懸停在選項上可在此檢視說明。", "Hover any option for details.");
        RefreshPresentationBanner();
    }


    private void RefreshPresentationBanner()
    {
        Dispatcher.Invoke(() =>
        {
            bool active = _engine.IsPresenting;
            LblGenPresentTitle.Text = L10n.Tr("演讲模式", "簡報模式", "Presentation Mode");
            LblGenPresentSub.Text = active
                ? L10n.Tr("当前已开启 — 桌面、任务栏、右键菜单与隐私防护生效中", "目前已開啟 — 桌面、工作列、右鍵選單與隱私防護生效中", "Active — desktop, taskbar, context menus & app shield enabled")
                : L10n.Tr("当前为正常模式 — 点击右侧按钮可立即开启演讲防护", "目前為正常模式 — 點擊右側按鈕可立即開啟簡報防護", "Normal Mode — click the button on the right to start presenting");
            GenStatusDot.Fill = new SolidColorBrush(active ? Color.FromRgb(34, 197, 94) : Color.FromRgb(107, 114, 128));
            GenPresentCard.BorderBrush = new SolidColorBrush(active ? Color.FromRgb(34, 197, 94) : Color.FromRgb(44, 48, 58));
            BtnGenTogglePresent.Content = active
                ? L10n.Tr("退出演讲模式", "退出簡報模式", "Exit Presentation")
                : L10n.Tr("开启演讲模式", "開啟簡報模式", "Start Presentation");
            BtnGenTogglePresent.Background = new SolidColorBrush(active ? Color.FromRgb(22, 163, 74) : Color.FromRgb(37, 99, 235));
        });
    }

    private void OnTogglePresentationFromSettings(object sender, RoutedEventArgs e)
    {
        _engine.TogglePresentation();
        RefreshPresentationBanner();
    }

    private void RefreshHotKeyLabels()
    {
        TxtHkPresent.Text = _engine.Settings.TogglePresentationKey.DisplayString();
        TxtHkMic.Text = _engine.Settings.ToggleMicMuteKey.DisplayString();
        TxtHkSpeaker.Text = _engine.Settings.ToggleSpeakerMuteKey.DisplayString();
    }

    private void OnHoverInfo(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is FrameworkElement el && el.Tag is string tip)
            TxtInspector.Text = tip;
    }

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LangCombo.SelectedValue is not AppLanguage lang) return;
        _engine.Settings.Language = lang;
        _engine.SaveSettings();
        ApplyLocalization();
        PopulateUi();
    }

    private void OnSettingChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = _engine.Settings;
        s.LaunchAtStartup = ChkStartup.IsChecked == true;
        s.AutoCheckUpdates = ChkAutoUpdate.IsChecked == true;
        s.HideDesktopIcons = ChkHideIcons.IsChecked == true;
        s.SolidPresentationWallpaper = ChkSolidCurtain.IsChecked == true;
        s.ShowAllowedDesktopIcons = ChkShowAllowedDesktop.IsChecked == true;
        s.FilterTaskbarToAllowedApps = ChkFilterTaskbar.IsChecked == true;
        s.CleanTaskbarWidgets = ChkCleanTaskbarWidgets.IsChecked == true;
        s.AutoHideTaskbar = ChkAutoHideTaskbar.IsChecked == true;
        s.MuteSpeakersOnPresent = ChkMuteSpeaker.IsChecked == true;
        s.MuteMicOnPresent = ChkMuteMic.IsChecked == true;
        s.ApplyPresetVolume = ChkPresetVol.IsChecked == true;
        s.LockOutputDevice = ChkLockOutput.IsChecked == true;
        s.LockInputDevice = ChkLockInput.IsChecked == true;
        s.HideExplorerRecents = ChkHideRecents.IsChecked == true;
        s.ClearRecentJumpList = ChkClearJump.IsChecked == true;
        s.CleanContextMenus = ChkCleanContextMenus.IsChecked == true;
        s.EnableFocusDnd = ChkFocusDnd.IsChecked == true;
        _engine.SaveSettings();
    }

    private void OnRepoChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _engine.Settings.GitHubRepo = TxtRepo.Text.Trim();
        _engine.SaveSettings();
    }

    private async void OnCheckUpdate(object sender, RoutedEventArgs e)
    {
        BtnCheckUpdate.IsEnabled = false;
        _engine.Settings.GitHubRepo = TxtRepo.Text.Trim();
        await _engine.CheckForUpdatesAsync(manual: true);
        TxtUpdateStatus.Text = _engine.UpdateStatus;
        BtnOtaUpdate.Visibility = string.IsNullOrEmpty(_engine.LatestExeDownloadUrl) ? Visibility.Collapsed : Visibility.Visible;
        BtnOpenRelease.Visibility = string.IsNullOrEmpty(_engine.LatestReleaseUrl) ? Visibility.Collapsed : Visibility.Visible;
        BtnCheckUpdate.IsEnabled = true;
    }


    private async void OnOtaUpdate(object sender, RoutedEventArgs e)
    {
        BtnOtaUpdate.IsEnabled = false;
        BtnCheckUpdate.IsEnabled = false;
        bool started = await _engine.ApplyOtaUpdateAsync(status =>
            Dispatcher.Invoke(() => TxtUpdateStatus.Text = status));
        if (started)
        {
            System.Windows.Application.Current.Shutdown();
        }
        else
        {
            BtnOtaUpdate.IsEnabled = true;
            BtnCheckUpdate.IsEnabled = true;
        }
    }

    private void OnOpenRelease(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_engine.LatestReleaseUrl))
            Process.Start(new ProcessStartInfo(_engine.LatestReleaseUrl) { UseShellExecute = true });
    }

    private void OnScopeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ScopeCombo.SelectedValue is not DisplayScope scope) return;
        _engine.Settings.Scope = scope;
        _engine.SaveSettings();
    }

    private void OnTargetDisplayChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || DisplayCombo.SelectedItem is not DisplayInfo info) return;
        _engine.Settings.TargetDisplayName = info.DeviceName;
        _engine.SaveSettings();
    }

    private void OnStrategyChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || StrategyCombo.SelectedValue is not BlockStrategy strat) return;
        _engine.Settings.Strategy = strat;
        _engine.SaveSettings();
    }

    private void OnVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _engine.Settings.PresetVolumePercent = (float)SliderVolume.Value;
        TxtVolumePct.Text = $"{(int)SliderVolume.Value}%";
        _engine.SaveSettings();
    }

    private void OnAudioDeviceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (OutputDeviceCombo.SelectedItem is AudioDeviceInfo o) _engine.Settings.LockedOutputDeviceId = o.Id;
        if (InputDeviceCombo.SelectedItem is AudioDeviceInfo i) _engine.Settings.LockedInputDeviceId = i.Id;
        _engine.SaveSettings();
    }

    private void OnRefreshHardware(object sender, RoutedEventArgs e)
    {
        _engine.RefreshHardwareLists();
        PopulateUi();
    }

    private void OnAddProcess(object sender, RoutedEventArgs e)
    {
        var raw = TxtAddProcess.Text.Trim();
        var match = _engine.InstalledApps.FirstOrDefault(a =>
            string.Equals(a.ProcessName, raw, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a.DisplayName, raw, StringComparison.OrdinalIgnoreCase));
        if (match != null)
            _engine.AddOrBlockInstalledApp(match);
        else
            _engine.AddCustomBlockedApp(raw);
        TxtAddProcess.Clear();
        AppSuggestionsList.Visibility = Visibility.Collapsed;
    }
    private void OnSearchAppChanged(object sender, TextChangedEventArgs e)
    {
        var query = TxtAddProcess.Text.Trim();
        if (string.IsNullOrEmpty(query))
        {
            AppSuggestionsList.Visibility = Visibility.Collapsed;
            AppSuggestionsList.ItemsSource = null;
            return;
        }

        var matches = _engine.InstalledApps
            .Where(a => a.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                     || a.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Take(12)
            .ToList();

        if (matches.Count == 0)
        {
            AppSuggestionsList.Visibility = Visibility.Collapsed;
            AppSuggestionsList.ItemsSource = null;
            return;
        }

        AppSuggestionsList.ItemsSource = matches;
        AppSuggestionsList.Visibility = Visibility.Visible;
    }

    private void OnSearchAppKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (AppSuggestionsList.Items.Count > 0 && AppSuggestionsList.Items[0] is InstalledAppEntry first)
        {
            _engine.AddOrBlockInstalledApp(first);
            TxtAddProcess.Clear();
            AppSuggestionsList.Visibility = Visibility.Collapsed;
        }
        else
        {
            OnAddProcess(sender, new RoutedEventArgs());
        }
    }

    private void OnSuggestionPicked(object sender, SelectionChangedEventArgs e)
    {
        if (AppSuggestionsList.SelectedItem is not InstalledAppEntry entry) return;
        _engine.AddOrBlockInstalledApp(entry);
        TxtAddProcess.Clear();
        AppSuggestionsList.SelectedItem = null;
        AppSuggestionsList.Visibility = Visibility.Collapsed;
    }

    private void OnRescanApps(object sender, RoutedEventArgs e)
    {
        _engine.RescanInstalledApps(seedIfFirstRun: false);
        TxtInspector.Text = L10n.Tr(
            $"已扫描到 {_engine.InstalledApps.Count} 个本机应用。",
            $"已掃描到 {_engine.InstalledApps.Count} 個本機應用。",
            $"Scanned {_engine.InstalledApps.Count} installed apps on this PC.");
    }


    private void OnToggleAppRule(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: AppRuleItem item })
            _engine.ToggleAppRule(item);
    }

    private void OnRemoveAppRule(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: AppRuleItem item })
            _engine.RemoveAppRule(item);
    }

    private void OnRecordHotKey(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string target }) return;
        _recordingTarget = target;
        TxtHotkeyStatus.Text = L10n.Tr("请按下新的快捷键组合（Esc 取消）…", "請按下新的快捷鍵組合（Esc 取消）…", "Press a new key combination (Esc to cancel)…");
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_recordingTarget == null) return;
        e.Handled = true;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            _recordingTarget = null;
            TxtHotkeyStatus.Text = string.Empty;
            return;
        }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        uint mods = 0;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) mods |= 0x0002;
        if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) mods |= 0x0001;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) mods |= 0x0004;
        if ((Keyboard.Modifiers & ModifierKeys.Windows) != 0) mods |= 0x0008;

        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        var combo = new HotKeyCombo { Modifiers = mods, VirtualKey = vk };

        switch (_recordingTarget)
        {
            case "present": _engine.Settings.TogglePresentationKey = combo; break;
            case "mic": _engine.Settings.ToggleMicMuteKey = combo; break;
            case "speaker": _engine.Settings.ToggleSpeakerMuteKey = combo; break;
        }

        _recordingTarget = null;
        TxtHotkeyStatus.Text = string.Empty;
        _engine.ApplyHotKeys();
        RefreshHotKeyLabels();
    }
}
