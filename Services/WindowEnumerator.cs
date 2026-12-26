using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using FoldTab.Models;
using FoldTab.Native;

namespace FoldTab.Services;

public sealed class WindowEnumerator
{
    private static readonly HashSet<string> ExcludedClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow",
        "DV2ControlHost",
        "MsgrIMEWindowClass",
        "SysShadow"
    };

    private readonly ConcurrentDictionary<string, ImageSource?> _iconCache = new(StringComparer.OrdinalIgnoreCase);

    public List<OpenWindowInfo> GetOpenWindows(uint excludeProcessId)
    {
        var results = new List<OpenWindowInfo>();
        IntPtr shellWindow = Win32Interop.GetShellWindow();
        var titleBuilder = new StringBuilder(512);
        var classBuilder = new StringBuilder(256);

        Win32Interop.EnumWindows((hwnd, _) =>
        {
            if (hwnd == shellWindow)
                return true;

            if (!Win32Interop.IsWindowVisible(hwnd))
                return true;

            Win32Interop.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == excludeProcessId)
                return true;

            int titleLen = Win32Interop.GetWindowTextLength(hwnd);
            if (titleLen == 0)
                return true;

            classBuilder.Clear();
            Win32Interop.GetClassName(hwnd, classBuilder, classBuilder.Capacity);
            string className = classBuilder.ToString();
            if (ExcludedClasses.Contains(className))
                return true;

            // Skip cloaked (hidden UWP / other virtual desktop) windows
            if (Win32Interop.DwmGetWindowAttribute(hwnd, Win32Interop.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                return true;

            long exStyle = Win32Interop.GetWindowLongPtr(hwnd, Win32Interop.GWL_EXSTYLE);
            bool isAppWindow = (exStyle & Win32Interop.WS_EX_APPWINDOW) != 0;
            bool isToolWindow = (exStyle & Win32Interop.WS_EX_TOOLWINDOW) != 0;
            bool isNoActivate = (exStyle & Win32Interop.WS_EX_NOACTIVATE) != 0;

            if (isNoActivate && !isAppWindow)
                return true;

            if (isToolWindow && !isAppWindow)
                return true;

            // Standard Alt+Tab root-owner popup chain check
            IntPtr rootOwner = Win32Interop.GetAncestor(hwnd, Win32Interop.GA_ROOTOWNER);
            IntPtr lastActive = GetLastVisibleActivePopup(rootOwner);
            if (!isAppWindow && lastActive != hwnd)
                return true;

            titleBuilder.Clear();
            Win32Interop.GetWindowText(hwnd, titleBuilder, titleBuilder.Capacity);
            string title = titleBuilder.ToString().Trim();
            if (string.IsNullOrEmpty(title))
                return true;

            string exePath = TryGetExecutablePath(pid);
            string processName = TryGetProcessName(pid, exePath);
            string appKey = !string.IsNullOrWhiteSpace(exePath)
                ? exePath.ToLowerInvariant()
                : $"proc:{processName.ToLowerInvariant()}";

            ImageSource? icon = GetOrLoadIcon(hwnd, appKey, exePath);

            results.Add(new OpenWindowInfo
            {
                Handle = hwnd,
                Title = title,
                ProcessName = processName,
                ExecutablePath = exePath,
                AppKey = appKey,
                IsMinimized = Win32Interop.IsIconic(hwnd),
                Icon = icon
            });

            return true;
        }, IntPtr.Zero);

        return results;
    }

    public ImageSource? GetIconForExecutable(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return null;

        string key = exePath.ToLowerInvariant();
        if (_iconCache.TryGetValue(key, out var cached) && cached is not null)
            return cached;

        var loaded = ExtractIconFromFile(exePath);
        if (loaded is not null)
            _iconCache[key] = loaded;

        return loaded;
    }

    private static IntPtr GetLastVisibleActivePopup(IntPtr root)
    {
        if (root == IntPtr.Zero)
            return IntPtr.Zero;

        IntPtr current = root;
        for (int i = 0; i < 32; i++)
        {
            IntPtr popup = Win32Interop.GetLastActivePopup(current);
            if (popup == current || popup == IntPtr.Zero)
                return current;
            if (Win32Interop.IsWindowVisible(popup))
                return popup;
            current = popup;
        }
        return current;
    }

    private static string TryGetExecutablePath(uint pid)
    {
        IntPtr hProcess = Win32Interop.OpenProcess(Win32Interop.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProcess == IntPtr.Zero)
            return string.Empty;

        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            if (Win32Interop.QueryFullProcessImageName(hProcess, 0, sb, ref size))
                return sb.ToString();
        }
        catch
        {
            // Ignore access-denied / transient processes
        }
        finally
        {
            Win32Interop.CloseHandle(hProcess);
        }

        return string.Empty;
    }

    private static string TryGetProcessName(uint pid, string exePath)
    {
        if (!string.IsNullOrWhiteSpace(exePath))
        {
            try
            {
                return Path.GetFileNameWithoutExtension(exePath);
            }
            catch
            {
                // Fallback below
            }
        }

        try
        {
            using var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName;
        }
        catch
        {
            return LocalizationService.Instance.Get("Default.AppName");
        }
    }

    private ImageSource? GetOrLoadIcon(IntPtr hwnd, string appKey, string exePath)
    {
        if (_iconCache.TryGetValue(appKey, out var cached) && cached is not null)
            return cached;

        ImageSource? icon = TryGetWindowHIcon(hwnd);
        if (icon is null && !string.IsNullOrWhiteSpace(exePath))
            icon = ExtractIconFromFile(exePath);

        if (icon is not null)
            _iconCache[appKey] = icon;

        return icon;
    }

    private static ImageSource? TryGetWindowHIcon(IntPtr hwnd)
    {
        IntPtr hIcon = QueryIconMessage(hwnd, Win32Interop.ICON_BIG);
        if (hIcon == IntPtr.Zero)
            hIcon = QueryIconMessage(hwnd, Win32Interop.ICON_SMALL2);
        if (hIcon == IntPtr.Zero)
            hIcon = QueryIconMessage(hwnd, Win32Interop.ICON_SMALL);
        if (hIcon == IntPtr.Zero)
            hIcon = Win32Interop.GetClassLongPtr(hwnd, Win32Interop.GCL_HICON);
        if (hIcon == IntPtr.Zero)
            hIcon = Win32Interop.GetClassLongPtr(hwnd, Win32Interop.GCL_HICONSM);

        if (hIcon == IntPtr.Zero)
            return null;

        try
        {
            // Never destroy HICON returned by WM_GETICON / GetClassLongPtr — owned by the window/class.
            var source = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(48, 48));
            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
    }

    private static IntPtr QueryIconMessage(IntPtr hwnd, int iconType)
    {
        IntPtr result = Win32Interop.SendMessageTimeout(
            hwnd,
            Win32Interop.WM_GETICON,
            new IntPtr(iconType),
            IntPtr.Zero,
            Win32Interop.SMTO_ABORTIFHUNG,
            40,
            out IntPtr iconHandle);

        return result != IntPtr.Zero ? iconHandle : IntPtr.Zero;
    }

    private static ImageSource? ExtractIconFromFile(string exePath)
    {
        try
        {
            if (!File.Exists(exePath))
                return null;

            using Drawing.Icon? ico = Drawing.Icon.ExtractAssociatedIcon(exePath);
            if (ico is null)
                return null;

            var source = Imaging.CreateBitmapSourceFromHIcon(
                ico.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(48, 48));
            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
    }
}
