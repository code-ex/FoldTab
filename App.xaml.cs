using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Drawing2D = System.Drawing.Drawing2D;
using Forms = System.Windows.Forms;
using Microsoft.Win32;
using FoldTab.Native;
using FoldTab.Services;

namespace FoldTab;

public partial class App : System.Windows.Application
{
    private const string MutexName = "Local\\FoldTab_SingleInstance_Mutex";
    private const string StartupRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupValueName = "FoldTab";

    private Mutex? _singleInstanceMutex;
    private StorageService? _storage;
    private SwitcherStateService? _state;
    private WindowEnumerator? _enumerator;
    private WindowActivator? _activator;
    private AltTabHookService? _hook;
    private SwitcherWindow? _switcherWindow;
    private AppearanceWindow? _appearanceWindow;
    private Forms.ToolStripMenuItem? _previewMenuItem;
    private Forms.NotifyIcon? _trayIcon;
    private Drawing.Icon? _generatedIcon;
    private bool _isShuttingDown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, MutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            Shutdown(0);
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, _) => CleanupResources();
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        _storage = new StorageService();
        _state = new SwitcherStateService(_storage);
        _enumerator = new WindowEnumerator();
        _activator = new WindowActivator();
        _hook = new AltTabHookService(Dispatcher)
        {
            IsHookEnabled = _state.Config.HookEnabled
        };

        _switcherWindow = new SwitcherWindow(_state, _enumerator, _activator, _hook);

        _hook.AltTabPressed += reverse => _switcherWindow.ShowFromAltTab(reverse);
        _hook.AltReleased += () => _switcherWindow.HandleAltReleased();
        _hook.EscapePressed += () => _switcherWindow.HandleEscape();
        _hook.NavigationKeyPressed += (vk, shift) => _switcherWindow.HandleNavigationKey(vk, shift);

        CreateTrayIcon();
    }

    private void CreateTrayIcon()
    {
        _generatedIcon = LoadEmbeddedTrayIcon() ?? CreateProgrammaticTrayIcon();

        var menu = new Forms.ContextMenuStrip();

        var openItem = new Forms.ToolStripMenuItem("FoldTab'ı Aç (Düzenleme Modu)")
        {
            Font = new Drawing.Font(menu.Font, Drawing.FontStyle.Bold)
        };
        openItem.Click += (_, _) => Dispatcher.BeginInvoke(() => _switcherWindow?.ShowInEditMode());
        menu.Items.Add(openItem);

        var appearanceItem = new Forms.ToolStripMenuItem("Görünüş...");
        appearanceItem.Click += (_, _) => Dispatcher.BeginInvoke(OpenAppearanceWindow);
        menu.Items.Add(appearanceItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        var hookItem = new Forms.ToolStripMenuItem("Alt+Tab Yakalama Aktif")
        {
            Checked = _state?.Config.HookEnabled ?? true,
            CheckOnClick = true
        };
        hookItem.CheckedChanged += (_, _) =>
        {
            if (_state is null || _hook is null) return;
            _hook.IsHookEnabled = hookItem.Checked;
            _state.SetHookEnabled(hookItem.Checked);
            if (!hookItem.Checked)
                _switcherWindow?.HideSwitcher();
        };
        menu.Items.Add(hookItem);

        _previewMenuItem = new Forms.ToolStripMenuItem("Canlı Pencere Önizlemeleri (DWM)")
        {
            Checked = _state?.Config.LivePreviewsEnabled ?? true,
            CheckOnClick = true
        };
        _previewMenuItem.CheckedChanged += (_, _) =>
        {
            if (_state is null || _previewMenuItem is null) return;
            _state.SetLivePreviewsEnabled(_previewMenuItem.Checked);
            _switcherWindow?.SyncLivePreviewFlag(_previewMenuItem.Checked);
        };
        menu.Items.Add(_previewMenuItem);

        var startupItem = new Forms.ToolStripMenuItem("Windows Başlangıcında Çalıştır")
        {
            Checked = IsAutoStartEnabled(),
            CheckOnClick = true
        };
        startupItem.CheckedChanged += (_, _) => SetAutoStart(startupItem.Checked);
        menu.Items.Add(startupItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        var exitItem = new Forms.ToolStripMenuItem("Çıkış");
        exitItem.Click += (_, _) => ShutdownApp();
        menu.Items.Add(exitItem);

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = _generatedIcon,
            Text = "FoldTab — Klasörlü Alt+Tab",
            Visible = true,
            ContextMenuStrip = menu
        };
        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
                Dispatcher.BeginInvoke(() => _switcherWindow?.ShowInEditMode());
        };
    }

    private static Drawing.Icon? LoadEmbeddedTrayIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Assets/FoldTab.ico", UriKind.Absolute);
            var streamInfo = System.Windows.Application.GetResourceStream(uri);
            if (streamInfo?.Stream is null)
                return null;

            using var stream = streamInfo.Stream;
            return new Drawing.Icon(stream, 32, 32);
        }
        catch
        {
            return null;
        }
    }

    private static Drawing.Icon CreateProgrammaticTrayIcon()
    {
        using var bmp = new Drawing.Bitmap(32, 32);
        using (var g = Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Drawing.Color.Transparent);

            // Dark rounded tile background
            using var bgPath = CreateRoundedRect(new Drawing.Rectangle(1, 1, 30, 30), 8);
            using var bgBrush = new Drawing2D.LinearGradientBrush(
                new Drawing.Point(0, 0),
                new Drawing.Point(32, 32),
                Drawing.Color.FromArgb(255, 24, 34, 58),
                Drawing.Color.FromArgb(255, 14, 20, 36));
            g.FillPath(bgBrush, bgPath);

            using var borderPen = new Drawing.Pen(Drawing.Color.FromArgb(255, 96, 165, 250), 1.6f);
            g.DrawPath(borderPen, bgPath);

            // Mini 2x2 blue window folder grid glyph
            using var brightBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(255, 96, 165, 250));
            using var softBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(220, 56, 189, 248));
            using var whiteBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(230, 241, 245, 249));

            g.FillRectangle(brightBrush, 7, 7, 8, 8);
            g.FillRectangle(whiteBrush, 17, 7, 8, 8);
            g.FillRectangle(softBrush, 7, 17, 8, 8);
            g.FillRectangle(brightBrush, 17, 17, 8, 8);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Drawing.Icon.FromHandle(hIcon);
            return (Drawing.Icon)temp.Clone();
        }
        finally
        {
            Win32Interop.DestroyIcon(hIcon);
        }
    }

    private static Drawing2D.GraphicsPath CreateRoundedRect(Drawing.Rectangle rect, int radius)
    {
        var path = new Drawing2D.GraphicsPath();
        int d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRunKey, false);
            return key?.GetValue(StartupValueName) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    private static void SetAutoStart(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRunKey, true);
            if (key is null) return;

            if (enable)
            {
                string? exePath = Process.GetCurrentProcess().MainModule?.FileName;
                if (!string.IsNullOrWhiteSpace(exePath))
                    key.SetValue(StartupValueName, $"\"{exePath}\"");
            }
            else
            {
                key.DeleteValue(StartupValueName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Ignore registry permission errors
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Keep the desktop keyboard clean and prevent silent stuck Alt+Tab
        e.Handled = true;
        _switcherWindow?.HideSwitcher();
    }

    private void OpenAppearanceWindow()
    {
        if (_state is null || _switcherWindow is null)
            return;

        if (_appearanceWindow is not null)
        {
            _appearanceWindow.Activate();
            return;
        }

        _appearanceWindow = new AppearanceWindow(
            _state,
            onAppearanceChanged: settings => _switcherWindow.ApplyAppearance(settings),
            onLivePreviewChanged: enabled =>
            {
                if (_previewMenuItem is not null)
                    _previewMenuItem.Checked = enabled;
                _switcherWindow.SyncLivePreviewFlag(enabled);
            },
            onPreviewRequested: () => _switcherWindow.ShowInEditMode());

        _appearanceWindow.Closed += (_, _) => _appearanceWindow = null;
        _appearanceWindow.Show();
        _appearanceWindow.Activate();
    }

    private void ShutdownApp()
    {
        CleanupResources();
        Shutdown(0);
    }

    private void CleanupResources()
    {
        if (_isShuttingDown)
            return;
        _isShuttingDown = true;

        try { _hook?.Dispose(); } catch { }
        try { _appearanceWindow?.Close(); } catch { }
        try { _switcherWindow?.HideSwitcher(); } catch { }
        try
        {
            if (_trayIcon is not null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
        }
        catch { }
        try { _generatedIcon?.Dispose(); } catch { }
        try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
        try { _singleInstanceMutex?.Dispose(); } catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        CleanupResources();
        base.OnExit(e);
    }
}
