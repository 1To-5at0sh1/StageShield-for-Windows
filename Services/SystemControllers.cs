using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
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
    private static readonly IntPtr HwndBottom = new(1);
    private readonly List<Window> _curtains = new();

    public void Show(
        DisplayScope scope,
        string targetDeviceName,
        string hexColor,
        bool showAllowedIcons,
        bool cleanContextMenu,
        IEnumerable<string> allowedProcesses,
        IReadOnlyList<InstalledAppEntry> installedApps,
        Action? onRefreshDesktop = null,
        Action? onToggleSpeaker = null,
        Action? onToggleMic = null,
        Action? onOpenSettings = null,
        Action? onExitPresentation = null)
    {
        Hide();
        var targets = scope == DisplayScope.AllDisplays
            ? Screen.AllScreens
            : Screen.AllScreens.Where(s => string.Equals(s.DeviceName, targetDeviceName, StringComparison.OrdinalIgnoreCase)).ToArray();

        if (targets.Length == 0) targets = new[] { Screen.PrimaryScreen ?? Screen.AllScreens[0] };

        Color color;
        try { color = (Color)ColorConverter.ConvertFromString(hexColor); }
        catch { color = Color.FromRgb(11, 13, 18); }

        var desktopShortcuts = showAllowedIcons
            ? ResolveAllowedDesktopShortcuts(allowedProcesses, installedApps)
            : new List<(string Label, string LaunchTarget, string Arguments, ImageSource? Icon)>();

        foreach (var screen in targets)
        {
            // Strictly use WorkingArea so the Windows Taskbar is NEVER covered or suppressed!
            var work = screen.WorkingArea;

            var w = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                ShowActivated = false,
                AllowsTransparency = false,
                Background = new SolidColorBrush(color),
                Topmost = false,
                Left = work.Left,
                Top = work.Top,
                Width = 400,
                Height = 300
            };

            if (desktopShortcuts.Count > 0)
            {
                var panel = new WrapPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Vertical,
                    Margin = new Thickness(22, 22, 22, 22),
                    VerticalAlignment = VerticalAlignment.Top,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left
                };

                foreach (var item in desktopShortcuts)
                {
                    var tile = new System.Windows.Controls.Button
                    {
                        Width = 92,
                        Height = 94,
                        Margin = new Thickness(6),
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Cursor = System.Windows.Input.Cursors.Hand,
                        ToolTip = item.Label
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
                        Text = item.Label,
                        Foreground = new SolidColorBrush(Color.FromRgb(243, 244, 246)),
                        FontSize = 11.5,
                        TextAlignment = TextAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxWidth = 84
                    });

                    tile.Content = stack;
                    var targetExe = item.LaunchTarget;
                    var targetArgs = item.Arguments;
                    tile.Click += (_, _) =>
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo
                            {
                                FileName = targetExe,
                                Arguments = targetArgs,
                                UseShellExecute = true
                            });
                        }
                        catch { }
                    };

                    panel.Children.Add(tile);
                }

                w.Content = panel;
            }

            if (cleanContextMenu)
            {
                w.ContextMenu = BuildCleanDesktopContextMenu(
                    onRefreshDesktop, onToggleSpeaker, onToggleMic, onOpenSettings, onExitPresentation);
            }

            w.SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(w).Handle;
                // Hide curtain from Alt+Tab via WS_EX_TOOLWINDOW
                int exStyle = NativeWin32.GetWindowLong(hwnd, NativeWin32.GwlExStyle);
                NativeWin32.SetWindowLong(hwnd, NativeWin32.GwlExStyle, exStyle | NativeWin32.WsExToolWindow);

                // Pin permanently at HWND_BOTTOM via WM_WINDOWPOSCHANGING so clicking icons NEVER covers open windows or taskbar
                var source = HwndSource.FromHwnd(hwnd);
                source?.AddHook((IntPtr _, int msg, IntPtr _, IntPtr lParam, ref bool _) =>
                {
                    if (msg == NativeWin32.WmWindowPosChanging && lParam != IntPtr.Zero)
                    {
                        var wp = Marshal.PtrToStructure<NativeWin32.WindowPos>(lParam);
                        wp.hwndInsertAfter = HwndBottom;
                        Marshal.StructureToPtr(wp, lParam, false);
                    }
                    return IntPtr.Zero;
                });

                // Position using exact physical pixels of WorkingArea (excludes taskbar on any DPI scaling)
                NativeWin32.SetWindowPos(
                    hwnd, HwndBottom,
                    work.Left, work.Top, work.Width, work.Height,
                    NativeWin32.SwpNoActivate);
            };

            w.Show();
            _curtains.Add(w);
        }
    }

    private static List<(string Label, string LaunchTarget, string Arguments, ImageSource? Icon)> ResolveAllowedDesktopShortcuts(
        IEnumerable<string> allowedProcesses,
        IReadOnlyList<InstalledAppEntry> installedApps)
    {
        var results = new List<(string Label, string LaunchTarget, string Arguments, ImageSource? Icon)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Always keep File Explorer ("此电脑 / File Explorer") as the first desktop icon!
        string explorerExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        if (File.Exists(explorerExe))
        {
            results.Add((
                L10n.Tr("文件资源管理器", "檔案總管", "File Explorer"),
                explorerExe,
                "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}",
                ExtractIconImage(explorerExe)));
            seen.Add("explorer");
        }

        var installedMap = installedApps
            .GroupBy(a => a.ProcessName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        // 2. Add all green Allowed apps installed on this PC (whether already running or not)
        foreach (var raw in allowedProcesses)
        {
            var procName = raw.Trim();
            if (string.IsNullOrEmpty(procName) || !seen.Add(procName)) continue;

            string? exePath = null;
            string label = procName;

            if (installedMap.TryGetValue(procName, out var entry))
            {
                if (File.Exists(entry.ExePath)) exePath = entry.ExePath;
                if (!string.IsNullOrWhiteSpace(entry.DisplayName)) label = entry.DisplayName;
            }

            if (string.IsNullOrEmpty(exePath))
            {
                foreach (var p in Process.GetProcessesByName(procName))
                {
                    try { exePath ??= NativeWin32.TryGetProcessPath(p.Id); }
                    catch { }
                    finally { p.Dispose(); }
                }
            }

            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) continue;
            results.Add((label, exePath, string.Empty, ExtractIconImage(exePath)));
        }

        return results;
    }

    private static ImageSource? ExtractIconImage(string exePath)
    {
        try
        {
            using var ico = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
            if (ico == null) return null;
            var bmp = Imaging.CreateBitmapSourceFromHIcon(
                ico.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(48, 48));
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    private static System.Windows.Controls.ContextMenu BuildCleanDesktopContextMenu(
        Action? onRefresh,
        Action? onToggleSpeaker,
        Action? onToggleMic,
        Action? onOpenSettings,
        Action? onExitPresentation)
    {
        var menu = new System.Windows.Controls.ContextMenu
        {
            Background = new SolidColorBrush(Color.FromRgb(26, 29, 38)),
            Foreground = new SolidColorBrush(Color.FromRgb(243, 244, 246)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(51, 56, 69)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4)
        };

        System.Windows.Controls.MenuItem MakeItem(string header, Action? action)
        {
            var mi = new System.Windows.Controls.MenuItem
            {
                Header = header,
                Foreground = new SolidColorBrush(Color.FromRgb(243, 244, 246)),
                Background = new SolidColorBrush(Color.FromRgb(26, 29, 38)),
                Padding = new Thickness(8, 5, 12, 5),
                FontSize = 12.5
            };
            if (action != null)
                mi.Click += (_, _) => action.Invoke();
            return mi;
        }

        string explorerExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

        // Open File Explorer
        menu.Items.Add(MakeItem(L10n.Tr("打开文件资源管理器", "開啟檔案總管", "Open File Explorer"), () =>
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = explorerExe,
                    Arguments = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}",
                    UseShellExecute = true
                });
            }
            catch { }
        }));

        // Paste files to Desktop
        var pasteItem = MakeItem(L10n.Tr("粘贴", "貼上", "Paste"), () =>
        {
            try
            {
                if (!System.Windows.Clipboard.ContainsFileDropList()) return;
                var files = System.Windows.Clipboard.GetFileDropList();
                string? lastDest = null;
                foreach (string? src in files)
                {
                    if (string.IsNullOrEmpty(src)) continue;
                    string name = Path.GetFileName(src);
                    string dest = GetUniqueDesktopPath(desktopDir, name, isDir: Directory.Exists(src));
                    if (File.Exists(src))
                    {
                        File.Copy(src, dest, overwrite: false);
                        lastDest = dest;
                    }
                    else if (Directory.Exists(src))
                    {
                        CopyDirectoryRecursive(src, dest);
                        lastDest = dest;
                    }
                }
                if (!string.IsNullOrEmpty(lastDest))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = explorerExe,
                        Arguments = $"/select,\"{lastDest}\"",
                        UseShellExecute = true
                    });
                }
            }
            catch { }
        });

        menu.Opened += (_, _) =>
        {
            try { pasteItem.IsEnabled = System.Windows.Clipboard.ContainsFileDropList(); }
            catch { pasteItem.IsEnabled = false; }
        };
        menu.Items.Add(pasteItem);

        // New -> Folder / Text Document
        var newParent = MakeItem(L10n.Tr("新建", "新增", "New"), null);
        newParent.Items.Add(MakeItem(L10n.Tr("文件夹", "資料夾", "Folder"), () =>
        {
            try
            {
                string folderPath = GetUniqueDesktopPath(desktopDir, L10n.Tr("新建文件夹", "新增資料夾", "New Folder"), isDir: true);
                Directory.CreateDirectory(folderPath);
                Process.Start(new ProcessStartInfo
                {
                    FileName = explorerExe,
                    Arguments = $"\"{folderPath}\"",
                    UseShellExecute = true
                });
            }
            catch { }
        }));
        newParent.Items.Add(MakeItem(L10n.Tr("文本文档 (.txt)", "文字文件 (.txt)", "Text Document (.txt)"), () =>
        {
            try
            {
                string txtPath = GetUniqueDesktopPath(desktopDir, L10n.Tr("新建文本文档.txt", "新增文字文件.txt", "New Text Document.txt"), isDir: false);
                File.WriteAllText(txtPath, string.Empty);
                Process.Start(new ProcessStartInfo { FileName = txtPath, UseShellExecute = true });
            }
            catch { }
        }));
        menu.Items.Add(newParent);

        menu.Items.Add(MakeItem(L10n.Tr("刷新", "重新整理", "Refresh"), onRefresh));
        menu.Items.Add(new System.Windows.Controls.Separator { Background = new SolidColorBrush(Color.FromRgb(45, 50, 62)) });

        menu.Items.Add(MakeItem(L10n.Tr("切换扬声器静音", "切換揚聲器靜音", "Toggle Speaker Mute"), onToggleSpeaker));
        menu.Items.Add(MakeItem(L10n.Tr("切换麦克风闭麦", "切換麥克風閉麥", "Toggle Microphone Mute"), onToggleMic));
        menu.Items.Add(new System.Windows.Controls.Separator { Background = new SolidColorBrush(Color.FromRgb(45, 50, 62)) });

        menu.Items.Add(MakeItem(L10n.Tr("属性（显示设置）", "內容（顯示設定）", "Properties (Display Settings)"), () =>
        {
            try { Process.Start(new ProcessStartInfo { FileName = "ms-settings:display", UseShellExecute = true }); }
            catch { }
        }));
        menu.Items.Add(MakeItem(L10n.Tr("StageShield 设置…", "StageShield 設定…", "StageShield Settings…"), onOpenSettings));
        menu.Items.Add(MakeItem(L10n.Tr("退出演讲模式", "退出簡報模式", "Exit Presentation Mode"), onExitPresentation));
        return menu;
    }

    private static string GetUniqueDesktopPath(string dir, string baseName, bool isDir)
    {
        string candidate = Path.Combine(dir, baseName);
        if (!File.Exists(candidate) && !Directory.Exists(candidate))
            return candidate;

        string stem = isDir ? baseName : Path.GetFileNameWithoutExtension(baseName);
        string ext = isDir ? string.Empty : Path.GetExtension(baseName);
        for (int i = 2; i < 1000; i++)
        {
            string next = Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!File.Exists(next) && !Directory.Exists(next))
                return next;
        }
        return Path.Combine(dir, $"{stem}_{Guid.NewGuid():N}{ext}");
    }

    private static void CopyDirectoryRecursive(string sourceDir, string targetDir)
    {
        Directory.CreateDirectory(targetDir);
        foreach (var file in Directory.GetFiles(sourceDir))
            File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), overwrite: false);
        foreach (var sub in Directory.GetDirectories(sourceDir))
            CopyDirectoryRecursive(sub, Path.Combine(targetDir, Path.GetFileName(sub)));
    }

    public void Hide()
    {
        foreach (var w in _curtains)
        {
            try { w.Close(); } catch { }
        }
        _curtains.Clear();
    }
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
            LParam = autoHide ? (NativeWin32.AbsAutoHide | NativeWin32.AbsAlwaysOnTop) : NativeWin32.AbsAlwaysOnTop
        };
        NativeWin32.SHAppBarMessage(NativeWin32.AbmSetState, ref data);
    }
}


