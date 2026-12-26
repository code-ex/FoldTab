using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using FoldTab.Native;

namespace FoldTab.Controls;

public sealed class DwmThumbnailHost : FrameworkElement
{
    private IntPtr _thumbnailHandle = IntPtr.Zero;
    private IntPtr _registeredSource = IntPtr.Zero;
    private Window? _hostWindow;
    private ScrollViewer? _ancestorScrollViewer;
    private bool _subscribedLayout;

    public static readonly DependencyProperty SourceHandleProperty =
        DependencyProperty.Register(
            nameof(SourceHandle),
            typeof(IntPtr),
            typeof(DwmThumbnailHost),
            new PropertyMetadata(IntPtr.Zero, OnStateChanged));

    public static readonly DependencyProperty IsLivePreviewEnabledProperty =
        DependencyProperty.Register(
            nameof(IsLivePreviewEnabled),
            typeof(bool),
            typeof(DwmThumbnailHost),
            new PropertyMetadata(true, OnStateChanged));

    public static readonly DependencyProperty IsTemporarilyHiddenProperty =
        DependencyProperty.Register(
            nameof(IsTemporarilyHidden),
            typeof(bool),
            typeof(DwmThumbnailHost),
            new PropertyMetadata(false, OnStateChanged));

    public IntPtr SourceHandle
    {
        get => (IntPtr)GetValue(SourceHandleProperty);
        set => SetValue(SourceHandleProperty, value);
    }

    public bool IsLivePreviewEnabled
    {
        get => (bool)GetValue(IsLivePreviewEnabledProperty);
        set => SetValue(IsLivePreviewEnabledProperty, value);
    }

    public bool IsTemporarilyHidden
    {
        get => (bool)GetValue(IsTemporarilyHiddenProperty);
        set => SetValue(IsTemporarilyHiddenProperty, value);
    }

    public DwmThumbnailHost()
    {
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += OnSizeChanged;
        IsVisibleChanged += OnIsVisibleChanged;
    }

