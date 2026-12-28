using System.IO;
using FoldTab.Models;

namespace FoldTab.Services;

public sealed class SwitcherStateService
{
    private readonly StorageService _storage;
    // Session-only per-HWND overrides so individual windows of multi-window apps (e.g. Opera, Chrome)
    // can be moved, ejected, or grouped independently without affecting sibling windows.
    // Non-null value = assigned folderId; null value = explicitly standalone.
    private readonly Dictionary<IntPtr, string?> _windowFolderOverrides = [];
    private readonly HashSet<IntPtr> _hiddenWindowHandles = [];
    private readonly HashSet<IntPtr> _unhiddenWindowHandles = [];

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
    public static string WindowOrderKey(IntPtr handle) => $"win:{handle.ToInt64()}";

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

    public string? GetFolderIdForWindow(OpenWindowInfo window)
    {
        if (_windowFolderOverrides.TryGetValue(window.Handle, out string? overrideFolderId))
        {
            if (overrideFolderId is null)
                return null;
            if (Config.Folders.Any(f => f.Id == overrideFolderId))
                return overrideFolderId;

            _windowFolderOverrides.Remove(window.Handle);
        }

        return Config.Folders.FirstOrDefault(f =>
            f.Rules.Any(r => string.Equals(r.AppKey, window.AppKey, StringComparison.OrdinalIgnoreCase)))?.Id;
    }

    public bool IsWindowHidden(OpenWindowInfo window)
    {
        if (_unhiddenWindowHandles.Contains(window.Handle))
            return false;
        if (_hiddenWindowHandles.Contains(window.Handle))
            return true;
        return Config.HiddenAppKeys.Any(k => string.Equals(k, window.AppKey, StringComparison.OrdinalIgnoreCase));
    }

    public void HideWindow(OpenWindowInfo window, IReadOnlyList<OpenWindowInfo>? allOpenWindows = null)
    {
        _unhiddenWindowHandles.Remove(window.Handle);

        bool hasVisibleSiblings = allOpenWindows is not null &&
            allOpenWindows.Any(w =>
                w.Handle != window.Handle &&
                string.Equals(w.AppKey, window.AppKey, StringComparison.OrdinalIgnoreCase) &&
                !IsWindowHidden(w));

        _hiddenWindowHandles.Add(window.Handle);

        if (!hasVisibleSiblings &&
            !Config.HiddenAppKeys.Any(k => string.Equals(k, window.AppKey, StringComparison.OrdinalIgnoreCase)))
        {
            Config.HiddenAppKeys.Add(window.AppKey);
        }

        Persist();
    }

    public void UnhideWindow(OpenWindowInfo window, IReadOnlyList<OpenWindowInfo>? allOpenWindows = null)
    {
        _hiddenWindowHandles.Remove(window.Handle);

        bool hasOtherHiddenSiblings = allOpenWindows is not null &&
            allOpenWindows.Any(w =>
                w.Handle != window.Handle &&
                string.Equals(w.AppKey, window.AppKey, StringComparison.OrdinalIgnoreCase) &&
                IsWindowHidden(w));

        if (!hasOtherHiddenSiblings)
        {
            Config.HiddenAppKeys.RemoveAll(k => string.Equals(k, window.AppKey, StringComparison.OrdinalIgnoreCase));
            _unhiddenWindowHandles.Remove(window.Handle);
        }
        else
        {
            _unhiddenWindowHandles.Add(window.Handle);
        }

        Persist();
    }

    public List<SwitcherCardItem> BuildHiddenSnapshot(IReadOnlyList<OpenWindowInfo> openWindows)
    {
        return openWindows
            .Where(IsWindowHidden)
            .Select(win => new SwitcherCardItem
            {
                Kind = SwitcherItemKind.Window,
                IsHiddenCard = true,
                OrderKey = WindowOrderKey(win.Handle),
                Window = win,
                Name = win.Title,
                OpenWindows = [win]
            })
            .ToList();
    }

