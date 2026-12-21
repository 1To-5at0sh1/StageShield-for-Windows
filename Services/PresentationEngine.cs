using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using StageShield.Models;

namespace StageShield.Services;

public sealed class PresentationEngine : INotifyPropertyChanged, IDisposable
{
    private readonly WallpaperCurtainManager _curtains = new();
    private readonly DispatcherTimer _guardTimer;
    private readonly RealTimeWindowHook _windowHook;
    private readonly GlobalHotKeyManager _hotKeys;

    private bool _isPresenting;
    private bool _isSpeakerMuted;
    private bool _isMicMuted;
    private string _statusMessage = string.Empty;
    private string _hoveredInspectorText = string.Empty;
    private string _updateStatus = string.Empty;
    private string? _latestReleaseUrl;
    private string? _latestExeDownloadUrl;

    public AppSettings Settings { get; }
    public PresentationSnapshot Snapshot { get; private set; }
    public ObservableCollection<AppRuleItem> AppRules { get; } = new();
    public List<InstalledAppEntry> InstalledApps { get; private set; } = new();
    public ObservableCollection<DisplayInfo> Displays { get; } = new();
    public ObservableCollection<AudioDeviceInfo> OutputDevices { get; } = new();
    public ObservableCollection<AudioDeviceInfo> InputDevices { get; } = new();

    public bool IsPresenting
    {
        get => _isPresenting;
        private set { _isPresenting = value; OnPropertyChanged(); OnPropertyChanged(nameof(StateLabel)); }
    }

    public bool IsSpeakerMuted
    {
        get => _isSpeakerMuted;
        private set { _isSpeakerMuted = value; OnPropertyChanged(); }
    }

    public bool IsMicMuted
    {
        get => _isMicMuted;
        private set { _isMicMuted = value; OnPropertyChanged(); }
    }

    public string StateLabel => IsPresenting
        ? L10n.Tr("演讲模式已开启", "簡報模式已開啟", "Presentation Active")
        : L10n.Tr("正常模式", "正常模式", "Normal Mode");

    public string StatusMessage
    {
        get => _statusMessage;
        set { _statusMessage = value; OnPropertyChanged(); }
    }

    public string HoveredInspectorText
    {
        get => _hoveredInspectorText;
        set { _hoveredInspectorText = value; OnPropertyChanged(); }
    }

    public string UpdateStatus
    {
        get => _updateStatus;
        set { _updateStatus = value; OnPropertyChanged(); }
    }

    public string? LatestReleaseUrl => _latestReleaseUrl;
    public string? LatestExeDownloadUrl => _latestExeDownloadUrl;

    public event Action? StateChanged;
    public event Action? OpenSettingsRequested;
    public event Action<string>? BlockedAppIntercepted;
    public event PropertyChangedEventHandler? PropertyChanged;

    public PresentationEngine()
    {
        Settings = SettingsStore.Load();
        L10n.OverrideLanguage = Settings.Language;

        var stale = SettingsStore.LoadSnapshot();
        if (stale is { IsActive: true })
        {
            Snapshot = stale;
            RestoreFromSnapshot();
        }
        else
        {
            Snapshot = new PresentationSnapshot();
        }

        RefreshHardwareLists();
        bool needsSeed = !Settings.HasInitializedInstalledApps ||
                         (Settings.BlockedProcesses.Count == 0 && Settings.AllowedProcesses.Count == 0);
        RescanInstalledApps(seedIfFirstRun: needsSeed);
        RebuildAppRules();
        SyncAudioStates();

        _guardTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _guardTimer.Tick += (_, _) => RunGuardPass();

        _windowHook = new RealTimeWindowHook(RunGuardPass);

        _hotKeys = new GlobalHotKeyManager(HandleHotKey);
        _hotKeys.RegisterAll(Settings);

        if (Settings.AutoCheckUpdates &&
            (!Settings.LastUpdateCheck.HasValue || DateTimeOffset.UtcNow - Settings.LastUpdateCheck.Value > TimeSpan.FromHours(24)))
        {
            _ = CheckForUpdatesAsync(manual: false);
        }
    }

