# TFT-Planer

A lightweight native **macOS & Windows** floating overlay for **Teamfight Tactics**.

It keeps your active meta comp plan, phase targets, carry/tank item kits, and optional live screen-based coaching visible in a compact, freely draggable and resizable HUD — without stealing focus from the game window.

## Screenshots

### Overlay In-Game (with Live Claude Coach)
![TFT-Planer overlay live in-game](docs/overlay-ingame.jpg)

### Main App Window
![TFT-Planer main window](docs/app-window.png)

### Overlay States (Normal, Pivot Alert, Narrow Mode & Live Shop OCR)
![TFT-Planer overlay states](docs/overlay-states.png)

---

## Features

- **Curated Comp Plans & One-Click Team Planner Code:** Pick from configured meta comps (`data/plan.json` → `app/Resources/comps.json`) and copy the Team Planner import code directly to your clipboard.
- **Automatic Round Detection:** Captures a configurable screen region (macOS: `ScreenCaptureKit` + Apple `Vision` · Windows: GDI + built-in `Windows.Media.Ocr`) to detect the current stage/round (e.g. `3-2`) and advance your phase plan automatically.
- **Instant Local Shop & HUD OCR:** Scans the lower HUD strip every ~1.5s to highlight comp units currently appearing in your shop along with detected level & gold.
- **Optional Claude Vision Live Coach:** On round change (toggleable) or on demand (`Ctrl+Alt+F` / `⌃⌥F`), captures the game screen (excluding the overlay itself) and asks Claude (`sonnet` or `haiku`) via the local `claude` CLI for concise, structured buy / roll / level / hold / item / board / pivot recommendations.
- **Freely Draggable & Resizable Overlay:** Drag anywhere on the overlay to reposition it and drag the bottom-right corner grip to resize smoothly (`0.5×–1.4×`). Position and scale persist automatically. Toggle click-through lock anytime with `Ctrl+Alt+L` / `⌃⌥L`.

## Global Hotkeys

| macOS | Windows | Action |
|---|---|---|
| `⌃⌥F` | `Ctrl+Alt+F` | Run live coach analysis now |
| `⌃⌥L` | `Ctrl+Alt+L` | Lock / unlock overlay (click-through mode) |
| `⌃⌥P` | `Ctrl+Alt+P` | Switch to pivot comp (uses coach recommendation when active) / switch back |
| `⌃⌥→` / `⌃⌥←` | `Ctrl+Alt+→` / `Ctrl+Alt+←` | Next / previous phase manually |
| `⌃⌥↑` | `Ctrl+Alt+↑` | Return to automatic round tracking |
| `⌃⌥↓` | `Ctrl+Alt+↓` | Toggle compact narrow mode |
| `⌃⌥H` | `Ctrl+Alt+H` | Hide / show overlay |

---

## macOS (Native SwiftUI + AppKit)

### Requirements
- macOS 14.0+ (Apple Silicon `arm64`)
- Xcode Command Line Tools (`swiftc`)
- Screen Recording permission for `TFT-Planer.app` (System Settings → Privacy & Security → Screen & System Audio Recording)
- Optional (for Live Coach): [Claude Code CLI](https://docs.anthropic.com/en/docs/claude-code) installed and signed in

### Build & Run
```zsh
./app/build.sh
cp -R app/build/TFT-Planer.app ~/Applications/TFT-Planer.app
open ~/Applications/TFT-Planer.app
```

Run the built-in self-tests:
```zsh
mkdir -p app/build/pruefung
./app/build/TFT-Planer.app/Contents/MacOS/TFTPlaner --pruefen app/build/pruefung
```

---

## Windows (Native C# / WPF on .NET 8)

Located in [`windows/`](windows/), sharing the exact same `app/Resources/comps.json` and champion/item assets as the macOS app.

### Requirements
- Windows 10 (build 19041+) or Windows 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (only required to build from source; GitHub Actions builds a self-contained `.exe`)
- Optional (for Live Coach): [Claude Code CLI](https://docs.anthropic.com/en/docs/claude-code) installed and signed in (`claude.exe` / `claude.cmd` in `~/.local/bin` or `PATH`)

### Download Prebuilt Executable
Download the latest `TFT-Planer-win-x64.zip` from the **Actions** tab (**Build Windows Native App** workflow artifacts), unzip, and run `TFT-Planer.exe`.

### Build & Run from Source (PowerShell)
```powershell
dotnet test windows/TFTPlaner.Tests/TFTPlaner.Tests.csproj -c Release
dotnet publish windows/TFTPlaner/TFTPlaner.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist/TFT-Planer-win-x64
.\dist\TFT-Planer-win-x64\TFT-Planer.exe
```

> **Tip:** Run TFT in **Borderless Windowed** mode on Windows so the always-on-top overlay renders cleanly above the game.

---

## Updating Comps for a New Patch

Edit `data/plan.json` (and `PATCH` in `data/build_comps.py`), then regenerate `app/Resources/comps.json` and champion/item icons (shared by both macOS and Windows):

```zsh
python3 data/build_comps.py
./app/build.sh
```

## Disclaimer

- Both the macOS and Windows apps only perform passive OS screen capture (`ScreenCaptureKit` / `CopyFromScreen` with capture-exclusion for the overlay). They do **not** read game memory, inject into the client, modify game files, or automate inputs.
- Please review Riot Games' Third-Party Application Policy before enabling live in-game coaching recommendations in live matches.
- *TFT-Planer isn't endorsed by Riot Games and doesn't reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games, Teamfight Tactics, and all associated properties are trademarks or registered trademarks of Riot Games, Inc.*
