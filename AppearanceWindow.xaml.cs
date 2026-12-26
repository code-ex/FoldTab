using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using FoldTab.Models;
using FoldTab.Native;
using FoldTab.Services;

namespace FoldTab;

public partial class AppearanceWindow : Window
{
    private readonly SwitcherStateService _state;
    private readonly Action<AppearanceSettings> _onAppearanceChanged;
    private readonly Action<bool> _onLivePreviewChanged;
    private readonly Action _onPreviewRequested;
    private readonly AppearanceSettings _working;
    private bool _suppressEvents;

    private readonly System.Windows.Controls.Button[] _tintSwatches;
    private readonly System.Windows.Controls.Button[] _accentSwatches;

    public AppearanceWindow(
        SwitcherStateService state,
        Action<AppearanceSettings> onAppearanceChanged,
        Action<bool> onLivePreviewChanged,
        Action onPreviewRequested)
    {
        _state = state;
        _onAppearanceChanged = onAppearanceChanged;
        _onLivePreviewChanged = onLivePreviewChanged;
        _onPreviewRequested = onPreviewRequested;

        var src = _state.Config.Appearance;
        _working = new AppearanceSettings
        {
            Backdrop = src.Backdrop,
            PanelTintOpacity = src.PanelTintOpacity,
            PanelTintHex = src.PanelTintHex,
            AccentHex = src.AccentHex,
            CardScale = src.CardScale,
            CardCornerRadius = src.CardCornerRadius
        };

        InitializeComponent();

        _tintSwatches = [TintSwatch1, TintSwatch2, TintSwatch3, TintSwatch4, TintSwatch5];
        _accentSwatches = [AccentSwatch1, AccentSwatch2, AccentSwatch3, AccentSwatch4, AccentSwatch5, AccentSwatch6];

        SourceInitialized += AppearanceWindow_SourceInitialized;
        SyncControlsFromWorking();
    }

    private void AppearanceWindow_SourceInitialized(object? sender, EventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        int darkMode = 1;
        Win32Interop.DwmSetWindowAttribute(hwnd, Win32Interop.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

        int corner = Win32Interop.DWMWCP_ROUND;
        Win32Interop.DwmSetWindowAttribute(hwnd, Win32Interop.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

        int backdrop = Win32Interop.DWMSBT_TRANSIENTWINDOW;
        Win32Interop.DwmSetWindowAttribute(hwnd, Win32Interop.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
    }

    private void SyncControlsFromWorking()
    {
        _suppressEvents = true;
        try
        {
            BackdropCombo.SelectedIndex = Math.Clamp((int)_working.Backdrop, 0, BackdropCombo.Items.Count - 1);

            int opacityPct = (int)Math.Round(Math.Clamp(_working.PanelTintOpacity, 0.0, 0.90) * 100);
            TintOpacitySlider.Value = opacityPct;
            TintOpacityText.Text = $"%{opacityPct}";

            int scalePct = (int)Math.Round(Math.Clamp(_working.CardScale, 0.80, 1.20) * 100);
            CardScaleSlider.Value = scalePct;
            CardScaleText.Text = $"%{scalePct}";

            int radius = (int)Math.Round(Math.Clamp(_working.CardCornerRadius, 4.0, 18.0));
            CornerRadiusSlider.Value = radius;
            CornerRadiusText.Text = $"{radius} px";

            AccentHexBox.Text = _working.AccentHex;
            LivePreviewsCheckBox.IsChecked = _state.Config.LivePreviewsEnabled;

            HighlightSelectedSwatches();
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void HighlightSelectedSwatches()
    {
        var activeBorder = new SolidColorBrush(Colors.White);
        var inactiveBorder = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF));

        foreach (var btn in _tintSwatches)
        {
            bool selected = btn.Tag is string hex &&
                            string.Equals(hex, _working.PanelTintHex, StringComparison.OrdinalIgnoreCase);
            btn.BorderBrush = selected ? activeBorder : inactiveBorder;
            btn.BorderThickness = selected ? new Thickness(2.5) : new Thickness(1.5);
        }

        foreach (var btn in _accentSwatches)
        {
            bool selected = btn.Tag is string hex &&
                            string.Equals(hex, _working.AccentHex, StringComparison.OrdinalIgnoreCase);
            btn.BorderBrush = selected ? activeBorder : inactiveBorder;
            btn.BorderThickness = selected ? new Thickness(2.5) : new Thickness(1.5);
        }
    }

    private void CommitAppearance()
    {
        if (_suppressEvents)
            return;

        _state.UpdateAppearance(_working);
        _onAppearanceChanged(_state.Config.Appearance);
    }

    private void BackdropCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || BackdropCombo.SelectedIndex < 0)
            return;

        _working.Backdrop = (BackdropStyle)BackdropCombo.SelectedIndex;
        CommitAppearance();
    }

    private void TintOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TintOpacityText is null)
            return;

