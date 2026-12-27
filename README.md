# TFT-Planer

A lightweight native macOS floating overlay for **Teamfight Tactics** (SwiftUI + AppKit + `ScreenCaptureKit` + Apple `Vision`).

It keeps your active meta comp plan, phase targets, carry/tank item kits, and optional live screen-based coaching visible in a compact, freely draggable and resizable HUD — without stealing focus from the game window.

## Features

- **Curated Comp Plans & One-Click Team Planner Code:** Pick from configured meta comps (`data/plan.json` → `app/Resources/comps.json`) and copy the Team Planner import code directly to your clipboard.
- **Automatic Round Detection:** Captures a configurable screen region (`ScreenCaptureKit` + Apple `Vision` OCR) to detect the current stage/round (e.g. `3-2`) and advance your phase plan automatically.
- **Instant Local Shop & HUD OCR:** Scans the lower HUD strip every ~1.5s to highlight comp units currently appearing in your shop along with detected level & gold.
- **Optional Claude Vision Live Coach:** On round change (toggleable) or on demand (`⌃⌥F`), captures the game screen (excluding the overlay itself) and asks Claude (`sonnet` or `haiku`) via the local `claude` CLI for concise, structured buy / roll / level / hold / item / board / pivot recommendations.
- **Freely Draggable & Resizable Overlay:** Drag anywhere on the overlay to reposition it and drag the bottom-right corner grip to resize smoothly (`0.5×–1.4×`). Position and scale persist automatically. Toggle click-through lock anytime with `⌃⌥L`.

## Global Hotkeys

| Shortcut | Action |
|---|---|
| `⌃⌥F` | Run live coach analysis now |
| `⌃⌥L` | Lock / unlock overlay (click-through mode) |
| `⌃⌥P` | Switch to pivot comp (uses coach recommendation when active) / switch back |
| `⌃⌥→` / `⌃⌥←` | Next / previous phase manually |
| `⌃⌥↑` | Return to automatic round tracking |
| `⌃⌥↓` | Toggle compact narrow mode |
| `⌃⌥H` | Hide / show overlay |

## Requirements

- macOS 14.0+ (Apple Silicon `arm64`)
- Xcode Command Line Tools (`swiftc`)
- Screen Recording permission for `TFT-Planer.app` (System Settings → Privacy & Security → Screen & System Audio Recording)
- Optional (for Live Coach): [Claude Code CLI](https://docs.anthropic.com/en/docs/claude-code) installed and signed in (`claude` in `~/.local/bin` or `PATH`)

## Build & Run

```zsh
./app/build.sh
cp -R app/build/TFT-Planer.app ~/Applications/TFT-Planer.app
open ~/Applications/TFT-Planer.app
```

Run the built-in self-tests (OCR, JSON/stream parsing, shop matching, pivot logic, UI render):

```zsh
mkdir -p app/build/pruefung
./app/build/TFT-Planer.app/Contents/MacOS/TFTPlaner --pruefen app/build/pruefung
```

## Updating Comps for a New Patch

Edit `data/plan.json` (and `PATCH` in `data/build_comps.py`), then regenerate `app/Resources/comps.json` and champion/item icons:

```zsh
python3 data/build_comps.py
./app/build.sh
```

## Disclaimer

- This tool only performs passive macOS screen capture (`ScreenCaptureKit`). It does **not** read game memory, inject into the client, modify game files, or automate inputs.
- Please review Riot Games' Third-Party Application Policy before enabling live in-game coaching recommendations in live matches.
- *TFT-Planer isn't endorsed by Riot Games and doesn't reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games, Teamfight Tactics, and all associated properties are trademarks or registered trademarks of Riot Games, Inc.*
