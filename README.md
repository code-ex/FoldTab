<p align="center">
  <img src="Assets/FoldTab.png" width="128" alt="FoldTab Logo" />
</p>

<h1 align="center">FoldTab</h1>

<p align="center">
  <strong>English</strong> · <a href="README.tr.md">Türkçe</a>
</p>

<p align="center">
  A lightweight native <strong>C# (.NET 9 WPF + Win32/DWM)</strong> Alt+Tab replacement for Windows 11<br/>
  with drag-and-drop folders, persistent custom ordering, a workspace launcher, and Fluent Acrylic glass UI.
</p>

---

## Features

- **Native Alt+Tab Capture:** Intercepts Windows' default Alt+Tab switcher using a lightweight low-level keyboard hook (`WH_KEYBOARD_LL`). Toggle it off anytime from the system tray to revert immediately to the stock Windows switcher.
- **Windows 11 Fluent Acrylic UI:** Real `DWMWA_SYSTEMBACKDROP_TYPE` blurred glass backdrop, unmistakable double-ring selection highlight, spacious 16:10 widescreen cards, hover `✕` close buttons, and accurate per-monitor HiDPI centering.
- **Drag-and-Drop Reordering & Folder Creation:**
  - Drag a card to the **left or right edge** of another card → permanently reorders your cards.
  - Drag a window card onto the **center** of another window card → instantly creates a named folder and focuses inline renaming.
  - Drag a window card onto an active folder card or top rule pill → adds it to that folder.
  - Drag an **active folder card up** to the top rule bar → permanently pins it as a reusable workspace pill.
- **Top Rule Bar — Workspace Pills & Launcher (`[ ▶ | Folder | ▾ ]` + `+`):**
  - **`▶` Play button:** Launches all enabled apps (highlighted with an animated rotating blue border) in one click like a saved workspace.
  - **`▾` Chevron selector:** Pick which apps launch on startup, add running windows or `.exe` paths, rename, pin/unpin from the top bar, or delete the folder.
  - Pinned folders with open windows show a subtle live status dot next to their name.
- **Smart In-Folder `Alt+Tab` & Single-`Esc` Jump:**
  - When your active window belongs to a folder with 2+ open windows, pressing `Alt+Tab` immediately expands that folder and selects the next window inside.
  - Arrow keys (`↑ / ↓ / ← / →`) and `Tab` work right from the very first `Alt+Tab` press (handling both WPF `Key.System` and low-level hook routing).
  - **First `Esc`:** Closes the expanded folder and jumps selection straight to the **card to the right**. **Second `Esc`:** Closes FoldTab.
- **6-Per-Row Grid & Modern Overlay Pill Scrollbar:**
  - `UniformGrid` keeps 1–6 cards on a single clean row and starts a new row every 6 cards.
  - No scrollbar appears while rows fit on screen; when many apps overflow, a slim, arrowless, transparent-track overlay capsule scrollbar floats over content without stealing card width.
- **Hidden Alt+Tab View (`Edit Mode` → `Alt+N`):**
  - Drag any window card onto the bottom **`🔒 Drop here to move to Hidden`** zone to hide it from normal `Alt+Tab` (supports hiding individual windows of multi-window apps like Opera without hiding sibling windows).
  - Enter **Edit Mode** (click the `📌` button or tray menu) and press **`Alt+N`** to open the secondary Hidden Windows view, browse with arrow keys, or restore windows back via `🔓` or drag-and-drop.
- **System Tray → `Appearance & Settings...` (Live Personalization):**
  - Switch **Language (`English` / `Türkçe`)** live without restarting.
  - Customize Backdrop Style (`Acrylic`, `Mica`, `Tabbed Mica`, `Solid Dark`), Tint Opacity, Tint Color, Selection/Accent Color (presets + custom HEX), Card Size, Corner Radius, and DWM Live Previews — all applied instantly and persisted to disk.
- **Zero Bloat:** Built with zero external NuGet packages and no Electron. Optional lightweight icon-only mode available for minimal RAM/CPU usage.

## Keyboard Shortcuts

| Shortcut | Action |
| :--- | :--- |
| `Alt+Tab` / `Alt+Shift+Tab` | Open switcher and cycle cards (or windows inside the active folder) |
| `↑ / ↓ / ← / →` / `Tab` | Navigate main cards or items inside an expanded folder |
| `Enter` | Switch to selected window (or expand selected folder) |
| `Shift+Enter` | Bring all open windows in the selected folder to the front together |
| `Alt+N` *(in Edit Mode)* | Toggle the Hidden Windows secondary Alt+Tab view |
| `Esc` | Jump right out of an expanded folder; second `Esc` closes FoldTab |

## Configuration & Persistence

All folders, app rules, custom card ordering, language preference, and appearance settings are saved atomically to:

`%LocalAppData%\FoldTab\config.json`

## Build & Test

```powershell
dotnet build FoldTab.sln -c Release
dotnet run --project tests\FoldTab.Tests\FoldTab.Tests.csproj -c Release
```

Output executable:

`bin\Release\net9.0-windows\FoldTab.exe`

> **Note:** Due to Windows UIPI security, a standard-privilege keyboard hook cannot intercept `Alt+Tab` while an elevated (Admin) window (such as Task Manager) is focused. Run `FoldTab.exe` as Administrator if you need it active over elevated windows.

## License

Licensed under the [MIT License](LICENSE).
