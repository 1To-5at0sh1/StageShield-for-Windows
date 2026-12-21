using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using StageShield.Models;

namespace StageShield.Services;

public static class DisplayInspector
{
    public static List<DisplayInfo> GetDisplays()
    {
        var list = new List<DisplayInfo>();
        int index = 1;
        foreach (var screen in Screen.AllScreens)
        {
            var tag = screen.Primary ? L10n.Tr("主屏", "主螢幕", "Primary") : $"{L10n.Tr("副屏", "副螢幕", "Display")} {index}";
            list.Add(new DisplayInfo
            {
                DeviceName = screen.DeviceName,
                Width = screen.Bounds.Width,
                Height = screen.Bounds.Height,
                IsPrimary = screen.Primary,
                FriendlyLabel = $"{tag} ({screen.Bounds.Width}×{screen.Bounds.Height})"
            });
            index++;
        }
        return list;
    }
}

public static class DesktopIconsController
{
    private static IntPtr GetIconListView()
    {
        IntPtr progman = NativeWin32.FindWindow("Progman", null);
        IntPtr shellView = NativeWin32.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (shellView == IntPtr.Zero)
        {
            IntPtr workerW = IntPtr.Zero;
            NativeWin32.EnumWindows((hwnd, _) =>
            {
                IntPtr child = NativeWin32.FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (child != IntPtr.Zero)
                {
                    shellView = child;
                    workerW = hwnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
        }
        return shellView == IntPtr.Zero ? IntPtr.Zero : NativeWin32.FindWindowEx(shellView, IntPtr.Zero, "SysListView32", null);
    }

    public static bool AreIconsVisible()
    {
        var listView = GetIconListView();
        return listView == IntPtr.Zero || NativeWin32.IsWindowVisible(listView);
    }

    public static void SetIconsVisible(bool visible)
    {
        var listView = GetIconListView();
        if (listView != IntPtr.Zero)
            NativeWin32.ShowWindow(listView, visible ? NativeWin32.SwShow : NativeWin32.SwHide);
    }
}

public sealed class WallpaperCurtainManager
{
    private readonly List<Window> _curtains = new();

    public void Show(DisplayScope scope, string targetDeviceName, string hexColor)
    {
        Hide();
        var targets = scope == DisplayScope.AllDisplays
            ? Screen.AllScreens
            : Screen.AllScreens.Where(s => string.Equals(s.DeviceName, targetDeviceName, StringComparison.OrdinalIgnoreCase)).ToArray();

        if (targets.Length == 0) targets = new[] { Screen.PrimaryScreen ?? Screen.AllScreens[0] };

        Color color;
        try { color = (Color)ColorConverter.ConvertFromString(hexColor); }
        catch { color = Color.FromRgb(11, 13, 18); }

        foreach (var screen in targets)
        {
            var w = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                ShowActivated = false,
                AllowsTransparency = false,
                Background = new SolidColorBrush(color),
                Left = screen.Bounds.Left,
                Top = screen.Bounds.Top,
                Width = screen.Bounds.Width,
                Height = screen.Bounds.Height,
                Topmost = false
            };
            w.Show();
            // Send curtain behind normal apps using HWND_BOTTOM
            var hwnd = new WindowInteropHelper(w).Handle;
            SetWindowPos(hwnd, new IntPtr(1), screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Width, screen.Bounds.Height, 0x0010);
            _curtains.Add(w);
        }
    }

    public void Hide()
    {
        foreach (var w in _curtains)
        {
            try { w.Close(); } catch { }
        }
        _curtains.Clear();
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
}

public static class TaskbarController
{
    public static int GetState()
    {
        var data = new NativeWin32.AppBarData { CbSize = Marshal.SizeOf<NativeWin32.AppBarData>() };
        return (int)NativeWin32.SHAppBarMessage(NativeWin32.AbmGetState, ref data);
    }

    public static void SetAutoHide(bool autoHide)
    {
        var data = new NativeWin32.AppBarData
        {
            CbSize = Marshal.SizeOf<NativeWin32.AppBarData>(),
            LParam = autoHide ? NativeWin32.AbsAutoHide : 0
        };
        NativeWin32.SHAppBarMessage(NativeWin32.AbmSetState, ref data);
    }
}

public static class ExplorerPrivacyController
{
    private const string ExplorerAdvancedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer";

    public static (int? showRecent, int? showFrequent) GetState()
    {
        using var key = Registry.CurrentUser.OpenSubKey(ExplorerKey);
        return (key?.GetValue("ShowRecent") as int?, key?.GetValue("ShowFrequent") as int?);
    }

    public static void Apply(bool hideRecents, bool clearJumpList)
    {
        if (hideRecents)
        {
            using var key = Registry.CurrentUser.CreateSubKey(ExplorerKey);
            key.SetValue("ShowRecent", 0, RegistryValueKind.DWord);
            key.SetValue("ShowFrequent", 0, RegistryValueKind.DWord);
        }
        if (clearJumpList)
        {
            try { NativeWin32.SHAddToRecentDocs(0, IntPtr.Zero); } catch { }
        }
        _ = ExplorerAdvancedKey;
    }

    public static void Restore(int? prevRecent, int? prevFrequent)
    {
        using var key = Registry.CurrentUser.CreateSubKey(ExplorerKey);
        if (prevRecent.HasValue) key.SetValue("ShowRecent", prevRecent.Value, RegistryValueKind.DWord);
        else key.DeleteValue("ShowRecent", false);

        if (prevFrequent.HasValue) key.SetValue("ShowFrequent", prevFrequent.Value, RegistryValueKind.DWord);
        else key.DeleteValue("ShowFrequent", false);
    }
}

public static class FocusModeController
{
    private const string PushNotifKey = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications";

    public static int? GetToastEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PushNotifKey);
        return key?.GetValue("ToastEnabled") as int?;
    }

    public static void SetToastEnabled(int value)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(PushNotifKey);
            key.SetValue("ToastEnabled", value, RegistryValueKind.DWord);
        }
        catch { }
    }
}

