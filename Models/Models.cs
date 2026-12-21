using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace StageShield.Models;

public enum AppLanguage
{
    System,
    ZhHans,
    ZhHant,
    English
}

public enum DisplayScope
{
    AllDisplays,
    SingleDisplay
}

public enum BlockStrategy
{
    StrictClean,         // Force-close/quit blocked apps + block accidental launches immediately
    KeepRunning,         // Keep alive; minimize/hide immediately on focus (Alt bypass)
    ScreenShareInvisible // WDA_EXCLUDEFROMCAPTURE: visible locally, invisible on Zoom/Teams/Meet
}

public sealed class HotKeyCombo
{
    public uint Modifiers { get; set; }
    public uint VirtualKey { get; set; }

    public bool IsEmpty => VirtualKey == 0;

    public string DisplayString()
    {
        if (IsEmpty) return "None";
        var parts = new List<string>();
        if ((Modifiers & 0x0002) != 0) parts.Add("Ctrl");
        if ((Modifiers & 0x0001) != 0) parts.Add("Alt");
        if ((Modifiers & 0x0004) != 0) parts.Add("Shift");
        if ((Modifiers & 0x0008) != 0) parts.Add("Win");
        var keyName = ((System.Windows.Forms.Keys)VirtualKey).ToString();
        parts.Add(keyName);
        return string.Join(" + ", parts);
    }

    public bool Matches(HotKeyCombo other) =>
        !IsEmpty && !other.IsEmpty && Modifiers == other.Modifiers && VirtualKey == other.VirtualKey;
}

public sealed class InstalledAppEntry
{
    public string ProcessName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string ExePath { get; set; } = string.Empty;

    public string SearchLabel => string.Equals(DisplayName, ProcessName, StringComparison.OrdinalIgnoreCase)
        ? ProcessName
        : $"{DisplayName} ({ProcessName})";

    public override string ToString() => SearchLabel;
}

public sealed class AppRuleItem : INotifyPropertyChanged
{
    private bool _isAllowed;

    public string ProcessName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;

    public string RowLabel => string.Equals(DisplayName, ProcessName, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(DisplayName)
        ? ProcessName
        : $"{DisplayName}  ({ProcessName})";

    public bool IsAllowed
    {
        get => _isAllowed;
        set
        {
            if (_isAllowed == value) return;
            _isAllowed = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsBlocked));
        }
    }

    public bool IsBlocked => !_isAllowed;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class DisplayInfo
{
    public string DeviceName { get; set; } = string.Empty;
    public string FriendlyLabel { get; set; } = string.Empty;
    public int Width { get; set; }
    public int Height { get; set; }
    public bool IsPrimary { get; set; }

    public override string ToString() => FriendlyLabel;
}

public sealed class AudioDeviceInfo
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsDefault { get; set; }

    public override string ToString() => Name;
}

public sealed class AppSettings
{
    public AppLanguage Language { get; set; } = AppLanguage.System;
    public bool LaunchAtStartup { get; set; } = false;
    public bool AutoCheckUpdates { get; set; } = true;
    public string GitHubRepo { get; set; } = string.Empty;
    public DateTimeOffset? LastUpdateCheck { get; set; }

    // First-run onboarding UX
    public bool HasCompletedFirstRun { get; set; } = false;
    public bool HasShownTrayMinimizeTip { get; set; } = false;

    // Displays & clean desktop
    public DisplayScope Scope { get; set; } = DisplayScope.AllDisplays;
    public string TargetDisplayName { get; set; } = string.Empty;
    public bool HideDesktopIcons { get; set; } = true;
    public bool SolidPresentationWallpaper { get; set; } = true;
    public bool ShowAllowedDesktopIcons { get; set; } = true;
    public string PresentationBgColor { get; set; } = "#0B0D12";

    // Apps & Taskbar — default StrictClean so blocked apps are genuinely prevented from launching
    public BlockStrategy Strategy { get; set; } = BlockStrategy.StrictClean;
    public bool FilterTaskbarToAllowedApps { get; set; } = true;
    public bool AutoHideTaskbar { get; set; } = false;
    public bool HasInitializedInstalledApps { get; set; } = false;
    public List<string> AllowedProcesses { get; set; } = new();
    public List<string> BlockedProcesses { get; set; } = new();
    public Dictionary<string, string> AppDisplayNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Audio
    public bool MuteSpeakersOnPresent { get; set; } = false;
    public bool MuteMicOnPresent { get; set; } = true;
    public bool ApplyPresetVolume { get; set; } = false;
    public float PresetVolumePercent { get; set; } = 35f;
    public bool LockOutputDevice { get; set; } = false;
    public string LockedOutputDeviceId { get; set; } = string.Empty;
    public bool LockInputDevice { get; set; } = false;
    public string LockedInputDeviceId { get; set; } = string.Empty;

