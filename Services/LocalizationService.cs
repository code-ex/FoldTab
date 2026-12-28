using System.ComponentModel;

namespace FoldTab.Services;

public sealed class LocalizationService : INotifyPropertyChanged
{
    public static LocalizationService Instance { get; } = new();

    private string _currentLanguage = "en";

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? LanguageChanged;

    public string CurrentLanguage => _currentLanguage;
    public bool IsTurkish => string.Equals(_currentLanguage, "tr", StringComparison.OrdinalIgnoreCase);

    public string this[string key] => Get(key);

    private static readonly Dictionary<string, string> En = new(StringComparer.Ordinal)
    {
        // Tray
        ["Tray.Tooltip"] = "FoldTab — Alt+Tab Folder Switcher",
        ["Tray.OpenEditMode"] = "Open FoldTab (Edit Mode)",
        ["Tray.Appearance"] = "Appearance & Settings...",
        ["Tray.HookActive"] = "Enable Alt+Tab Capture",
        ["Tray.LivePreviews"] = "Live Window Previews (DWM)",
        ["Tray.StartWithWindows"] = "Start with Windows",
        ["Tray.Exit"] = "Exit",

        // Top Bar
        ["Pill.LaunchTooltip"] = "Launch workspace (open selected apps)",
        ["Pill.SelectAppsTooltip"] = "Choose which apps to launch",
        ["Pill.HasOpenWindowsTooltip"] = "This folder has open windows",
        ["TopBar.NewFolderTooltip"] = "Create new rule-based folder",
        ["TopBar.DropToPinHint"] = "📌 Drop here to pin to rule bar",
        ["TopBar.EditModeBadge"] = "📌 Edit Mode",
        ["TopBar.EditModeTooltip"] = "Edit lock is active — releasing Alt won't close the switcher. Click to toggle.",
        ["TopBar.EnterEditModeTooltip"] = "Enter Edit Mode (Alt+N opens Hidden view)",

        // Hidden view
        ["Hidden.BannerTitleFmt"] = "🔒 Hidden Windows ({0})",
        ["Hidden.BackToNormalButton"] = "← Back (Alt+N)",
        ["Hidden.DropToHideHint"] = "🔒 Drop here to move to Hidden",
        ["Hidden.DropToUnhideHint"] = "🔓 Drop here to restore to normal Alt+Tab",
        ["Hidden.UnhideTooltip"] = "Restore to normal Alt+Tab",
        ["Hidden.EmptyTitle"] = "No hidden windows",
        ["Hidden.EmptySubtitle"] = "Drag any window onto the Hide zone in normal Alt+Tab to move it here.",

        // Switcher hints & cards
        ["Switcher.BottomHint"] = "Drag: Reorder   •   Center: Create Folder   •   Alt+N: Hidden   •   Shift+Enter: All   •   Esc: Close",
        ["Card.DoubleClickRenameTooltip"] = "Double-click to rename",
        ["Card.BringAllTooltip"] = "Bring all windows in folder to front (Shift+Enter)",
        ["Card.EditLaunchTooltip"] = "Edit / launch apps in folder",
        ["Card.CloseWindowTooltip"] = "Close window",
        ["Card.WindowsOpenSingular"] = "1 window open",
        ["Card.WindowsOpenPlural"] = "{0} windows open",

        // Drag ghost
        ["Drag.Default"] = "Reorder / Group",
        ["Drag.PinToRuleBar"] = "📌 Pin to rule bar",
        ["Drag.AddToFolderFmt"] = "+ Add to \"{0}\"",
        ["Drag.MoveRight"] = "Place right",
        ["Drag.MoveLeft"] = "Place left",
        ["Drag.CreateNewFolder"] = "+ Create new folder",
        ["Drag.MoveToHidden"] = "🔒 Move to Hidden",
        ["Drag.RestoreFromHidden"] = "🔓 Restore to normal Alt+Tab",

        // Chevron popup
        ["Chevron.AllButton"] = "All",
        ["Chevron.AllTooltip"] = "Toggle all apps for launch",
        ["Chevron.PinTooltip"] = "Pin to top rule bar",
        ["Chevron.UnpinTooltip"] = "Unpin from top bar (folder is kept)",
        ["Chevron.DeleteTooltip"] = "Delete folder",
        ["Chevron.Hint"] = "Click to choose which apps launch (blue border = launch):",
        ["Chevron.AddAppButton"] = "+ Add App",
        ["Chevron.LaunchSelectedFmt"] = "▶ Launch Selected ({0})",
        ["Chevron.RemoveRuleTooltip"] = "Remove from folder",
        ["Chevron.PickExeMenu"] = "Browse for .exe...",
        ["Chevron.OpenAppMenuFmt"] = "Open: {0}",
        ["Chevron.ExeDialogTitle"] = "Select an application to add to folder",
        ["Chevron.ExeDialogFilter"] = "Applications (*.exe)|*.exe|All files (*.*)|*.*",

        // Expanded folder popup
        ["Expand.BringAllButton"] = "⊞ Bring All to Front",
        ["Expand.EjectButton"] = "↗ Remove",
        ["Expand.EjectTooltip"] = "Remove this app from folder",
        ["Expand.FooterHint"] = "↑ / ↓: Navigate   •   Enter: Open   •   Shift+Enter: All   •   Esc: Jump Right",

        // Status & defaults
        ["Status.Open"] = "Open",
        ["Status.Closed"] = "Closed",
        ["Status.NoPath"] = "No path",
        ["Default.FolderPrefix"] = "Folder",
        ["Default.AppName"] = "App",

        // Settings / Appearance window
        ["Settings.WindowTitle"] = "FoldTab — Appearance & Settings",
        ["Settings.HeaderTitle"] = "Appearance & Settings",
        ["Settings.HeaderSubtitle"] = "Changes apply instantly and are saved automatically.",
        ["Settings.LanguageLabel"] = "Language",
        ["Settings.BackdropLabel"] = "Backdrop Style",
        ["Settings.BackdropAcrylic"] = "Acrylic (Blurred Glass)",
        ["Settings.BackdropMica"] = "Mica (Subtle Desktop)",
        ["Settings.BackdropTabbedMica"] = "Tabbed Mica",
        ["Settings.BackdropSolidDark"] = "Solid Dark",
        ["Settings.OpacityLabel"] = "Backdrop Tint Opacity",
        ["Settings.TintLabel"] = "Backdrop Tint Color",
        ["Settings.TintNeutral"] = "Neutral Charcoal (#202020)",
        ["Settings.TintDeepBlack"] = "Deep Black (#141414)",
        ["Settings.TintAnthracite"] = "Light Anthracite (#383838)",
        ["Settings.TintMidnightBlue"] = "Midnight Blue (#162033)",
        ["Settings.TintDeepPurple"] = "Deep Purple (#21182E)",
        ["Settings.AccentLabel"] = "Selection & Accent Color",
        ["Settings.AccentWinBlue"] = "Windows Ice Blue",
        ["Settings.AccentElectricBlue"] = "Electric Blue",
        ["Settings.AccentLavender"] = "Lavender Purple",
        ["Settings.AccentEmerald"] = "Emerald Green",
        ["Settings.AccentCoral"] = "Coral Pink",
        ["Settings.AccentAmber"] = "Amber Yellow",
        ["Settings.AccentHexTooltip"] = "Enter custom HEX color (e.g. #60CDFF)",
        ["Settings.CardScaleLabel"] = "Card Size",
        ["Settings.CornerRadiusLabel"] = "Corner Radius",
        ["Settings.LivePreviewsCheck"] = "Show live window previews (DWM)",
        ["Settings.ResetButton"] = "Reset Defaults",
        ["Settings.PreviewButton"] = "👁 Live Preview",
        ["Settings.CloseButton"] = "Close"
    };

