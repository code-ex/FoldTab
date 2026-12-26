using System.IO;
using FoldTab.Models;

namespace FoldTab.Services;

public sealed class SwitcherStateService
{
    private readonly StorageService _storage;
    public FoldTabConfig Config { get; }

    public SwitcherStateService(StorageService storage, FoldTabConfig? initialConfig = null)
    {
        _storage = storage;
        Config = initialConfig ?? storage.Load();
        Config.Language = LocalizationService.NormalizeLanguageCode(Config.Language);
        LocalizationService.Instance.SetLanguage(Config.Language);
    }

    public static string FolderOrderKey(string folderId) => $"folder:{folderId}";
    public static string AppOrderKey(string appKey) => $"app:{appKey}";

    public static (int FolderIndex, int ForegroundWindowIndex)? FindActiveFolderForForegroundWindow(
        IReadOnlyList<SwitcherCardItem> mainCards,
        IntPtr foregroundHwnd)
    {
        if (foregroundHwnd == IntPtr.Zero)
            return null;

        for (int i = 0; i < mainCards.Count; i++)
        {
            var card = mainCards[i];
            if (!card.IsFolder || card.OpenWindows.Count < 2)
                continue;

            int winIdx = card.OpenWindows.FindIndex(w => w.Handle == foregroundHwnd);
            if (winIdx >= 0)
                return (i, winIdx);
        }

        return null;
    }

    public static int ComputeNextCardIndexAfterFolderEscape(int folderIndex, int mainCardsCount)
    {
        if (mainCardsCount <= 0)
            return -1;
        if (mainCardsCount == 1)
            return 0;
        if (folderIndex < 0)
            return 0;

        return (folderIndex + 1) % mainCardsCount;
    }

    public SwitcherSnapshot BuildSnapshot(IReadOnlyList<OpenWindowInfo> openWindows)
    {
        var folderWindowsMap = new Dictionary<string, List<OpenWindowInfo>>(StringComparer.Ordinal);
        foreach (var folder in Config.Folders)
            folderWindowsMap[folder.Id] = [];

        var unmatchedWindows = new List<OpenWindowInfo>();

        // Preserve Windows MRU order while matching open windows to their first matching folder rule
        foreach (var win in openWindows)
        {
            FolderConfig? matched = Config.Folders.FirstOrDefault(f =>
                f.Rules.Any(r => string.Equals(r.AppKey, win.AppKey, StringComparison.OrdinalIgnoreCase)));

            if (matched is not null)
                folderWindowsMap[matched.Id].Add(win);
            else
                unmatchedWindows.Add(win);
        }

        var topFolderPills = new List<FolderPillItem>();
        var mainCards = new List<SwitcherCardItem>();

        foreach (var folder in Config.Folders)
        {
            var matchedWindows = folderWindowsMap[folder.Id];
            if (folder.IsPinned)
            {
                topFolderPills.Add(new FolderPillItem
                {
                    Config = folder,
                    Name = folder.Name,
                    HasOpenWindows = matchedWindows.Count > 0,
                    EnabledCount = folder.Rules.Count(r => r.LaunchEnabled),
                    TotalRulesCount = folder.Rules.Count
                });
            }

            if (matchedWindows.Count > 0)
            {
                mainCards.Add(new SwitcherCardItem
                {
                    Kind = SwitcherItemKind.Folder,
                    OrderKey = FolderOrderKey(folder.Id),
                    Folder = folder,
                    Name = folder.Name,
                    OpenWindows = matchedWindows
                });
            }
        }

        foreach (var win in unmatchedWindows)
        {
            mainCards.Add(new SwitcherCardItem
            {
                Kind = SwitcherItemKind.Window,
                OrderKey = AppOrderKey(win.AppKey),
                Window = win,
                Name = win.Title,
                OpenWindows = [win]
            });
        }

        // Apply saved custom ordering: ordered items appear first in exact saved order,
        // newly seen items follow in their natural Windows MRU order.
        var orderIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < Config.CustomOrder.Count; i++)
            orderIndex.TryAdd(Config.CustomOrder[i], i);