public static class StartupController
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "StageShield";

    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
            {
                var exePath = Process.GetCurrentProcess().MainModule?.FileName;
                if (!string.IsNullOrEmpty(exePath))
                    key.SetValue(ValueName, $"\"{exePath}\"", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(ValueName, false);
            }
        }
        catch { }
    }
}

public static class AppGuardController
{
    private static readonly int SelfPid = Environment.ProcessId;

    public static void Enforce(
        IEnumerable<string> blockedProcesses,
        BlockStrategy strategy,
        PresentationSnapshot snapshot)
    {
        var blockedSet = new HashSet<string>(
            blockedProcesses.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()),
            StringComparer.OrdinalIgnoreCase);
        if (blockedSet.Count == 0) return;

        // Alt key bypass for KeepRunning
        bool altHeld = (NativeWin32.GetAsyncKeyState(0x12) & 0x8000) != 0;

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id == SelfPid) continue;
                if (!blockedSet.Contains(proc.ProcessName)) continue;

                if (strategy == BlockStrategy.StrictClean)
                {
                    if (!proc.CloseMainWindow())
                        proc.Kill(entireProcessTree: false);
                    continue;
                }

                var hwnd = proc.MainWindowHandle;
                if (hwnd == IntPtr.Zero) continue;

                if (strategy == BlockStrategy.ScreenShareInvisible)
                {
                    if (NativeWin32.SetWindowDisplayAffinity(hwnd, NativeWin32.AffinityExcludeFromCapture))
                    {
                        long handle = hwnd.ToInt64();
                        if (!snapshot.CloakedWindowHandles.Contains(handle))
                            snapshot.CloakedWindowHandles.Add(handle);
                    }
                }
                else if (strategy == BlockStrategy.KeepRunning && !altHeld)
                {
                    if (NativeWin32.IsWindowVisible(hwnd))
                    {
                        NativeWin32.ShowWindow(hwnd, NativeWin32.SwMinimize);
                        long handle = hwnd.ToInt64();
                        if (!snapshot.HiddenWindowHandles.Contains(handle))
                            snapshot.HiddenWindowHandles.Add(handle);
                    }
                }
            }
            catch { }
            finally { proc.Dispose(); }
        }
    }

    public static void RestoreWindows(PresentationSnapshot snapshot)
    {
        foreach (long raw in snapshot.CloakedWindowHandles)
        {
            var hwnd = new IntPtr(raw);
            if (NativeWin32.IsWindow(hwnd))
                NativeWin32.SetWindowDisplayAffinity(hwnd, NativeWin32.AffinityNone);
        }
        snapshot.CloakedWindowHandles.Clear();

        foreach (long raw in snapshot.HiddenWindowHandles)
        {
            var hwnd = new IntPtr(raw);
            if (NativeWin32.IsWindow(hwnd))
                NativeWin32.ShowWindow(hwnd, NativeWin32.SwRestore);
        }
        snapshot.HiddenWindowHandles.Clear();
    }
}