    private static void OnStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DwmThumbnailHost host)
            host.RefreshRegistration();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _hostWindow = Window.GetWindow(this);
        _ancestorScrollViewer = FindAncestor<ScrollViewer>(this);
        if (!_subscribedLayout)
        {
            LayoutUpdated += OnLayoutUpdated;
            _subscribedLayout = true;
        }
        RefreshRegistration();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_subscribedLayout)
        {
            LayoutUpdated -= OnLayoutUpdated;
            _subscribedLayout = false;
        }
        Unregister();
        _hostWindow = null;
        _ancestorScrollViewer = null;
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => UpdateThumbnailBounds();
    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => RefreshRegistration();
    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (_thumbnailHandle != IntPtr.Zero)
            UpdateThumbnailBounds();
    }

    public void ForceUpdateBounds()
    {
        if (_thumbnailHandle == IntPtr.Zero)
            RefreshRegistration();
        else
            UpdateThumbnailBounds();
    }

    public void RefreshRegistration()
    {
        if (!IsLoaded || !IsVisible || !IsLivePreviewEnabled || IsTemporarilyHidden || SourceHandle == IntPtr.Zero)
        {
            Unregister();
            return;
        }

        if (_hostWindow is null)
            _hostWindow = Window.GetWindow(this);

        if (_hostWindow is null || !_hostWindow.IsVisible)
        {
            Unregister();
            return;
        }

        if (!Win32Interop.IsWindow(SourceHandle))
        {
            Unregister();
            return;
        }

        if (_thumbnailHandle != IntPtr.Zero && _registeredSource == SourceHandle)
        {
            UpdateThumbnailBounds();
            return;
        }

        Unregister();

        IntPtr destHwnd = new WindowInteropHelper(_hostWindow).Handle;
        if (destHwnd == IntPtr.Zero || destHwnd == SourceHandle)
            return;

        int hr = Win32Interop.DwmRegisterThumbnail(destHwnd, SourceHandle, out IntPtr thumb);
        if (hr == 0 && thumb != IntPtr.Zero)
        {
            _thumbnailHandle = thumb;
            _registeredSource = SourceHandle;
            UpdateThumbnailBounds();
        }
    }

    public void Unregister()
    {
        if (_thumbnailHandle != IntPtr.Zero)
        {
            try
            {
                Win32Interop.DwmUnregisterThumbnail(_thumbnailHandle);
            }
            catch
            {
                // Ignore if destination window is already closing
            }
            _thumbnailHandle = IntPtr.Zero;
            _registeredSource = IntPtr.Zero;
        }
    }

    private void UpdateThumbnailBounds()
    {
        if (_thumbnailHandle == IntPtr.Zero || _hostWindow is null || !IsLoaded || !IsVisible)
            return;

        if (ActualWidth < 4 || ActualHeight < 4 || IsTemporarilyHidden || !IsLivePreviewEnabled)
        {
            HideThumbnail();
            return;
        }

        Rect elementBounds;
        try
        {
            Point topLeft = TransformToAncestor(_hostWindow).Transform(new Point(0, 0));
            elementBounds = new Rect(topLeft, new Size(ActualWidth, ActualHeight));
        }
        catch
        {
            HideThumbnail();
            return;
        }

        // Clip cleanly against ancestor ScrollViewer viewport with tolerance so scrolling never bleeds outside
        if (_ancestorScrollViewer is not null && _ancestorScrollViewer.IsLoaded)
        {
            try
            {
                Point svTopLeft = _ancestorScrollViewer.TransformToAncestor(_hostWindow).Transform(new Point(0, 0));
                var svRect = new Rect(svTopLeft, new Size(_ancestorScrollViewer.ActualWidth, _ancestorScrollViewer.ActualHeight));
                svRect.Inflate(2, 2);
                var inter = Rect.Intersect(svRect, elementBounds);
                if (inter.IsEmpty || inter.Width < elementBounds.Width * 0.5 || inter.Height < elementBounds.Height * 0.5)
                {
                    HideThumbnail();
                    return;
                }
            }
            catch
            {
                // Ignore transform race during layout transitions
            }
        }

        if (Win32Interop.DwmQueryThumbnailSourceSize(_thumbnailHandle, out var sourceSize) != 0
            || sourceSize.X <= 0 || sourceSize.Y <= 0)
        {
            HideThumbnail();
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        double targetLeft = elementBounds.Left * dpi.DpiScaleX;
        double targetTop = elementBounds.Top * dpi.DpiScaleY;
        double targetWidth = elementBounds.Width * dpi.DpiScaleX;
        double targetHeight = elementBounds.Height * dpi.DpiScaleY;

        double scale = Math.Min(targetWidth / sourceSize.X, targetHeight / sourceSize.Y);
        double drawW = Math.Max(1, sourceSize.X * scale);
        double drawH = Math.Max(1, sourceSize.Y * scale);
        double drawLeft = targetLeft + (targetWidth - drawW) * 0.5;
        double drawTop = targetTop + (targetHeight - drawH) * 0.5;

        var props = new Win32Interop.DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = Win32Interop.DWM_TNP_RECTDESTINATION
                      | Win32Interop.DWM_TNP_VISIBLE
                      | Win32Interop.DWM_TNP_OPACITY
                      | Win32Interop.DWM_TNP_SOURCECLIENTAREAONLY,
            rcDestination = new Win32Interop.RECT(
                (int)Math.Round(drawLeft),
                (int)Math.Round(drawTop),
                (int)Math.Round(drawLeft + drawW),
                (int)Math.Round(drawTop + drawH)),
            opacity = 255,
            fVisible = true,
            fSourceClientAreaOnly = false
        };

        Win32Interop.DwmUpdateThumbnailProperties(_thumbnailHandle, ref props);
    }

    private void HideThumbnail()
    {
        if (_thumbnailHandle == IntPtr.Zero)
            return;

        var props = new Win32Interop.DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = Win32Interop.DWM_TNP_VISIBLE,
            fVisible = false
        };
        Win32Interop.DwmUpdateThumbnailProperties(_thumbnailHandle, ref props);
    }

    private static T? FindAncestor<T>(DependencyObject child) where T : DependencyObject
    {
        DependencyObject? current = VisualTreeHelper.GetParent(child);
        while (current is not null)
        {
            if (current is T match)
                return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
}