public static class TaskbarClutterController
{
    private const string SearchKey = @"Software\Microsoft\Windows\CurrentVersion\Search";
    private const string ExplorerAdvKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string PeopleKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\People";
    private const string FeedsKey = @"Software\Microsoft\Windows\CurrentVersion\Feeds";

    private static readonly List<Window> WidgetMasks = new();
    private static DateTimeOffset _lastHeavyWatchdog = DateTimeOffset.MinValue;

    public static void Apply(PresentationSnapshot snapshot)
    {
        CloseMasks();

        snapshot.DidCleanTaskbarClutter = true;
        snapshot.PreviousSearchboxMode = ReadDword(SearchKey, "SearchboxTaskbarMode");
        snapshot.PreviousShowTaskView = ReadDword(ExplorerAdvKey, "ShowTaskViewButton");
        snapshot.PreviousShowCopilot = ReadDword(ExplorerAdvKey, "ShowCopilotButton");
        snapshot.PreviousTaskbarChat = ReadDword(ExplorerAdvKey, "TaskbarMn");
        snapshot.PreviousTaskbarWidgets = ReadDword(ExplorerAdvKey, "TaskbarDa");
        snapshot.PreviousPeopleBand = ReadDword(PeopleKey, "PeopleBand");
        snapshot.PreviousFeedsViewMode = ReadDword(FeedsKey, "ShellFeedsTaskbarViewMode");

        EnforceRegistryAndProcessState();
        HideTrayClutterChildWindows(snapshot);
        EnsureWin11WidgetsMaskIfNeeded();
        _lastHeavyWatchdog = DateTimeOffset.UtcNow;
    }

