# TFT-Planer

A lightweight native **macOS & Windows** floating overlay for **Teamfight Tactics** — with live AI coaching, glowing 4×7 hex board positioning, multi-provider subscription support, an AI Meta-Research Agent, and instant **German / English (`DE | EN`)** language switching.

## Screenshots

### Overlay In-Game (with Live AI Coach)
![TFT-Planer overlay live in-game](docs/overlay-ingame.jpg)

### Glowing 4×7 Hex Board Positioning Overlay (Vision-Assisted)
![TFT-Planer 4x7 hex positioning overlay](docs/board-overlay.png)

### Main App Window
![TFT-Planer main window](docs/app-window.png)

### Responsive Overlay Layouts (Wide Horizontal, Pivot Alert & Narrow Vertical Sidebar)
![TFT-Planer responsive overlay layouts](docs/overlay-states.png)

---

## Features

- **Glowing 4×7 Hex Board Positioning Overlay (`⌃⌥B` / `Ctrl+Alt+B`):** Projects role-colored glowing hexagons directly onto your TFT board (Electric Blue = Main Carry, Amber = Main Tank, Emerald = Support/Utility, Crimson = Live Reposition Warning) with champion portraits and 3★ targets. On macOS the board follows the game window on its own and matches the perspective of the TFT camera, so no dragging is needed. Windows uses board detection. On both, 4-corner fine-tuning stays available, and it stays 100% click-through so you can drag units straight onto the highlighted hexes.
- **Challenger Positioning Knowledge:** Ships with exact 4×7 meta hex layouts from `tft.build` plus high-elo positioning doctrine (frontline clumping, strong-side/weak-side, row-2 melee carry wrapping, corner vs. one-hex-off anti-AoE, and live counter-positioning overrides from the AI coach).
- **Sell Marker on the Bench (macOS):** Each round the coach reads your bench and puts a red spotlight on the units you no longer need. Units that your comp still uses are never marked, the marker disappears as soon as the unit leaves its spot, and nothing is marked when the app is not sure which unit it sees.
- **Item Plan for Every Phase:** Each comp comes with a build order, carousel components, alternatives and the unit that holds the items until the carry arrives. The coach uses the same plan on macOS and Windows.
- **Rank Setting (macOS):** Pick your rank, from unranked to Master and above. It changes the order and average place of the comps and which strategy rules the coach follows.
- **Match History (macOS):** While the overlay runs, every game from round 2-1 on is saved locally with the comps you played, one screenshot per comp and your placement. Placements that could not be read are set with one click. Filter by comp to see average place, top 4 rate and wins.
- **Connect Your Own AI Subscription + AI Meta-Research Agent:** Connect **Claude (`claude` CLI)**, **ChatGPT (`codex` CLI)**, **Gemini (`gemini` CLI)**, or a local **API key** (Anthropic / Gemini / OpenAI). Run the built-in **AI Meta-Research Agent** to fetch the latest patch comps & hex layouts from `tft.build`, build fresh phase plans & pivot rules, download missing icons, and hot-reload the app live. With Claude the check runs on **Opus 5.6** (or Sonnet on macOS), separate from the faster live coach model, and it builds on the season-independent rules of the knowledge base.
- **Freely Movable & Responsive Width/Height Resizable Overlay:** Click and drag **anywhere inside the overlay** to place it wherever you want (no setup mode needed), and drag **any edge or corner** (or the bottom-right grip) to resize width and height independently (`280×95` up to `1200×760`). Narrowing the overlay automatically switches it into a vertical top-to-bottom sidebar; pulling it taller gives unconstrained room for full multi-line coaching, item, and board tips. Text/icon density scales independently (`0.75×–1.35×`), and `⌃⌥L` / `Ctrl+Alt+L` toggles click-through lock anytime.
- **Live Coach With Its Own Knowledge Base:** `app/Resources/wissen.json` holds short, sourced rules on economy, leveling, items, positioning and pivots. For every request the app picks the rules that match the current round, level, gold, HP and comp. When a rule fits the situation for certain, it is shown right away while the AI is still thinking, and with the Claude CLI the advice itself appears before the full answer has finished. Rules that hold in any season are tagged, and only those are used once a new set is out.
- **Only the Game Is Sent to the AI:** The coach captures the TFT window, not your whole screen. If no TFT window is found, nothing is sent and the overlay says so.
- **API Keys Stay Encrypted:** Keys are stored in the macOS Keychain or with Windows DPAPI. Keys saved in plain text by older versions are moved over on first start.
- **Automatic Round & Shop OCR:** Detects current stage/round + highlights comp units in your shop with level & gold every ~1.5s locally on-device (`ScreenCaptureKit` + Apple `Vision` on macOS · GDI + `Windows.Media.Ocr` on Windows).
- **German / English (`DE | EN`) Switch:** Instant UI and AI coach output language switch in the main window.

## Global Hotkeys

| macOS | Windows | Action |
|---|---|---|
| `⌃⌥B` | `Ctrl+Alt+B` | Toggle 4×7 Hex Board Positioning Overlay |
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
- Optional (for Live Coach & Meta Agent): `claude`, `codex`, or `gemini` CLI signed into your subscription — or an API key in **Account & Meta Agent**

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
- Optional (for Live Coach & Meta Agent): `claude`, `codex`, or `gemini` CLI signed into your subscription — or an API key in **Account & Meta Agent**

### Download Prebuilt Executable
Download the latest `TFT-Planer-win-x64.zip` from the **Actions** tab (**Build Windows Native App** workflow artifacts), unzip, and run `TFT-Planer.exe`.

### Build & Run from Source (PowerShell)
```powershell
dotnet test windows/TFTPlaner.Tests/TFTPlaner.Tests.csproj -c Release
dotnet publish windows/TFTPlaner/TFTPlaner.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist/TFT-Planer-win-x64
.\dist\TFT-Planer-win-x64\TFT-Planer.exe
```

> **Tip:** Run TFT in **Borderless Windowed** mode on Windows so both the floating HUD and the 4×7 hex board overlay render cleanly above the game.

---

## Updating Comps for a New Patch

Either click **Account & Meta Agent → Update Meta with AI now** directly inside the app, or update `data/plan.json` and regenerate the bundled dataset:

```zsh
python3 data/build_comps.py
./app/build.sh
```

## Disclaimer

- Both the macOS and Windows apps only perform passive OS screen capture (`ScreenCaptureKit` / `CopyFromScreen` with capture-exclusion for the overlays). They do **not** read game memory, inject into the client, modify game files, or automate inputs.
- Please review Riot Games' Third-Party Application Policy before enabling live in-game coaching recommendations in live matches.
- *TFT-Planer isn't endorsed by Riot Games and doesn't reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games, Teamfight Tactics, and all associated properties are trademarks or registered trademarks of Riot Games, Inc.*