    private void RunGuardPass()
    {
        if (!IsPresenting) return;
        if (Settings.CleanTaskbarWidgets)
            TaskbarClutterController.EnforceContinuous(Snapshot);

        var intercepted = AppGuardController.Enforce(
            Settings.BlockedProcesses,
            InstalledApps,
            Settings.Strategy,
            Settings.FilterTaskbarToAllowedApps,
            Snapshot);

        if (intercepted.Count > 0)
        {
            var friendlyNames = intercepted
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(p => Settings.AppDisplayNames.TryGetValue(p, out var dn) ? dn : p);
            var joined = string.Join(", ", friendlyNames);
            var msg = Settings.Strategy == BlockStrategy.StrictClean
                ? L10n.Tr($"已拦截并自动关闭：{joined}", $"已攔截並自動關閉：{joined}", $"Blocked & closed: {joined}")
                : L10n.Tr($"已拦截并转入后台静默运行：{joined}", $"已攔截並轉入背景靜默執行：{joined}", $"Hidden to silent background: {joined}");
            BlockedAppIntercepted?.Invoke(msg);
        }
    }

    private void HandleHotKey(int id)
    {
        switch (id)
        {
            case GlobalHotKeyManager.IdTogglePresentation:
                TogglePresentation();
                break;
            case GlobalHotKeyManager.IdToggleMicMute:
                ToggleMicMute();
                break;
            case GlobalHotKeyManager.IdToggleSpeakerMute:
                ToggleSpeakerMute();
                break;
        }
    }

    public void RefreshHardwareLists()
    {
        Displays.Clear();
        foreach (var d in DisplayInspector.GetDisplays()) Displays.Add(d);
        if (string.IsNullOrEmpty(Settings.TargetDisplayName) && Displays.Count > 0)
            Settings.TargetDisplayName = Displays[0].DeviceName;

        OutputDevices.Clear();
        foreach (var o in CoreAudioController.ListDevices(EDataFlow.Render)) OutputDevices.Add(o);

        InputDevices.Clear();
        foreach (var i in CoreAudioController.ListDevices(EDataFlow.Capture)) InputDevices.Add(i);
    }

    public void RescanInstalledApps(bool seedIfFirstRun)
    {
        InstalledApps = InstalledAppsScanner.ScanInstalledApps();
        foreach (var app in InstalledApps)
        {
            Settings.AppDisplayNames[app.ProcessName] = app.DisplayName;
        }

        // Remove any stale uninstalled default entries while keeping user-customized entries that exist
        Settings.BlockedProcesses.RemoveAll(AppGuardController.IsSystemProtectedProcess);

        if (seedIfFirstRun)
        {
            foreach (var app in InstalledApps)
            {
                if (AppSettings.KnownBlockedSeeds.Contains(app.ProcessName))
                {
                    if (!Settings.BlockedProcesses.Contains(app.ProcessName, StringComparer.OrdinalIgnoreCase))
                        Settings.BlockedProcesses.Add(app.ProcessName);
                }
                else if (AppSettings.KnownAllowedSeeds.Contains(app.ProcessName))
                {
                    if (!Settings.AllowedProcesses.Contains(app.ProcessName, StringComparer.OrdinalIgnoreCase))
                        Settings.AllowedProcesses.Add(app.ProcessName);
                }
            }
            Settings.HasInitializedInstalledApps = true;
            SaveSettings();
        }
    }

