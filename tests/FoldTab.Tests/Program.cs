using System.IO;
using FoldTab.Models;
using FoldTab.Services;

string tempConfigPath = Path.Combine(Path.GetTempPath(), $"foldtab-test-{Guid.NewGuid():N}.json");

try
{
    int passed = 0;

    void RunTest(string name, Action body)
    {
        body();
        Console.WriteLine($"PASS: {name}");
        passed++;
    }

    static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new Exception($"ASSERTION FAILED: {message}");
    }

    // Helper windows
    var codeWin = new OpenWindowInfo
    {
        Handle = new IntPtr(101),
        Title = "Program.cs - Visual Studio Code",
        ProcessName = "Code",
        ExecutablePath = @"C:\Apps\Code.exe",
        AppKey = @"c:\apps\code.exe"
    };
    var termWin = new OpenWindowInfo
    {
        Handle = new IntPtr(102),
        Title = "Windows Terminal",
        ProcessName = "WindowsTerminal",
        ExecutablePath = @"C:\Apps\wt.exe",
        AppKey = @"c:\apps\wt.exe"
    };
    var browserWin = new OpenWindowInfo
    {
        Handle = new IntPtr(103),
        Title = "Docs - Chrome",
        ProcessName = "chrome",
        ExecutablePath = @"C:\Apps\chrome.exe",
        AppKey = @"c:\apps\chrome.exe"
    };

    string createdFolderId = string.Empty;

    RunTest("1. Merging two standalone windows creates a named folder at target position", () =>
    {
        var storage = new StorageService(tempConfigPath);
        var state = new SwitcherStateService(storage);
        var initialKeys = new[]
        {
            SwitcherStateService.AppOrderKey(browserWin.AppKey),
            SwitcherStateService.AppOrderKey(codeWin.AppKey),
            SwitcherStateService.AppOrderKey(termWin.AppKey)
        };

        var folder = state.MergeWindowsIntoNewFolder(termWin, codeWin, initialKeys);
        createdFolderId = folder.Id;

        Assert(folder.Name == "Folder 1", $"Expected 'Folder 1', got '{folder.Name}'");
        Assert(folder.Rules.Count == 2, "Expected 2 rules in merged folder");
        Assert(folder.Rules.All(r => r.LaunchEnabled), "Expected both rules LaunchEnabled = true");

        var snapshot = state.BuildSnapshot([browserWin, codeWin, termWin]);
        Assert(snapshot.MainCards.Count == 2, $"Expected 2 main cards, got {snapshot.MainCards.Count}");
        Assert(snapshot.MainCards[0].OrderKey == SwitcherStateService.AppOrderKey(browserWin.AppKey), "Browser should stay first");
        Assert(snapshot.MainCards[1].IsFolder && snapshot.MainCards[1].Folder?.Id == folder.Id, "Merged folder should sit at target's index");
    });

    RunTest("2. Unpinned folder stays out of TopFolderPills until pinned, then shows HasOpenWindows accurately", () =>
    {
        var storage = new StorageService(tempConfigPath);
        var state = new SwitcherStateService(storage);

        // Merged folder starts unpinned (session folder)
        var unpinnedSnap = state.BuildSnapshot([browserWin, codeWin]);
        Assert(unpinnedSnap.TopFolderPills.Count == 0, "Expected 0 top pills before user pins the folder");
        Assert(unpinnedSnap.MainCards.Any(c => c.IsFolder && c.Folder?.Id == createdFolderId), "Folder should still appear in main cards");

        // Dragging up to top rule bar pins it permanently
        state.PinFolderToRuleBar(createdFolderId, isPinned: true);

        var reloaded = new SwitcherStateService(new StorageService(tempConfigPath));

        // Only browser open -> pinned folder stays in top pill bar with HasOpenWindows == false
        var sleepingSnap = reloaded.BuildSnapshot([browserWin]);
        Assert(sleepingSnap.TopFolderPills.Count == 1, "Expected 1 top pill when pinned folder apps are closed");
        Assert(sleepingSnap.TopFolderPills[0].FolderId == createdFolderId, "Top pill ID mismatch");
        Assert(!sleepingSnap.TopFolderPills[0].HasOpenWindows, "Expected HasOpenWindows == false when closed");
        Assert(sleepingSnap.MainCards.Count == 1 && sleepingSnap.MainCards[0].IsSingleWindow, "Only browser should be in main cards");

        // Code open -> pinned folder stays in top pill bar with HasOpenWindows == true AND wakes up in main cards
        var activeSnap = reloaded.BuildSnapshot([browserWin, codeWin]);
        Assert(activeSnap.TopFolderPills.Count == 1 && activeSnap.TopFolderPills[0].HasOpenWindows, "Expected pinned pill with HasOpenWindows == true");
        Assert(activeSnap.MainCards.Any(c => c.IsFolder && c.Folder?.Id == createdFolderId), "Folder should be active in main cards");
    });

    RunTest("3. ReorderMainCards moves cards and persists across reload", () =>
    {
        var storage = new StorageService(tempConfigPath);
        var state = new SwitcherStateService(storage);

        var snapBefore = state.BuildSnapshot([browserWin, codeWin, termWin]);
        var visibleKeys = snapBefore.MainCards.Select(c => c.OrderKey).ToList();
        string folderKey = SwitcherStateService.FolderOrderKey(createdFolderId);
        string browserKey = SwitcherStateService.AppOrderKey(browserWin.AppKey);

        state.ReorderMainCards(folderKey, browserKey, insertAfter: false, visibleKeys);

        var reloaded = new SwitcherStateService(new StorageService(tempConfigPath));
        var snapAfter = reloaded.BuildSnapshot([browserWin, codeWin, termWin]);
        Assert(snapAfter.MainCards[0].OrderKey == folderKey, "Folder should now be first after reload");
        Assert(snapAfter.MainCards[1].OrderKey == browserKey, "Browser should now be second after reload");
    });

    RunTest("4. ToggleAppLaunchEnabled updates BuildLaunchPlan accurately", () =>
    {
        var storage = new StorageService(tempConfigPath);
        var state = new SwitcherStateService(storage);

        bool nowEnabled = state.ToggleAppLaunchEnabled(createdFolderId, termWin.AppKey);
        Assert(!nowEnabled, "Expected Terminal rule to become disabled");

        // Reload to confirm persistence
        var reloaded = new SwitcherStateService(new StorageService(tempConfigPath));
        var plan = reloaded.BuildLaunchPlan(createdFolderId, []);
        Assert(plan.AppsToStart.Count == 1, $"Expected 1 app to start, got {plan.AppsToStart.Count}");
        Assert(plan.AppsToStart[0].AppKey == codeWin.AppKey, "Expected only VS Code to launch");

        // When VS Code is already open and Terminal disabled
        var planWithCodeOpen = reloaded.BuildLaunchPlan(createdFolderId, [codeWin]);
        Assert(planWithCodeOpen.AlreadyOpenHandles.SequenceEqual([codeWin.Handle]), "Expected VS Code handle to be brought to front");
        Assert(planWithCodeOpen.AppsToStart.Count == 0, "Disabled Terminal should not launch");
    });

    RunTest("5. Removing a rule returns window to standalone main cards", () =>
    {
        var storage = new StorageService(tempConfigPath);
        var state = new SwitcherStateService(storage);

        state.RemoveRuleFromFolder(createdFolderId, termWin.AppKey);
        var snap = state.BuildSnapshot([browserWin, codeWin, termWin]);

        Assert(snap.MainCards.Any(c => c.IsSingleWindow && c.Window?.AppKey == termWin.AppKey),
            "Removed app should appear as standalone window card");
        var folderCard = snap.MainCards.First(c => c.IsFolder);
        Assert(folderCard.OpenWindows.Count == 1, "Folder should contain only remaining open app");
    });

    RunTest("6. Unpinning removes folder from TopFolderPills while preserving rules", () =>
    {
        var storage = new StorageService(tempConfigPath);
        var state = new SwitcherStateService(storage);

        state.PinFolderToRuleBar(createdFolderId, isPinned: false);
        var reloaded = new SwitcherStateService(new StorageService(tempConfigPath));
        var snap = reloaded.BuildSnapshot([browserWin, codeWin]);
        Assert(snap.TopFolderPills.Count == 0, "Expected 0 top pills after unpinning");
        Assert(snap.MainCards.Any(c => c.IsFolder && c.Folder?.Id == createdFolderId), "Unpinned active folder should keep grouping open windows");
    });

    RunTest("7. Renaming and deleting folders persist cleanly", () =>
    {
        var storage = new StorageService(tempConfigPath);
        var state = new SwitcherStateService(storage);

        state.RenameFolder(createdFolderId, "Kodlama");
        var renamed = new SwitcherStateService(new StorageService(tempConfigPath));
        Assert(renamed.Config.Folders.First(f => f.Id == createdFolderId).Name == "Kodlama", "Renamed folder did not persist");

        renamed.DeleteFolder(createdFolderId);
        var deleted = new SwitcherStateService(new StorageService(tempConfigPath));
        Assert(deleted.Config.Folders.Count == 0, "Deleted folder should be removed after reload");
    });

    RunTest("8. Appearance settings update, persist, and reset cleanly", () =>
    {
        var storage = new StorageService(tempConfigPath);
        var state = new SwitcherStateService(storage);

        state.UpdateAppearance(new AppearanceSettings
        {
            Backdrop = BackdropStyle.Mica,
            PanelTintOpacity = 0.28,
            PanelTintHex = "#162033",
            AccentHex = "#A78BFA",
            CardScale = 1.12,
            CardCornerRadius = 14
        });

        var reloaded = new SwitcherStateService(new StorageService(tempConfigPath));
        var a = reloaded.Config.Appearance;
        Assert(a.Backdrop == BackdropStyle.Mica, "Backdrop did not persist");
        Assert(Math.Abs(a.PanelTintOpacity - 0.28) < 0.001, "PanelTintOpacity did not persist");
        Assert(a.PanelTintHex == "#162033", "PanelTintHex did not persist");
        Assert(a.AccentHex == "#A78BFA", "AccentHex did not persist");
        Assert(Math.Abs(a.CardScale - 1.12) < 0.001, "CardScale did not persist");
        Assert(Math.Abs(a.CardCornerRadius - 14) < 0.001, "CardCornerRadius did not persist");

        reloaded.ResetAppearance();
        var afterReset = new SwitcherStateService(new StorageService(tempConfigPath));
        Assert(afterReset.Config.Appearance.Backdrop == BackdropStyle.Acrylic, "Reset backdrop mismatch");
        Assert(afterReset.Config.Appearance.AccentHex == "#60CDFF", "Reset accent mismatch");
    });

    RunTest("9. Smart in-folder Alt+Tab lookup and single-Esc next-card jump wrap correctly", () =>
    {
        var folderCard = new SwitcherCardItem
        {
            Kind = SwitcherItemKind.Folder,
            OrderKey = "folder:f1",
            Name = "Kodlama",
            OpenWindows = [codeWin, termWin]
        };
        var singleWinCard = new SwitcherCardItem
        {
            Kind = SwitcherItemKind.Window,
            OrderKey = SwitcherStateService.AppOrderKey(browserWin.AppKey),
            Window = browserWin,
            OpenWindows = [browserWin]
        };
        var singleAppFolderCard = new SwitcherCardItem
        {
            Kind = SwitcherItemKind.Folder,
            OrderKey = "folder:f2",
            Name = "Tekli",
            OpenWindows = [browserWin]
        };

        var cards = new List<SwitcherCardItem> { folderCard, singleWinCard };
        var found = SwitcherStateService.FindActiveFolderForForegroundWindow(cards, termWin.Handle);
        Assert(found is not null && found.Value.FolderIndex == 0 && found.Value.ForegroundWindowIndex == 1,
            "Expected active folder 0 and window index 1 for Terminal");

        Assert(SwitcherStateService.FindActiveFolderForForegroundWindow(cards, browserWin.Handle) is null,
            "Standalone window should not trigger in-folder auto-expand");

        Assert(SwitcherStateService.FindActiveFolderForForegroundWindow([singleAppFolderCard, singleWinCard], browserWin.Handle) is null,
            "Folder with only 1 open window should not auto-expand");

        Assert(SwitcherStateService.ComputeNextCardIndexAfterFolderEscape(0, 3) == 1, "Esc from folder 0 should jump to card 1");
        Assert(SwitcherStateService.ComputeNextCardIndexAfterFolderEscape(2, 3) == 0, "Esc from last folder should wrap to card 0");
    });

    RunTest("10. Language switching updates LocalizationService, folder naming, and persists across reload", () =>
    {
        var storage = new StorageService(tempConfigPath);
        var state = new SwitcherStateService(storage);

        Assert(state.Config.Language == "en", $"Expected default language 'en', got '{state.Config.Language}'");
        Assert(LocalizationService.Instance.CurrentLanguage == "en", "LocalizationService should start in 'en'");
        Assert(LocalizationService.Instance.Get("Tray.Exit") == "Exit", "Expected English 'Exit'");

        state.SetLanguage("tr");
        Assert(LocalizationService.Instance.CurrentLanguage == "tr", "LocalizationService should switch to 'tr'");
        Assert(LocalizationService.Instance.Get("Tray.Exit") == "Çıkış", "Expected Turkish 'Çıkış'");
        var trFolder = state.CreateEmptyFolder();
        Assert(trFolder.Name == "Klasör 1", $"Expected Turkish default folder name 'Klasör 1', got '{trFolder.Name}'");

        var reloadedTr = new SwitcherStateService(new StorageService(tempConfigPath));
        Assert(reloadedTr.Config.Language == "tr", "Turkish language did not persist");

        reloadedTr.SetLanguage("en");
        Assert(LocalizationService.Instance.CurrentLanguage == "en", "LocalizationService should switch back to 'en'");
        var enFolder = reloadedTr.CreateEmptyFolder();
        Assert(enFolder.Name == "Folder 1", $"Expected English default folder name 'Folder 1', got '{enFolder.Name}'");

        var reloadedEn = new SwitcherStateService(new StorageService(tempConfigPath));
        Assert(reloadedEn.Config.Language == "en", "English language did not persist");
    });

    RunTest("11. Ejecting and moving ONE Opera window leaves sibling Opera windows untouched", () =>
    {
        var path2 = Path.Combine(Path.GetTempPath(), $"foldtab-mw1-{Guid.NewGuid():N}.json");
        try
        {
            var opera1 = new OpenWindowInfo { Handle = new IntPtr(201), Title = "Opera - Tab Group A", ProcessName = "opera", ExecutablePath = @"C:\Apps\opera.exe", AppKey = @"c:\apps\opera.exe" };
            var opera2 = new OpenWindowInfo { Handle = new IntPtr(202), Title = "Opera - Tab Group B", ProcessName = "opera", ExecutablePath = @"C:\Apps\opera.exe", AppKey = @"c:\apps\opera.exe" };
            var opera3 = new OpenWindowInfo { Handle = new IntPtr(203), Title = "Opera - Tab Group C", ProcessName = "opera", ExecutablePath = @"C:\Apps\opera.exe", AppKey = @"c:\apps\opera.exe" };
            var allOpen = new List<OpenWindowInfo> { opera1, opera2, opera3, codeWin };

            var state = new SwitcherStateService(new StorageService(path2));
            var classic = state.CreateEmptyFolder("Classic");
            var work = state.CreateEmptyFolder("Work");

            state.AddWindowToFolder(opera1, classic.Id, allOpen);
            state.AddWindowToFolder(opera2, classic.Id, allOpen);
            state.AddWindowToFolder(opera3, classic.Id, allOpen);
            state.AddWindowToFolder(codeWin, work.Id, allOpen);

            // Eject ONLY opera2 from Classic
            state.EjectWindowFromFolder(classic.Id, opera2, allOpen);

            var snapAfterEject = state.BuildSnapshot(allOpen);
            var classicCard = snapAfterEject.MainCards.First(c => c.IsFolder && c.Folder?.Id == classic.Id);
            Assert(classicCard.OpenWindows.Count == 2, $"Expected 2 Opera windows remaining in Classic, got {classicCard.OpenWindows.Count}");
            Assert(classicCard.OpenWindows.Any(w => w.Handle == opera1.Handle) && classicCard.OpenWindows.Any(w => w.Handle == opera3.Handle),
                "opera1 and opera3 must remain in Classic");
            Assert(snapAfterEject.MainCards.Any(c => c.IsSingleWindow && c.Window?.Handle == opera2.Handle),
                "ONLY opera2 should be ejected as standalone");

            // Move ONLY opera2 into Work
            state.AddWindowToFolder(opera2, work.Id, allOpen);
            var snapAfterMove = state.BuildSnapshot(allOpen);
            var classicCard2 = snapAfterMove.MainCards.First(c => c.IsFolder && c.Folder?.Id == classic.Id);
            var workCard2 = snapAfterMove.MainCards.First(c => c.IsFolder && c.Folder?.Id == work.Id);

            Assert(classicCard2.OpenWindows.Count == 2, "Classic must still contain opera1 & opera3");
            Assert(workCard2.OpenWindows.Count == 2 && workCard2.OpenWindows.Any(w => w.Handle == opera2.Handle) && workCard2.OpenWindows.Any(w => w.Handle == codeWin.Handle),
                "Work must contain codeWin & ONLY opera2");
        }
        finally
        {
            if (File.Exists(path2)) File.Delete(path2);
        }
    });

    RunTest("12. Multiple standalone Opera windows have unique keys, reorder independently, and keep config.json clean", () =>
    {
        var path3 = Path.Combine(Path.GetTempPath(), $"foldtab-mw2-{Guid.NewGuid():N}.json");
        try
        {
            var opera1 = new OpenWindowInfo { Handle = new IntPtr(301), Title = "Opera - Docs", ProcessName = "opera", ExecutablePath = @"C:\Apps\opera.exe", AppKey = @"c:\apps\opera.exe" };
            var opera2 = new OpenWindowInfo { Handle = new IntPtr(302), Title = "Opera - Music", ProcessName = "opera", ExecutablePath = @"C:\Apps\opera.exe", AppKey = @"c:\apps\opera.exe" };
            var allOpen = new List<OpenWindowInfo> { opera1, codeWin, opera2 };

            var state = new SwitcherStateService(new StorageService(path3));
            var snap0 = state.BuildSnapshot(allOpen);
            Assert(snap0.MainCards.Count == 3, "Expected 3 standalone cards");
            Assert(snap0.MainCards[0].OrderKey != snap0.MainCards[2].OrderKey, "Each standalone Opera window must have a unique OrderKey");
            Assert(snap0.MainCards[0].OrderKey == SwitcherStateService.WindowOrderKey(opera1.Handle), "Expected win:301 key");
            Assert(snap0.MainCards[2].OrderKey == SwitcherStateService.WindowOrderKey(opera2.Handle), "Expected win:302 key");

            var visibleKeys = snap0.MainCards.Select(c => c.OrderKey).ToList();
            state.ReorderMainCards(snap0.MainCards[2].OrderKey, snap0.MainCards[0].OrderKey, insertAfter: false, visibleKeys);

            var snapReordered = state.BuildSnapshot(allOpen);
            Assert(snapReordered.MainCards[0].Window?.Handle == opera2.Handle, "opera2 should now be first");
            Assert(snapReordered.MainCards[1].Window?.Handle == opera1.Handle, "opera1 should now be second");

            // Ephemeral win: keys must NOT be saved to disk config.json
            string jsonOnDisk = File.ReadAllText(path3);
            Assert(!jsonOnDisk.Contains("\"win:"), "Ephemeral win: keys must not pollute config.json");

            // Merging ONLY opera2 with codeWin leaves opera1 standalone
            state.MergeWindowsIntoNewFolder(opera2, codeWin, snapReordered.MainCards.Select(c => c.OrderKey).ToList(), allOpen);
            var snapMerged = state.BuildSnapshot(allOpen);
            Assert(snapMerged.MainCards.Any(c => c.IsSingleWindow && c.Window?.Handle == opera1.Handle),
                "opera1 must stay standalone when opera2 is merged with codeWin");
            var mergedFolder = snapMerged.MainCards.First(c => c.IsFolder);
            Assert(mergedFolder.OpenWindows.Count == 2 && mergedFolder.OpenWindows.Any(w => w.Handle == opera2.Handle),
                "Merged folder should contain only opera2 and codeWin");
        }
        finally
        {
            if (File.Exists(path3)) File.Delete(path3);
        }
    });

    RunTest("13. Hiding a single-window app persists across reload and unhiding restores it", () =>
    {
        var path4 = Path.Combine(Path.GetTempPath(), $"foldtab-hide1-{Guid.NewGuid():N}.json");
        try
        {
            var allOpen = new List<OpenWindowInfo> { browserWin, codeWin };
            var state = new SwitcherStateService(new StorageService(path4));

            state.HideWindow(browserWin, allOpen);

            var reloaded = new SwitcherStateService(new StorageService(path4));
            var normalSnap = reloaded.BuildSnapshot(allOpen);
            Assert(normalSnap.MainCards.Count == 1 && normalSnap.MainCards[0].Window?.Handle == codeWin.Handle,
                "Hidden app must disappear from normal Alt+Tab snapshot");

            var hiddenSnap = reloaded.BuildHiddenSnapshot(allOpen);
            Assert(hiddenSnap.Count == 1 && hiddenSnap[0].IsHiddenCard && hiddenSnap[0].Window?.Handle == browserWin.Handle,
                "Hidden app must appear in Hidden snapshot");

            reloaded.UnhideWindow(browserWin, allOpen);
            var reloadedAfterUnhide = new SwitcherStateService(new StorageService(path4));
            Assert(reloadedAfterUnhide.BuildSnapshot(allOpen).MainCards.Count == 2, "Unhidden app should return to normal snapshot");
            Assert(reloadedAfterUnhide.BuildHiddenSnapshot(allOpen).Count == 0, "Hidden snapshot should be empty after unhide");
        }
        finally
        {
            if (File.Exists(path4)) File.Delete(path4);
        }
    });

    RunTest("14. Hiding ONE of two Opera windows hides only that window and preserves its sibling", () =>
    {
        var path5 = Path.Combine(Path.GetTempPath(), $"foldtab-hide2-{Guid.NewGuid():N}.json");
        try
        {
            var opera1 = new OpenWindowInfo { Handle = new IntPtr(401), Title = "Opera - Work", ProcessName = "opera", ExecutablePath = @"C:\Apps\opera.exe", AppKey = @"c:\apps\opera.exe" };
            var opera2 = new OpenWindowInfo { Handle = new IntPtr(402), Title = "Opera - Private", ProcessName = "opera", ExecutablePath = @"C:\Apps\opera.exe", AppKey = @"c:\apps\opera.exe" };
            var allOpen = new List<OpenWindowInfo> { opera1, opera2 };

            var state = new SwitcherStateService(new StorageService(path5));
            state.HideWindow(opera2, allOpen);

            var normalSnap = state.BuildSnapshot(allOpen);
            Assert(normalSnap.MainCards.Count == 1 && normalSnap.MainCards[0].Window?.Handle == opera1.Handle,
                "ONLY opera1 should stay visible in normal Alt+Tab");

            var hiddenSnap = state.BuildHiddenSnapshot(allOpen);
            Assert(hiddenSnap.Count == 1 && hiddenSnap[0].Window?.Handle == opera2.Handle,
                "ONLY opera2 should appear in Hidden view");

            Assert(!state.Config.HiddenAppKeys.Contains(opera1.AppKey),
                "AppKey must NOT be globally hidden when a sibling window remains visible");

            state.UnhideWindow(opera2, allOpen);
            Assert(state.BuildSnapshot(allOpen).MainCards.Count == 2, "Both Opera windows should be visible again");
            Assert(state.BuildHiddenSnapshot(allOpen).Count == 0, "Hidden view should be empty");
        }
        finally
        {
            if (File.Exists(path5)) File.Delete(path5);
        }
    });

    Console.WriteLine($"ALL {passed} TESTS PASSED.");
}
finally
{
    if (File.Exists(tempConfigPath))
        File.Delete(tempConfigPath);
}
