using System.Diagnostics;
using FoldTab.Models;
using FoldTab.Native;

namespace FoldTab.Services;

public sealed class WindowActivator
{
    public void ActivateWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !Win32Interop.IsWindow(hwnd))
            return;

        if (Win32Interop.IsIconic(hwnd))
            Win32Interop.ShowWindow(hwnd, Win32Interop.SW_RESTORE);

        IntPtr foreground = Win32Interop.GetForegroundWindow();
        uint currentThread = Win32Interop.GetCurrentThreadId();
        uint foregroundThread = foreground != IntPtr.Zero
            ? Win32Interop.GetWindowThreadProcessId(foreground, out _)
            : 0;

        bool attached = false;
        try
        {
            if (foregroundThread != 0 && foregroundThread != currentThread)
                attached = Win32Interop.AttachThreadInput(currentThread, foregroundThread, true);

            Win32Interop.BringWindowToTop(hwnd);
            Win32Interop.SetForegroundWindow(hwnd);
            Win32Interop.SetWindowPos(
                hwnd,
                Win32Interop.HWND_TOP,
                0, 0, 0, 0,
                Win32Interop.SWP_NOMOVE | Win32Interop.SWP_NOSIZE | Win32Interop.SWP_SHOWWINDOW);
        }
        finally
        {
            if (attached)
                Win32Interop.AttachThreadInput(currentThread, foregroundThread, false);
        }
    }

    public void ActivateFolderWorkspace(IReadOnlyList<IntPtr> windowHandles)
    {
        if (windowHandles.Count == 0)
            return;

        var valid = windowHandles.Where(h => h != IntPtr.Zero && Win32Interop.IsWindow(h)).Distinct().ToList();
        if (valid.Count == 0)
            return;

        // Bring siblings from back to front so valid[0] ends up on top with focus.
        for (int i = valid.Count - 1; i >= 1; i--)
        {
            IntPtr h = valid[i];
            if (Win32Interop.IsIconic(h))
                Win32Interop.ShowWindow(h, Win32Interop.SW_RESTORE);

            Win32Interop.SetWindowPos(
                h,
                Win32Interop.HWND_TOP,
                0, 0, 0, 0,
                Win32Interop.SWP_NOMOVE | Win32Interop.SWP_NOSIZE | Win32Interop.SWP_NOACTIVATE);
        }

        ActivateWindow(valid[0]);
    }

    public void CloseWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !Win32Interop.IsWindow(hwnd))
            return;

        Win32Interop.PostMessage(hwnd, Win32Interop.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    public void LaunchApps(IEnumerable<AppRuleItem> appsToLaunch)
    {
        foreach (var app in appsToLaunch)
        {
            if (string.IsNullOrWhiteSpace(app.ExecutablePath))
                continue;

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = app.ExecutablePath,
                    Arguments = app.Arguments ?? string.Empty,
                    UseShellExecute = true
                };
                Process.Start(startInfo);
            }
            catch
            {
                // Keep FoldTab resilient if an app was moved/uninstalled or requires elevation.
            }
        }
    }
}