        var ordered = mainCards
            .Select((card, originalIndex) => (card, originalIndex))
            .OrderBy(x => orderIndex.TryGetValue(x.card.OrderKey, out int idx) ? 0 : 1)
            .ThenBy(x => orderIndex.TryGetValue(x.card.OrderKey, out int idx) ? idx : x.originalIndex)
            .ThenBy(x => x.originalIndex)
            .Select(x => x.card)
            .ToList();

        return new SwitcherSnapshot
        {
            TopFolderPills = topFolderPills,
            MainCards = ordered
        };
    }

    public FolderConfig CreateEmptyFolder(string? name = null)
    {
        var folder = new FolderConfig
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = string.IsNullOrWhiteSpace(name) ? GenerateNextFolderName() : name.Trim(),
            Rules = [],
            IsPinned = true
        };

        Config.Folders.Add(folder);
        Persist();
        return folder;
    }

    public FolderConfig MergeWindowsIntoNewFolder(
        OpenWindowInfo dragged,
        OpenWindowInfo target,
        IReadOnlyList<string> currentVisibleOrderKeys)
    {
        SyncOrderWithVisible(currentVisibleOrderKeys);

        var folder = new FolderConfig
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = GenerateNextFolderName(),
            IsPinned = false,
            Rules = []
        };

        AddRuleIfMissing(folder, CreateRuleFromWindow(target));
        AddRuleIfMissing(folder, CreateRuleFromWindow(dragged));

        Config.Folders.Add(folder);

        string targetKey = AppOrderKey(target.AppKey);
        string draggedKey = AppOrderKey(dragged.AppKey);
        string newFolderKey = FolderOrderKey(folder.Id);

        int targetIdx = Config.CustomOrder.FindIndex(k => string.Equals(k, targetKey, StringComparison.OrdinalIgnoreCase));
        if (targetIdx >= 0)
            Config.CustomOrder[targetIdx] = newFolderKey;
        else
            Config.CustomOrder.Add(newFolderKey);

        Config.CustomOrder.RemoveAll(k =>
            string.Equals(k, draggedKey, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(k, targetKey, StringComparison.OrdinalIgnoreCase));

        Persist();
        return folder;
    }

    public void AddWindowToFolder(OpenWindowInfo window, string folderId)
    {
        var folder = Config.Folders.FirstOrDefault(f => f.Id == folderId);
        if (folder is null)
            return;

        // Ensure an app belongs to at most one folder so rule matching is deterministic
        foreach (var other in Config.Folders)
        {
            if (other.Id != folderId)
                other.Rules.RemoveAll(r => string.Equals(r.AppKey, window.AppKey, StringComparison.OrdinalIgnoreCase));
        }

        AddRuleIfMissing(folder, CreateRuleFromWindow(window));

        Config.CustomOrder.RemoveAll(k => string.Equals(k, AppOrderKey(window.AppKey), StringComparison.OrdinalIgnoreCase));
        string fKey = FolderOrderKey(folder.Id);
        if (!Config.CustomOrder.Any(k => string.Equals(k, fKey, StringComparison.OrdinalIgnoreCase)))
            Config.CustomOrder.Add(fKey);

        Persist();
    }

    public void AddExecutableRuleToFolder(string folderId, string exePath, string? displayName = null)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return;

        var folder = Config.Folders.FirstOrDefault(f => f.Id == folderId);
        if (folder is null)
            return;

        string normalizedKey = exePath.Trim().ToLowerInvariant();
        string name = string.IsNullOrWhiteSpace(displayName)
            ? Path.GetFileNameWithoutExtension(exePath)
            : displayName.Trim();

        foreach (var other in Config.Folders)
        {
            if (other.Id != folderId)
                other.Rules.RemoveAll(r => string.Equals(r.AppKey, normalizedKey, StringComparison.OrdinalIgnoreCase));
        }

        AddRuleIfMissing(folder, new AppRuleItem
        {
            AppKey = normalizedKey,
            DisplayName = string.IsNullOrWhiteSpace(name) ? LocalizationService.Instance.Get("Default.AppName") : name,
            ExecutablePath = exePath.Trim(),
            LaunchEnabled = true
        });

        Config.CustomOrder.RemoveAll(k => string.Equals(k, AppOrderKey(normalizedKey), StringComparison.OrdinalIgnoreCase));
        Persist();
    }

    public void RemoveRuleFromFolder(string folderId, string appKey)
    {
        var folder = Config.Folders.FirstOrDefault(f => f.Id == folderId);
        if (folder is null)
            return;

        folder.Rules.RemoveAll(r => string.Equals(r.AppKey, appKey, StringComparison.OrdinalIgnoreCase));
        Persist();
    }

    public void RenameFolder(string folderId, string newName)
    {
        var folder = Config.Folders.FirstOrDefault(f => f.Id == folderId);
        if (folder is null)
            return;

        string trimmed = newName.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return;

        folder.Name = trimmed;
        Persist();
    }

    public void PinFolderToRuleBar(string folderId, bool isPinned = true)
    {
        var folder = Config.Folders.FirstOrDefault(f => f.Id == folderId);
        if (folder is null)
            return;

        folder.IsPinned = isPinned;
        Persist();
    }

    public void DeleteFolder(string folderId)
    {
        Config.Folders.RemoveAll(f => f.Id == folderId);
        Config.CustomOrder.RemoveAll(k => string.Equals(k, FolderOrderKey(folderId), StringComparison.OrdinalIgnoreCase));
        Persist();
    }

    public bool ToggleAppLaunchEnabled(string folderId, string appKey)
    {
        var folder = Config.Folders.FirstOrDefault(f => f.Id == folderId);
        var rule = folder?.Rules.FirstOrDefault(r => string.Equals(r.AppKey, appKey, StringComparison.OrdinalIgnoreCase));
        if (rule is null)
            return false;

        rule.LaunchEnabled = !rule.LaunchEnabled;
        Persist();
        return rule.LaunchEnabled;
    }

    public void SetAllAppsLaunchEnabled(string folderId, bool enabled)
    {
        var folder = Config.Folders.FirstOrDefault(f => f.Id == folderId);
        if (folder is null)
            return;

        foreach (var rule in folder.Rules)
            rule.LaunchEnabled = enabled;

        Persist();
    }

    public void ReorderMainCards(
        string draggedOrderKey,
        string targetOrderKey,
        bool insertAfter,
        IReadOnlyList<string> currentVisibleOrderKeys)
    {
        if (string.Equals(draggedOrderKey, targetOrderKey, StringComparison.OrdinalIgnoreCase))
            return;

        SyncOrderWithVisible(currentVisibleOrderKeys);

        int draggedIndex = Config.CustomOrder.FindIndex(k => string.Equals(k, draggedOrderKey, StringComparison.OrdinalIgnoreCase));
        int targetIndex = Config.CustomOrder.FindIndex(k => string.Equals(k, targetOrderKey, StringComparison.OrdinalIgnoreCase));
        if (draggedIndex < 0 || targetIndex < 0)
            return;

        string draggedKey = Config.CustomOrder[draggedIndex];
        Config.CustomOrder.RemoveAt(draggedIndex);

        int newTargetIndex = Config.CustomOrder.FindIndex(k => string.Equals(k, targetOrderKey, StringComparison.OrdinalIgnoreCase));
        int insertIndex = insertAfter ? newTargetIndex + 1 : newTargetIndex;
        insertIndex = Math.Clamp(insertIndex, 0, Config.CustomOrder.Count);

        Config.CustomOrder.Insert(insertIndex, draggedKey);
        Persist();
    }

    public WorkspaceLaunchPlan BuildLaunchPlan(string folderId, IReadOnlyList<OpenWindowInfo> openWindows)
    {
        var folder = Config.Folders.FirstOrDefault(f => f.Id == folderId);
        if (folder is null)
            return new WorkspaceLaunchPlan();

        var enabledRules = folder.Rules.Where(r => r.LaunchEnabled).ToList();
        var openMatches = new List<IntPtr>();
        var appsToStart = new List<AppRuleItem>();

        foreach (var rule in enabledRules)
        {
            var matchingOpen = openWindows
                .Where(w => string.Equals(w.AppKey, rule.AppKey, StringComparison.OrdinalIgnoreCase))
                .Select(w => w.Handle)
                .ToList();

            if (matchingOpen.Count > 0)
            {
                openMatches.AddRange(matchingOpen);
            }
            else if (!string.IsNullOrWhiteSpace(rule.ExecutablePath))
            {
                appsToStart.Add(rule);
            }
        }

        return new WorkspaceLaunchPlan
        {
            AlreadyOpenHandles = openMatches.Distinct().ToList(),
            AppsToStart = appsToStart
        };
    }

    public void SetHookEnabled(bool enabled)
    {
        Config.HookEnabled = enabled;
        Persist();
    }

    public void SetLanguage(string language)
    {
        string normalized = LocalizationService.NormalizeLanguageCode(language);
        Config.Language = normalized;
        LocalizationService.Instance.SetLanguage(normalized);
        Persist();
    }

    public void SetLivePreviewsEnabled(bool enabled)
    {
        Config.LivePreviewsEnabled = enabled;
        Persist();
    }

    public void UpdateAppearance(AppearanceSettings settings)
    {
        Config.Appearance = new AppearanceSettings
        {
            Backdrop = Enum.IsDefined(typeof(BackdropStyle), settings.Backdrop) ? settings.Backdrop : BackdropStyle.Acrylic,
            PanelTintOpacity = Math.Clamp(settings.PanelTintOpacity, 0.0, 0.90),
            PanelTintHex = string.IsNullOrWhiteSpace(settings.PanelTintHex) ? "#202020" : settings.PanelTintHex.Trim(),
            AccentHex = string.IsNullOrWhiteSpace(settings.AccentHex) ? "#60CDFF" : settings.AccentHex.Trim(),
            CardScale = Math.Clamp(settings.CardScale, 0.80, 1.20),
            CardCornerRadius = Math.Clamp(settings.CardCornerRadius, 4.0, 18.0)
        };
        Persist();
    }

    public AppearanceSettings ResetAppearance()
    {
        Config.Appearance = new AppearanceSettings();
        Persist();
        return Config.Appearance;
    }

    public void Persist() => _storage.Save(Config);

    private void SyncOrderWithVisible(IReadOnlyList<string> currentVisibleOrderKeys)
    {
        // Keep any existing sleeping folder keys intact while placing all currently visible
        // cards in their exact current visual order (deduplicating app keys for multi-window apps).
        var visibleUnique = currentVisibleOrderKeys
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var visibleSet = new HashSet<string>(visibleUnique, StringComparer.OrdinalIgnoreCase);
        var sleepingFolderKeys = Config.CustomOrder
            .Where(k => k.StartsWith("folder:", StringComparison.OrdinalIgnoreCase) && !visibleSet.Contains(k))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        Config.CustomOrder.Clear();
        Config.CustomOrder.AddRange(visibleUnique);
        Config.CustomOrder.AddRange(sleepingFolderKeys);
    }

    private string GenerateNextFolderName()
    {
        string prefix = LocalizationService.Instance.Get("Default.FolderPrefix");
        int n = 1;
        while (Config.Folders.Any(f => string.Equals(f.Name, $"{prefix} {n}", StringComparison.OrdinalIgnoreCase)))
            n++;
        return $"{prefix} {n}";
    }

    private static AppRuleItem CreateRuleFromWindow(OpenWindowInfo window) => new()
    {
        AppKey = window.AppKey,
        DisplayName = string.IsNullOrWhiteSpace(window.ProcessName) ? window.Title : window.ProcessName,
        ExecutablePath = window.ExecutablePath,
        LaunchEnabled = true
    };

    private static void AddRuleIfMissing(FolderConfig folder, AppRuleItem rule)
    {
        if (folder.Rules.Any(r => string.Equals(r.AppKey, rule.AppKey, StringComparison.OrdinalIgnoreCase)))
            return;
        folder.Rules.Add(rule);
    }
}