    public void AddOrBlockInstalledApp(InstalledAppEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.ProcessName) || AppGuardController.IsSystemProtectedProcess(entry.ProcessName))
            return;
        Settings.AppDisplayNames[entry.ProcessName] = entry.DisplayName;
        if (!Settings.BlockedProcesses.Any(p => string.Equals(p, entry.ProcessName, StringComparison.OrdinalIgnoreCase)))
        {
            Settings.AllowedProcesses.RemoveAll(p => string.Equals(p, entry.ProcessName, StringComparison.OrdinalIgnoreCase));
            Settings.BlockedProcesses.Add(entry.ProcessName);
            SaveSettings();
            RebuildAppRules();
        }
    }

    public void RebuildAppRules()
    {
        AppRules.Clear();
        foreach (var p in Settings.BlockedProcesses.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (AppGuardController.IsSystemProtectedProcess(p)) continue;
            AppRules.Add(new AppRuleItem
            {
                ProcessName = p,
                DisplayName = Settings.AppDisplayNames.TryGetValue(p, out var dn) ? dn : p,
                IsAllowed = false
            });
        }
        foreach (var p in Settings.AllowedProcesses.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (AppGuardController.IsSystemProtectedProcess(p)) continue;
            AppRules.Add(new AppRuleItem
            {
                ProcessName = p,
                DisplayName = Settings.AppDisplayNames.TryGetValue(p, out var dn) ? dn : p,
                IsAllowed = true
            });
        }
    }

    public void ToggleAppRule(AppRuleItem item)
    {
        item.IsAllowed = !item.IsAllowed;
        Settings.AllowedProcesses.RemoveAll(p => string.Equals(p, item.ProcessName, StringComparison.OrdinalIgnoreCase));
        Settings.BlockedProcesses.RemoveAll(p => string.Equals(p, item.ProcessName, StringComparison.OrdinalIgnoreCase));
        if (item.IsAllowed) Settings.AllowedProcesses.Add(item.ProcessName);
        else Settings.BlockedProcesses.Add(item.ProcessName);
        SaveSettings();
    }

    public void AddCustomBlockedApp(string processName)
    {
        var clean = processName.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(clean) || AppGuardController.IsSystemProtectedProcess(clean)) return;
        if (AppRules.Any(r => string.Equals(r.ProcessName, clean, StringComparison.OrdinalIgnoreCase))) return;
        Settings.BlockedProcesses.Add(clean);
        SaveSettings();
        RebuildAppRules();
    }

    public void RemoveAppRule(AppRuleItem item)
    {
        Settings.AllowedProcesses.RemoveAll(p => string.Equals(p, item.ProcessName, StringComparison.OrdinalIgnoreCase));
        Settings.BlockedProcesses.RemoveAll(p => string.Equals(p, item.ProcessName, StringComparison.OrdinalIgnoreCase));
        SaveSettings();
        RebuildAppRules();
    }

    public void SyncAudioStates()
    {
        IsSpeakerMuted = CoreAudioController.GetMute(EDataFlow.Render);
        IsMicMuted = CoreAudioController.GetMute(EDataFlow.Capture);
    }

    public void ToggleSpeakerMute()
    {
        bool next = !CoreAudioController.GetMute(EDataFlow.Render);
        CoreAudioController.SetMute(EDataFlow.Render, next);
        IsSpeakerMuted = next;
        StateChanged?.Invoke();
    }

    public void ToggleMicMute()
    {
        bool next = !CoreAudioController.GetMute(EDataFlow.Capture);
        CoreAudioController.SetMute(EDataFlow.Capture, next);
        IsMicMuted = next;
        StateChanged?.Invoke();
    }

    public void TogglePresentation()
    {
        if (IsPresenting) ExitPresentation();
        else EnterPresentation();
    }

    public void ShowCleanDesktopCurtain()
    {
        _curtains.Show(
            Settings.Scope,
            Settings.TargetDisplayName,
            Settings.PresentationBgColor,
            Settings.ShowAllowedDesktopIcons,
            Settings.CleanContextMenus,
            Settings.AllowedProcesses,
            InstalledApps,
            onRefreshDesktop: () =>
            {
                RescanInstalledApps(seedIfFirstRun: false);
                if (IsPresenting && Settings.SolidPresentationWallpaper)
                    ShowCleanDesktopCurtain();
            },
            onToggleSpeaker: ToggleSpeakerMute,
            onToggleMic: ToggleMicMute,
            onOpenSettings: () => OpenSettingsRequested?.Invoke(),
            onExitPresentation: ExitPresentation);
    }

    public void EnterPresentation()
    {
        if (IsPresenting) return;
        SaveSettings();
        RescanInstalledApps(seedIfFirstRun: false);

        Snapshot = new PresentationSnapshot
        {
            IsActive = true,
            PreviousDesktopIconsVisible = DesktopIconsController.AreIconsVisible(),
            DidModifyTaskbarAutoHide = Settings.AutoHideTaskbar,
            PreviousTaskbarAutoHide = Settings.AutoHideTaskbar ? TaskbarController.GetState() : null,
            PreviousToastEnabled = FocusModeController.GetToastEnabled(),
            PreviousSpeakerMuted = CoreAudioController.GetMute(EDataFlow.Render),
            PreviousSpeakerVolume = CoreAudioController.GetVolumePercent(EDataFlow.Render),
            PreviousMicMuted = CoreAudioController.GetMute(EDataFlow.Capture),
            PreviousOutputDeviceId = CoreAudioController.GetDefaultDeviceId(EDataFlow.Render),
            PreviousInputDeviceId = CoreAudioController.GetDefaultDeviceId(EDataFlow.Capture)
        };
        var (prevRecent, prevFreq) = ExplorerPrivacyController.GetState();
        Snapshot.PreviousShowRecent = prevRecent;
        Snapshot.PreviousShowFrequent = prevFreq;
        SettingsStore.SaveSnapshot(Snapshot);

        if (Settings.HideDesktopIcons)
            DesktopIconsController.SetIconsVisible(false);

        if (Settings.SolidPresentationWallpaper)
        {
            ShowCleanDesktopCurtain();
        }

        if (Settings.CleanTaskbarWidgets)
        {
            TaskbarClutterController.Apply(Snapshot);
            SettingsStore.SaveSnapshot(Snapshot);
        }

        // Only touch taskbar auto-hide if user explicitly opted into hiding the whole taskbar
        if (Settings.AutoHideTaskbar)
            TaskbarController.SetAutoHide(true);

        if (Settings.HideExplorerRecents || Settings.ClearRecentJumpList)
            ExplorerPrivacyController.Apply(Settings.HideExplorerRecents, Settings.ClearRecentJumpList);

        if (Settings.CleanContextMenus)
        {
            ContextMenuPrivacyController.Apply(Snapshot);
            SettingsStore.SaveSnapshot(Snapshot);
        }

        if (Settings.EnableFocusDnd)
            FocusModeController.SetToastEnabled(0);

        if (Settings.LockOutputDevice && !string.IsNullOrEmpty(Settings.LockedOutputDeviceId))
            CoreAudioController.SetDefaultDevice(Settings.LockedOutputDeviceId);

        if (Settings.LockInputDevice && !string.IsNullOrEmpty(Settings.LockedInputDeviceId))
            CoreAudioController.SetDefaultDevice(Settings.LockedInputDeviceId);

        if (Settings.ApplyPresetVolume)
            CoreAudioController.SetVolumePercent(EDataFlow.Render, Settings.PresetVolumePercent);

        if (Settings.MuteSpeakersOnPresent)
            CoreAudioController.SetMute(EDataFlow.Render, true);

        if (Settings.MuteMicOnPresent)
            CoreAudioController.SetMute(EDataFlow.Capture, true);

        IsPresenting = true;
        RunGuardPass();
        SettingsStore.SaveSnapshot(Snapshot);

        _windowHook.Start();
        _guardTimer.Start();
        SyncAudioStates();
        StateChanged?.Invoke();
    }

    public void ExitPresentation()
    {
        if (!IsPresenting) return;
        _guardTimer.Stop();
        _windowHook.Stop();
        RestoreFromSnapshot();
        IsPresenting = false;
        SyncAudioStates();
        StateChanged?.Invoke();
    }

    private void RestoreFromSnapshot()
    {
        AppGuardController.RestoreWindows(Snapshot);
        TaskbarClutterController.Restore(Snapshot);
        ContextMenuPrivacyController.Restore(Snapshot);
        _curtains.Hide();

        if (Snapshot.PreviousDesktopIconsVisible.HasValue)
            DesktopIconsController.SetIconsVisible(Snapshot.PreviousDesktopIconsVisible.Value);

        if (Snapshot.DidModifyTaskbarAutoHide && Snapshot.PreviousTaskbarAutoHide.HasValue)
            TaskbarController.SetAutoHide((Snapshot.PreviousTaskbarAutoHide.Value & NativeWin32.AbsAutoHide) != 0);

        ExplorerPrivacyController.Restore(Snapshot.PreviousShowRecent, Snapshot.PreviousShowFrequent);

        if (Snapshot.PreviousToastEnabled.HasValue)
            FocusModeController.SetToastEnabled(Snapshot.PreviousToastEnabled.Value);

        if (!string.IsNullOrEmpty(Snapshot.PreviousOutputDeviceId))
            CoreAudioController.SetDefaultDevice(Snapshot.PreviousOutputDeviceId);

        if (!string.IsNullOrEmpty(Snapshot.PreviousInputDeviceId))
            CoreAudioController.SetDefaultDevice(Snapshot.PreviousInputDeviceId);

        if (Snapshot.PreviousSpeakerVolume.HasValue && Settings.ApplyPresetVolume)
            CoreAudioController.SetVolumePercent(EDataFlow.Render, Snapshot.PreviousSpeakerVolume.Value);

        if (Snapshot.PreviousSpeakerMuted.HasValue && Settings.MuteSpeakersOnPresent)
            CoreAudioController.SetMute(EDataFlow.Render, Snapshot.PreviousSpeakerMuted.Value);

        if (Snapshot.PreviousMicMuted.HasValue && Settings.MuteMicOnPresent)
            CoreAudioController.SetMute(EDataFlow.Capture, Snapshot.PreviousMicMuted.Value);

        Snapshot = new PresentationSnapshot();
        SettingsStore.ClearSnapshot();
    }

    public void ApplyHotKeys()
    {
        SaveSettings();
        _hotKeys.RegisterAll(Settings);
    }

    public void SaveSettings()
    {
        L10n.OverrideLanguage = Settings.Language;
        StartupController.SetEnabled(Settings.LaunchAtStartup);
        SettingsStore.Save(Settings);
    }

    public async Task CheckForUpdatesAsync(bool manual)
    {
        if (manual) UpdateStatus = L10n.Tr("正在检查更新…", "正在檢查更新…", "Checking for updates…");
        var (hasUpdate, msg, url, exeUrl) = await UpdateChecker.CheckAsync(Settings.GitHubRepo);
        Settings.LastUpdateCheck = DateTimeOffset.UtcNow;
        SettingsStore.Save(Settings);
        _latestReleaseUrl = url;
        _latestExeDownloadUrl = exeUrl;
        UpdateStatus = msg;
        if (hasUpdate) StatusMessage = msg;
    }

    public async Task<bool> ApplyOtaUpdateAsync(Action<string> onProgress)
    {
        if (string.IsNullOrEmpty(_latestExeDownloadUrl)) return false;
        if (IsPresenting) ExitPresentation();
        return await UpdateChecker.DownloadAndApplyOtaAsync(_latestExeDownloadUrl, onProgress);
    }

    public void Dispose()
    {
        _guardTimer.Stop();
        _windowHook.Dispose();
        if (IsPresenting) RestoreFromSnapshot();
        _hotKeys.Dispose();
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