    private static readonly Dictionary<string, string> Tr = new(StringComparer.Ordinal)
    {
        // Tray
        ["Tray.Tooltip"] = "FoldTab — Klasörlü Alt+Tab",
        ["Tray.OpenEditMode"] = "FoldTab'ı Aç (Düzenleme Modu)",
        ["Tray.Appearance"] = "Görünüş ve Ayarlar...",
        ["Tray.HookActive"] = "Alt+Tab Yakalama Aktif",
        ["Tray.LivePreviews"] = "Canlı Pencere Önizlemeleri (DWM)",
        ["Tray.StartWithWindows"] = "Windows Başlangıcında Çalıştır",
        ["Tray.Exit"] = "Çıkış",

        // Top Bar
        ["Pill.LaunchTooltip"] = "Workspace'i başlat (seçili uygulamaları aç)",
        ["Pill.SelectAppsTooltip"] = "Hangi uygulamaların açılacağını seç",
        ["Pill.HasOpenWindowsTooltip"] = "Bu klasörde açık pencere var",
        ["TopBar.NewFolderTooltip"] = "Yeni kurallı klasör oluştur",
        ["TopBar.DropToPinHint"] = "📌 Kurallı kısma oturtmak için buraya bırak",
        ["TopBar.EditModeBadge"] = "📌 Düzenleme Modu",
        ["TopBar.EditModeTooltip"] = "Düzenleme kilidi açık — Alt tuşunu bıraksanız da kapanmaz. Kapatmak için tıklayın.",
        ["TopBar.EnterEditModeTooltip"] = "Düzenleme Moduna geç (Alt+N ile Gizli alanı aç)",

        // Hidden view
        ["Hidden.BannerTitleFmt"] = "🔒 Gizli Pencereler ({0})",
        ["Hidden.BackToNormalButton"] = "← Normal Görünüm (Alt+N)",
        ["Hidden.DropToHideHint"] = "🔒 Gizliye taşımak için buraya bırak",
        ["Hidden.DropToUnhideHint"] = "🔓 Normal Alt+Tab'a geri almak için buraya bırak",
        ["Hidden.UnhideTooltip"] = "Normal Alt+Tab'a geri al",
        ["Hidden.EmptyTitle"] = "Gizlenmiş pencere yok",
        ["Hidden.EmptySubtitle"] = "Normal Alt+Tab ekranında bir pencereyi sürükleyip Gizle alanına bırakabilirsin.",

        // Switcher hints & cards
        ["Switcher.BottomHint"] = "Sürükle: Sırala   •   Orta: Klasör Oluştur   •   Alt+N: Gizli   •   Shift+Enter: Tümü   •   Esc: Kapat",
        ["Card.DoubleClickRenameTooltip"] = "Adı değiştirmek için çift tıklayın",
        ["Card.BringAllTooltip"] = "Klasördeki tüm pencereleri birlikte öne getir (Shift+Enter)",
        ["Card.EditLaunchTooltip"] = "Klasördeki uygulamaları düzenle / başlat",
        ["Card.CloseWindowTooltip"] = "Pencereyi kapat",
        ["Card.WindowsOpenSingular"] = "1 pencere açık",
        ["Card.WindowsOpenPlural"] = "{0} pencere açık",

        // Drag ghost
        ["Drag.Default"] = "Sırala / Klasörle",
        ["Drag.PinToRuleBar"] = "📌 Kurallı klasörlere oturt",
        ["Drag.AddToFolderFmt"] = "+ \"{0}\" klasörüne ekle",
        ["Drag.MoveRight"] = "Sağına sırala",
        ["Drag.MoveLeft"] = "Soluna sırala",
        ["Drag.CreateNewFolder"] = "+ Yeni klasör oluştur",
        ["Drag.MoveToHidden"] = "🔒 Gizliye taşı",
        ["Drag.RestoreFromHidden"] = "🔓 Normal Alt+Tab'a geri al",

        // Chevron popup
        ["Chevron.AllButton"] = "Tümü",
        ["Chevron.AllTooltip"] = "Tüm uygulamaları açılacak olarak işaretle / kaldır",
        ["Chevron.PinTooltip"] = "Üst kurallı çubuğa sabitle",
        ["Chevron.UnpinTooltip"] = "Üst kurallı çubuktan kaldır (klasör korunur)",
        ["Chevron.DeleteTooltip"] = "Klasörü sil",
        ["Chevron.Hint"] = "Tıklayarak açılacak uygulamaları seç (mavi çerçeve = açılır):",
        ["Chevron.AddAppButton"] = "+ Uygulama Ekle",
        ["Chevron.LaunchSelectedFmt"] = "▶ Seçilenleri Aç ({0})",
        ["Chevron.RemoveRuleTooltip"] = "Klasörden kaldır",
        ["Chevron.PickExeMenu"] = "Bilgisayardan .exe seç...",
        ["Chevron.OpenAppMenuFmt"] = "Açık: {0}",
        ["Chevron.ExeDialogTitle"] = "Klasöre eklenecek uygulamayı seç",
        ["Chevron.ExeDialogFilter"] = "Uygulamalar (*.exe)|*.exe|Tüm dosyalar (*.*)|*.*",

        // Expanded folder popup
        ["Expand.BringAllButton"] = "⊞ Tümünü Öne Getir",
        ["Expand.EjectButton"] = "↗ Çıkar",
        ["Expand.EjectTooltip"] = "Bu uygulamayı klasörden çıkar",
        ["Expand.FooterHint"] = "↑ / ↓: Gez   •   Enter: Aç   •   Shift+Enter: Tümü   •   Esc: Sağdaki Karta Geç",

        // Status & defaults
        ["Status.Open"] = "Açık",
        ["Status.Closed"] = "Kapalı",
        ["Status.NoPath"] = "Yol yok",
        ["Default.FolderPrefix"] = "Klasör",
        ["Default.AppName"] = "Uygulama",

        // Settings / Appearance window
        ["Settings.WindowTitle"] = "FoldTab — Görünüş ve Ayarlar",
        ["Settings.HeaderTitle"] = "Görünüş ve Ayarlar",
        ["Settings.HeaderSubtitle"] = "Değişiklikler anlık uygulanır ve otomatik kaydedilir.",
        ["Settings.LanguageLabel"] = "Dil / Language",
        ["Settings.BackdropLabel"] = "Arka Plan Stili",
        ["Settings.BackdropAcrylic"] = "Acrylic (Bulanık Cam)",
        ["Settings.BackdropMica"] = "Mica (Yumuşak Masaüstü)",
        ["Settings.BackdropTabbedMica"] = "Tabbed Mica",
        ["Settings.BackdropSolidDark"] = "Düz Koyu",
        ["Settings.OpacityLabel"] = "Arka Plan Koyuluğu (Şeffaflık)",
        ["Settings.TintLabel"] = "Arka Plan Renk Tonu",
        ["Settings.TintNeutral"] = "Nötr Füme (#202020)",
        ["Settings.TintDeepBlack"] = "Derin Siyah (#141414)",
        ["Settings.TintAnthracite"] = "Açık Antrasit (#383838)",
        ["Settings.TintMidnightBlue"] = "Gece Laciverti (#162033)",
        ["Settings.TintDeepPurple"] = "Koyu Mor (#21182E)",
        ["Settings.AccentLabel"] = "Seçim ve Vurgu Rengi",
        ["Settings.AccentWinBlue"] = "Windows Buz Mavisi",
        ["Settings.AccentElectricBlue"] = "Elektrik Mavisi",
        ["Settings.AccentLavender"] = "Lavanta Moru",
        ["Settings.AccentEmerald"] = "Zümrüt Yeşili",
        ["Settings.AccentCoral"] = "Mercan Pembesi",
        ["Settings.AccentAmber"] = "Kehribar Sarısı",
        ["Settings.AccentHexTooltip"] = "Özel HEX renk kodu girin (örn. #60CDFF)",
        ["Settings.CardScaleLabel"] = "Kart Boyutu",
        ["Settings.CornerRadiusLabel"] = "Köşe Yuvarlaklığı",
        ["Settings.LivePreviewsCheck"] = "Canlı pencere önizlemelerini göster (DWM)",
        ["Settings.ResetButton"] = "Varsayılana Sıfırla",
        ["Settings.PreviewButton"] = "👁 Canlı Önizle",
        ["Settings.CloseButton"] = "Kapat"
    };

    public string FormatPercent(int value) => IsTurkish ? $"%{value}" : $"{value}%";

    public string Get(string key)
    {
        var dict = IsTurkish ? Tr : En;
        if (dict.TryGetValue(key, out string? value))
            return value;
        if (En.TryGetValue(key, out string? fallback))
            return fallback;
        return key;
    }

    public string Format(string key, params object[] args)
        => string.Format(Get(key), args);

    public static string NormalizeLanguageCode(string? languageCode)
    {
        if (!string.IsNullOrWhiteSpace(languageCode) &&
            languageCode.Trim().StartsWith("tr", StringComparison.OrdinalIgnoreCase))
            return "tr";
        return "en";
    }

    public void SetLanguage(string? languageCode)
    {
        string normalized = NormalizeLanguageCode(languageCode);
        if (string.Equals(_currentLanguage, normalized, StringComparison.Ordinal))
            return;

        _currentLanguage = normalized;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLanguage)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsTurkish)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        LanguageChanged?.Invoke();
    }
}
