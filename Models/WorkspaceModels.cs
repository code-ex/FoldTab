using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using FoldTab.Services;

namespace FoldTab.Models;

public sealed class AppRuleItem
{
    public string AppKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string ExecutablePath { get; set; } = string.Empty;
    public string? Arguments { get; set; }
    public bool LaunchEnabled { get; set; } = true;
}

public sealed class FolderConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Folder 1";
    public List<AppRuleItem> Rules { get; set; } = [];
    public bool IsPinned { get; set; } = true;
}

public enum BackdropStyle
{
    Acrylic = 0,
    Mica = 1,
    TabbedMica = 2,
    SolidDark = 3
}

public sealed class AppearanceSettings
{
    public BackdropStyle Backdrop { get; set; } = BackdropStyle.Acrylic;
    public double PanelTintOpacity { get; set; } = 0.12;
    public string PanelTintHex { get; set; } = "#202020";
    public string AccentHex { get; set; } = "#60CDFF";
    public double CardScale { get; set; } = 1.0;
    public double CardCornerRadius { get; set; } = 8.0;
}

public sealed class FoldTabConfig
{
    public string Language { get; set; } = "en";
    public bool HookEnabled { get; set; } = true;
    public bool LivePreviewsEnabled { get; set; } = true;
    public AppearanceSettings Appearance { get; set; } = new();
    public List<FolderConfig> Folders { get; set; } = [];
    public List<string> CustomOrder { get; set; } = [];
    public List<string> HiddenAppKeys { get; set; } = [];
}

public sealed class OpenWindowInfo
{
    public IntPtr Handle { get; init; }
    public string Title { get; init; } = string.Empty;
    public string ProcessName { get; init; } = string.Empty;
    public string ExecutablePath { get; init; } = string.Empty;
    public string AppKey { get; init; } = string.Empty;
    public bool IsMinimized { get; init; }
    public ImageSource? Icon { get; init; }
    public string DisplayName => string.IsNullOrWhiteSpace(ProcessName) ? Title : ProcessName;
}

public enum SwitcherItemKind
{
    Window,
    Folder
}

public abstract class NotifyObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}

public sealed class FolderMiniPreviewItem
{
    public OpenWindowInfo Window { get; init; } = null!;
    public string Title => Window.Title;
    public ImageSource? Icon => Window.Icon;
    public bool IsOverflowBadge { get; init; }
    public string OverflowText { get; init; } = string.Empty;
}

public sealed class SwitcherCardItem : NotifyObject
{
    private bool _isSelected;
    private bool _isMergeTarget;
    private bool _insertBeforeIndicator;
    private bool _insertAfterIndicator;
    private bool _isRenaming;
    private string _name = string.Empty;

    public SwitcherItemKind Kind { get; init; }
    public string OrderKey { get; init; } = string.Empty;
    public OpenWindowInfo? Window { get; init; }
    public FolderConfig? Folder { get; init; }
    public List<OpenWindowInfo> OpenWindows { get; init; } = [];

    public bool IsFolder => Kind == SwitcherItemKind.Folder;
    public bool IsSingleWindow => Kind == SwitcherItemKind.Window;
    public bool IsHiddenCard { get; init; }

    public string Name
    {
        get => _name;
        set => SetField(ref _name, value);
    }

    public string Subtitle => IsFolder
        ? (OpenWindows.Count == 1
            ? LocalizationService.Instance.Get("Card.WindowsOpenSingular")
            : LocalizationService.Instance.Format("Card.WindowsOpenPlural", OpenWindows.Count))
        : (Window?.DisplayName ?? string.Empty);

    public IntPtr PreviewHandle => Window?.Handle ?? IntPtr.Zero;
    public ImageSource? Icon => Window?.Icon ?? OpenWindows.FirstOrDefault()?.Icon;
    public bool IsMinimized => Window?.IsMinimized ?? false;
    public int OpenCount => OpenWindows.Count;

