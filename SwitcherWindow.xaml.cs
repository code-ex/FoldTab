using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using TextBox = System.Windows.Controls.TextBox;
using Microsoft.Win32;
using FoldTab.Controls;
using FoldTab.Models;
using FoldTab.Native;
using FoldTab.Services;

namespace FoldTab;

public partial class SwitcherWindow : Window, INotifyPropertyChanged
{
    private readonly SwitcherStateService _state;
    private readonly WindowEnumerator _enumerator;
    private readonly WindowActivator _activator;
    private readonly AltTabHookService _hook;

    private List<OpenWindowInfo> _currentOpenWindows = [];
    private List<FolderPillItem> _topPills = [];
    private List<SwitcherCardItem> _mainCards = [];
    private int _selectedIndex;
    private bool _isEditLocked;
    private bool _isDwmPaused;
    private bool _livePreviewsEnabled;
    private bool _isClosingToHide;
    private bool _isDraggingFolder;
    private bool _isDraggingSingleWindow;
    private bool _isTopRuleBarDropHovered;
    private bool _isHideDropZoneHovered;
    private bool _isHiddenView;
    private bool _isAutoExpandedFromAltTab;
    private double _cardWidth = 332;
    private double _cardHeight = 222;
    private double _gridMaxWidth = 1440;
    private int _gridColumns = 1;
    private CornerRadius _cardCornerRadius = new(8);
    private CornerRadius _outerCardCornerRadius = new(12);
    private AppearanceSettings _appearance = new();

    // Drag & Drop state
    private bool _isPointerDownOnCard;
    private bool _isDragging;
    private Point _dragStartPoint;
    private SwitcherCardItem? _draggedCard;
    private SwitcherCardItem? _hoveredDropCard;
    private FolderPillItem? _hoveredDropPill;

    // Separate-HWND Popups (guaranteed above DWM thumbnails!)
    private Popup? _chevronPopup;
    private Popup? _folderExpandPopup;
    private Popup? _dragGhostPopup;
    private TextBlock? _dragGhostActionText;
    private TextBlock? _dragGhostTitleText;
    private System.Windows.Controls.Image? _dragGhostIcon;

    private string? _activeChevronFolderId;
    private TextBox? _chevronNameBox;
    private System.Windows.Controls.Button? _chevronPinButton;
    private ItemsControl? _chevronTilesControl;
    private System.Windows.Controls.Button? _chevronLaunchButton;
    private readonly ObservableCollection<PopoverAppTileItem> _popoverTiles = [];

    private string? _activeExpandFolderId;
    private Border? _expandRootBorder;
    private TextBlock? _expandTitleText;
    private ItemsControl? _expandWindowsControl;
    private List<ExpandedFolderWindowItem> _expandItems = [];
    private int _expandSelectedIndex;

    private string? _pendingRenameFolderId;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool LivePreviewsEnabled
    {
        get => _livePreviewsEnabled;
        set
        {
            if (_livePreviewsEnabled == value) return;
            _livePreviewsEnabled = value;
            OnPropertyChanged();
        }
    }

    public double CardWidth
    {
        get => _cardWidth;
        set
        {
            if (Math.Abs(_cardWidth - value) < 0.5) return;
            _cardWidth = value;
            OnPropertyChanged();
        }
    }

    public double CardHeight
    {
        get => _cardHeight;
        set
        {
            if (Math.Abs(_cardHeight - value) < 0.5) return;
            _cardHeight = value;
            OnPropertyChanged();
        }
    }

    public double GridMaxWidth
    {
        get => _gridMaxWidth;
        set
        {
            if (Math.Abs(_gridMaxWidth - value) < 0.5) return;
            _gridMaxWidth = value;
            OnPropertyChanged();
        }
    }

    public int GridColumns
    {
        get => _gridColumns;
        set
        {
            if (_gridColumns == value) return;
            _gridColumns = value;
            OnPropertyChanged();
        }
    }

    public CornerRadius CardCornerRadius
    {
        get => _cardCornerRadius;
        set
        {
            if (_cardCornerRadius == value) return;
            _cardCornerRadius = value;
            OnPropertyChanged();
        }
    }

    public CornerRadius OuterCardCornerRadius
    {
        get => _outerCardCornerRadius;
        set
        {
            if (_outerCardCornerRadius == value) return;
            _outerCardCornerRadius = value;
            OnPropertyChanged();
        }
    }

    public bool IsDwmPaused
    {
        get => _isDwmPaused;
        set
        {
            if (_isDwmPaused == value) return;
            _isDwmPaused = value;
            OnPropertyChanged();
        }
    }