    public SwitcherSnapshot BuildSnapshot(IReadOnlyList<OpenWindowInfo> openWindows)
    {
        var visibleWindows = openWindows.Where(w => !IsWindowHidden(w)).ToList();

        var folderWindowsMap = new Dictionary<string, List<OpenWindowInfo>>(StringComparer.Ordinal);
        foreach (var folder in Config.Folders)
            folderWindowsMap[folder.Id] = [];

        var unmatchedWindows = new List<OpenWindowInfo>();

        // Preserve Windows MRU order while matching open windows using per-HWND overrides first, then folder rules
        foreach (var win in visibleWindows)
        {
            string? matchedFolderId = GetFolderIdForWindow(win);
            if (matchedFolderId is not null && folderWindowsMap.TryGetValue(matchedFolderId, out var bucket))
                bucket.Add(win);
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

        var standaloneCountByApp = unmatchedWindows
            .GroupBy(w => w.AppKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        foreach (var win in unmatchedWindows)
        {
            string winKey = WindowOrderKey(win.Handle);
            bool usePerWindowKey = standaloneCountByApp[win.AppKey] > 1
                                   || Config.CustomOrder.Any(k => string.Equals(k, winKey, StringComparison.OrdinalIgnoreCase));

            mainCards.Add(new SwitcherCardItem
            {
                Kind = SwitcherItemKind.Window,
                OrderKey = usePerWindowKey ? winKey : AppOrderKey(win.AppKey),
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

        int ResolveSortIndex(SwitcherCardItem card)
        {
            if (orderIndex.TryGetValue(card.OrderKey, out int idx))
                return idx;
            if (card.IsSingleWindow && card.Window is not null &&
                orderIndex.TryGetValue(AppOrderKey(card.Window.AppKey), out int appIdx))
                return appIdx;
            return -1;
        }

        var ordered = mainCards
            .Select((card, originalIndex) => (card, originalIndex, sortIdx: ResolveSortIndex(card)))
            .OrderBy(x => x.sortIdx >= 0 ? 0 : 1)
            .ThenBy(x => x.sortIdx >= 0 ? x.sortIdx : x.originalIndex)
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
        IReadOnlyList<string> currentVisibleOrderKeys,
        IReadOnlyList<OpenWindowInfo>? allOpenWindows = null)
    {
        SyncOrderWithVisible(currentVisibleOrderKeys);

        // Lock sibling windows' current folder/standalone locations before mutating rules
        SnapshotSiblingOverrides(target.AppKey, target.Handle, dragged.Handle, allOpenWindows);
        SnapshotSiblingOverrides(dragged.AppKey, dragged.Handle, target.Handle, allOpenWindows);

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

        _windowFolderOverrides[target.Handle] = folder.Id;
        _windowFolderOverrides[dragged.Handle] = folder.Id;

        string targetWinKey = WindowOrderKey(target.Handle);
        string draggedWinKey = WindowOrderKey(dragged.Handle);
        string targetAppKey = AppOrderKey(target.AppKey);
        string draggedAppKey = AppOrderKey(dragged.AppKey);
        string newFolderKey = FolderOrderKey(folder.Id);

        int targetIdx = Config.CustomOrder.FindIndex(k =>
            string.Equals(k, targetWinKey, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(k, targetAppKey, StringComparison.OrdinalIgnoreCase));
        if (targetIdx >= 0)
            Config.CustomOrder[targetIdx] = newFolderKey;
        else
            Config.CustomOrder.Add(newFolderKey);

        bool targetHasOtherStandalone = HasOtherStandaloneWindow(target.AppKey, target.Handle, dragged.Handle, allOpenWindows);
        bool draggedHasOtherStandalone = HasOtherStandaloneWindow(dragged.AppKey, dragged.Handle, target.Handle, allOpenWindows);

        Config.CustomOrder.RemoveAll(k =>
            string.Equals(k, draggedWinKey, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(k, targetWinKey, StringComparison.OrdinalIgnoreCase) ||
            (!draggedHasOtherStandalone && string.Equals(k, draggedAppKey, StringComparison.OrdinalIgnoreCase)) ||
            (!targetHasOtherStandalone && string.Equals(k, targetAppKey, StringComparison.OrdinalIgnoreCase)));

        Persist();
        return folder;
    }

    public void AddWindowToFolder(
        OpenWindowInfo window,
        string folderId,
        IReadOnlyList<OpenWindowInfo>? allOpenWindows = null)
    {
        var folder = Config.Folders.FirstOrDefault(f => f.Id == folderId);
        if (folder is null)
            return;

        // Lock sibling windows' current locations before touching any folder rules
        SnapshotSiblingOverrides(window.AppKey, window.Handle, IntPtr.Zero, allOpenWindows);

        bool hasSiblingsElsewhere = allOpenWindows is not null &&
            allOpenWindows.Any(w =>
                w.Handle != window.Handle &&
                string.Equals(w.AppKey, window.AppKey, StringComparison.OrdinalIgnoreCase) &&
                GetFolderIdForWindow(w) != folderId);

        // For single-window apps (no sibling windows), move the persistent rule cleanly
        if (!hasSiblingsElsewhere)
        {
            foreach (var other in Config.Folders)
            {
                if (other.Id != folderId)
                    other.Rules.RemoveAll(r => string.Equals(r.AppKey, window.AppKey, StringComparison.OrdinalIgnoreCase));
            }
        }

        AddRuleIfMissing(folder, CreateRuleFromWindow(window));
        _windowFolderOverrides[window.Handle] = folder.Id;

        Config.CustomOrder.RemoveAll(k =>
            string.Equals(k, WindowOrderKey(window.Handle), StringComparison.OrdinalIgnoreCase) ||
            (!hasSiblingsElsewhere && string.Equals(k, AppOrderKey(window.AppKey), StringComparison.OrdinalIgnoreCase)));

        string fKey = FolderOrderKey(folder.Id);
        if (!Config.CustomOrder.Any(k => string.Equals(k, fKey, StringComparison.OrdinalIgnoreCase)))
            Config.CustomOrder.Add(fKey);

        Persist();
    }

    public void EjectWindowFromFolder(
        string folderId,
        OpenWindowInfo window,
        IReadOnlyList<OpenWindowInfo> allOpenWindows)
    {
        var folder = Config.Folders.FirstOrDefault(f => f.Id == folderId);
        if (folder is null)
            return;

        // Snapshot all sibling windows of this app BEFORE mutating anything
        SnapshotSiblingOverrides(window.AppKey, window.Handle, IntPtr.Zero, allOpenWindows);

        bool hasOtherSameAppInFolder = allOpenWindows.Any(w =>
            w.Handle != window.Handle &&
            string.Equals(w.AppKey, window.AppKey, StringComparison.OrdinalIgnoreCase) &&
            GetFolderIdForWindow(w) == folderId);

        // Mark ONLY this specific window as standalone
        _windowFolderOverrides[window.Handle] = null;

        if (!hasOtherSameAppInFolder)
        {
            folder.Rules.RemoveAll(r => string.Equals(r.AppKey, window.AppKey, StringComparison.OrdinalIgnoreCase));
            bool anotherFolderHasRule = Config.Folders.Any(f =>
                f.Id != folderId &&
                f.Rules.Any(r => string.Equals(r.AppKey, window.AppKey, StringComparison.OrdinalIgnoreCase)));
            if (!anotherFolderHasRule)
                _windowFolderOverrides.Remove(window.Handle);
        }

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

    public void RemoveRuleFromFolder(
        string folderId,
        string appKey,
        IReadOnlyList<OpenWindowInfo>? allOpenWindows = null)
    {
        var folder = Config.Folders.FirstOrDefault(f => f.Id == folderId);
        if (folder is null)
            return;

        folder.Rules.RemoveAll(r => string.Equals(r.AppKey, appKey, StringComparison.OrdinalIgnoreCase));

        if (allOpenWindows is not null)
        {
            foreach (var win in allOpenWindows)
            {
                if (string.Equals(win.AppKey, appKey, StringComparison.OrdinalIgnoreCase) &&
                    _windowFolderOverrides.TryGetValue(win.Handle, out string? fid) &&
                    fid == folderId)
                {
                    _windowFolderOverrides.Remove(win.Handle);
                }
            }
        }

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
        var staleHandles = _windowFolderOverrides
            .Where(kv => kv.Value == folderId)
            .Select(kv => kv.Key)
            .ToList();
        foreach (var h in staleHandles)
            _windowFolderOverrides.Remove(h);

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
            var matchingInThisFolder = openWindows
                .Where(w =>
                    string.Equals(w.AppKey, rule.AppKey, StringComparison.OrdinalIgnoreCase) &&
                    GetFolderIdForWindow(w) == folderId)
                .Select(w => w.Handle)
                .ToList();

            if (matchingInThisFolder.Count > 0)
            {
                openMatches.AddRange(matchingInThisFolder);
            }
            else if (!openWindows.Any(w => string.Equals(w.AppKey, rule.AppKey, StringComparison.OrdinalIgnoreCase)) &&
                     !string.IsNullOrWhiteSpace(rule.ExecutablePath))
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

    public void Persist()
    {
        // Keep disk config clean: strip ephemeral session-only HWND keys ("win:...")
        var toSave = new FoldTabConfig
        {
            Language = Config.Language,
            HookEnabled = Config.HookEnabled,
            LivePreviewsEnabled = Config.LivePreviewsEnabled,
            Appearance = Config.Appearance,
            Folders = Config.Folders,
            CustomOrder = Config.CustomOrder
                .Where(k => !k.StartsWith("win:", StringComparison.OrdinalIgnoreCase))
                .ToList(),
            HiddenAppKeys = Config.HiddenAppKeys
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList()
        };
        _storage.Save(toSave);
    }

    private void SnapshotSiblingOverrides(
        string appKey,
        IntPtr excludeHandle1,
        IntPtr excludeHandle2,
        IReadOnlyList<OpenWindowInfo>? allOpenWindows)
    {
        if (allOpenWindows is null)
            return;

        foreach (var w in allOpenWindows)
        {
            if (w.Handle == excludeHandle1 || w.Handle == excludeHandle2)
                continue;
            if (!string.Equals(w.AppKey, appKey, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!_windowFolderOverrides.ContainsKey(w.Handle))
                _windowFolderOverrides[w.Handle] = GetFolderIdForWindow(w);
        }
    }

    private bool HasOtherStandaloneWindow(
        string appKey,
        IntPtr excludeHandle1,
        IntPtr excludeHandle2,
        IReadOnlyList<OpenWindowInfo>? allOpenWindows)
    {
        if (allOpenWindows is null)
            return false;

        return allOpenWindows.Any(w =>
            w.Handle != excludeHandle1 &&
            w.Handle != excludeHandle2 &&
            string.Equals(w.AppKey, appKey, StringComparison.OrdinalIgnoreCase) &&
            GetFolderIdForWindow(w) is null);
    }

    private void SyncOrderWithVisible(IReadOnlyList<string> currentVisibleOrderKeys)
    {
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