    // Called continuously during Presentation Mode (both on EVENT_OBJECT_SHOW and 200ms sweep) so Weather/News & Interests can NEVER respawn!
    public static void EnforceContinuous(PresentationSnapshot snapshot)
    {
        if (!snapshot.DidCleanTaskbarClutter) return;

        // 1. Ultra-fast (<0.1ms) Win32 child HWND sweep — immediately re-hides Windows 10/11 bottom-right Weather/Feeds if Explorer re-shows it
        if (HideTrayClutterChildWindows(snapshot))
            SettingsStore.SaveSnapshot(snapshot);

        // 2. Throttled (every 1.2s) registry + Widgets.exe + UIAutomation mask watchdog in case Feeds/Widgets service resets its registry flag
        var now = DateTimeOffset.UtcNow;
        if ((now - _lastHeavyWatchdog).TotalMilliseconds < 1200) return;
        _lastHeavyWatchdog = now;

        bool regResetDetected =
            (ReadDword(SearchKey, "SearchboxTaskbarMode") is int s && s != 0) ||
            (ReadDword(FeedsKey, "ShellFeedsTaskbarViewMode") is int f && f != 2) ||
            (ReadDword(ExplorerAdvKey, "TaskbarDa") is int w && w != 0);

        if (regResetDetected)
            EnforceRegistryAndProcessState();
        else
            KillProcessByName("Widgets");

        EnsureWin11WidgetsMaskIfNeeded();

        // Keep any existing micro-masks anchored topmost over the widget slot
        foreach (var mask in WidgetMasks)
        {
            try
            {
                var hwnd = new WindowInteropHelper(mask).Handle;
                if (hwnd != IntPtr.Zero)
                    NativeWin32.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0,
                        NativeWin32.SwpNoMove | NativeWin32.SwpNoSize | NativeWin32.SwpNoActivate);
            }
            catch { }
        }
    }

    private static void EnforceRegistryAndProcessState()
    {
        WriteDwordSafe(SearchKey, "SearchboxTaskbarMode", 0);
        WriteDwordSafe(ExplorerAdvKey, "ShowTaskViewButton", 0);
        WriteDwordSafe(ExplorerAdvKey, "ShowCopilotButton", 0);
        WriteDwordSafe(ExplorerAdvKey, "TaskbarMn", 0);
        WriteDwordSafe(PeopleKey, "PeopleBand", 0);
        WriteDwordSafe(ExplorerAdvKey, "TaskbarDa", 0);
        WriteDwordSafe(FeedsKey, "ShellFeedsTaskbarViewMode", 2);

        NativeWin32.BroadcastTraySettingsChanged();
        KillProcessByName("Widgets");
    }

    private static bool HideTrayClutterChildWindows(PresentationSnapshot snapshot)
    {
        bool addedAny = false;
        var trays = new List<IntPtr>();
        IntPtr primary = NativeWin32.FindWindow("Shell_TrayWnd", null);
        if (primary != IntPtr.Zero) trays.Add(primary);

        IntPtr sec = IntPtr.Zero;
        while ((sec = NativeWin32.FindWindowEx(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
            trays.Add(sec);

        foreach (var tray in trays)
        {
            NativeWin32.EnumChildWindows(tray, (child, _) =>
            {
                if (!NativeWin32.IsWindowVisible(child)) return true;
                var sb = new StringBuilder(64);
                NativeWin32.GetClassName(child, sb, sb.Capacity);
                string cls = sb.ToString();

                // DynamicContent* = Windows bottom-right Weather / News & Interests ("资讯和兴趣");
                // TrayDummySearchControl = Taskbar Search box; PeopleBand = Taskbar People icon
                if (cls.Equals("TrayDummySearchControl", StringComparison.OrdinalIgnoreCase) ||
                    cls.StartsWith("DynamicContent", StringComparison.OrdinalIgnoreCase) ||
                    cls.Contains("Feeds", StringComparison.OrdinalIgnoreCase) ||
                    cls.Equals("PeopleBand", StringComparison.OrdinalIgnoreCase))
                {
                    NativeWin32.ShowWindow(child, NativeWin32.SwHide);
                    long h = child.ToInt64();
                    if (!snapshot.HiddenTrayChildHandles.Contains(h))
                    {
                        snapshot.HiddenTrayChildHandles.Add(h);
                        addedAny = true;
                    }
                }
                return true;
            }, IntPtr.Zero);
        }

        // Also dismiss any floating News & Interests / Feeds popup flyout window if it tried to open
        IntPtr feedsFlyout = NativeWin32.FindWindow("Windows.UI.Core.CoreWindow", "资讯和兴趣");
        if (feedsFlyout != IntPtr.Zero && NativeWin32.IsWindowVisible(feedsFlyout))
            NativeWin32.ShowWindow(feedsFlyout, NativeWin32.SwHide);

        return addedAny;
    }

    private static void EnsureWin11WidgetsMaskIfNeeded()
    {
        if (Environment.OSVersion.Version.Build < 22000) return;

        // Always inspect live UIAutomation for WidgetsButton on Windows 11:
        // If WidgetsButton is still rendered on screen (e.g. UCPD blocked TaskbarDa or Feeds service respawned it), cover its exact slot!
        try
        {
            var trayHandles = new List<IntPtr>();
            IntPtr primary = NativeWin32.FindWindow("Shell_TrayWnd", null);
            if (primary != IntPtr.Zero) trayHandles.Add(primary);

            IntPtr sec = IntPtr.Zero;
            while ((sec = NativeWin32.FindWindowEx(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                trayHandles.Add(sec);

            var liveRects = new List<(IntPtr Tray, RectBounds Bounds)>();
            foreach (var trayHwnd in trayHandles)
            {
                try
                {
                    var root = System.Windows.Automation.AutomationElement.FromHandle(trayHwnd);
                    var cond = new System.Windows.Automation.PropertyCondition(
                        System.Windows.Automation.AutomationElement.AutomationIdProperty, "WidgetsButton");
                    var btn = root.FindFirst(System.Windows.Automation.TreeScope.Descendants, cond);
                    if (btn != null && !btn.Current.IsOffscreen)
                    {
                        var r = btn.Current.BoundingRectangle;
                        if (!r.IsEmpty && r.Width >= 16 && r.Height >= 16 && r.Width <= 300)
                        {
                            liveRects.Add((trayHwnd, new RectBounds(
                                (int)Math.Floor(r.Left),
                                (int)Math.Floor(r.Top),
                                (int)Math.Ceiling(r.Width),
                                (int)Math.Ceiling(r.Height))));
                        }
                    }
                }
                catch { }
            }

            if (liveRects.Count == 0)
            {
                if (WidgetMasks.Count > 0) CloseMasks();
                return;
            }

            if (WidgetMasks.Count == liveRects.Count)
            {
                for (int i = 0; i < liveRects.Count; i++)
                {
                    var wr = liveRects[i].Bounds;
                    var hwnd = new WindowInteropHelper(WidgetMasks[i]).Handle;
                    if (hwnd != IntPtr.Zero)
                        NativeWin32.SetWindowPos(hwnd, new IntPtr(-1), wr.X, wr.Y, wr.W, wr.H, NativeWin32.SwpNoActivate);
                }
                return;
            }

            CloseMasks();
            foreach (var (trayHwnd, wr) in liveRects)
            {
                Color bg = SampleTaskbarBackdrop(trayHwnd, wr);
                var mask = new Window
                {
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    AllowsTransparency = false,
                    Background = new SolidColorBrush(bg),
                    Topmost = true,
                    Left = wr.X,
                    Top = wr.Y,
                    Width = 10,
                    Height = 10
                };

                mask.SourceInitialized += (_, _) =>
                {
                    var hwnd = new WindowInteropHelper(mask).Handle;
                    int ex = NativeWin32.GetWindowLong(hwnd, NativeWin32.GwlExStyle);
                    NativeWin32.SetWindowLong(hwnd, NativeWin32.GwlExStyle, ex | NativeWin32.WsExToolWindow | NativeWin32.WsExNoActivate);
                    NativeWin32.SetWindowPos(hwnd, new IntPtr(-1), wr.X, wr.Y, wr.W, wr.H, NativeWin32.SwpNoActivate);
                };
                mask.Show();
                WidgetMasks.Add(mask);
            }
        }
        catch { }
    }

    private readonly record struct RectBounds(int X, int Y, int W, int H);

    private static Color SampleTaskbarBackdrop(IntPtr trayHwnd, RectBounds widgetRect)
    {
        try
        {
            if (NativeWin32.GetWindowRect(trayHwnd, out var tr))
            {
                int sampleX = widgetRect.X > (tr.Left + tr.Right) / 2
                    ? Math.Max(tr.Left + 4, widgetRect.X - 6)
                    : Math.Min(tr.Right - 4, widgetRect.X + widgetRect.W + 6);
                int sampleY = tr.Top + Math.Max(2, (tr.Bottom - tr.Top) / 2);

                using var bmp = new System.Drawing.Bitmap(1, 1);
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(sampleX, sampleY, 0, 0, new System.Drawing.Size(1, 1));
                }
                var px = bmp.GetPixel(0, 0);
                return Color.FromRgb(px.R, px.G, px.B);
            }
        }
        catch { }
        return Color.FromRgb(28, 30, 36);
    }

    public static void Restore(PresentationSnapshot snapshot)
    {
        CloseMasks();

        foreach (long raw in snapshot.HiddenTrayChildHandles)
        {
            var hwnd = new IntPtr(raw);
            if (NativeWin32.IsWindow(hwnd))
                NativeWin32.ShowWindow(hwnd, NativeWin32.SwShow);
        }
        snapshot.HiddenTrayChildHandles.Clear();

        if (!snapshot.DidCleanTaskbarClutter) return;

        RestoreDwordSafe(SearchKey, "SearchboxTaskbarMode", snapshot.PreviousSearchboxMode);
        RestoreDwordSafe(ExplorerAdvKey, "ShowTaskViewButton", snapshot.PreviousShowTaskView);
        RestoreDwordSafe(ExplorerAdvKey, "ShowCopilotButton", snapshot.PreviousShowCopilot);
        RestoreDwordSafe(ExplorerAdvKey, "TaskbarMn", snapshot.PreviousTaskbarChat);
        RestoreDwordSafe(ExplorerAdvKey, "TaskbarDa", snapshot.PreviousTaskbarWidgets);
        RestoreDwordSafe(PeopleKey, "PeopleBand", snapshot.PreviousPeopleBand);
        RestoreDwordSafe(FeedsKey, "ShellFeedsTaskbarViewMode", snapshot.PreviousFeedsViewMode);

        snapshot.DidCleanTaskbarClutter = false;
        NativeWin32.BroadcastTraySettingsChanged();
    }

    public static void CloseMasks()
    {
        foreach (var w in WidgetMasks)
        {
            try { w.Close(); } catch { }
        }
        WidgetMasks.Clear();
    }

    private static void KillProcessByName(string name)
    {
        foreach (var p in Process.GetProcessesByName(name))
        {
            try { p.Kill(entireProcessTree: true); }
            catch { }
            finally { p.Dispose(); }
        }
    }

    private static int? ReadDword(string subKey, string name)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(subKey);
            return k?.GetValue(name) is int v ? v : null;
        }
        catch { return null; }
    }

    private static bool WriteDwordSafe(string subKey, string name, int value)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(subKey);
            k.SetValue(name, value, RegistryValueKind.DWord);
            return true;
        }
        catch { return false; }
    }

    private static void RestoreDwordSafe(string subKey, string name, int? previous)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(subKey);
            if (previous.HasValue)
                k.SetValue(name, previous.Value, RegistryValueKind.DWord);
            else
                k.DeleteValue(name, false);
        }
        catch { }
    }
}