    public bool IsEditLocked
    {
        get => _isEditLocked;
        set
        {
            if (_isEditLocked == value) return;
            _isEditLocked = value;
            EditLockBadge.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowEnterEditButton));
            OnPropertyChanged(nameof(ShowEditModeHint));
            if (IsVisible)
                ApplyExactWindowBounds();
        }
    }

    public bool IsDraggingFolder
    {
        get => _isDraggingFolder;
        set
        {
            if (_isDraggingFolder == value) return;
            _isDraggingFolder = value;
            OnPropertyChanged();
        }
    }

    public bool IsDraggingSingleWindow
    {
        get => _isDraggingSingleWindow;
        set
        {
            if (_isDraggingSingleWindow == value) return;
            _isDraggingSingleWindow = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowEditModeHint));
        }
    }

    public bool IsTopRuleBarDropHovered
    {
        get => _isTopRuleBarDropHovered;
        set
        {
            if (_isTopRuleBarDropHovered == value) return;
            _isTopRuleBarDropHovered = value;
            OnPropertyChanged();
        }
    }

    public bool IsHideDropZoneHovered
    {
        get => _isHideDropZoneHovered;
        set
        {
            if (_isHideDropZoneHovered == value) return;
            _isHideDropZoneHovered = value;
            OnPropertyChanged();
        }
    }

    public bool IsHiddenView
    {
        get => _isHiddenView;
        set
        {
            if (_isHiddenView == value) return;
            _isHiddenView = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowNormalTopBar));
            OnPropertyChanged(nameof(ShowHiddenEmptyState));
        }
    }

    public bool ShowNormalTopBar => !_isHiddenView;
    public bool ShowHiddenEmptyState => _isHiddenView && _mainCards.Count == 0;
    public bool ShowEnterEditButton => !_isEditLocked;
    public bool ShowEditModeHint => _isEditLocked && !_isDraggingSingleWindow;

    public SwitcherWindow(
        SwitcherStateService state,
        WindowEnumerator enumerator,
        WindowActivator activator,
        AltTabHookService hook)
    {
        _state = state;
        _enumerator = enumerator;
        _activator = activator;
        _hook = hook;

        _livePreviewsEnabled = _state.Config.LivePreviewsEnabled;
        _appearance = _state.Config.Appearance;

        InitializeComponent();
        DataContext = this;

        SourceInitialized += SwitcherWindow_SourceInitialized;
        LocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        BuildPopups();
        ApplyAppearance(_appearance);
    }

    private void OnLanguageChanged()
    {
        ClosePopups();
        BuildPopups();
        ApplyAppearance(_appearance);
        UpdateHiddenTexts();
        if (IsVisible)
            RefreshData(resetSelection: false, reverseInitial: false);
    }

    private void UpdateHiddenTexts()
    {
        if (HiddenHeaderTitle is not null)
            HiddenHeaderTitle.Text = LocalizationService.Instance.Format("Hidden.BannerTitleFmt", _mainCards.Count);
        if (HideDropZoneText is not null)
            HideDropZoneText.Text = LocalizationService.Instance.Get(_isHiddenView ? "Hidden.DropToUnhideHint" : "Hidden.DropToHideHint");
    }

    public void HandleAltN()
    {
        if (!IsVisible || !IsEditLocked || _hook.IsTextInputActive)
            return;

        ClosePopups();
        EndDragVisuals();
        IsHiddenView = !IsHiddenView;
        RefreshData(resetSelection: true, reverseInitial: false);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private void SwitcherWindow_SourceInitialized(object? sender, EventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        if (HwndSource.FromHwnd(hwnd) is { CompositionTarget: not null } source)
            source.CompositionTarget.BackgroundColor = Colors.Transparent;

        var margins = new Win32Interop.MARGINS
        {
            LeftWidth = -1,
            RightWidth = -1,
            TopHeight = -1,
            BottomHeight = -1
        };
        Win32Interop.DwmExtendFrameIntoClientArea(hwnd, ref margins);

        int darkMode = 1;
        Win32Interop.DwmSetWindowAttribute(hwnd, Win32Interop.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

        int corner = Win32Interop.DWMWCP_ROUND;
        Win32Interop.DwmSetWindowAttribute(hwnd, Win32Interop.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

        ApplyAppearance(_state.Config.Appearance);
    }

    public void ApplyAppearance(AppearanceSettings settings)
    {
        _appearance = settings ?? new AppearanceSettings();

        var accentColor = TryParseColor(_appearance.AccentHex, System.Windows.Media.Color.FromRgb(0x60, 0xCD, 0xFF));
        var accentBrush = new SolidColorBrush(accentColor);
        var accentSoftBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x1C, accentColor.R, accentColor.G, accentColor.B));
        var accentHoverBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x30, accentColor.R, accentColor.G, accentColor.B));
        var accentGlow = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = accentColor,
            BlurRadius = 10,
            ShadowDepth = 0,
            Opacity = 0.45
        };
        var accentStrongGlow = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = accentColor,
            BlurRadius = 14,
            ShadowDepth = 0,
            Opacity = 0.72
        };

        Resources["AccentBrush"] = accentBrush;
        Resources["AccentSoftFillBrush"] = accentSoftBrush;
        Resources["AccentHoverFillBrush"] = accentHoverBrush;
        Resources["AccentGlowEffect"] = accentGlow;
        Resources["AccentStrongGlowEffect"] = accentStrongGlow;

        if (_expandRootBorder is not null)
        {
            _expandRootBorder.Resources["AccentBrush"] = accentBrush;
            _expandRootBorder.Resources["AccentSoftFillBrush"] = accentSoftBrush;
            _expandRootBorder.Resources["AccentHoverFillBrush"] = accentHoverBrush;
        }

        var tintColor = TryParseColor(_appearance.PanelTintHex, System.Windows.Media.Color.FromRgb(0x20, 0x20, 0x20));
        double effectiveOpacity = _appearance.Backdrop == BackdropStyle.SolidDark
            ? Math.Clamp(Math.Max(_appearance.PanelTintOpacity, 0.82), 0.50, 0.98)
            : Math.Clamp(_appearance.PanelTintOpacity, 0.0, 0.90);
        byte alpha = (byte)Math.Round(effectiveOpacity * 255);
        ShellRoot.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(alpha, tintColor.R, tintColor.G, tintColor.B));

        double radius = Math.Clamp(_appearance.CardCornerRadius, 4.0, 18.0);
        CardCornerRadius = new CornerRadius(radius);
        OuterCardCornerRadius = new CornerRadius(radius + 4);

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            int backdropType = _appearance.Backdrop switch
            {
                BackdropStyle.Mica => Win32Interop.DWMSBT_MAINWINDOW,
                BackdropStyle.TabbedMica => Win32Interop.DWMSBT_TABBEDWINDOW,
                BackdropStyle.SolidDark => Win32Interop.DWMSBT_NONE,
                _ => Win32Interop.DWMSBT_TRANSIENTWINDOW
            };
            int hr = Win32Interop.DwmSetWindowAttribute(hwnd, Win32Interop.DWMWA_SYSTEMBACKDROP_TYPE, ref backdropType, sizeof(int));
            if (hr != 0 && _appearance.Backdrop != BackdropStyle.SolidDark)
            {
                ShellRoot.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xE8, tintColor.R, tintColor.G, tintColor.B));
            }
        }

        if (IsVisible)
        {
            ApplyExactWindowBounds();
            _ = Dispatcher.BeginInvoke(() =>
            {
                UpdateLayout();
                RefreshAllThumbnails(this);
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private static System.Windows.Media.Color TryParseColor(string? hex, System.Windows.Media.Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;
        try
        {
            var converted = System.Windows.Media.ColorConverter.ConvertFromString(hex.Trim());
            if (converted is System.Windows.Media.Color c)
                return c;
        }
        catch
        {
            // Fallback below
        }
        return fallback;
    }

    public void ShowFromAltTab(bool reverse)
    {
        if (IsVisible)
        {
            if (_folderExpandPopup?.IsOpen == true)
                StepExpandSelection(reverse);
            else
                StepSelection(reverse);
            return;
        }

        IntPtr foregroundHwnd = Win32Interop.GetForegroundWindow();

        ClosePopups();
        IsEditLocked = false;
        IsDwmPaused = false;
        _isAutoExpandedFromAltTab = false;
        _hook.IsTextInputActive = false;
        RefreshData(resetSelection: true, reverseInitial: reverse);

        var activeFolderMatch = SwitcherStateService.FindActiveFolderForForegroundWindow(_mainCards, foregroundHwnd);
        if (activeFolderMatch is { } match)
        {
            _selectedIndex = match.FolderIndex;
            ApplySelectionHighlight();
            PresentWindowOnCursorMonitor();
            UpdateLayout();

            var folderCard = _mainCards[match.FolderIndex];
            int winCount = folderCard.OpenWindows.Count;
            int initialExpandIdx = (match.ForegroundWindowIndex + (reverse ? -1 : 1) + winCount) % winCount;
            OpenFolderExpandPopup(folderCard, initialExpandIdx, autoFromAltTab: true);
            return;
        }

        PresentWindowOnCursorMonitor();
    }

    public void ShowInEditMode()
    {
        ClosePopups();
        IsEditLocked = true;
        IsDwmPaused = false;
        _isAutoExpandedFromAltTab = false;
        _hook.IsTextInputActive = false;
        RefreshData(resetSelection: true, reverseInitial: false);
        PresentWindowOnCursorMonitor();
    }

    public void HandleAltReleased()
    {
        if (!IsVisible || IsEditLocked || _isDragging)
            return;

        if (_chevronPopup?.IsOpen == true)
            return;

        bool shiftHeld = (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LSHIFT) & 0x8000) != 0
                         || (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RSHIFT) & 0x8000) != 0;

        if (_folderExpandPopup?.IsOpen == true)
        {
            if (_isAutoExpandedFromAltTab)
                CommitExpandedFolderSelection(bringAll: shiftHeld);
            return;
        }

        CommitSelectedCard(bringAllIfFolder: shiftHeld);
    }

    public void HandleEscape()
    {
        if (!IsVisible)
            return;

        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox tb)
        {
            if (tb.Tag is SwitcherCardItem renameCard && renameCard.Folder is not null && renameCard.IsRenaming)
            {
                renameCard.Name = renameCard.Folder.Name;
                renameCard.IsRenaming = false;
                _hook.IsTextInputActive = false;
                Focus();
                return;
            }
            if (_chevronPopup?.IsOpen == true)
            {
                _chevronPopup.IsOpen = false;
                _hook.IsTextInputActive = false;
                Focus();
                return;
            }
        }

        if (_folderExpandPopup?.IsOpen == true)
        {
            int folderIdx = _mainCards.FindIndex(c => c.IsFolder && c.Folder?.Id == _activeExpandFolderId);
            if (folderIdx < 0)
                folderIdx = _selectedIndex;

            _isAutoExpandedFromAltTab = false;
            _folderExpandPopup.IsOpen = false;

            int nextIdx = SwitcherStateService.ComputeNextCardIndexAfterFolderEscape(folderIdx, _mainCards.Count);
            if (nextIdx >= 0)
            {
                _selectedIndex = nextIdx;
                ApplySelectionHighlight();
            }

            Focus();
            return;
        }

        if (_chevronPopup?.IsOpen == true)
        {
            _chevronPopup.IsOpen = false;
            Focus();
            return;
        }

        HideSwitcher();
    }

    public void SyncLivePreviewFlag(bool enabled)
    {
        LivePreviewsEnabled = enabled;
    }

    private (double waLeft, double waTop, double waW, double waH, double scaleX, double scaleY) GetCursorMonitorWorkAreaDip()
    {
        try
        {
            if (Win32Interop.GetCursorPos(out var pt))
            {
                IntPtr hMon = Win32Interop.MonitorFromPoint(pt, Win32Interop.MONITOR_DEFAULTTONEAREST);
                var mi = new Win32Interop.MONITORINFO { cbSize = Marshal.SizeOf<Win32Interop.MONITORINFO>() };
                if (hMon != IntPtr.Zero && Win32Interop.GetMonitorInfo(hMon, ref mi))
                {
                    double scaleX = 1.0;
                    double scaleY = 1.0;
                    try
                    {
                        if (Win32Interop.GetDpiForMonitor(hMon, Win32Interop.MDT_EFFECTIVE_DPI, out uint dpiX, out uint dpiY) == 0 && dpiX > 0 && dpiY > 0)
                        {
                            scaleX = dpiX / 96.0;
                            scaleY = dpiY / 96.0;
                        }
                        else
                        {
                            var fallbackDpi = VisualTreeHelper.GetDpi(this);
                            scaleX = fallbackDpi.DpiScaleX > 0 ? fallbackDpi.DpiScaleX : 1.0;
                            scaleY = fallbackDpi.DpiScaleY > 0 ? fallbackDpi.DpiScaleY : 1.0;
                        }
                    }
                    catch
                    {
                        var fallbackDpi = VisualTreeHelper.GetDpi(this);
                        scaleX = fallbackDpi.DpiScaleX > 0 ? fallbackDpi.DpiScaleX : 1.0;
                        scaleY = fallbackDpi.DpiScaleY > 0 ? fallbackDpi.DpiScaleY : 1.0;
                    }

                    double left = mi.rcWork.Left / scaleX;
                    double top = mi.rcWork.Top / scaleY;
                    double width = (mi.rcWork.Right - mi.rcWork.Left) / scaleX;
                    double height = (mi.rcWork.Bottom - mi.rcWork.Top) / scaleY;
                    return (left, top, width, height, scaleX, scaleY);
                }
            }
        }
        catch
        {
            // Fallback below
        }

        var wa = SystemParameters.WorkArea;
        return (wa.Left, wa.Top, wa.Width, wa.Height, 1.0, 1.0);
    }

    private void ApplyExactWindowBounds()
    {
        var (waLeft, waTop, waW, waH, _, _) = GetCursorMonitorWorkAreaDip();

        int count = _mainCards.Count;
        int cols = Math.Clamp(count, 1, 6);
        int rows = count == 0 ? 1 : (int)Math.Ceiling(count / 6.0);
        GridColumns = cols;

        double maxPanelW = Math.Min(waW * 0.92, 1680);
        const double shellPadX = 48;     // 24 left + 24 right
        const double cardSlotExtra = 20; // outer margin 6 + frame padding 8 + border up to 6
        double maxAvailForCols = maxPanelW - shellPadX - 8;
        double naturalMaxForCols = Math.Max(165, Math.Floor((maxAvailForCols - cols * cardSlotExtra) / cols));

        double idealBaseW = cols <= 4
            ? Math.Min(336, naturalMaxForCols)
            : Math.Min(270, naturalMaxForCols);

        double scale = Math.Clamp(_appearance.CardScale, 0.80, 1.20);
        double cardW = Math.Floor(Math.Clamp(idealBaseW * scale, 165, Math.Min(400, naturalMaxForCols)));
        double cardH = Math.Round(cardW * 0.67);

        CardWidth = cardW;
        CardHeight = cardH;

        double slotW = cardW + cardSlotExtra;
        double slotH = cardH + cardSlotExtra;
        double cardsW = cols * slotW;
        double totalCardsH = count == 0 ? 120 : (rows * slotH);
        GridMaxWidth = cardsW + 4;

        double topBarAvailW = Math.Max(360, maxPanelW - shellPadX);
        double topBarW;
        double topBarH;
        if (IsHiddenView)
        {
            topBarW = Math.Max(380, cardsW);
            topBarH = 44;
        }
        else
        {
            TopRuleBarZone.Measure(new Size(topBarAvailW, 140));
            topBarW = Math.Min(TopRuleBarZone.DesiredSize.Width + 20, topBarAvailW);
            topBarH = Math.Max(46, Math.Max(TopRuleBarZone.ActualHeight, TopRuleBarZone.DesiredSize.Height));
        }

        double hintH = (IsEditLocked || IsDraggingSingleWindow) ? 46 : 0;
        const double shellPadY = 44; // 16 top + 18 bottom + 10 safety margin so fitting rows never trigger scroll
        const double rowGap = 12;

        double maxPanelH = waH * 0.84;
        double desiredTotalH = topBarH + rowGap + totalCardsH + hintH + shellPadY;
        bool needsScroll = desiredTotalH > maxPanelH;

        CardsScrollViewer.VerticalScrollBarVisibility = needsScroll
            ? ScrollBarVisibility.Auto
            : ScrollBarVisibility.Disabled;

        double targetW = IsHiddenView && count == 0
            ? 480
            : Math.Round(Math.Clamp(Math.Max(cardsW, topBarW) + shellPadX + 8, 420, maxPanelW));
        double targetH = IsHiddenView && count == 0
            ? 250
            : Math.Round(Math.Clamp(desiredTotalH, 240, maxPanelH));

        MaxWidth = waW * 0.94;
        MaxHeight = waH * 0.88;
        Width = targetW;
        Height = targetH;
        Left = Math.Round(waLeft + (waW - targetW) * 0.5);
        Top = Math.Round(waTop + (waH - targetH) * 0.47);
    }

    private void PresentWindowOnCursorMonitor()
    {
        _isClosingToHide = false;
        _hook.IsSwitcherVisible = true;

        double prevH = TopRuleBarZone.DesiredSize.Height;
        ApplyExactWindowBounds();

        Show();
        _activator.ActivateWindow(new WindowInteropHelper(this).Handle);
        Activate();
        Focus();

        // Crisp opacity fade only (no ScaleTransform so DWM thumbnails lock in at exact 1:1 bounds)
        ShellRoot.Opacity = 0.0;
        ShellRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(95)));

        _ = Dispatcher.BeginInvoke(() =>
        {
            UpdateLayout();
            if (Math.Abs(TopRuleBarZone.ActualHeight - prevH) > 6)
                ApplyExactWindowBounds();
            RefreshAllThumbnails(this);
            ScrollSelectedIntoView();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public void HideSwitcher()
    {
        if (_isClosingToHide)
            return;

        _isClosingToHide = true;
        ClosePopups();
        EndDragVisuals();
        UnregisterAllThumbnails(this);
        _hook.IsSwitcherVisible = false;
        _hook.IsTextInputActive = false;
        _isAutoExpandedFromAltTab = false;
        IsHiddenView = false;
        IsEditLocked = false;
        Hide();
        _isClosingToHide = false;
    }

    private void RefreshData(bool resetSelection, bool reverseInitial)
    {
        uint selfPid = (uint)Environment.ProcessId;
        _currentOpenWindows = _enumerator.GetOpenWindows(selfPid);

        if (IsHiddenView)
        {
            _topPills = [];
            _mainCards = _state.BuildHiddenSnapshot(_currentOpenWindows);
            SleepingPillsControl.ItemsSource = null;
            MainCardsControl.ItemsSource = null;
            MainCardsControl.ItemsSource = _mainCards;
            _selectedIndex = _mainCards.Count == 0
                ? -1
                : (resetSelection ? 0 : Math.Clamp(_selectedIndex, 0, _mainCards.Count - 1));
        }
        else
        {
            var snapshot = _state.BuildSnapshot(_currentOpenWindows);
            _topPills = snapshot.TopFolderPills;
            _mainCards = snapshot.MainCards;

            SleepingPillsControl.ItemsSource = null;
            SleepingPillsControl.ItemsSource = _topPills;

            MainCardsControl.ItemsSource = null;
            MainCardsControl.ItemsSource = _mainCards;

            if (_mainCards.Count == 0)
            {
                _selectedIndex = -1;
            }
            else if (resetSelection)
            {
                if (_mainCards.Count == 1)
                    _selectedIndex = 0;
                else
                    _selectedIndex = reverseInitial ? _mainCards.Count - 1 : 1;
            }
            else
            {
                _selectedIndex = Math.Clamp(_selectedIndex, 0, _mainCards.Count - 1);
            }
        }

        UpdateHiddenTexts();
        OnPropertyChanged(nameof(ShowHiddenEmptyState));
        ApplySelectionHighlight();

        if (IsVisible)
        {
            ApplyExactWindowBounds();
            _ = Dispatcher.BeginInvoke(() =>
            {
                UpdateLayout();
                RefreshAllThumbnails(this);
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        }

        if (!string.IsNullOrEmpty(_pendingRenameFolderId))
        {
            string targetId = _pendingRenameFolderId;
            _pendingRenameFolderId = null;
            Dispatcher.BeginInvoke(() =>
            {
                var card = _mainCards.FirstOrDefault(c => c.IsFolder && c.Folder?.Id == targetId);
                if (card is not null)
                    card.IsRenaming = true;
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private void StepSelection(bool reverse)
    {
        if (_mainCards.Count == 0)
            return;

        if (_selectedIndex < 0)
            _selectedIndex = 0;
        else
            _selectedIndex = (_selectedIndex + (reverse ? -1 : 1) + _mainCards.Count) % _mainCards.Count;

        ApplySelectionHighlight();
    }

    private void ApplySelectionHighlight()
    {
        for (int i = 0; i < _mainCards.Count; i++)
            _mainCards[i].IsSelected = i == _selectedIndex;

        ScrollSelectedIntoView();
    }

    private void ScrollSelectedIntoView()
    {
        if (_selectedIndex < 0 || _selectedIndex >= _mainCards.Count)
            return;

        if (MainCardsControl.ItemContainerGenerator.ContainerFromIndex(_selectedIndex) is FrameworkElement container)
            container.BringIntoView();
    }

    private void CommitSelectedCard(bool bringAllIfFolder)
    {
        if (_selectedIndex < 0 || _selectedIndex >= _mainCards.Count)
        {
            HideSwitcher();
            return;
        }

        var card = _mainCards[_selectedIndex];
        if (card.IsSingleWindow && card.Window is not null)
        {
            IntPtr target = card.Window.Handle;
            HideSwitcher();
            _activator.ActivateWindow(target);
        }
        else if (card.IsFolder && card.Folder is not null)
        {
            if (bringAllIfFolder)
            {
                var handles = card.OpenWindows.Select(w => w.Handle).ToList();
                HideSwitcher();
                _activator.ActivateFolderWorkspace(handles);
            }
            else
            {
                // Enter Edit Lock and open folder expanded view so user can pick a window or launch all
                IsEditLocked = true;
                OpenFolderExpandPopup(card);
            }
        }
    }

    private void CardsScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (IsVisible && !IsDwmPaused)
            RefreshAllThumbnails(this);
    }

    private async void CloseWindowButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is SwitcherCardItem card && card.Window is not null)
        {
            IntPtr hwnd = card.Window.Handle;
            _activator.CloseWindow(hwnd);
            e.Handled = true;
            await Task.Delay(120);
            if (IsVisible)
            {
                RefreshData(resetSelection: false, reverseInitial: false);
                _ = Dispatcher.BeginInvoke(() => RefreshAllThumbnails(this), System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }
    }

    // ------------------------------------------------------------------
    // Keyboard handling
    // ------------------------------------------------------------------
    public void HandleNavigationKey(uint vkCode, bool shiftHeld)
    {
        if (!IsVisible)
            return;

        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox)
            return;

        if (_folderExpandPopup?.IsOpen == true)
        {
            switch (vkCode)
            {
                case Win32Interop.VK_DOWN:
                case Win32Interop.VK_RIGHT:
                    StepExpandSelection(reverse: false);
                    break;
                case Win32Interop.VK_UP:
                case Win32Interop.VK_LEFT:
                    StepExpandSelection(reverse: true);
                    break;
                case Win32Interop.VK_RETURN:
                    CommitExpandedFolderSelection(bringAll: shiftHeld);
                    break;
            }
            return;
        }

        switch (vkCode)
        {
            case Win32Interop.VK_RIGHT:
                StepSelection(reverse: false);
                break;
            case Win32Interop.VK_LEFT:
                StepSelection(reverse: true);
                break;
            case Win32Interop.VK_DOWN:
                StepMainRowSelection(down: true);
                break;
            case Win32Interop.VK_UP:
                StepMainRowSelection(down: false);
                break;
            case Win32Interop.VK_RETURN:
                CommitSelectedCard(bringAllIfFolder: shiftHeld);
                break;
        }
    }

    private void StepMainRowSelection(bool down)
    {
        if (_mainCards.Count == 0)
            return;

        int cols = Math.Max(1, GridColumns);
        if (_mainCards.Count <= cols)
        {
            StepSelection(reverse: !down);
            return;
        }

        int target = _selectedIndex + (down ? cols : -cols);
        if (target >= _mainCards.Count)
            target = down ? _mainCards.Count - 1 : 0;
        else if (target < 0)
            target = 0;

        _selectedIndex = target;
        ApplySelectionHighlight();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        Key effectiveKey = e.Key == Key.System ? e.SystemKey : e.Key;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

        // Do not hijack keys while user is typing in a folder name TextBox
        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox)
        {
            if (effectiveKey == Key.Escape)
            {
                HandleEscape();
                e.Handled = true;
            }
            return;
        }

        switch (effectiveKey)
        {
            case Key.Escape:
                HandleEscape();
                e.Handled = true;
                break;

            case Key.Down:
                HandleNavigationKey(Win32Interop.VK_DOWN, shift);
                e.Handled = true;
                break;

            case Key.Up:
                HandleNavigationKey(Win32Interop.VK_UP, shift);
                e.Handled = true;
                break;

            case Key.Right:
                HandleNavigationKey(Win32Interop.VK_RIGHT, shift);
                e.Handled = true;
                break;

            case Key.Left:
                HandleNavigationKey(Win32Interop.VK_LEFT, shift);
                e.Handled = true;
                break;

            case Key.Tab:
                if (_folderExpandPopup?.IsOpen == true)
                    StepExpandSelection(reverse: shift);
                else
                    StepSelection(reverse: shift);
                e.Handled = true;
                break;

            case Key.N when (Keyboard.Modifiers & ModifierKeys.Alt) != 0:
                HandleAltN();
                e.Handled = true;
                break;

            case Key.Enter:
                HandleNavigationKey(Win32Interop.VK_RETURN, shift);
                e.Handled = true;
                break;
        }
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (!IsVisible || _isClosingToHide || IsEditLocked)
            return;

        if (_chevronPopup?.IsOpen == true || _folderExpandPopup?.IsOpen == true)
            return;

        HideSwitcher();
    }

    // ------------------------------------------------------------------
    // Top bar pills & utility clicks
    // ------------------------------------------------------------------
    private void Pill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep && FindParent<System.Windows.Controls.Button>(dep) is not null)
            return;

        if (sender is FrameworkElement fe && fe.Tag is FolderPillItem pill)
        {
            IsEditLocked = true;
            OpenChevronPopup(pill.Config, fe);
            e.Handled = true;
        }
    }

    private void PillPlayButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is FolderPillItem pill)
        {
            ExecuteWorkspaceLaunch(pill.FolderId);
            e.Handled = true;
        }
    }

    private void PillChevronButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is FolderPillItem pill)
        {
            IsEditLocked = true;
            OpenChevronPopup(pill.Config, fe);
            e.Handled = true;
        }
    }

    private void AddFolderButton_Click(object sender, RoutedEventArgs e)
    {
        IsEditLocked = true;
        var folder = _state.CreateEmptyFolder();
        RefreshData(resetSelection: false, reverseInitial: false);
        OpenChevronPopup(folder, AddFolderButton, focusNameBox: true);
    }

    private void EditLockBadge_Click(object sender, MouseButtonEventArgs e)
    {
        IsEditLocked = !IsEditLocked;
    }

    private void EnterEditModeButton_Click(object sender, RoutedEventArgs e)
    {
        IsEditLocked = true;
    }

    private void ExitHiddenViewButton_Click(object sender, RoutedEventArgs e)
    {
        if (IsHiddenView)
            HandleAltN();
    }

    private void UnhideWindowButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is SwitcherCardItem card && card.Window is not null)
        {
            _state.UnhideWindow(card.Window, _currentOpenWindows);
            RefreshData(resetSelection: false, reverseInitial: false);
            e.Handled = true;
        }
    }

    private void ExecuteWorkspaceLaunch(string folderId)
    {
        var plan = _state.BuildLaunchPlan(folderId, _currentOpenWindows);
        if (plan.AlreadyOpenHandles.Count == 0 && plan.AppsToStart.Count == 0)
        {
            // Nothing selected yet — open chevron selector so user can pick apps
            var folder = _state.Config.Folders.FirstOrDefault(f => f.Id == folderId);
            if (folder is not null)
            {
                IsEditLocked = true;
                OpenChevronPopup(folder, AddFolderButton);
            }
            return;
        }

        HideSwitcher();
        if (plan.AppsToStart.Count > 0)
            _activator.LaunchApps(plan.AppsToStart);
        if (plan.AlreadyOpenHandles.Count > 0)
            _activator.ActivateFolderWorkspace(plan.AlreadyOpenHandles);
    }

    // ------------------------------------------------------------------
    // Active folder card inline actions
    // ------------------------------------------------------------------
    private void FolderBringAllButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is SwitcherCardItem card && card.IsFolder)
        {
            var handles = card.OpenWindows.Select(w => w.Handle).ToList();
            HideSwitcher();
            _activator.ActivateFolderWorkspace(handles);
            e.Handled = true;
        }
    }

    private void FolderCardChevronButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is SwitcherCardItem card && card.Folder is not null)
        {
            IsEditLocked = true;
            OpenChevronPopup(card.Folder, fe);
            e.Handled = true;
        }
    }

    private void MiniTile_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is FolderMiniPreviewItem mini)
        {
            if (mini.IsOverflowBadge)
                return;

            IntPtr target = mini.Window.Handle;
            HideSwitcher();
            _activator.ActivateWindow(target);
            e.Handled = true;
        }
    }

    private void InlineRenameBox_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.TextBox tb)
        {
            _hook.IsTextInputActive = true;
            tb.Focus();
            tb.SelectAll();
        }
    }

    private void InlineRenameBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (sender is not System.Windows.Controls.TextBox tb || tb.Tag is not SwitcherCardItem card || card.Folder is null)
            return;

        if (e.Key == Key.Enter)
        {
            CommitInlineRename(tb, card);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            card.Name = card.Folder.Name;
            card.IsRenaming = false;
            _hook.IsTextInputActive = false;
            e.Handled = true;
        }
    }

    private void InlineRenameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        _hook.IsTextInputActive = false;
        if (sender is System.Windows.Controls.TextBox tb && tb.Tag is SwitcherCardItem card && card.IsRenaming)
            CommitInlineRename(tb, card);
    }

    private void CommitInlineRename(System.Windows.Controls.TextBox tb, SwitcherCardItem card)
    {
        _hook.IsTextInputActive = false;
        if (card.Folder is null)
            return;

        string newName = tb.Text.Trim();
        if (!string.IsNullOrEmpty(newName))
        {
            _state.RenameFolder(card.Folder.Id, newName);
            card.Name = newName;
        }
        else
        {
            card.Name = card.Folder.Name;
        }
        card.IsRenaming = false;
    }

    // ------------------------------------------------------------------
    // Drag-and-Drop Reorder & Folder Merge Engine
    // ------------------------------------------------------------------
    private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep &&
            (FindParent<System.Windows.Controls.Button>(dep) is not null ||
             FindParent<System.Windows.Controls.TextBox>(dep) is not null))
            return;

        if (sender is not FrameworkElement fe || fe.Tag is not SwitcherCardItem card)
            return;

        // Double-click on folder header starts inline rename
        if (e.ClickCount == 2 && card.IsFolder && card.Folder is not null)
        {
            IsEditLocked = true;
            card.IsRenaming = true;
            e.Handled = true;
            return;
        }

        _isPointerDownOnCard = true;
        _isDragging = false;
        _dragStartPoint = e.GetPosition(this);
        _draggedCard = card;
        e.Handled = true;
    }

    private void Window_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isPointerDownOnCard || _draggedCard is null)
            return;

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            EndDragVisuals();
            return;
        }

        Point current = e.GetPosition(this);
        if (!_isDragging)
        {
            Vector delta = current - _dragStartPoint;
            if (Math.Abs(delta.X) < 8 && Math.Abs(delta.Y) < 8)
                return;

            _isDragging = true;
            IsEditLocked = true;
            IsDraggingFolder = _draggedCard.IsFolder;
            IsDraggingSingleWindow = _draggedCard.IsSingleWindow;
            ClosePopups();
            IsDwmPaused = true;
            Mouse.Capture(this);
            ShowDragGhost(_draggedCard);
            ApplyExactWindowBounds();
        }

        UpdateDragGhostPosition();
        UpdateDropHighlight(current);
    }

    private void Window_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPointerDownOnCard)
            return;

        var dragged = _draggedCard;
        bool wasDragging = _isDragging;
        bool dropOnTopRuleBar = IsTopRuleBarDropHovered;
        bool dropOnHideZone = IsHideDropZoneHovered;
        var dropPill = _hoveredDropPill;
        var dropCard = _hoveredDropCard;
        bool dropInsertBefore = dropCard?.InsertBeforeIndicator == true;
        bool dropInsertAfter = dropCard?.InsertAfterIndicator == true;
        bool dropMerge = dropCard?.IsMergeTarget == true;

        EndDragVisuals();

        if (dragged is null)
            return;

        if (!wasDragging)
        {
            // Plain click on card
            if (dragged.IsSingleWindow && dragged.Window is not null)
            {
                IntPtr hwnd = dragged.Window.Handle;
                HideSwitcher();
                _activator.ActivateWindow(hwnd);
            }
            else if (dragged.IsFolder)
            {
                IsEditLocked = true;
                OpenFolderExpandPopup(dragged);
            }
            return;
        }

        // Execute drop action
        var currentOrderKeys = _mainCards.Select(c => c.OrderKey).ToList();

        if (dropOnHideZone && dragged.IsSingleWindow && dragged.Window is not null)
        {
            if (IsHiddenView)
                _state.UnhideWindow(dragged.Window, _currentOpenWindows);
            else
                _state.HideWindow(dragged.Window, _currentOpenWindows);
            RefreshData(resetSelection: false, reverseInitial: false);
            return;
        }

        if (IsHiddenView)
            return;

        if (dropOnTopRuleBar && dragged.IsFolder && dragged.Folder is not null)
        {
            _state.PinFolderToRuleBar(dragged.Folder.Id, isPinned: true);
            RefreshData(resetSelection: false, reverseInitial: false);
            return;
        }

        if (dropPill is not null && dragged.IsSingleWindow && dragged.Window is not null)
        {
            _state.AddWindowToFolder(dragged.Window, dropPill.FolderId, _currentOpenWindows);
            RefreshData(resetSelection: false, reverseInitial: false);
            return;
        }

        if (dropCard is not null && dropCard != dragged)
        {
            if (dropMerge && dragged.IsSingleWindow && dragged.Window is not null)
            {
                if (dropCard.IsSingleWindow && dropCard.Window is not null)
                {
                    var newFolder = _state.MergeWindowsIntoNewFolder(dragged.Window, dropCard.Window, currentOrderKeys, _currentOpenWindows);
                    _pendingRenameFolderId = newFolder.Id;
                    RefreshData(resetSelection: false, reverseInitial: false);
                }
                else if (dropCard.IsFolder && dropCard.Folder is not null)
                {
                    _state.AddWindowToFolder(dragged.Window, dropCard.Folder.Id, _currentOpenWindows);
                    RefreshData(resetSelection: false, reverseInitial: false);
                }
            }
            else if (dropInsertBefore || dropInsertAfter)
            {
                _state.ReorderMainCards(dragged.OrderKey, dropCard.OrderKey, dropInsertAfter, currentOrderKeys);
                RefreshData(resetSelection: false, reverseInitial: false);
            }
        }
    }

    private void UpdateDropHighlight(Point windowPoint)
    {
        ClearDropHighlights();
        if (_draggedCard is null)
            return;

        // -1. Dragging a single window onto the bottom Hide / Restore drop zone
        if (_draggedCard.IsSingleWindow &&
            (IsPointInsideElement(windowPoint, HideDropZone) ||
             windowPoint.Y >= Math.Max(0, ActualHeight - 66)))
        {
            IsHideDropZoneHovered = true;
            if (_dragGhostActionText is not null)
                _dragGhostActionText.Text = LocalizationService.Instance.Get(IsHiddenView ? "Drag.RestoreFromHidden" : "Drag.MoveToHidden");
            return;
        }

        if (IsHiddenView)
            return;

        // 0. Dragging a folder card up onto the Top Rule Bar pins it permanently to the rule bar
        if (_draggedCard.IsFolder &&
            (IsPointInsideElement(windowPoint, TopRuleBarZone) ||
             (windowPoint.Y >= 0 && windowPoint.Y <= TopRuleBarZone.ActualHeight + 28)))
        {
            IsTopRuleBarDropHovered = true;
            if (_dragGhostActionText is not null)
                _dragGhostActionText.Text = LocalizationService.Instance.Get("Drag.PinToRuleBar");
            return;
        }

        // 1. Check top rule folder pills first (only single window can drop into a pill)
        if (_draggedCard.IsSingleWindow)
        {
            var pillEl = FindPillUnderPoint(windowPoint);
            if (pillEl?.Tag is FolderPillItem pill)
            {
                pill.IsDropTarget = true;
                _hoveredDropPill = pill;
                if (_dragGhostActionText is not null)
                    _dragGhostActionText.Text = LocalizationService.Instance.Format("Drag.AddToFolderFmt", pill.Name);
                return;
            }
        }

        // 2. Check main cards
        var cardEl = FindCardBorderUnderPoint(windowPoint);
        if (cardEl?.Tag is SwitcherCardItem target && target != _draggedCard)
        {
            _hoveredDropCard = target;
            Point local = TranslatePoint(windowPoint, cardEl);
            double w = Math.Max(1, cardEl.ActualWidth);

            if (_draggedCard.IsFolder)
            {
                bool after = local.X > w * 0.5;
                target.InsertBeforeIndicator = !after;
                target.InsertAfterIndicator = after;
                if (_dragGhostActionText is not null)
                    _dragGhostActionText.Text = LocalizationService.Instance.Get(after ? "Drag.MoveRight" : "Drag.MoveLeft");
            }
            else
            {
                if (local.X < w * 0.26)
                {
                    target.InsertBeforeIndicator = true;
                    if (_dragGhostActionText is not null)
                        _dragGhostActionText.Text = LocalizationService.Instance.Get("Drag.MoveLeft");
                }
                else if (local.X > w * 0.74)
                {
                    target.InsertAfterIndicator = true;
                    if (_dragGhostActionText is not null)
                        _dragGhostActionText.Text = LocalizationService.Instance.Get("Drag.MoveRight");
                }
                else
                {
                    target.IsMergeTarget = true;
                    if (_dragGhostActionText is not null)
                        _dragGhostActionText.Text = target.IsFolder
                            ? LocalizationService.Instance.Format("Drag.AddToFolderFmt", target.Name)
                            : LocalizationService.Instance.Get("Drag.CreateNewFolder");
                }
            }
            return;
        }

        if (_dragGhostActionText is not null)
            _dragGhostActionText.Text = LocalizationService.Instance.Get("Drag.Default");
    }

    private void ClearDropHighlights()
    {
        IsTopRuleBarDropHovered = false;
        IsHideDropZoneHovered = false;
        if (_hoveredDropPill is not null)
        {
            _hoveredDropPill.IsDropTarget = false;
            _hoveredDropPill = null;
        }
        if (_hoveredDropCard is not null)
        {
            _hoveredDropCard.InsertBeforeIndicator = false;
            _hoveredDropCard.InsertAfterIndicator = false;
            _hoveredDropCard.IsMergeTarget = false;
            _hoveredDropCard = null;
        }
    }

    private FrameworkElement? FindPillUnderPoint(Point windowPoint)
    {
        foreach (var pill in _topPills)
        {
            if (SleepingPillsControl.ItemContainerGenerator.ContainerFromItem(pill) is not DependencyObject container)
                continue;
            var border = FindDescendant<Border>(container, b => b.Tag == pill);
            if (border is not null && IsPointInsideElement(windowPoint, border))
                return border;
        }
        return null;
    }

    private FrameworkElement? FindCardBorderUnderPoint(Point windowPoint)
    {
        foreach (var card in _mainCards)
        {
            if (MainCardsControl.ItemContainerGenerator.ContainerFromItem(card) is not DependencyObject container)
                continue;
            var border = FindDescendant<Border>(container, b => b.Name == "CardBorder");
            if (border is not null && IsPointInsideElement(windowPoint, border))
                return border;
        }
        return null;
    }

    private bool IsPointInsideElement(Point windowPoint, FrameworkElement element)
    {
        if (!element.IsVisible || element.ActualWidth <= 0 || element.ActualHeight <= 0)
            return false;
        try
        {
            Point topLeft = element.TransformToAncestor(this).Transform(new Point(0, 0));
            var rect = new Rect(topLeft, new Size(element.ActualWidth, element.ActualHeight));
            return rect.Contains(windowPoint);
        }
        catch
        {
            return false;
        }
    }

    private void ShowDragGhost(SwitcherCardItem card)
    {
        if (_dragGhostPopup is null)
            return;

        if (_dragGhostTitleText is not null)
            _dragGhostTitleText.Text = card.Name;
        if (_dragGhostIcon is not null)
            _dragGhostIcon.Source = card.Icon;
        if (_dragGhostActionText is not null)
            _dragGhostActionText.Text = LocalizationService.Instance.Get("Drag.Default");

        UpdateDragGhostPosition();
        _dragGhostPopup.IsOpen = true;
    }

    private void UpdateDragGhostPosition()
    {
        if (_dragGhostPopup is null)
            return;

        if (Win32Interop.GetCursorPos(out var pt))
        {
            var (_, _, _, _, scaleX, scaleY) = GetCursorMonitorWorkAreaDip();
            _dragGhostPopup.HorizontalOffset = (pt.X / scaleX) + 14;
            _dragGhostPopup.VerticalOffset = (pt.Y / scaleY) + 14;
        }
    }

    private void EndDragVisuals()
    {
        ClearDropHighlights();
        if (_dragGhostPopup is not null)
            _dragGhostPopup.IsOpen = false;
        if (Mouse.Captured == this)
            Mouse.Capture(null);
        _isPointerDownOnCard = false;
        _isDragging = false;
        IsDraggingFolder = false;
        IsDraggingSingleWindow = false;
        IsTopRuleBarDropHovered = false;
        IsHideDropZoneHovered = false;
        _draggedCard = null;
        IsDwmPaused = false;
    }

    // ------------------------------------------------------------------
    // Separate-HWND Popups: Chevron App Selector, Folder Expand, Drag Ghost
    // ------------------------------------------------------------------
    private void BuildPopups()
    {
        BuildChevronPopup();
        BuildFolderExpandPopup();
        BuildDragGhostPopup();
    }

    private void BuildChevronPopup()
    {
        var root = new Border
        {
            Width = 352,
            MaxHeight = 440,
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xF5, 0x23, 0x23, 0x23)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14)
        };
        root.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = 22,
            ShadowDepth = 6,
            Opacity = 0.55
        };

        var stack = new StackPanel();

        // Header: editable name + Select All + Delete
        var header = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _chevronNameBox = new System.Windows.Controls.TextBox
        {
            Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0E, 0x13, 0x20)),
            Foreground = System.Windows.Media.Brushes.White,
            CaretBrush = System.Windows.Media.Brushes.White,
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 5, 8, 5),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold
        };
        _chevronNameBox.GotKeyboardFocus += (_, _) => _hook.IsTextInputActive = true;
        _chevronNameBox.LostKeyboardFocus += (_, _) => _hook.IsTextInputActive = false;
        _chevronNameBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _activeChevronFolderId is not null)
            {
                _state.RenameFolder(_activeChevronFolderId, _chevronNameBox.Text);
                RefreshData(resetSelection: false, reverseInitial: false);
                e.Handled = true;
            }
        };
        _chevronNameBox.LostFocus += (_, _) =>
        {
            if (_activeChevronFolderId is not null && !string.IsNullOrWhiteSpace(_chevronNameBox.Text))
            {
                _state.RenameFolder(_activeChevronFolderId, _chevronNameBox.Text);
                RefreshData(resetSelection: false, reverseInitial: false);
            }
        };
        Grid.SetColumn(_chevronNameBox, 0);
        header.Children.Add(_chevronNameBox);

        var selectAllBtn = new System.Windows.Controls.Button
        {
            Content = LocalizationService.Instance.Get("Chevron.AllButton"),
            Style = (Style)FindResource("DarkSecondaryButton"),
            Padding = new Thickness(8, 5, 8, 5),
            Margin = new Thickness(6, 0, 0, 0),
            FontSize = 11,
            ToolTip = LocalizationService.Instance.Get("Chevron.AllTooltip")
        };
        selectAllBtn.Click += (_, _) =>
        {
            if (_activeChevronFolderId is null) return;
            bool anyUnselected = _popoverTiles.Any(t => !t.LaunchEnabled);
            _state.SetAllAppsLaunchEnabled(_activeChevronFolderId, anyUnselected);
            ReloadChevronTiles(_activeChevronFolderId);
            RefreshData(resetSelection: false, reverseInitial: false);
        };
        Grid.SetColumn(selectAllBtn, 1);
        header.Children.Add(selectAllBtn);

        _chevronPinButton = new System.Windows.Controls.Button
        {
            Content = "📌",
            Style = (Style)FindResource("IconChipButton"),
            Width = 30,
            Height = 30,
            Margin = new Thickness(4, 0, 0, 0),
            ToolTip = LocalizationService.Instance.Get("Chevron.PinTooltip")
        };
        _chevronPinButton.Click += (_, _) =>
        {
            if (_activeChevronFolderId is null) return;
            var folder = _state.Config.Folders.FirstOrDefault(f => f.Id == _activeChevronFolderId);
            if (folder is null) return;
            _state.PinFolderToRuleBar(folder.Id, !folder.IsPinned);
            UpdateChevronPinButtonVisual(folder.IsPinned);
            RefreshData(resetSelection: false, reverseInitial: false);
        };
        Grid.SetColumn(_chevronPinButton, 2);
        header.Children.Add(_chevronPinButton);

        var deleteBtn = new System.Windows.Controls.Button
        {
            Content = "🗑",
            Style = (Style)FindResource("IconChipButton"),
            Width = 30,
            Height = 30,
            Margin = new Thickness(2, 0, 0, 0),
            ToolTip = LocalizationService.Instance.Get("Chevron.DeleteTooltip")
        };
        deleteBtn.Click += (_, _) =>
        {
            if (_activeChevronFolderId is null) return;
            _state.DeleteFolder(_activeChevronFolderId);
            ClosePopups();
            RefreshData(resetSelection: false, reverseInitial: false);
        };
        Grid.SetColumn(deleteBtn, 3);
        header.Children.Add(deleteBtn);

        stack.Children.Add(header);

        // Instruction hint
        stack.Children.Add(new TextBlock
        {
            Text = LocalizationService.Instance.Get("Chevron.Hint"),
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x94, 0xA3, 0xB8)),
            FontSize = 11,
            Margin = new Thickness(0, 0, 0, 8)
        });

        // Scrollable 2-column animated blue-border tile grid
        var scroll = new ScrollViewer
        {
            MaxHeight = 260,
            Style = (Style)FindResource("ModernOverlayScrollViewerStyle"),
            Padding = new Thickness(0, 0, 6, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        _chevronTilesControl = new ItemsControl
        {
            ItemsSource = _popoverTiles
        };
        var panelFactory = new FrameworkElementFactory(typeof(UniformGrid));
        panelFactory.SetValue(UniformGrid.ColumnsProperty, 2);
        _chevronTilesControl.ItemsPanel = new ItemsPanelTemplate(panelFactory);
        _chevronTilesControl.ItemTemplate = CreatePopoverTileTemplate();

        scroll.Content = _chevronTilesControl;
        stack.Children.Add(scroll);

        // Footer actions: + Uygulama Ekle | ▶ Seçilenleri Aç
        var footer = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var addAppBtn = new System.Windows.Controls.Button
        {
            Content = LocalizationService.Instance.Get("Chevron.AddAppButton"),
            Style = (Style)FindResource("DarkSecondaryButton")
        };
        addAppBtn.Click += (s, _) => ShowAddAppMenu(addAppBtn);
        Grid.SetColumn(addAppBtn, 0);
        footer.Children.Add(addAppBtn);

        _chevronLaunchButton = new System.Windows.Controls.Button
        {
            Content = LocalizationService.Instance.Format("Chevron.LaunchSelectedFmt", 0),
            Style = (Style)FindResource("BluePrimaryButton")
        };
        _chevronLaunchButton.Click += (_, _) =>
        {
            if (_activeChevronFolderId is null) return;
            string fid = _activeChevronFolderId;
            ClosePopups();
            ExecuteWorkspaceLaunch(fid);
        };
        Grid.SetColumn(_chevronLaunchButton, 2);
        footer.Children.Add(_chevronLaunchButton);

        stack.Children.Add(footer);
        root.Child = stack;

        _chevronPopup = new Popup
        {
            Child = root,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            Placement = PlacementMode.Bottom,
            VerticalOffset = 8,
            StaysOpen = false
        };
        _chevronPopup.Closed += (_, _) =>
        {
            _activeChevronFolderId = null;
            if (!_isDragging && _folderExpandPopup?.IsOpen != true)
                IsDwmPaused = false;
        };
    }

    private DataTemplate CreatePopoverTileTemplate()
    {
        // Parse XAML so AnimatedBlueBorder receives TileContent cleanly with full data bindings.
        string escapedRemoveTooltip = System.Security.SecurityElement.Escape(
            LocalizationService.Instance.Get("Chevron.RemoveRuleTooltip")) ?? "Remove from folder";
        string xaml = """
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                          xmlns:controls="clr-namespace:FoldTab.Controls;assembly=FoldTab">
                <controls:AnimatedBlueBorder Margin="4"
                                             CornerRadius="11"
                                             Cursor="Hand"
                                             Tag="{Binding}"
                                             IsActive="{Binding LaunchEnabled}">
                    <controls:AnimatedBlueBorder.TileContent>
                        <Grid Margin="9,8,8,8" Background="Transparent">
                            <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                                <Image Source="{Binding Icon}" Width="26" Height="26" Margin="0,0,8,0"
                                       RenderOptions.BitmapScalingMode="HighQuality"/>
                                <StackPanel VerticalAlignment="Center">
                                    <TextBlock Text="{Binding DisplayName}" Foreground="White"
                                               FontSize="12" FontWeight="Medium"
                                               MaxWidth="82" TextTrimming="CharacterEllipsis"/>
                                    <TextBlock Text="{Binding StatusText}" Foreground="#93C5FD" FontSize="10"/>
                                </StackPanel>
                            </StackPanel>
                            <Button Content="×" Width="18" Height="18"
                                    HorizontalAlignment="Right" VerticalAlignment="Top"
                                    Margin="0,-5,-4,0"
                                    Background="Transparent" Foreground="#CBD5E1"
                                    BorderThickness="0" Cursor="Hand"
                                    ToolTip="__REMOVE_TOOLTIP__"
                                    Tag="{Binding}"
                                    Name="RemoveRuleBtn"/>
                        </Grid>
                    </controls:AnimatedBlueBorder.TileContent>
                </controls:AnimatedBlueBorder>
            </DataTemplate>
            """.Replace("__REMOVE_TOOLTIP__", escapedRemoveTooltip);

        return (DataTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
    }

    private void AttachPopoverTileHandlers()
    {
        if (_chevronTilesControl is null) return;
        _chevronTilesControl.UpdateLayout();

        for (int i = 0; i < _popoverTiles.Count; i++)
        {
            if (_chevronTilesControl.ItemContainerGenerator.ContainerFromIndex(i) is not DependencyObject container)
                continue;

            var blueBorder = FindDescendant<AnimatedBlueBorder>(container, _ => true);
            if (blueBorder is not null)
            {
                blueBorder.MouseLeftButtonDown -= PopoverTile_MouseLeftButtonDown;
                blueBorder.MouseLeftButtonDown += PopoverTile_MouseLeftButtonDown;
            }

            var removeBtn = FindDescendant<System.Windows.Controls.Button>(container, b => b.Name == "RemoveRuleBtn");
            if (removeBtn is not null)
            {
                removeBtn.Click -= RemoveRuleButton_Click;
                removeBtn.Click += RemoveRuleButton_Click;
            }
        }
    }

    private void PopoverTile_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep && FindParent<System.Windows.Controls.Button>(dep) is not null)
            return;

        if (_activeChevronFolderId is null)
            return;

        if (sender is FrameworkElement fe && fe.Tag is PopoverAppTileItem tile)
        {
            bool next = _state.ToggleAppLaunchEnabled(_activeChevronFolderId, tile.AppKey);
            tile.LaunchEnabled = next;
            UpdateChevronLaunchButtonText();
            RefreshData(resetSelection: false, reverseInitial: false);
            e.Handled = true;
        }
    }

    private void RemoveRuleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeChevronFolderId is null)
            return;

        if (sender is FrameworkElement fe && fe.Tag is PopoverAppTileItem tile)
        {
            _state.RemoveRuleFromFolder(_activeChevronFolderId, tile.AppKey, _currentOpenWindows);
            ReloadChevronTiles(_activeChevronFolderId);
            RefreshData(resetSelection: false, reverseInitial: false);
            e.Handled = true;
        }
    }

    private void ShowAddAppMenu(FrameworkElement anchor)
    {
        if (_activeChevronFolderId is null)
            return;

        string folderId = _activeChevronFolderId;
        var menu = new ContextMenu();

        var pickFileItem = new MenuItem { Header = LocalizationService.Instance.Get("Chevron.PickExeMenu") };
        pickFileItem.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = LocalizationService.Instance.Get("Chevron.ExeDialogTitle"),
                Filter = LocalizationService.Instance.Get("Chevron.ExeDialogFilter")
            };
            if (dlg.ShowDialog(this) == true)
            {
                _state.AddExecutableRuleToFolder(folderId, dlg.FileName);
                ReloadChevronTiles(folderId);
                RefreshData(resetSelection: false, reverseInitial: false);
            }
        };
        menu.Items.Add(pickFileItem);

        var openWindowsNotInFolder = _currentOpenWindows
            .Where(w => _state.GetFolderIdForWindow(w) != folderId)
            .ToList();

        var appCounts = openWindowsNotInFolder
            .GroupBy(w => w.AppKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        if (openWindowsNotInFolder.Count > 0)
        {
            menu.Items.Add(new Separator());
            foreach (var win in openWindowsNotInFolder)
            {
                string label = appCounts[win.AppKey] > 1 ||
                               _popoverTiles.Any(t => string.Equals(t.AppKey, win.AppKey, StringComparison.OrdinalIgnoreCase))
                    ? $"{win.DisplayName} — {(win.Title.Length > 34 ? win.Title[..34] + "..." : win.Title)}"
                    : win.DisplayName;

                var item = new MenuItem { Header = LocalizationService.Instance.Format("Chevron.OpenAppMenuFmt", label) };
                var captured = win;
                item.Click += (_, _) =>
                {
                    _state.AddWindowToFolder(captured, folderId, _currentOpenWindows);
                    ReloadChevronTiles(folderId);
                    RefreshData(resetSelection: false, reverseInitial: false);
                };
                menu.Items.Add(item);
            }
        }

        menu.PlacementTarget = anchor;
        menu.Placement = PlacementMode.Top;
        menu.IsOpen = true;
    }

    private void OpenChevronPopup(FolderConfig folder, FrameworkElement anchor, bool focusNameBox = false)
    {
        if (_chevronPopup is null)
            return;

        if (_folderExpandPopup is not null)
            _folderExpandPopup.IsOpen = false;

        _activeChevronFolderId = folder.Id;
        if (_chevronNameBox is not null)
            _chevronNameBox.Text = folder.Name;
        UpdateChevronPinButtonVisual(folder.IsPinned);

        ReloadChevronTiles(folder.Id);

        IsDwmPaused = true;
        _chevronPopup.PlacementTarget = anchor;
        _chevronPopup.IsOpen = true;

        Dispatcher.BeginInvoke(() =>
        {
            AttachPopoverTileHandlers();
            if (focusNameBox && _chevronNameBox is not null)
            {
                _chevronNameBox.Focus();
                _chevronNameBox.SelectAll();
            }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void UpdateChevronPinButtonVisual(bool isPinned)
    {
        if (_chevronPinButton is null) return;
        _chevronPinButton.Opacity = isPinned ? 1.0 : 0.45;
        _chevronPinButton.ToolTip = isPinned
            ? LocalizationService.Instance.Get("Chevron.UnpinTooltip")
            : LocalizationService.Instance.Get("Chevron.PinTooltip");
    }

    private void ReloadChevronTiles(string folderId)
    {
        _popoverTiles.Clear();
        var folder = _state.Config.Folders.FirstOrDefault(f => f.Id == folderId);
        if (folder is null)
            return;

        foreach (var rule in folder.Rules)
        {
            var runningWin = _currentOpenWindows.FirstOrDefault(w =>
                string.Equals(w.AppKey, rule.AppKey, StringComparison.OrdinalIgnoreCase));

            _popoverTiles.Add(new PopoverAppTileItem
            {
                Rule = rule,
                LaunchEnabled = rule.LaunchEnabled,
                IsRunning = runningWin is not null,
                Icon = runningWin?.Icon ?? _enumerator.GetIconForExecutable(rule.ExecutablePath)
            });
        }

        UpdateChevronLaunchButtonText();
        Dispatcher.BeginInvoke(AttachPopoverTileHandlers, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void UpdateChevronLaunchButtonText()
    {
        if (_chevronLaunchButton is null)
            return;
        int count = _popoverTiles.Count(t => t.LaunchEnabled);
        _chevronLaunchButton.Content = LocalizationService.Instance.Format("Chevron.LaunchSelectedFmt", count);
        _chevronLaunchButton.IsEnabled = count > 0;
    }

    private void BuildFolderExpandPopup()
    {
        var root = new Border
        {
            Width = 376,
            MaxHeight = 450,
            Focusable = true,
            FocusVisualStyle = null,
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xF5, 0x23, 0x23, 0x23)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14)
        };
        _expandRootBorder = root;
        root.PreviewKeyDown += Window_PreviewKeyDown;
        root.Resources["AccentBrush"] = Resources["AccentBrush"];
        root.Resources["AccentSoftFillBrush"] = Resources["AccentSoftFillBrush"];
        root.Resources["AccentHoverFillBrush"] = Resources["AccentHoverFillBrush"];
        root.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = 24,
            ShadowDepth = 6,
            Opacity = 0.58
        };

        var stack = new StackPanel();

        var header = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _expandTitleText = new TextBlock
        {
            Foreground = System.Windows.Media.Brushes.White,
            FontWeight = FontWeights.SemiBold,
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(_expandTitleText, 0);
        header.Children.Add(_expandTitleText);

        var bringAllBtn = new System.Windows.Controls.Button
        {
            Content = LocalizationService.Instance.Get("Expand.BringAllButton"),
            Style = (Style)FindResource("BluePrimaryButton"),
            Padding = new Thickness(10, 5, 10, 5)
        };
        bringAllBtn.Click += (_, _) =>
        {
            if (_activeExpandFolderId is null) return;
            var card = _mainCards.FirstOrDefault(c => c.IsFolder && c.Folder?.Id == _activeExpandFolderId);
            if (card is null) return;
            var handles = card.OpenWindows.Select(w => w.Handle).ToList();
            HideSwitcher();
            _activator.ActivateFolderWorkspace(handles);
        };
        Grid.SetColumn(bringAllBtn, 1);
        header.Children.Add(bringAllBtn);

        stack.Children.Add(header);

        var scroll = new ScrollViewer
        {
            MaxHeight = 310,
            Style = (Style)FindResource("ModernOverlayScrollViewerStyle"),
            Padding = new Thickness(0, 0, 6, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };

        string itemXaml = """
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <Border Margin="0,0,0,6"
                        Padding="10,8"
                        CornerRadius="10"
                        Cursor="Hand"
                        Tag="{Binding}">
                    <Border.Style>
                        <Style TargetType="Border">
                            <Setter Property="Background" Value="#18FFFFFF"/>
                            <Setter Property="BorderBrush" Value="#22FFFFFF"/>
                            <Setter Property="BorderThickness" Value="1.5"/>
                            <Style.Triggers>
                                <Trigger Property="IsMouseOver" Value="True">
                                    <Setter Property="Background" Value="#28FFFFFF"/>
                                    <Setter Property="BorderBrush" Value="#48FFFFFF"/>
                                </Trigger>
                                <DataTrigger Binding="{Binding IsSelected}" Value="True">
                                    <Setter Property="Background" Value="{DynamicResource AccentSoftFillBrush}"/>
                                    <Setter Property="BorderBrush" Value="{DynamicResource AccentBrush}"/>
                                    <Setter Property="BorderThickness" Value="2"/>
                                </DataTrigger>
                            </Style.Triggers>
                        </Style>
                    </Border.Style>
                    <Grid>
                        <Grid.ColumnDefinitions>
                            <ColumnDefinition Width="Auto"/>
                            <ColumnDefinition Width="*"/>
                            <ColumnDefinition Width="Auto"/>
                        </Grid.ColumnDefinitions>
                        <Image Grid.Column="0" Source="{Binding Icon}" Width="24" Height="24"
                               Margin="0,0,10,0" RenderOptions.BitmapScalingMode="HighQuality"/>
                        <StackPanel Grid.Column="1" VerticalAlignment="Center">
                            <TextBlock Text="{Binding Title}" Foreground="White" FontSize="12.5"
                                       TextTrimming="CharacterEllipsis"/>
                            <TextBlock Text="{Binding DisplayName}" Foreground="#A6A6A6" FontSize="10.5"/>
                        </StackPanel>
                        <Button Grid.Column="2" Content="__EJECT_TEXT__"
                                Name="EjectWinBtn"
                                Tag="{Binding}"
                                Background="#24FFFFFF" Foreground="#E2E8F0"
                                BorderThickness="0" Padding="8,4" Margin="8,0,0,0"
                                FontSize="11" Cursor="Hand"
                                ToolTip="__EJECT_TOOLTIP__"/>
                    </Grid>
                </Border>
            </DataTemplate>
            """.Replace("__EJECT_TEXT__", System.Security.SecurityElement.Escape(LocalizationService.Instance.Get("Expand.EjectButton")) ?? "↗ Remove")
               .Replace("__EJECT_TOOLTIP__", System.Security.SecurityElement.Escape(LocalizationService.Instance.Get("Expand.EjectTooltip")) ?? "Remove this app from folder");

        _expandWindowsControl = new ItemsControl
        {
            ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse(itemXaml)
        };
        scroll.Content = _expandWindowsControl;
        stack.Children.Add(scroll);

        stack.Children.Add(new TextBlock
        {
            Text = LocalizationService.Instance.Get("Expand.FooterHint"),
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x9E, 0x9E, 0x9E)),
            FontSize = 10.5,
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        });

        root.Child = stack;

        _folderExpandPopup = new Popup
        {
            Child = root,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            Placement = PlacementMode.Center,
            PlacementTarget = this,
            StaysOpen = false
        };
        _folderExpandPopup.Closed += (_, _) =>
        {
            _activeExpandFolderId = null;
            _expandItems = [];
            _expandSelectedIndex = -1;
            _isAutoExpandedFromAltTab = false;
            if (!_isDragging && _chevronPopup?.IsOpen != true)
            {
                IsDwmPaused = false;
                if (IsVisible)
                    _ = Dispatcher.BeginInvoke(() => RefreshAllThumbnails(this), System.Windows.Threading.DispatcherPriority.Loaded);
            }
        };
    }

    private void OpenFolderExpandPopup(SwitcherCardItem card, int initialSelectedIndex = 0, bool autoFromAltTab = false)
    {
        if (_folderExpandPopup is null || !card.IsFolder || card.Folder is null)
            return;

        if (_chevronPopup is not null)
            _chevronPopup.IsOpen = false;

        _isAutoExpandedFromAltTab = autoFromAltTab;
        _activeExpandFolderId = card.Folder.Id;
        if (_expandTitleText is not null)
            _expandTitleText.Text = card.Name;

        _expandItems = card.OpenWindows
            .Select(w => new ExpandedFolderWindowItem { Window = w })
            .ToList();
        _expandSelectedIndex = _expandItems.Count > 0
            ? Math.Clamp(initialSelectedIndex, 0, _expandItems.Count - 1)
            : -1;

        if (_expandWindowsControl is not null)
        {
            _expandWindowsControl.ItemsSource = null;
            _expandWindowsControl.ItemsSource = _expandItems;
        }

        ApplyExpandSelectionHighlight();

        IsDwmPaused = true;
        _folderExpandPopup.IsOpen = true;

        _ = Dispatcher.BeginInvoke(() =>
        {
            if (_expandWindowsControl is null) return;
            for (int i = 0; i < _expandItems.Count; i++)
            {
                if (_expandWindowsControl.ItemContainerGenerator.ContainerFromIndex(i) is not DependencyObject container)
                    continue;

                var border = FindDescendant<Border>(container, _ => true);
                if (border is not null)
                {
                    border.MouseLeftButtonDown -= ExpandWindowRow_Click;
                    border.MouseLeftButtonDown += ExpandWindowRow_Click;
                }

                var ejectBtn = FindDescendant<System.Windows.Controls.Button>(container, b => b.Name == "EjectWinBtn");
                if (ejectBtn is not null)
                {
                    ejectBtn.Click -= EjectWindowFromFolder_Click;
                    ejectBtn.Click += EjectWindowFromFolder_Click;
                }
            }

            if (_expandRootBorder is not null)
                Keyboard.Focus(_expandRootBorder);
            ApplyExpandSelectionHighlight();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void StepExpandSelection(bool reverse)
    {
        if (_expandItems.Count == 0)
            return;

        if (_expandSelectedIndex < 0)
            _expandSelectedIndex = 0;
        else
            _expandSelectedIndex = (_expandSelectedIndex + (reverse ? -1 : 1) + _expandItems.Count) % _expandItems.Count;

        ApplyExpandSelectionHighlight();
    }

    private void ApplyExpandSelectionHighlight()
    {
        for (int i = 0; i < _expandItems.Count; i++)
            _expandItems[i].IsSelected = i == _expandSelectedIndex;

        if (_expandWindowsControl is not null &&
            _expandSelectedIndex >= 0 &&
            _expandSelectedIndex < _expandItems.Count &&
            _expandWindowsControl.ItemContainerGenerator.ContainerFromIndex(_expandSelectedIndex) is FrameworkElement container)
        {
            container.BringIntoView();
        }
    }

    private void CommitExpandedFolderSelection(bool bringAll)
    {
        if (_expandItems.Count == 0)
        {
            ClosePopups();
            return;
        }

        if (bringAll)
        {
            var handles = _expandItems.Select(x => x.Window.Handle).ToList();
            HideSwitcher();
            _activator.ActivateFolderWorkspace(handles);
            return;
        }

        if (_expandSelectedIndex >= 0 && _expandSelectedIndex < _expandItems.Count)
        {
            IntPtr hwnd = _expandItems[_expandSelectedIndex].Window.Handle;
            HideSwitcher();
            _activator.ActivateWindow(hwnd);
        }
    }

    private void ExpandWindowRow_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep && FindParent<System.Windows.Controls.Button>(dep) is not null)
            return;

        if (sender is FrameworkElement fe && fe.Tag is ExpandedFolderWindowItem item)
        {
            IntPtr hwnd = item.Window.Handle;
            HideSwitcher();
            _activator.ActivateWindow(hwnd);
            e.Handled = true;
        }
    }

    private void EjectWindowFromFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_activeExpandFolderId is null)
            return;

        if (sender is FrameworkElement fe && fe.Tag is ExpandedFolderWindowItem item)
        {
            string fid = _activeExpandFolderId;
            _state.EjectWindowFromFolder(fid, item.Window, _currentOpenWindows);
            ClosePopups();
            RefreshData(resetSelection: false, reverseInitial: false);
            e.Handled = true;
        }
    }

    private void BuildDragGhostPopup()
    {
        var border = new Border
        {
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xE8, 0x1D, 0x2B, 0x4F)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x60, 0xA5, 0xFA)),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 7, 12, 7),
            IsHitTestVisible = false
        };

        var stack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        _dragGhostIcon = new System.Windows.Controls.Image
        {
            Width = 22,
            Height = 22,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        RenderOptions.SetBitmapScalingMode(_dragGhostIcon, BitmapScalingMode.HighQuality);
        stack.Children.Add(_dragGhostIcon);

        var textStack = new StackPanel();
        _dragGhostTitleText = new TextBlock
        {
            Foreground = System.Windows.Media.Brushes.White,
            FontWeight = FontWeights.SemiBold,
            FontSize = 12,
            MaxWidth = 170,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _dragGhostActionText = new TextBlock
        {
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x93, 0xC5, 0xFD)),
            FontSize = 10.5
        };
        textStack.Children.Add(_dragGhostTitleText);
        textStack.Children.Add(_dragGhostActionText);
        stack.Children.Add(textStack);

        border.Child = stack;

        _dragGhostPopup = new Popup
        {
            Child = border,
            AllowsTransparency = true,
            Placement = PlacementMode.Absolute,
            StaysOpen = true
        };
    }

    private void ClosePopups()
    {
        _hook.IsTextInputActive = false;
        if (_chevronPopup is not null) _chevronPopup.IsOpen = false;
        if (_folderExpandPopup is not null) _folderExpandPopup.IsOpen = false;
    }

    // ------------------------------------------------------------------
    // Visual tree helpers
    // ------------------------------------------------------------------
    private static void RefreshAllThumbnails(DependencyObject parent)
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is DwmThumbnailHost host)
                host.ForceUpdateBounds();
            else
                RefreshAllThumbnails(child);
        }
    }

    private static void UnregisterAllThumbnails(DependencyObject parent)
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is DwmThumbnailHost host)
                host.Unregister();
            else
                UnregisterAllThumbnails(child);
        }
    }

    private static T? FindParent<T>(DependencyObject current) where T : DependencyObject
    {
        DependencyObject? cur = current;
        while (cur is not null)
        {
            if (cur is T match)
                return match;
            cur = VisualTreeHelper.GetParent(cur);
        }
        return null;
    }

    private static T? FindDescendant<T>(DependencyObject parent, Func<T, bool> predicate) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match && predicate(match))
                return match;

            var nested = FindDescendant(child, predicate);
            if (nested is not null)
                return nested;
        }
        return null;
    }
}
