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
    public event Action<string>? BlockedAppIntercepted;
    public event PropertyChangedEventHandler? PropertyChanged;

    public PresentationEngine()
    {
        Settings = SettingsStore.Load();
        L10n.OverrideLanguage = Settings.Language;

        // Crash recovery: restore previous state if app exited unexpectedly while presenting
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
        RescanInstalledApps(seedIfFirstRun: !Settings.HasInitializedInstalledApps);
        RebuildAppRules();
        SyncAudioStates();

        _guardTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _guardTimer.Tick += (_, _) =>
        {
            if (IsPresenting)
            {
                var intercepted = AppGuardController.Enforce(Settings.BlockedProcesses, Settings.Strategy, Settings.FilterTaskbarToAllowedApps, Snapshot);
                if (intercepted.Count > 0)
                {
                    var names = string.Join(", ", intercepted.Distinct(StringComparer.OrdinalIgnoreCase));
                    BlockedAppIntercepted?.Invoke(L10n.Tr($"已拦截封锁应用：{names}", $"已攔截封鎖應用：{names}", $"Blocked app prevented: {names}"));
                }
            }
        };

        _hotKeys = new GlobalHotKeyManager(HandleHotKey);
        _hotKeys.RegisterAll(Settings);

        if (Settings.AutoCheckUpdates &&
            (!Settings.LastUpdateCheck.HasValue || DateTimeOffset.UtcNow - Settings.LastUpdateCheck.Value > TimeSpan.FromHours(24)))
        {
            _ = CheckForUpdatesAsync(manual: false);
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
            if (!Settings.AppDisplayNames.ContainsKey(app.ProcessName))
                Settings.AppDisplayNames[app.ProcessName] = app.DisplayName;
        }

        if (seedIfFirstRun)
        {
            Settings.AllowedProcesses.Clear();
            Settings.BlockedProcesses.Clear();
            foreach (var app in InstalledApps)
            {
                if (AppSettings.KnownBlockedSeeds.Contains(app.ProcessName))
                    Settings.BlockedProcesses.Add(app.ProcessName);
                else if (AppSettings.KnownAllowedSeeds.Contains(app.ProcessName))
                    Settings.AllowedProcesses.Add(app.ProcessName);
            }
            Settings.HasInitializedInstalledApps = true;
            SaveSettings();
        }
    }

    public void AddOrBlockInstalledApp(InstalledAppEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.ProcessName)) return;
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
            AppRules.Add(new AppRuleItem { ProcessName = p, DisplayName = Settings.AppDisplayNames.TryGetValue(p, out var dn) ? dn : p, IsAllowed = false });
        foreach (var p in Settings.AllowedProcesses.Distinct(StringComparer.OrdinalIgnoreCase))
            AppRules.Add(new AppRuleItem { ProcessName = p, DisplayName = Settings.AppDisplayNames.TryGetValue(p, out var dn) ? dn : p, IsAllowed = true });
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
        if (string.IsNullOrEmpty(clean)) return;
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

    public void EnterPresentation()
    {
        if (IsPresenting) return;
        SaveSettings();

        Snapshot = new PresentationSnapshot
        {
            IsActive = true,
            PreviousDesktopIconsVisible = DesktopIconsController.AreIconsVisible(),
            PreviousTaskbarAutoHide = TaskbarController.GetState(),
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
            _curtains.Show(Settings.Scope, Settings.TargetDisplayName, Settings.PresentationBgColor, Settings.ShowAllowedDesktopIcons, Settings.AllowedProcesses);

        if (Settings.AutoHideTaskbar)
            TaskbarController.SetAutoHide(true);

        if (Settings.HideExplorerRecents || Settings.ClearRecentJumpList)
            ExplorerPrivacyController.Apply(Settings.HideExplorerRecents, Settings.ClearRecentJumpList);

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

        var intercepted = AppGuardController.Enforce(Settings.BlockedProcesses, Settings.Strategy, Settings.FilterTaskbarToAllowedApps, Snapshot);
                if (intercepted.Count > 0)
                {
                    var names = string.Join(", ", intercepted.Distinct(StringComparer.OrdinalIgnoreCase));
                    BlockedAppIntercepted?.Invoke(L10n.Tr($"已拦截封锁应用：{names}", $"已攔截封鎖應用：{names}", $"Blocked app prevented: {names}"));
                }
        SettingsStore.SaveSnapshot(Snapshot);

        _guardTimer.Start();
        IsPresenting = true;
        SyncAudioStates();
        StateChanged?.Invoke();
    }

    public void ExitPresentation()
    {
        if (!IsPresenting) return;
        _guardTimer.Stop();
        RestoreFromSnapshot();
        IsPresenting = false;
        SyncAudioStates();
        StateChanged?.Invoke();
    }

    private void RestoreFromSnapshot()
    {
        AppGuardController.RestoreWindows(Snapshot);
        _curtains.Hide();

        if (Snapshot.PreviousDesktopIconsVisible.HasValue)
            DesktopIconsController.SetIconsVisible(Snapshot.PreviousDesktopIconsVisible.Value);

        if (Snapshot.PreviousTaskbarAutoHide.HasValue)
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
        if (IsPresenting) RestoreFromSnapshot();
        _hotKeys.Dispose();
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