    public List<FolderMiniPreviewItem> MiniPreviews
    {
        get
        {
            if (!IsFolder) return [];
            var result = new List<FolderMiniPreviewItem>(4);
            if (OpenWindows.Count <= 4)
            {
                foreach (var w in OpenWindows)
                    result.Add(new FolderMiniPreviewItem { Window = w });
            }
            else
            {
                for (int i = 0; i < 3; i++)
                    result.Add(new FolderMiniPreviewItem { Window = OpenWindows[i] });
                result.Add(new FolderMiniPreviewItem
                {
                    Window = OpenWindows[3],
                    IsOverflowBadge = true,
                    OverflowText = $"+{OpenWindows.Count - 3}"
                });
            }
            return result;
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    public bool IsMergeTarget
    {
        get => _isMergeTarget;
        set => SetField(ref _isMergeTarget, value);
    }

    public bool InsertBeforeIndicator
    {
        get => _insertBeforeIndicator;
        set => SetField(ref _insertBeforeIndicator, value);
    }

    public bool InsertAfterIndicator
    {
        get => _insertAfterIndicator;
        set => SetField(ref _insertAfterIndicator, value);
    }

    public bool IsRenaming
    {
        get => _isRenaming;
        set => SetField(ref _isRenaming, value);
    }
}

public sealed class FolderPillItem : NotifyObject
{
    private bool _isDropTarget;
    private bool _hasOpenWindows;
    private int _enabledCount;
    private int _totalRulesCount;
    private string _name = string.Empty;

    public FolderConfig Config { get; init; } = null!;
    public string FolderId => Config.Id;

    public bool HasOpenWindows
    {
        get => _hasOpenWindows;
        set => SetField(ref _hasOpenWindows, value);
    }

    public string Name
    {
        get => _name;
        set => SetField(ref _name, value);
    }

    public int EnabledCount
    {
        get => _enabledCount;
        set
        {
            if (SetField(ref _enabledCount, value))
                OnPropertyChanged(nameof(BadgeText));
        }
    }

    public int TotalRulesCount
    {
        get => _totalRulesCount;
        set
        {
            if (SetField(ref _totalRulesCount, value))
                OnPropertyChanged(nameof(BadgeText));
        }
    }

    public string BadgeText => TotalRulesCount == 0 ? "0" : $"{EnabledCount}/{TotalRulesCount}";

    public bool IsDropTarget
    {
        get => _isDropTarget;
        set => SetField(ref _isDropTarget, value);
    }
}

public sealed class PopoverAppTileItem : NotifyObject
{
    private bool _launchEnabled;

    public AppRuleItem Rule { get; init; } = null!;
    public string AppKey => Rule.AppKey;
    public string DisplayName => Rule.DisplayName;
    public string ExecutablePath => Rule.ExecutablePath;
    public bool IsRunning { get; init; }
    public ImageSource? Icon { get; init; }

    public bool LaunchEnabled
    {
        get => _launchEnabled;
        set => SetField(ref _launchEnabled, value);
    }

    public string StatusText => IsRunning
        ? LocalizationService.Instance.Get("Status.Open")
        : (string.IsNullOrWhiteSpace(ExecutablePath)
            ? LocalizationService.Instance.Get("Status.NoPath")
            : LocalizationService.Instance.Get("Status.Closed"));
}

public sealed class ExpandedFolderWindowItem : NotifyObject
{
    private bool _isSelected;

    public OpenWindowInfo Window { get; init; } = null!;
    public string Title => Window.Title;
    public string DisplayName => Window.DisplayName;
    public ImageSource? Icon => Window.Icon;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }
}

public sealed class SwitcherSnapshot
{
    public List<FolderPillItem> TopFolderPills { get; init; } = [];
    public List<SwitcherCardItem> MainCards { get; init; } = [];
}

public sealed class WorkspaceLaunchPlan
{
    public List<IntPtr> AlreadyOpenHandles { get; init; } = [];
    public List<AppRuleItem> AppsToStart { get; init; } = [];
}