        int pct = (int)Math.Round(e.NewValue);
        TintOpacityText.Text = $"%{pct}";
        if (_suppressEvents)
            return;

        _working.PanelTintOpacity = pct / 100.0;
        CommitAppearance();
    }

    private void TintSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string hex)
        {
            _working.PanelTintHex = hex;
            HighlightSelectedSwatches();
            CommitAppearance();
        }
    }

    private void AccentSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string hex)
        {
            _working.AccentHex = hex;
            _suppressEvents = true;
            AccentHexBox.Text = hex;
            _suppressEvents = false;
            HighlightSelectedSwatches();
            CommitAppearance();
        }
    }

    private void AccentHexBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyCustomAccentHex();
            e.Handled = true;
        }
    }

    private void AccentHexBox_LostFocus(object sender, RoutedEventArgs e) => ApplyCustomAccentHex();

    private void ApplyCustomAccentHex()
    {
        if (_suppressEvents)
            return;

        string raw = AccentHexBox.Text.Trim();
        if (!raw.StartsWith('#'))
            raw = "#" + raw;

        try
        {
            var converted = System.Windows.Media.ColorConverter.ConvertFromString(raw);
            if (converted is System.Windows.Media.Color)
            {
                _working.AccentHex = raw.ToUpperInvariant();
                _suppressEvents = true;
                AccentHexBox.Text = _working.AccentHex;
                _suppressEvents = false;
                HighlightSelectedSwatches();
                CommitAppearance();
            }
        }
        catch
        {
            _suppressEvents = true;
            AccentHexBox.Text = _working.AccentHex;
            _suppressEvents = false;
        }
    }

    private void CardScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (CardScaleText is null)
            return;

        int pct = (int)Math.Round(e.NewValue);
        CardScaleText.Text = $"%{pct}";
        if (_suppressEvents)
            return;

        _working.CardScale = pct / 100.0;
        CommitAppearance();
    }

    private void CornerRadiusSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (CornerRadiusText is null)
            return;

        int radius = (int)Math.Round(e.NewValue);
        CornerRadiusText.Text = $"{radius} px";
        if (_suppressEvents)
            return;

        _working.CardCornerRadius = radius;
        CommitAppearance();
    }

    private void LivePreviewsCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents)
            return;

        bool enabled = LivePreviewsCheckBox.IsChecked == true;
        _state.SetLivePreviewsEnabled(enabled);
        _onLivePreviewChanged(enabled);
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        var defaults = _state.ResetAppearance();
        _working.Backdrop = defaults.Backdrop;
        _working.PanelTintOpacity = defaults.PanelTintOpacity;
        _working.PanelTintHex = defaults.PanelTintHex;
        _working.AccentHex = defaults.AccentHex;
        _working.CardScale = defaults.CardScale;
        _working.CardCornerRadius = defaults.CardCornerRadius;

        SyncControlsFromWorking();
        _onAppearanceChanged(defaults);
    }

    private void PreviewButton_Click(object sender, RoutedEventArgs e)
    {
        _onPreviewRequested();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