public sealed class GlobalHotKeyManager : IDisposable
{
    public const int IdTogglePresentation = 9101;
    public const int IdToggleMicMute = 9102;
    public const int IdToggleSpeakerMute = 9103;

    private HwndSource? _source;
    private readonly Action<int> _onHotKey;

    public GlobalHotKeyManager(Action<int> onHotKey)
    {
        _onHotKey = onHotKey;
        var parameters = new HwndSourceParameters("StageShieldHotKeySink")
        {
            Width = 0, Height = 0, WindowStyle = 0
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    public void RegisterAll(AppSettings settings)
    {
        UnregisterAll();
        if (_source == null) return;
        TryRegister(IdTogglePresentation, settings.TogglePresentationKey);
        TryRegister(IdToggleMicMute, settings.ToggleMicMuteKey);
        TryRegister(IdToggleSpeakerMute, settings.ToggleSpeakerMuteKey);
    }

    private void TryRegister(int id, HotKeyCombo combo)
    {
        if (_source == null || combo.IsEmpty) return;
        NativeWin32.RegisterHotKey(_source.Handle, id, combo.Modifiers, combo.VirtualKey);
    }

    public void UnregisterAll()
    {
        if (_source == null) return;
        NativeWin32.UnregisterHotKey(_source.Handle, IdTogglePresentation);
        NativeWin32.UnregisterHotKey(_source.Handle, IdToggleMicMute);
        NativeWin32.UnregisterHotKey(_source.Handle, IdToggleSpeakerMute);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeWin32.WmHotKey)
        {
            _onHotKey(wParam.ToInt32());
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        _source?.RemoveHook(WndProc);
        _source?.Dispose();
        _source = null;
    }
}

public static class UpdateChecker
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(10) };

    public static string CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";

    public static string BundledRepoSlug
    {
        get
        {
            var attrs = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>();
            var raw = attrs.FirstOrDefault(a => a.Key == "GitHubRepo")?.Value?.Trim() ?? string.Empty;
            return string.IsNullOrEmpty(raw) ? "1To-5at0sh1/StageShield-for-Windows" : raw;
        }
    }

    public static async Task<(bool hasUpdate, string message, string? releaseUrl)> CheckAsync(string? repoOverride)
    {
        var slug = NormalizeSlug(string.IsNullOrWhiteSpace(repoOverride) ? BundledRepoSlug : repoOverride);
        if (string.IsNullOrEmpty(slug) || !slug.Contains('/'))
            return (false, L10n.Tr("未配置仓库路径", "未設定儲存庫路徑", "Repository not configured"), null);

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{slug}/releases/latest");
            req.Headers.Add("Accept", "application/vnd.github+json");
            req.Headers.Add("User-Agent", $"StageShield-Windows/{CurrentVersion}");

            using var resp = await Client.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
                return (false, $"HTTP {(int)resp.StatusCode}", null);

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            var htmlUrl = doc.RootElement.GetProperty("html_url").GetString();
            var latest = tag.TrimStart('v', 'V', 'w', 'i', 'n', '-');

            if (Version.TryParse(NormalizeVer(latest), out var latestV) &&
                Version.TryParse(NormalizeVer(CurrentVersion), out var currV) &&
                latestV > currV)
            {
                return (true, L10n.Tr($"发现新版本 v{latest}", $"發現新版本 v{latest}", $"Update available: v{latest}"), htmlUrl);
            }

            return (false, L10n.Tr($"已是最新版本 (v{CurrentVersion})", $"已是最新版本 (v{CurrentVersion})", $"Up to date (v{CurrentVersion})"), htmlUrl);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, null);
        }
    }

    private static string NormalizeSlug(string raw)
    {
        var s = raw.Trim();
        var idx = s.IndexOf("github.com/", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0) s = s[(idx + "github.com/".Length)..];
        s = s.Trim('/');
        if (s.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        var parts = s.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? $"{parts[0]}/{parts[1]}" : string.Empty;
    }

    private static string NormalizeVer(string raw)
    {
        var parts = raw.Split('.', StringSplitOptions.RemoveEmptyEntries).Take(3).ToList();
        while (parts.Count < 3) parts.Add("0");
        return string.Join('.', parts.Select(p => new string(p.TakeWhile(char.IsDigit).ToArray()) is { Length: > 0 } d ? d : "0"));
    }
}