    // Explorer & Focus
    public bool HideExplorerRecents { get; set; } = true;
    public bool ClearRecentJumpList { get; set; } = false;
    public bool EnableFocusDnd { get; set; } = true;

    // Global Hotkeys
    public HotKeyCombo TogglePresentationKey { get; set; } = new() { Modifiers = 0x0002 | 0x0004, VirtualKey = (uint)System.Windows.Forms.Keys.P };
    public HotKeyCombo ToggleMicMuteKey { get; set; } = new() { Modifiers = 0x0002 | 0x0004, VirtualKey = (uint)System.Windows.Forms.Keys.M };
    public HotKeyCombo ToggleSpeakerMuteKey { get; set; } = new() { Modifiers = 0x0002 | 0x0004, VirtualKey = (uint)System.Windows.Forms.Keys.S };

    public static readonly HashSet<string> KnownAllowedSeeds = new(StringComparer.OrdinalIgnoreCase)
    {
        "POWERPNT", "chrome", "msedge", "firefox", "brave", "Code", "WindowsTerminal",
        "Acrobat", "SumatraPDF", "Obsidian", "Notion", "Zoom", "Teams", "ms-teams", "wps", "wpp"
    };

    public static readonly HashSet<string> KnownBlockedSeeds = new(StringComparer.OrdinalIgnoreCase)
    {
        "WeChat", "Weixin", "WeChatApp", "QQ", "TIM", "Telegram", "WhatsApp", "Discord", "Slack",
        "OUTLOOK", "olk", "HxOutlook", "PhoneExperienceHost", "Photos", "Microsoft.Photos",
        "notepad", "StickyNotes", "OneNote", "DingTalk", "Feishu", "Lark", "AliIM", "WXWork"
    };
}

public sealed class PresentationSnapshot
{
    public bool IsActive { get; set; }
    public bool? PreviousDesktopIconsVisible { get; set; }
    public int? PreviousTaskbarAutoHide { get; set; }
    public int? PreviousShowRecent { get; set; }
    public int? PreviousShowFrequent { get; set; }
    public int? PreviousToastEnabled { get; set; }
    public bool? PreviousSpeakerMuted { get; set; }
    public float? PreviousSpeakerVolume { get; set; }
    public bool? PreviousMicMuted { get; set; }
    public string? PreviousOutputDeviceId { get; set; }
    public string? PreviousInputDeviceId { get; set; }
    public List<long> CloakedWindowHandles { get; set; } = new();
    public List<long> HiddenWindowHandles { get; set; } = new();
    public List<long> HiddenTaskbarHandles { get; set; } = new();
}

public static class SettingsStore
{
    public static readonly string AppDataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StageShield");

    public static readonly string SettingsPath = Path.Combine(AppDataDir, "settings.json");
    public static readonly string SnapshotPath = Path.Combine(AppDataDir, "snapshot.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static AppSettings Load()
    {
        try
        {
            Directory.CreateDirectory(AppDataDir);
            if (!File.Exists(SettingsPath))
                return new AppSettings();
            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(AppDataDir);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, JsonOptions));
        }
        catch { }
    }

    public static PresentationSnapshot? LoadSnapshot()
    {
        try
        {
            if (!File.Exists(SnapshotPath)) return null;
            return JsonSerializer.Deserialize<PresentationSnapshot>(File.ReadAllText(SnapshotPath), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static void SaveSnapshot(PresentationSnapshot snapshot)
    {
        try
        {
            Directory.CreateDirectory(AppDataDir);
            File.WriteAllText(SnapshotPath, JsonSerializer.Serialize(snapshot, JsonOptions));
        }
        catch { }
    }

    public static void ClearSnapshot()
    {
        try
        {
            if (File.Exists(SnapshotPath)) File.Delete(SnapshotPath);
        }
        catch { }
    }
}