public static class ContextMenuPrivacyController
{
    private const string BlockedExtKey = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";

    // Optional AI/media promotional right-click clutter CLSIDs (Ask Copilot, Edit with Clipchamp/Photos/Paint)
    private static readonly string[] KnownClutterGuids =
    {
        "{CB3B0003-8088-4EDE-8769-8B354AB2FF8C}",
        "{CA6CC9F1-867A-481E-951E-A28C5E4F01EA}",
        "{8BCF599D-B158-450F-B4C2-430932F2AF2F}",
        "{2430F218-B743-4FD6-97BF-5C76541B4AE9}"
    };

    private static readonly string[] HandlerScopes =
    {
        @"*\shellex\ContextMenuHandlers",
        @"AllFilesystemObjects\shellex\ContextMenuHandlers",
        @"Directory\shellex\ContextMenuHandlers",
        @"Directory\Background\shellex\ContextMenuHandlers",
        @"Folder\shellex\ContextMenuHandlers"
    };

    private static readonly string[] VerbScopes =
    {
        @"*\shell",
        @"AllFilesystemObjects\shell",
        @"Directory\shell",
        @"Directory\Background\shell",
        @"Folder\shell"
    };

    // Essential native Windows verbs (Open, Copy, Paste, New, Properties, Compress/Extract, etc.) — ALWAYS preserved
    private static readonly HashSet<string> EssentialSystemVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "open", "opennewprocess", "opennewwindow", "opennewtab", "edit", "new",
        "explore", "find", "print", "printto", "properties", "runas", "runasuser",
        "pintohome", "cut", "copy", "paste", "delete", "rename",
        "extract", "extractall", "compress", "CompressedFolder", "Windows.Share", "Windows.ModernShare"
    };

    // Universal archiver signatures covering 7-Zip, WinRAR, Bandizip, NanaZip, PeaZip, WinZip, 2345好压/HaoZip, 360压缩, 快压, BreeZip, etc.
    private static readonly string[] ArchiverKeywords =
    {
        "7-zip", "7zip", "7z", "winrar", "rarext", "rarlab", "bandizip", "bandisoft", "bdzshl",
        "nanazip", "peazip", "winzip", "haozip", "2345", "360zip", "kuaizip", "breezip",
        "izarc", "alzip", "zipfldr", "tarfldr", "archiver", "compress", "extract",
        "压缩", "解压", "好压"
    };

    public static void Apply(PresentationSnapshot snapshot)
    {
        snapshot.DidCleanContextMenus = true;
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var archiverDirs = DiscoverInstalledArchiverDirectories(winDir);

        // 1. Block ONLY non-archiver third-party COM ContextMenuHandlers + promotional AI/media clutter
        try
        {
            using var blockedKey = Registry.CurrentUser.CreateSubKey(BlockedExtKey);
            var alreadyBlocked = new HashSet<string>(blockedKey.GetValueNames(), StringComparer.OrdinalIgnoreCase);
            var guidsToBlock = new HashSet<string>(KnownClutterGuids, StringComparer.OrdinalIgnoreCase);

            foreach (var scope in HandlerScopes)
            {
                try
                {
                    using var sk = Registry.ClassesRoot.OpenSubKey(scope);
                    if (sk == null) continue;
                    foreach (var subName in sk.GetSubKeyNames())
                    {
                        // Never touch New, SendTo, Open With, or any Archiver handler subkey!
                        if (subName.Equals("New", StringComparison.OrdinalIgnoreCase) ||
                            subName.Equals("SendTo", StringComparison.OrdinalIgnoreCase) ||
                            subName.Equals("Open With", StringComparison.OrdinalIgnoreCase) ||
                            MatchesArchiverKeyword(subName))
                        {
                            continue;
                        }

                        string? guid = ExtractGuid(subName);
                        if (guid == null)
                        {
                            using var child = sk.OpenSubKey(subName);
                            guid = ExtractGuid(child?.GetValue(null) as string);
                        }
                        if (guid == null) continue;

                        if (ShouldBlockThirdPartyClsid(guid, subName, winDir, archiverDirs))
                            guidsToBlock.Add(guid);
                    }
                }
                catch { }
            }

            foreach (var guid in guidsToBlock)
            {
                if (alreadyBlocked.Contains(guid)) continue;
                blockedKey.SetValue(guid, "StageShield", RegistryValueKind.String);
                snapshot.AddedBlockedShellExtGuids.Add(guid);
            }
        }
        catch { }

        // 2. Hide ONLY non-archiver third-party static verbs (preserving all native Windows & user Archiver verbs!)
        foreach (var scope in VerbScopes)
        {
            try
            {
                using var crScope = Registry.ClassesRoot.OpenSubKey(scope);
                if (crScope == null) continue;

                foreach (var verb in crScope.GetSubKeyNames())
                {
                    if (EssentialSystemVerbs.Contains(verb) || MatchesArchiverKeyword(verb))
                        continue;

                    using var crVerb = crScope.OpenSubKey(verb);
                    if (crVerb == null || crVerb.GetValue("LegacyDisable") != null)
                        continue;

                    // Keep native Windows verbs & user's installed archiver verbs completely untouched!
                    if (!IsNonArchiverThirdPartyVerb(crVerb, verb, winDir, archiverDirs))
                        continue;

                    string hkcuSubPath = $@"Software\Classes\{scope}\{verb}";
                    bool existedBefore;
                    using (var test = Registry.CurrentUser.OpenSubKey(hkcuSubPath))
                        existedBefore = test != null;

                    using var hkcuVerb = Registry.CurrentUser.CreateSubKey(hkcuSubPath);
                    hkcuVerb.SetValue("LegacyDisable", string.Empty, RegistryValueKind.String);
                    snapshot.DisabledContextVerbs.Add(new ContextVerbBackupEntry
                    {
                        SubKeyPath = hkcuSubPath,
                        CreatedSubKey = !existedBefore
                    });
                }
            }
            catch { }
        }

        NativeWin32.SHChangeNotify(NativeWin32.ShcneAssocChanged, NativeWin32.ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
    }

    public static void Restore(PresentationSnapshot snapshot)
    {
        if (!snapshot.DidCleanContextMenus) return;

        try
        {
            using var blockedKey = Registry.CurrentUser.OpenSubKey(BlockedExtKey, writable: true);
            if (blockedKey != null)
            {
                foreach (var guid in snapshot.AddedBlockedShellExtGuids)
                    blockedKey.DeleteValue(guid, false);
            }
        }
        catch { }
        snapshot.AddedBlockedShellExtGuids.Clear();

        foreach (var entry in snapshot.DisabledContextVerbs)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(entry.SubKeyPath, writable: true))
                {
                    k?.DeleteValue("LegacyDisable", false);
                }

                if (entry.CreatedSubKey)
                {
                    using var check = Registry.CurrentUser.OpenSubKey(entry.SubKeyPath);
                    if (check != null && check.ValueCount == 0 && check.SubKeyCount == 0)
                    {
                        check.Close();
                        Registry.CurrentUser.DeleteSubKey(entry.SubKeyPath, false);
                    }
                }
            }
            catch { }
        }
        snapshot.DisabledContextVerbs.Clear();
        snapshot.DidCleanContextMenus = false;

        NativeWin32.SHChangeNotify(NativeWin32.ShcneAssocChanged, NativeWin32.ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
    }

    // Dynamically discovers the installation directories of whatever compression software (.zip/.rar/.7z/.tar/.gz) is installed on this PC
    private static List<string> DiscoverInstalledArchiverDirectories(string winDir)
    {
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAddDirFromBinaryPath(string? rawCmd)
        {
            var bin = ExtractFirstBinaryPath(rawCmd);
            if (string.IsNullOrEmpty(bin)) return;
            var dir = Path.GetDirectoryName(bin);
            if (string.IsNullOrEmpty(dir) || dir.StartsWith(winDir, StringComparison.OrdinalIgnoreCase)) return;
            if (dir.Split(Path.DirectorySeparatorChar).Length >= 3)
                dirs.Add(dir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar);
        }

        // 1. Inspect user's registered file associations for .zip, .rar, .7z, .tar, .gz
        foreach (var ext in new[] { ".zip", ".rar", ".7z", ".tar", ".gz" })
        {
            try
            {
                var progIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var uc = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{ext}\UserChoice"))
                {
                    if (uc?.GetValue("ProgId") is string pid && !string.IsNullOrWhiteSpace(pid))
                        progIds.Add(pid);
                }
                using (var ow = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{ext}\OpenWithProgids"))
                {
                    if (ow != null)
                        foreach (var name in ow.GetValueNames())
                            if (!string.IsNullOrWhiteSpace(name)) progIds.Add(name);
                }
                using (var crExt = Registry.ClassesRoot.OpenSubKey(ext))
                {
                    if (crExt?.GetValue(null) is string defPid && !string.IsNullOrWhiteSpace(defPid))
                        progIds.Add(defPid);
                    using var crOw = crExt?.OpenSubKey("OpenWithProgids");
                    if (crOw != null)
                        foreach (var name in crOw.GetValueNames())
                            if (!string.IsNullOrWhiteSpace(name)) progIds.Add(name);
                }

                foreach (var pid in progIds)
                {
                    using var cmdKey = Registry.ClassesRoot.OpenSubKey($@"{pid}\shell\open\command");
                    TryAddDirFromBinaryPath(cmdKey?.GetValue(null) as string);
                }
            }
            catch { }
        }

        // 2. Inspect Uninstall registry for any installed archiver software (7-Zip, WinRAR, Bandizip, 2345好压, 360压缩, PeaZip, etc.)
        var uninstallRoots = new[]
        {
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")
        };
        foreach (var (hive, subPath) in uninstallRoots)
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
                        var disp = sub?.GetValue("DisplayName") as string ?? string.Empty;
                        if (!MatchesArchiverKeyword(disp) && !MatchesArchiverKeyword(name)) continue;

                        var loc = (sub?.GetValue("InstallLocation") as string)?.Trim().Trim('"');
                        if (!string.IsNullOrEmpty(loc) && Directory.Exists(loc) && !loc.StartsWith(winDir, StringComparison.OrdinalIgnoreCase))
                            dirs.Add(loc.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar);

                        TryAddDirFromBinaryPath(sub?.GetValue("DisplayIcon") as string);
                    }
                    catch { }
                }
            }
            catch { }
        }

        return dirs.ToList();
    }

    private static bool MatchesArchiverKeyword(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return ArchiverKeywords.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsBinaryFromArchiver(string binaryPath, List<string> archiverDirs)
    {
        if (MatchesArchiverKeyword(binaryPath)) return true;
        if (archiverDirs.Any(d => binaryPath.StartsWith(d, StringComparison.OrdinalIgnoreCase))) return true;
        try
        {
            if (File.Exists(binaryPath))
            {
                var info = FileVersionInfo.GetVersionInfo(binaryPath);
                if (MatchesArchiverKeyword(info.ProductName) ||
                    MatchesArchiverKeyword(info.FileDescription) ||
                    MatchesArchiverKeyword(info.CompanyName))
                {
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    private static bool ShouldBlockThirdPartyClsid(string guid, string subKeyName, string winDir, List<string> archiverDirs)
    {
        // Never block Windows' built-in New menu, SendTo menu, or Open With handlers
        if (guid.Equals("{D969A300-E7FF-11d0-A93B-00A0C90F2719}", StringComparison.OrdinalIgnoreCase) ||
            guid.Equals("{7BA4C740-9E81-11CF-99D3-00AA004AE837}", StringComparison.OrdinalIgnoreCase) ||
            guid.Equals("{09799AFB-AD67-11d1-ABCD-00C04FC30936}", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            using var clsidKey = Registry.ClassesRoot.OpenSubKey($@"CLSID\{guid}");
            var clsidDesc = clsidKey?.GetValue(null) as string;
            if (MatchesArchiverKeyword(subKeyName) || MatchesArchiverKeyword(clsidDesc))
                return false;

            using var inproc = clsidKey?.OpenSubKey("InprocServer32");
            var dll = ExtractFirstBinaryPath(inproc?.GetValue(null) as string);
            if (string.IsNullOrEmpty(dll)) return false;

            // Keep all native Windows shell extensions inside C:\Windows (New, Copy/Paste, native ZIP/TAR/7z, Properties, etc.)
            if (!dll.Contains('\\') || dll.StartsWith(winDir, StringComparison.OrdinalIgnoreCase))
                return false;

            // Keep all user-installed Archiver shell extensions (7-Zip, WinRAR, Bandizip, 2345好压, 360压缩, PeaZip, etc.)
            if (IsBinaryFromArchiver(dll, archiverDirs))
                return false;

            return true;
        }
        catch { return false; }
    }

    private static bool IsNonArchiverThirdPartyVerb(RegistryKey crVerb, string verbName, string winDir, List<string> archiverDirs)
    {
        try
        {
            var mui = crVerb.GetValue("MUIVerb") as string ?? (crVerb.GetValue(null) as string ?? string.Empty);
            if (MatchesArchiverKeyword(verbName) || MatchesArchiverKeyword(mui))
                return false;

            // If MUIVerb references a native Windows system resource (e.g. @shell32.dll,-1234 or @windows.storage.dll), keep it!
            if (mui.StartsWith("@", StringComparison.Ordinal) &&
                (!mui.Contains('\\') || mui.Contains(winDir, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            // Check command subkey executable
            using var cmdKey = crVerb.OpenSubKey("command");
            var rawCmd = cmdKey?.GetValue(null) as string;
            var exePath = ExtractFirstBinaryPath(rawCmd);

            if (!string.IsNullOrEmpty(exePath))
            {
                if (!exePath.Contains('\\') || exePath.StartsWith(winDir, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (IsBinaryFromArchiver(exePath, archiverDirs))
                    return false;
                return true;
            }

            // Check ExplorerCommandHandler / DelegateExecute CLSID if no direct command exe
            var handlerGuid = ExtractGuid(crVerb.GetValue("ExplorerCommandHandler") as string)
                           ?? ExtractGuid(cmdKey?.GetValue("DelegateExecute") as string);
            if (!string.IsNullOrEmpty(handlerGuid))
                return ShouldBlockThirdPartyClsid(handlerGuid, verbName, winDir, archiverDirs);

            // If there is no external binary outside C:\Windows, treat as native Windows verb and keep it
            return false;
        }
        catch { return false; }
    }

    private static string? ExtractFirstBinaryPath(string? rawCommand)
    {
        if (string.IsNullOrWhiteSpace(rawCommand)) return null;
        string s = Environment.ExpandEnvironmentVariables(rawCommand.Trim());
        if (s.StartsWith('"'))
        {
            int endQuote = s.IndexOf('"', 1);
            if (endQuote > 1) s = s.Substring(1, endQuote - 1);
        }
        else
        {
            int exeIdx = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            int dllIdx = s.IndexOf(".dll", StringComparison.OrdinalIgnoreCase);
            int cut = exeIdx >= 0 ? exeIdx + 4 : (dllIdx >= 0 ? dllIdx + 4 : -1);
            if (cut > 0) s = s[..cut];
            else s = s.Split(',', ' ')[0];
        }
        return s.Trim().Trim('"');
    }

    private static string? ExtractGuid(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim();
        int open = s.IndexOf('{');
        int close = s.IndexOf('}');
        if (open >= 0 && close > open && (close - open) >= 36)
        {
            var candidate = s.Substring(open, close - open + 1);
            return Guid.TryParse(candidate, out Guid _) ? candidate : null;
        }
        return null;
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
        "uninstall", "unins0", "setup", "installer", "updater",
        "redist", "vcredist", "crashpad", "crashreporter", "helper",
        "service", "daemon", "elevate", "readme", "website", "license"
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
            if (AppGuardController.IsSystemProtectedProcess(procName)) return;

            string lowerProc = procName.ToLowerInvariant();
            string lowerDisp = (displayName ?? string.Empty).ToLowerInvariant();
            if (lowerProc == "update" || IgnoredKeywords.Any(k => lowerProc.Contains(k) || lowerDisp.Contains(k)))
                return;

            string lowerPath = exePath.ToLowerInvariant();
            if (lowerPath.Contains(@"\windows\system32\") &&
                !lowerProc.Equals("notepad", StringComparison.OrdinalIgnoreCase) &&
                !lowerProc.Equals("mspaint", StringComparison.OrdinalIgnoreCase) &&
                !lowerProc.Equals("calc", StringComparison.OrdinalIgnoreCase))
                return;

            string friendly = string.IsNullOrWhiteSpace(displayName) ? procName : displayName.Trim();
            if (!map.TryGetValue(procName, out var existing))
            {
                map[procName] = new InstalledAppEntry
                {
                    ProcessName = procName,
                    DisplayName = friendly,
                    ExePath = exePath
                };
            }
            else if (string.Equals(existing.DisplayName, existing.ProcessName, StringComparison.OrdinalIgnoreCase)
                     && !string.Equals(friendly, procName, StringComparison.OrdinalIgnoreCase))
            {
                existing.DisplayName = friendly;
            }
        }

        // 1. Scan ALL running user processes via QueryFullProcessImageName (catches tray-minimized WeChat/QQ/Telegram!)
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id <= 4 || p.Id == Environment.ProcessId) continue;
                if (AppGuardController.IsSystemProtectedProcess(p.ProcessName)) continue;

                string? path = NativeWin32.TryGetProcessPath(p.Id);
                if (string.IsNullOrEmpty(path)) continue;

                string lowerPath = path.ToLowerInvariant();
                if (lowerPath.Contains(@"\windows\system32\") || lowerPath.Contains(@"\windows\syswow64\"))
                {
                    if (!p.ProcessName.Equals("notepad", StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                string friendly = p.ProcessName;
                try
                {
                    var desc = FileVersionInfo.GetVersionInfo(path).FileDescription;
                    if (!string.IsNullOrWhiteSpace(desc)) friendly = desc;
                }
                catch { }
                TryAdd(path, friendly);
            }
            catch { }
            finally { p.Dispose(); }
        }

        // 2. Scan Start Menu & Desktop shortcuts (.lnk), resolving Squirrel Update.exe --processStart <App>.exe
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
                                string target = (shortcut.TargetPath as string ?? string.Empty).Trim();
                                string args = (shortcut.Arguments as string ?? string.Empty).Trim();
                                string name = Path.GetFileNameWithoutExtension(lnk);

                                if (target.EndsWith(@"\Update.exe", StringComparison.OrdinalIgnoreCase))
                                {
                                    target = ResolveSquirrelTarget(target, args) ?? string.Empty;
                                }
                                if (!string.IsNullOrEmpty(target) && File.Exists(target))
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

        // 3. Scan Registry App Paths (catches WeChat, QQ, Chrome, Office, etc.)
        var appPathRoots = new[]
        {
            (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths"),
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths")
        };
        foreach (var (hive, subPath) in appPathRoots)
        {
            try
            {
                using var baseKey = hive.OpenSubKey(subPath);
                if (baseKey == null) continue;
                foreach (var subName in baseKey.GetSubKeyNames())
                {
                    try
                    {
                        using var sub = baseKey.OpenSubKey(subName);
                        var exe = (sub?.GetValue(null) as string)?.Trim().Trim('"');
                        if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) continue;
                        string friendly = Path.GetFileNameWithoutExtension(exe);
                        try
                        {
                            var desc = FileVersionInfo.GetVersionInfo(exe).FileDescription;
                            if (!string.IsNullOrWhiteSpace(desc)) friendly = desc;
                        }
                        catch { }
                        TryAdd(exe, friendly);
                    }
                    catch { }
                }
            }
            catch { }
        }

        // 4. Scan Registry Uninstall keys (DisplayIcon + InstallLocation)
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
                        if (string.IsNullOrWhiteSpace(disp)) continue;

                        string? exe = null;
                        var icon = sub?.GetValue("DisplayIcon") as string;
                        if (!string.IsNullOrWhiteSpace(icon))
                        {
                            var candidate = icon.Split(',')[0].Trim().Trim('"');
                            if (candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(candidate))
                                exe = candidate;
                        }

                        if (string.IsNullOrEmpty(exe))
                        {
                            var installLoc = (sub?.GetValue("InstallLocation") as string)?.Trim().Trim('"');
                            if (!string.IsNullOrEmpty(installLoc) && Directory.Exists(installLoc))
                            {
                                exe = Directory.EnumerateFiles(installLoc, "*.exe", SearchOption.TopDirectoryOnly)
                                    .FirstOrDefault(f => !IgnoredKeywords.Any(k => Path.GetFileNameWithoutExtension(f).Contains(k, StringComparison.OrdinalIgnoreCase)));
                            }
                        }

                        if (!string.IsNullOrEmpty(exe))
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

    private static string? ResolveSquirrelTarget(string updateExePath, string arguments)
    {
        try
        {
            string? dir = Path.GetDirectoryName(updateExePath);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;

            string? targetExeName = null;
            var parts = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length - 1; i++)
            {
                if (parts[i].Equals("--processStart", StringComparison.OrdinalIgnoreCase))
                {
                    targetExeName = parts[i + 1].Trim('"');
                    break;
                }
            }

            foreach (var appDir in Directory.EnumerateDirectories(dir, "app-*").OrderByDescending(d => d))
            {
                if (!string.IsNullOrEmpty(targetExeName))
                {
                    var candidate = Path.Combine(appDir, targetExeName);
                    if (File.Exists(candidate)) return candidate;
                }
                var firstExe = Directory.EnumerateFiles(appDir, "*.exe", SearchOption.TopDirectoryOnly).FirstOrDefault();
                if (!string.IsNullOrEmpty(firstExe)) return firstExe;
            }
        }
        catch { }
        return null;
    }
}

public sealed class RealTimeWindowHook : IDisposable
{
    private readonly NativeWin32.WinEventDelegate _proc;
    private IntPtr _hookFg;
    private IntPtr _hookShow;

    public RealTimeWindowHook(Action onWindowActivity)
    {
        _proc = (_, _, hwnd, idObject, _, _, _) =>
        {
            if (hwnd != IntPtr.Zero && idObject == 0)
                onWindowActivity();
        };
    }

    public void Start()
    {
        Stop();
        uint flags = NativeWin32.WinEventOutOfContext | NativeWin32.WinEventSkipOwnProcess;
        _hookFg = NativeWin32.SetWinEventHook(NativeWin32.EventSystemForeground, NativeWin32.EventSystemForeground, IntPtr.Zero, _proc, 0, 0, flags);
        _hookShow = NativeWin32.SetWinEventHook(NativeWin32.EventObjectShow, NativeWin32.EventObjectShow, IntPtr.Zero, _proc, 0, 0, flags);
    }

    public void Stop()
    {
        if (_hookFg != IntPtr.Zero) { NativeWin32.UnhookWinEvent(_hookFg); _hookFg = IntPtr.Zero; }
        if (_hookShow != IntPtr.Zero) { NativeWin32.UnhookWinEvent(_hookShow); _hookShow = IntPtr.Zero; }
    }

    public void Dispose() => Stop();
}

public static class AppGuardController
{
    private static readonly int SelfPid = Environment.ProcessId;
    private static IntPtr _altBypassedHwnd = IntPtr.Zero;
    private static readonly Dictionary<string, DateTimeOffset> LastNotifyAt = new(StringComparer.OrdinalIgnoreCase);

    // Core Windows Shell & OS processes that MUST NEVER be terminated or stripped from the taskbar
    private static readonly HashSet<string> ProtectedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "StageShield", "dwm", "ShellExperienceHost", "StartMenuExperienceHost",
        "SearchHost", "SearchApp", "TextInputHost", "sihost", "taskhostw", "ctfmon", "conhost",
        "ApplicationFrameHost", "System", "Idle", "svchost", "csrss", "winlogon", "wininit",
        "services", "lsass", "smss", "fontdrvhost", "RuntimeBroker", "dllhost", "smartscreen",
        "SecurityHealthSystray", "audiodg", "spoolsv", "WmiPrvSE"
    };

    // Process-family alias groups so blocking one name catches launcher/UI companion processes automatically
    private static readonly string[][] ProcessAliasFamilies =
    {
        new[] { "WeChat", "Weixin", "WeChatApp", "WeChatAppEx", "WeChatPlayer" },
        new[] { "WXWork", "WXWorkWeb" },
        new[] { "QQ", "TIM", "QQConnect" },
        new[] { "WhatsApp", "WhatsApp.Root" },
        new[] { "Feishu", "Lark" },
        new[] { "Teams", "ms-teams" },
        new[] { "OUTLOOK", "olk", "HxOutlook", "HxTsr" },
        new[] { "Photos", "Microsoft.Photos" },
        new[] { "StickyNotes", "Microsoft.Notes" }
    };

    public static bool IsSystemProtectedProcess(string? processName) =>
        string.IsNullOrWhiteSpace(processName) || ProtectedProcesses.Contains(processName.Trim());

    private static HashSet<string> ExpandBlockedSet(IEnumerable<string> rawBlocked)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in rawBlocked)
        {
            var clean = raw?.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase) ?? string.Empty;
            if (string.IsNullOrEmpty(clean) || IsSystemProtectedProcess(clean)) continue;
            set.Add(clean);

            foreach (var family in ProcessAliasFamilies)
            {
                if (family.Any(m => m.Equals(clean, StringComparison.OrdinalIgnoreCase)))
                {
                    foreach (var member in family)
                        if (!IsSystemProtectedProcess(member)) set.Add(member);
                }
            }
        }
        return set;
    }

    public static List<string> Enforce(
        IEnumerable<string> blockedProcesses,
        IReadOnlyList<InstalledAppEntry> installedApps,
        BlockStrategy strategy,
        bool filterTaskbar,
        PresentationSnapshot snapshot)
    {
        var notifiedEvents = new List<string>();
        var blockedSet = ExpandBlockedSet(blockedProcesses);
        if (blockedSet.Count == 0) return notifiedEvents;

        // Also match child executables inside blocked app installation folders (excluding shared OS directories)
        var blockedDirs = new List<string>();
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var entry in installedApps)
        {
            if (!blockedSet.Contains(entry.ProcessName)) continue;
            var dir = Path.GetDirectoryName(entry.ExePath);
            if (string.IsNullOrEmpty(dir) || dir.StartsWith(winDir, StringComparison.OrdinalIgnoreCase)) continue;
            if (dir.Split(Path.DirectorySeparatorChar).Length >= 3)
                blockedDirs.Add(dir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar);
        }

        bool IsPidBlocked(int pid, out string matchedName)
        {
            matchedName = string.Empty;
            if (pid <= 4 || pid == SelfPid) return false;
            string procName = string.Empty;
            try
            {
                using var p = Process.GetProcessById(pid);
                procName = p.ProcessName;
            }
            catch { return false; }

            if (IsSystemProtectedProcess(procName)) return false;
            if (blockedSet.Contains(procName))
            {
                matchedName = procName;
                return true;
            }

            if (blockedDirs.Count > 0)
            {
                var path = NativeWin32.TryGetProcessPath(pid);
                if (!string.IsNullOrEmpty(path) &&
                    blockedDirs.Any(d => path.StartsWith(d, StringComparison.OrdinalIgnoreCase)))
                {
                    matchedName = procName;
                    return true;
                }
            }
            return false;
        }

        void RecordNotificationOnce(string procName)
        {
            var now = DateTimeOffset.UtcNow;
            if (!LastNotifyAt.TryGetValue(procName, out var prev) || (now - prev).TotalSeconds >= 4)
            {
                LastNotifyAt[procName] = now;
                notifiedEvents.Add(procName);
            }
        }

        // MODE 1: StrictClean — Immediately terminate blocked apps and any accidental relaunches
        if (strategy == BlockStrategy.StrictClean)
        {
            // Close UWP ApplicationFrameWindow wrappers hosting blocked Store apps first
            NativeWin32.EnumWindows((hwnd, _) =>
            {
                if (!NativeWin32.IsWindowVisible(hwnd)) return true;
                if (IsUwpFrameHostingBlockedApp(hwnd, IsPidBlocked, out int uwpPid, out string uwpName))
                {
                    KillPidSafely(uwpPid);
                    NativeWin32.PostMessage(hwnd, NativeWin32.WmClose, IntPtr.Zero, IntPtr.Zero);
                    RecordNotificationOnce(uwpName);
                }
                return true;
            }, IntPtr.Zero);

            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    if (proc.Id <= 4 || proc.Id == SelfPid) continue;
                    var pn = proc.ProcessName;
                    if (IsSystemProtectedProcess(pn)) continue;

                    bool match = blockedSet.Contains(pn);
                    if (!match && blockedDirs.Count > 0)
                    {
                        var path = NativeWin32.TryGetProcessPath(proc.Id);
                        if (!string.IsNullOrEmpty(path))
                            match = blockedDirs.Any(d => path.StartsWith(d, StringComparison.OrdinalIgnoreCase));
                    }

                    if (!match) continue;

                    if (KillProcessSafely(proc))
                        RecordNotificationOnce(pn);
                }
                catch { }
                finally { proc.Dispose(); }
            }

            return notifiedEvents;
        }

        // MODE 2: KeepRunning — Intercept ALL visible top-level windows so they never display, keeping apps running silently in background
        bool altHeld = (NativeWin32.GetAsyncKeyState(0x12) & 0x8000) != 0;
        IntPtr fg = NativeWin32.GetForegroundWindow();

        if (_altBypassedHwnd != IntPtr.Zero && fg != _altBypassedHwnd && !altHeld)
            _altBypassedHwnd = IntPtr.Zero;

        bool snapshotDirty = false;

        NativeWin32.EnumWindows((hwnd, _) =>
        {
            if (!NativeWin32.IsWindowVisible(hwnd)) return true;

            NativeWin32.GetWindowThreadProcessId(hwnd, out uint rawPid);
            int pid = (int)rawPid;

            bool blocked = IsPidBlocked(pid, out string matchedName);
            if (!blocked && IsUwpFrameHostingBlockedApp(hwnd, IsPidBlocked, out int _, out string uwpName))
            {
                blocked = true;
                matchedName = uwpName;
            }

            if (!blocked) return true;

            if (altHeld && hwnd == fg)
            {
                _altBypassedHwnd = hwnd;
                return true;
            }
            if (hwnd == _altBypassedHwnd)
                return true;

            long handleVal = hwnd.ToInt64();
            if (filterTaskbar && !snapshot.HiddenTaskbarHandles.Contains(handleVal))
            {
                if (TaskbarFilterController.HideTab(hwnd))
                {
                    snapshot.HiddenTaskbarHandles.Add(handleVal);
                    snapshotDirty = true;
                }
            }

            // Hide window completely from screen, taskbar, and Alt+Tab while keeping process alive silently in background
            NativeWin32.ShowWindow(hwnd, NativeWin32.SwHide);
            if (!snapshot.HiddenWindowHandles.Contains(handleVal))
            {
                snapshot.HiddenWindowHandles.Add(handleVal);
                snapshotDirty = true;
            }
            RecordNotificationOnce(matchedName);
            return true;
        }, IntPtr.Zero);

        if (snapshotDirty)
            SettingsStore.SaveSnapshot(snapshot);

        return notifiedEvents;
    }

    private delegate bool PidBlockedChecker(int pid, out string matchedName);

    private static bool IsUwpFrameHostingBlockedApp(IntPtr frameHwnd, PidBlockedChecker checker, out int childPid, out string matchedName)
    {
        childPid = 0;
        matchedName = string.Empty;

        var cls = new StringBuilder(64);
        NativeWin32.GetClassName(frameHwnd, cls, cls.Capacity);
        if (!cls.ToString().Equals("ApplicationFrameWindow", StringComparison.Ordinal))
            return false;

        int foundPid = 0;
        string foundName = string.Empty;
        NativeWin32.EnumChildWindows(frameHwnd, (child, _) =>
        {
            NativeWin32.GetWindowThreadProcessId(child, out uint cpid);
            if (cpid != 0 && checker((int)cpid, out string mName))
            {
                foundPid = (int)cpid;
                foundName = mName;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        if (foundPid != 0)
        {
            childPid = foundPid;
            matchedName = foundName;
            return true;
        }
        return false;
    }

    private static bool KillProcessSafely(Process proc)
    {
        try
        {
            proc.Kill(entireProcessTree: true);
            return true;
        }
        catch
        {
            try { proc.Kill(entireProcessTree: false); return true; }
            catch { return false; }
        }
    }

    private static void KillPidSafely(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            KillProcessSafely(p);
        }
        catch { }
    }

    public static void RestoreWindows(PresentationSnapshot snapshot)
    {
        _altBypassedHwnd = IntPtr.Zero;

        foreach (long raw in snapshot.HiddenWindowHandles)
        {
            var hwnd = new IntPtr(raw);
            if (NativeWin32.IsWindow(hwnd))
                NativeWin32.ShowWindow(hwnd, NativeWin32.SwShow);
        }
        snapshot.HiddenWindowHandles.Clear();

        foreach (long raw in snapshot.HiddenTaskbarHandles)
        {
            var hwnd = new IntPtr(raw);
            if (NativeWin32.IsWindow(hwnd))
                TaskbarFilterController.ShowTab(hwnd);
        }
        snapshot.HiddenTaskbarHandles.Clear();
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
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.6.0";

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
