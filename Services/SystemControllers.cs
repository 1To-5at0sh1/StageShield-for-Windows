using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
            NativeWin32.EnumWindows((hwnd, _) =>
            {
                IntPtr child = NativeWin32.FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (child != IntPtr.Zero)
                {
                    shellView = child;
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

[ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ITaskbarList
{
    [PreserveSig] int HrInit();
    [PreserveSig] int AddTab(IntPtr hwnd);
    [PreserveSig] int DeleteTab(IntPtr hwnd);
    [PreserveSig] int ActivateTab(IntPtr hwnd);
    [PreserveSig] int SetActiveAlt(IntPtr hwnd);
}

public static class TaskbarFilterController
{
    private static readonly Guid ClsidTaskbarList = new("56FDF344-FD6D-11d0-958A-006097C9A090");

    private static ITaskbarList? CreateList()
    {
        try
        {
            var type = Type.GetTypeFromCLSID(ClsidTaskbarList);
            if (type == null || Activator.CreateInstance(type) is not ITaskbarList list) return null;
            list.HrInit();
            return list;
        }
        catch { return null; }
    }

    public static bool HideTab(IntPtr hwnd)
    {
        var list = CreateList();
        if (list == null) return false;
        try { return list.DeleteTab(hwnd) == 0; }
        catch { return false; }
        finally { Marshal.ReleaseComObject(list); }
    }

    public static void ShowTab(IntPtr hwnd)
    {
        var list = CreateList();
        if (list == null) return;
        try { list.AddTab(hwnd); }
        catch { }
        finally { Marshal.ReleaseComObject(list); }
    }
}

public sealed class WallpaperCurtainManager
{
    private readonly List<Window> _curtains = new();

    public void Show(
        DisplayScope scope,
        string targetDeviceName,
        string hexColor,
        bool showAllowedIcons,
        IEnumerable<string> allowedProcesses)
    {
        Hide();
        var targets = scope == DisplayScope.AllDisplays
            ? Screen.AllScreens
            : Screen.AllScreens.Where(s => string.Equals(s.DeviceName, targetDeviceName, StringComparison.OrdinalIgnoreCase)).ToArray();

        if (targets.Length == 0) targets = new[] { Screen.PrimaryScreen ?? Screen.AllScreens[0] };

        Color color;
        try { color = (Color)ColorConverter.ConvertFromString(hexColor); }
        catch { color = Color.FromRgb(11, 13, 18); }

        var allowedItems = showAllowedIcons ? ResolveAllowedItems(allowedProcesses) : new List<(string Name, string ExePath, ImageSource? Icon)>();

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

            if (allowedItems.Count > 0)
            {
                var panel = new WrapPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Vertical,
                    Margin = new Thickness(28, 28, 28, 68),
                    VerticalAlignment = VerticalAlignment.Top,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left
                };

                foreach (var item in allowedItems)
                {
                    var tile = new System.Windows.Controls.Button
                    {
                        Width = 88,
                        Height = 90,
                        Margin = new Thickness(8),
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Cursor = System.Windows.Input.Cursors.Hand,
                        Tag = item.ExePath
                    };

                    var stack = new StackPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
                    if (item.Icon != null)
                    {
                        stack.Children.Add(new System.Windows.Controls.Image
                        {
                            Source = item.Icon,
                            Width = 42,
                            Height = 42,
                            Margin = new Thickness(0, 4, 0, 6)
                        });
                    }
                    else
                    {
                        stack.Children.Add(new TextBlock
                        {
                            Text = "▣",
                            FontSize = 30,
                            Foreground = new SolidColorBrush(Color.FromRgb(147, 197, 253)),
                            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                            Margin = new Thickness(0, 4, 0, 6)
                        });
                    }

                    stack.Children.Add(new TextBlock
                    {
                        Text = item.Name,
                        Foreground = new SolidColorBrush(Color.FromRgb(229, 231, 235)),
                        FontSize = 11.5,
                        TextAlignment = TextAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxWidth = 80
                    });

                    tile.Content = stack;
                    tile.Click += (_, _) =>
                    {
                        try
                        {
                            if (!string.IsNullOrEmpty(item.ExePath))
                                Process.Start(new ProcessStartInfo(item.ExePath) { UseShellExecute = true });
                        }
                        catch { }
                    };

                    panel.Children.Add(tile);
                }

                w.Content = panel;
            }

            w.Show();
            var hwnd = new WindowInteropHelper(w).Handle;
            SetWindowPos(hwnd, new IntPtr(1), screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Width, screen.Bounds.Height, 0x0010);
            _curtains.Add(w);
        }
    }

    private static List<(string Name, string ExePath, ImageSource? Icon)> ResolveAllowedItems(IEnumerable<string> allowedProcesses)
    {
        var results = new List<(string Name, string ExePath, ImageSource? Icon)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in allowedProcesses)
        {
            var procName = raw.Trim();
            if (string.IsNullOrEmpty(procName) || !seen.Add(procName)) continue;

            string? exePath = null;
            try
            {
                var running = Process.GetProcessesByName(procName);
                foreach (var p in running)
                {
                    try
                    {
                        exePath ??= p.MainModule?.FileName;
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(exePath))
                continue;

            ImageSource? iconSource = null;
            try
            {
                using var ico = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                if (ico != null)
                {
                    var bmp = Imaging.CreateBitmapSourceFromHIcon(
                        ico.Handle,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromWidthAndHeight(48, 48));
                    bmp.Freeze();
                    iconSource = bmp;
                }
            }
            catch { }

            results.Add((procName, exePath, iconSource));
        }

        return results;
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


public static class InstalledAppsScanner
{
    private static readonly string[] IgnoredKeywords =
    {
        "uninstall", "unins0", "setup", "installer", "update", "updater",
        "redist", "vcredist", "crashpad", "helper", "service", "daemon",
        "elevate", "launcher_helper", "readme", "website", "license"
    };

    public static List<InstalledAppEntry> ScanInstalledApps()
    {
        var map = new Dictionary<string, InstalledAppEntry>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string? exePath, string? displayName)
        {
            if (string.IsNullOrWhiteSpace(exePath)) return;
            exePath = exePath.Trim().Trim('"');
            if (!exePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return;

            string procName = Path.GetFileNameWithoutExtension(exePath);
            if (string.IsNullOrWhiteSpace(procName) || procName.Length < 2) return;

            string lowerProc = procName.ToLowerInvariant();
            string lowerDisp = (displayName ?? string.Empty).ToLowerInvariant();
            if (IgnoredKeywords.Any(k => lowerProc.Contains(k) || lowerDisp.Contains(k))) return;

            string lowerPath = exePath.ToLowerInvariant();
            if (lowerPath.Contains(@"\windows\system32\") &&
                !lowerProc.Equals("notepad", StringComparison.OrdinalIgnoreCase) &&
                !lowerProc.Equals("mspaint", StringComparison.OrdinalIgnoreCase) &&
                !lowerProc.Equals("calc", StringComparison.OrdinalIgnoreCase))
                return;

            string friendly = string.IsNullOrWhiteSpace(displayName) ? procName : displayName.Trim();
            if (!map.ContainsKey(procName))
            {
                map[procName] = new InstalledAppEntry
                {
                    ProcessName = procName,
                    DisplayName = friendly,
                    ExePath = exePath
                };
            }
        }

        // 1. Scan currently running GUI processes
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id == Environment.ProcessId || p.MainWindowHandle == IntPtr.Zero) continue;
                string? path = p.MainModule?.FileName;
                string friendly = p.ProcessName;
                try
                {
                    if (!string.IsNullOrEmpty(path))
                    {
                        var desc = FileVersionInfo.GetVersionInfo(path).FileDescription;
                        if (!string.IsNullOrWhiteSpace(desc)) friendly = desc;
                    }
                }
                catch { }
                TryAdd(path, friendly);
            }
            catch { }
            finally { p.Dispose(); }
        }

        // 2. Scan Start Menu & Desktop shortcuts (.lnk) via late-bound WScript.Shell (zero NuGet deps)
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType != null)
            {
                dynamic? shell = Activator.CreateInstance(shellType);
                if (shell != null)
                {
                    var roots = new[]
                    {
                        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
                    };

                    foreach (var root in roots.Where(Directory.Exists))
                    {
                        IEnumerable<string> links;
                        try { links = Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories); }
                        catch { continue; }

                        foreach (var lnk in links)
                        {
                            try
                            {
                                dynamic shortcut = shell.CreateShortcut(lnk);
                                string target = shortcut.TargetPath ?? string.Empty;
                                string name = Path.GetFileNameWithoutExtension(lnk);
                                TryAdd(target, name);
                            }
                            catch { }
                        }
                    }
                    Marshal.ReleaseComObject(shell);
                }
            }
        }
        catch { }

        // 3. Scan Registry Uninstall keys for DisplayIcon executable paths
        var regRoots = new[]
        {
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")
        };

        foreach (var (hive, subPath) in regRoots)
        {
            try
            {
                using var baseKey = hive.OpenSubKey(subPath);
                if (baseKey == null) continue;
                foreach (var name in baseKey.GetSubKeyNames())
                {
                    try
                    {
                        using var sub = baseKey.OpenSubKey(name);
                        var disp = sub?.GetValue("DisplayName") as string;
                        var icon = sub?.GetValue("DisplayIcon") as string;
                        if (string.IsNullOrWhiteSpace(disp) || string.IsNullOrWhiteSpace(icon)) continue;
                        var exe = icon.Split(',')[0].Trim().Trim('"');
                        TryAdd(exe, disp);
                    }
                    catch { }
                }
            }
            catch { }
        }

        return map.Values
            .OrderBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}

public static class AppGuardController
{
    private static readonly int SelfPid = Environment.ProcessId;

    public static List<string> Enforce(
        IEnumerable<string> blockedProcesses,
        BlockStrategy strategy,
        bool filterTaskbar,
        PresentationSnapshot snapshot)
    {
        var blockedEvents = new List<string>();
        var blockedList = blockedProcesses
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (blockedList.Count == 0) return blockedEvents;

        bool altHeld = (NativeWin32.GetAsyncKeyState(0x12) & 0x8000) != 0;

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id == SelfPid) continue;
                var pn = proc.ProcessName;
                if (!blockedList.Any(b => string.Equals(pn, b, StringComparison.OrdinalIgnoreCase)))
                    continue;

                if (strategy == BlockStrategy.StrictClean)
                {
                    try
                    {
                        proc.Kill(entireProcessTree: false);
                        blockedEvents.Add(pn);
                    }
                    catch { }
                    continue;
                }

                var hwnd = proc.MainWindowHandle;
                if (hwnd == IntPtr.Zero) continue;

                if (filterTaskbar)
                {
                    long handle = hwnd.ToInt64();
                    if (!snapshot.HiddenTaskbarHandles.Contains(handle) && TaskbarFilterController.HideTab(hwnd))
                        snapshot.HiddenTaskbarHandles.Add(handle);
                }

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
        return blockedEvents;
    }

    public static void RestoreWindows(PresentationSnapshot snapshot)
    {
        foreach (long raw in snapshot.HiddenTaskbarHandles)
        {
            var hwnd = new IntPtr(raw);
            if (NativeWin32.IsWindow(hwnd))
                TaskbarFilterController.ShowTab(hwnd);
        }
        snapshot.HiddenTaskbarHandles.Clear();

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
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(3) };

    public static string CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.3.0";

    public static string BundledRepoSlug
    {
        get
        {
            var attrs = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>();
            var raw = attrs.FirstOrDefault(a => a.Key == "GitHubRepo")?.Value?.Trim() ?? string.Empty;
            return string.IsNullOrEmpty(raw) ? "1To-5at0sh1/StageShield-for-Windows" : raw;
        }
    }

    public static async Task<(bool hasUpdate, string message, string? releaseUrl, string? exeDownloadUrl)> CheckAsync(string? repoOverride)
    {
        var slug = NormalizeSlug(string.IsNullOrWhiteSpace(repoOverride) ? BundledRepoSlug : repoOverride);
        if (string.IsNullOrEmpty(slug) || !slug.Contains('/'))
            return (false, L10n.Tr("未配置仓库路径", "未設定儲存庫路徑", "Repository not configured"), null, null);

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{slug}/releases/latest");
            req.Headers.Add("Accept", "application/vnd.github+json");
            req.Headers.Add("User-Agent", $"StageShield-Windows/{CurrentVersion}");

            using var resp = await Client.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
                return (false, $"HTTP {(int)resp.StatusCode}", null, null);

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? "";
            var htmlUrl = root.GetProperty("html_url").GetString();
            var latest = tag.TrimStart('v', 'V', 'w', 'i', 'n', '-');

            string? exeUrl = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    var dl = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(dl))
                    {
                        exeUrl = dl;
                        break;
                    }
                }
            }

            if (Version.TryParse(NormalizeVer(latest), out var latestV) &&
                Version.TryParse(NormalizeVer(CurrentVersion), out var currV) &&
                latestV > currV)
            {
                return (true, L10n.Tr($"发现新版本 v{latest}", $"發現新版本 v{latest}", $"Update available: v{latest}"), htmlUrl, exeUrl);
            }

            return (false, L10n.Tr($"已是最新版本 (v{CurrentVersion})", $"已是最新版本 (v{CurrentVersion})", $"Up to date (v{CurrentVersion})"), htmlUrl, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, null, null);
        }
    }

    public static async Task<bool> DownloadAndApplyOtaAsync(string exeDownloadUrl, Action<string> onProgress)
    {
        try
        {
            var currentExe = Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrEmpty(currentExe) || !currentExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                return false;

            var tempExe = Path.Combine(Path.GetTempPath(), $"StageShield_update_{Guid.NewGuid():N}.exe");
            using var req = new HttpRequestMessage(HttpMethod.Get, exeDownloadUrl);
            req.Headers.Add("User-Agent", $"StageShield-Windows/{CurrentVersion}");

            using var resp = await Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();

            long? totalBytes = resp.Content.Headers.ContentLength;
            await using (var remoteStream = await resp.Content.ReadAsStreamAsync())
            await using (var localStream = File.Create(tempExe))
            {
                var buffer = new byte[65536];
                long downloaded = 0;
                int lastPct = -1;
                int read;
                while ((read = await remoteStream.ReadAsync(buffer)) > 0)
                {
                    await localStream.WriteAsync(buffer.AsMemory(0, read));
                    downloaded += read;
                    if (totalBytes is > 0)
                    {
                        int pct = (int)Math.Clamp((downloaded * 100L) / totalBytes.Value, 0, 100);
                        if (pct != lastPct && pct % 5 == 0)
                        {
                            lastPct = pct;
                            onProgress(L10n.Tr($"正在下载更新… {pct}%", $"正在下載更新… {pct}%", $"Downloading update… {pct}%"));
                        }
                    }
                }
            }

            onProgress(L10n.Tr("正在安装并重启…", "正在安裝並重新啟動…", "Installing and restarting…"));

            var updaterScript = Path.Combine(Path.GetTempPath(), "stageshield_apply_update.cmd");
            var scriptBody =
                "@echo off\r\n" +
                "timeout /t 2 /nobreak >nul\r\n" +
                $"move /y \"{tempExe}\" \"{currentExe}\" >nul\r\n" +
                $"start \"\" \"{currentExe}\" --open-settings\r\n" +
                "del \"%~f0\" >nul 2>&1\r\n";
            File.WriteAllText(updaterScript, scriptBody);

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{updaterScript}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            return true;
        }
        catch (Exception ex)
        {
            onProgress(L10n.Tr($"更新失败：{ex.Message}", $"更新失敗：{ex.Message}", $"Update failed: {ex.Message}"));
            return false;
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
