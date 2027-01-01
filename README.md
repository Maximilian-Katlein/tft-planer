![TFT-Planer: Know your next move.](docs/brand/banner.jpg)

# TFT-Planer

A free overlay for **Teamfight Tactics** on **Windows and macOS**. It shows you what to buy, build, sell and place each round, and a live AI coach reads the board with you. In English and German.

**New here?** Start with the guide for [Windows](#get-started-on-windows) or [macOS](#get-started-on-macos).

## What it does

![One clear call: the coach card says what to buy, sell, build and place](docs/brand/one-clear-call.jpg)

One card per round says what to buy, what to sell, which item to build and where your units stand.

![Guinsoo's done, Kraken's next: Vayne with her item plan](docs/brand/items.jpg)

The app reads which items your champions already carry and shows the next one to build.

![Draven contested? Go Vayne.](docs/brand/pivot.jpg)

If your comp is contested, the coach suggests a pivot, and plan, items and board hexes switch with it.

![Coach cards: buy Kennen, wait for 20 gold, roll before the rival does](docs/start-and-rivals.png)

In the first rounds it finds the comp your start fits and tells you when to buy and when to wait. Later it warns you when an opponent plays the same reroll comp.

![Match review with timeline, mistakes and the round they happened in](docs/match-review.png)

After the match an AI reviews the recording and names your mistakes (Windows, sample data from a simulated match).

What is new in each version is in the [changelog](CHANGELOG.md).

## Screenshots

### In game
The overlay in the simulated match that tests every version: coach card, plan, board hexes and sell markers.
![Coach card, plan, board hexes and sell markers over a simulated match](docs/windows-in-game.jpg)

The card on an augment round, in the first rounds and later in the game:

| Augments | Start | Mid game |
|---|---|---|
| ![Take Investment Strategy, reroll the other two](docs/card-augment.png) | ![Buy Kennen, play your strongest board](docs/card-start.png) | ![Buy Olaf and Taric, sell Kennen and Lillia](docs/card-midgame.png) |

### Engine
Orders in the sequence you carry them out, the same orders marked on shop, bench and board, and the golden path to your final comp (simulated match, opponents made up):

![Buy Olaf and Taric, place Taric and Camille, move Gnar to the back, sell Kennen and Lillia, build Last Whisper, save 50, with the golden path at the top right](docs/engine-in-game.jpg)

| On an augment round | During the fight | Golden path |
|---|---|---|
| ![Card with augment, buy, place, sell, build and save](docs/engine-augment.png) | ![Card with the chance in this fight and what a win or a loss changes](docs/engine-fight.png) | ![Steps from the first round to the final comp](docs/engine-path.png) |

### Win Chance
Your chance for top 4 and first place, your odds in the next fight, and the whole lobby on one page. Players and numbers are made up:

| On the coach card | Odds tab |
|---|---|
| ![Top 4 chance, odds against the next opponents, and what a win or a loss changes](docs/win-chance.png) | ![All eight players with health, level, strength and chances](docs/odds-tab.png) |

### Next Opponent
The last board you saw of the players you can meet next, and the simulated moves you can switch on as an experiment. Players and boards are made up:

| Opponent boards on the coach card | Simulated moves |
|---|---|
| ![Boards of two possible opponents with items and the round they were seen](docs/opponent-boards.png) | ![Two gold arrows on the board](docs/simulated-moves.png) |

### Comps
| Windows | macOS |
|---|---|
| ![Comps on Windows](docs/windows-comps.png) | ![Comps on macOS](docs/app-window.png) |

### Match history (sample data)
![Match history on Windows](docs/windows-history.png)

### Reviews (sample data)
![Reviews page with the last match and the most common mistakes](docs/reviews.png)

### Account and Meta Agent
![Account and Meta Agent window](docs/windows-account.png)

---

## Get started on Windows

You need Windows 10 (build 19041 or newer) or Windows 11, 64-bit, and TFT installed.

1. **Download the app.** Get [TFT-Planer-win-x64.zip](https://github.com/Maximilian-Katlein/tft-planer/releases/latest/download/TFT-Planer-win-x64.zip) from the [latest patch](https://github.com/Maximilian-Katlein/tft-planer/releases/latest). You can also [build it yourself](#build-from-source-on-windows).
2. **Unzip it completely.** Extract it into a normal folder, for example `Documents\TFT-Planer`. Keep the `Resources` folder next to `TFT-Planer.exe`.
3. **Start `TFT-Planer.exe`.** The app is not signed, so Windows may show "Windows protected your PC". Click **More info**, then **Run anyway**.
4. **Pick your coach, language and rank.** The coach is in the sidebar. For language and rank click the gear at the top of the sidebar.
5. **Connect an AI** (optional, see [below](#connect-an-ai)). Without it you still get the plan for each round, shop highlights and board hexes.
6. **Set TFT to Borderless.** In the game's video settings choose **Borderless** as window mode. In exclusive full screen the overlay cannot appear above the game.
7. Continue with [your first match](#your-first-match).

## Get started on macOS

You need macOS 14 or newer on Apple Silicon, and TFT installed. There is no ready-made download for the Mac, you build the app once with four commands.

1. **Install Apple's command line tools** if you do not have them yet:
   ```zsh
   xcode-select --install
   ```
2. **Download and build the app** in Terminal:
   ```zsh
   git clone https://github.com/Maximilian-Katlein/tft-planer.git
   cd tft-planer
   ./app/build.sh
   mkdir -p ~/Applications && cp -R app/build/TFT-Planer.app ~/Applications/
   open ~/Applications/TFT-Planer.app
   ```
3. **Allow screen recording.** Click **Start Overlay** once. macOS asks for permission: open **System Settings → Privacy & Security → Screen & System Audio Recording**, turn on **TFT-Planer**, then quit and reopen the app. After a rebuild macOS may ask again.
4. **Pick your coach, language and rank.** The coach is in the sidebar. For language and rank click the gear at the top of the sidebar.
5. **Connect an AI** (optional, see below), then continue with [your first match](#your-first-match).

## Updates

TFT-Planer updates itself from 0.6.0 on. It looks for a new patch on GitHub when you start it and every 30 minutes, but never during a match. On the Mac it also waits until the overlay is closed. The patch is installed when you close the app, or right away with **Install patch** at the bottom left. **Check again** searches at any time. If the computer shuts down first, Windows installs the loaded patch at the next start. Switch updates off there with **Update automatically**.

On Windows the app downloads the ready-made package and checks its checksum. On the Mac it downloads the source of the release and builds it on your computer, which needs the command line tools from step 1 and takes a minute or two.

## Connect an AI

The live coach and the Meta Agent use your own subscription or API key. Click the gear and then **Account & Meta Agent** at the bottom of the page. Choose one:

| Provider | What to install first |
|---|---|
| Claude (recommended, fastest coach) | [Claude Code](https://code.claude.com/docs/en/setup) |
| ChatGPT | [Codex CLI](https://github.com/openai/codex) |
| Gemini | [Gemini CLI](https://github.com/google-gemini/gemini-cli) |
| API key | Nothing. Paste an Anthropic, Gemini or OpenAI key. You pay per request. |

For a subscription, install the tool, click **Connect Subscription (Login)** and finish the sign-in in the window that opens. While the coach runs, screenshots of the TFT window go to the provider you chose.

## Your first match

1. Open TFT-Planer and pick a comp on the left. With **Find the best comp early** switched on, the app replaces it once your start clearly fits another one. A comp you pick during the match always stays. **Copy Team Code** puts it on your clipboard for the Team Planner in TFT.
2. Click **Start Overlay**. Live feedback, the check on every new round and the board hexes should be switched on, you find them behind the gear.
3. Start your match. The app finds the TFT window, reads the round and moves the plan along by itself.
4. The coach card and the plan are two separate windows. Drag each one wherever you like and pull a side edge to set its width. The height grows and shrinks with the text. `Alt+L` (`⌃⌥L` on the Mac) locks it, so clicks go through to the game.
5. Every new round the coach checks your board. Press `Alt+F` (`⌃⌥F`) to ask at any time.
6. After the match, the **History** tab shows your comp, screenshots and placement. If the placement was not read, click the **?** and set it. The review starts by itself, and the **Reviews** tab shows your last match and the mistakes you make most often.

## Troubleshooting

| Problem | What to do |
|---|---|
| The overlay is not visible above the game | Set TFT to **Borderless**, then press `Alt+H` / `⌃⌥H`. |
| The round is not recognised | Click **Round Frame** and place the orange frame over the round number at the top of the game. You can always change phases with `Alt+→` / `⌃⌥→`. |
| Windows: nothing is recognised at all | Windows text recognition may be missing. Add **English (United States)** under **Settings → Time & language → Language & region**, then restart the app. |
| macOS: nothing is recognised at all | Check the screen recording permission, then quit and reopen the app. |
| The hexes are slightly off | Click **Auto Board** during a match (on Windows behind the gear). To adjust by hand, click **Calibrate Board** and drag the four corners. |
| "TFT window not found, nothing sent" | Bring the game to the front and press `Alt+F` / `⌃⌥F`. |
| The coach does not answer | Open **Account & Meta Agent** and sign in again. |
| Building on Windows: "No .NET SDKs were found" | Only a .NET runtime is installed. Run `windows\setup.ps1`, or install the .NET 8 SDK. |
| Building on Windows: `NU1100` | NuGet has no package source. The repo brings its own `nuget.config`, so pull the latest version and run the command inside the `tft-planer` folder. |
| Building on Windows: `TFTClient-Probe.exe` closes with `-2147450730` | The SDK is installed for your user only. Run `$env:DOTNET_ROOT = "$env:LOCALAPPDATA\Microsoft\dotnet"` first. |
| The comps are out of date | Open **Account & Meta Agent** and click **Update Meta with AI now**. Pin the comps you want to keep. |

---

## Features

- **Start Helper:** Up to round 2-5 the app compares your purchases, the shop and your item components with every comp and gives the result to the coach. It buys pairs and strong early units, names the comp once at least two signs agree, and says **play your strongest board**, **save and wait** or **stay flexible**. Without upgrades or a direction it tells you which gold to wait for.
- **Whole Opening Boards:** The app knows 32 openers with their item holders and the comps they lead to. When your units fit one, the card shows the whole board: what you have, what is missing and who holds which item.
- **Augments Steer the Comp:** On 2-1, 3-2 and 4-2 the app reads the augments on screen, rates them for your comp and says which one to take, which to reroll and why. It remembers the one you clicked. Investment Strategy, for example, moves the search to a reroll comp, and the coach no longer switches to a comp that the augment hurts. If the app got the wrong one, press `Alt+A` (`⌃⌥A`). The ratings cover 362 augments and are based on the tier lists of [TFTAcademy](https://tftacademy.com/tierlist/augments).
- **Only Items That Fit:** Every champion has a list of items that work on it. Advice such as Hextech Gunblade on Vayne is removed and replaced by the best item you can build.
- **One Anti-Heal, One Resistance Cut:** Red Buff, Morellonomicon and Sunfire Cape do the same job, so the app plans only one of them. It also makes sure your team gets armor or magic resist reduction that fits your damage, on a carry or on a tank.
- **Unlock Helper:** Champions such as Vayne, Zac and Kayle only enter the shop after you meet a condition. The card shows the condition and the units you need before your plan reaches them.
- **Win or Loss Streak:** The app reads the flame next to your gold, red for wins and blue for losses, with its length. The card shows it, and the coach gets the rules that fit the streak.
- **Gargoyle Placement:** The Gargoyle Stoneplate holder stands in the middle of the front row, where most enemies target it.
- **Win Chance:** From round 3-1 the card shows your chance to finish in the top 4 and to win the match. As soon as you have fought twice, it also shows your odds against the players you can meet next. The app plays the rest of the match 20,000 times on your computer, without AI. In recorded games it had not seen, it called 67 of 100 fights right. The **Odds** tab shows the whole lobby, and your history keeps the curve of every match.
- **Next Opponent's Board:** The app remembers the board of every player you fight. Before the next fight the card draws the last boards of the players you can meet, every unit on its hex, with the carry in red, its items and the round. It has its own switch, because Riot's developer site says apps may not track opponents' champions.
- **Simulated Moves (Experiment, Off by Default):** A fight simulator plays your board against the remembered ones and draws moves as arrows. In 396 real fights we could not show that these moves help. The fight mechanics come from [tft-simulator](https://github.com/hao511/tft-simulator) (MIT).
- **Rival Warning for Reroll Comps:** From 2-5 to 5-1 the app looks at the board during fights and searches it for the core units of your reroll comp. If the opponent collects the same units, the card says who is ahead and whether to roll now, switch or hold your copies. It only knows the opponents you have fought in the last seven rounds, and it can miss a unit in a crowded fight.
- **Match Recording:** Records the TFT window with the game's sound while the overlay runs. The coach overlay and other windows are not in it. Videos stay on your computer, the newest 5 are kept (1 to 20, or switched off), and nothing is recorded with less than 10 GB of free space.
- **Automatic Match Review:** After each match a high-reasoning model gets your rounds, gold, level, health, items, the coach's advice and still pictures from the recording. It names your mistakes with round, reason and the better play. Click one to jump to that moment in the video. The still pictures go to the AI provider you chose, the video does not. Switch off **Review games automatically** on the **Reviews** page to save tokens. You can still start the review of a single match by hand.
- **Glowing 4×7 Hex Board Positioning Overlay (`⌃⌥B` / `Alt+B`):** Projects role-colored glowing hexagons directly onto your TFT board (Electric Blue = Main Carry, Amber = Main Tank, Emerald = Support/Utility, Crimson = Live Reposition Warning) with champion portraits and 3★ targets. The board follows the game window on its own and matches the perspective of the TFT camera, so it should not need dragging. 4-corner fine-tuning stays available, and it stays 100% click-through so you can drag units straight onto the highlighted hexes.
- **Challenger Positioning Knowledge:** Ships with exact 4×7 hex layouts based on [TFTAcademy](https://tftacademy.com/tierlist/comps) and `tft.build` plus high-elo positioning doctrine (frontline clumping, strong-side/weak-side, row-2 melee carry wrapping, corner vs. one-hex-off anti-AoE, and live counter-positioning overrides from the AI coach).
- **Only S and A Tier Pivots:** The Engine coach picks and pivots only to comps that are S or A tier on TFT Academy. A lower comp stays only when you choose it yourself.
- **No Random Pivots:** The app compares what your units, components and augments already say for your comp and for the new one. If the new comp is not clearly better, the coach has to recommend it in two or three rounds before anything changes.
- **Pivots That Stick:** When a pivot is confirmed, the whole plan switches to the new comp (board hexes, items, shop highlights, sell markers) and stays there for the rest of the match. The overlay shows when you switched and from which comp, and one hotkey takes it back. A new match starts with your original comp again.
- **Sell Marker on the Bench:** Each round the coach compares your bench with the portraits of the units your plan still needs and puts a red spotlight on the units you no longer need. Units that your comp still uses are never marked, the marker disappears as soon as the unit leaves its spot, and nothing is marked when the app is not sure which unit it sees.
- **Item Plan for Every Phase:** Each comp comes with a build order, carousel components, alternatives and the unit that holds the items until the carry arrives. The coach uses the same plan.
- **Strongest Board and Stand-ins:** The app counts units, stars and finished items on your board and tells the coach when you are behind. Until your comp is ready, the card shows the strongest board you can field now and who can replace a missing champion, for example Karthus or Ziggs instead of Zoe.
- **Knows What Your Champions Already Wear:** The app reads the items on your board, bench and item bench straight from the game image, about every four seconds and without an AI call. Items a champion already carries get a green check mark, items you can build right now an orange ring, and the line below shows the next step, for example which two components make Last Whisper for Vayne. The coach gets the same list, so it no longer asks for an item that is already on the unit.
- **Item Remover, Reforger, Champion Duplicator:** The app looks for these tools on the item bench. The card says which unit to use the Item Remover or the Reforger on and why, or to sell the unit instead.
- **Advice in Pictures:** The coach card draws the next steps as icons with arrows: roll to 20, find a unit, save to 50, level up. Items show components, finished item and the unit that gets it. Text is only there for the reason or a condition.
- **Learned From Four Top Players:** The normal coach uses rules that at least two of Robinsongz, Setsuko, Dishsoap and Wasian share in their public videos and streams, for example which gap an augment should fill or when to end a loss streak. Not an official product of these players, the sources are in `app/Resources/wissen.json`.
- **Engine, the Coach That Calculates:** Pick **Engine** below your rank and your computer works out each round what to buy, where to place it, what to sell, what to build and what to do with your gold. On Windows it reads your board and bench, marks every order on the screen and shows the golden path to your final comp. It is based on 3,225 measured situations from 146 recorded games of top players. The advice is there in a fraction of a second and needs no AI account. With an AI account, an AI player also follows your whole match, holds components when that is better and tells you what to prepare for the next round.
- **Right-Click to Correct the Coach:** If the Engine coach mixes up a champion, right-click it. The app reads name, stars and items from the game's info window on the right and remembers them, also when you move the champion.
- **Share Your Match Data, If You Want:** The app asks once whether it may send your match data to the developer, so the Engine coach can learn from real matches. Names, pictures and videos are never sent. You can look at your data, switch sharing off or delete everything in the settings. [What exactly is sent](docs/match-data.md).
- **Three Coaches to Choose From:** Below your rank you switch between **Normal**, **Sologesang** and **Engine**. Normal and Sologesang ask the AI. Sologesang thinks and decides the way Challenger player [Sologesang](https://www.youtube.com/@Sologesang) explains it in his public videos: every roll and level needs a purpose, no half-strong boards, items early, scout before you commit, always a second path. **History** shows your average placement with each coach. It also uses tips from a coached game, marked separately in the source file. Not an official Sologesang product, the sources are in `app/Resources/coach_sologesang.json`.
- **Rank Setting:** Pick your rank, from unranked to Master and above. It changes the order and average place of the comps and which strategy rules the coach follows.
- **Clear Next Step, Readable Size:** The next click stands on top in large type with its own colour and icon (Buy, Roll, Level, Hold, Pivot). Units to buy, units still missing from your target board and units to sell follow with portraits. **Overlay text size** scales from 75 to 200 percent, **Background** goes from solid to fully see-through.
- **Missing-Unit Reminder:** From stage 3 on the coach compares your board with the target board for your level and keeps naming the unit you still lack until you buy it.
- **Light on the CPU:** Text recognition only runs when the round, level, gold or shop on screen has changed, with a forced re-read every few seconds.
- **Match History:** While the overlay runs, every game from round 2-1 on is saved locally with the comps you played, one screenshot per comp and your placement. Placements that could not be read are set with one click. Filter by comp to see average place, top 4 rate and wins.
- **Connect Your Own AI Subscription + AI Meta-Research Agent:** Connect **Claude (`claude` CLI)**, **ChatGPT (`codex` CLI)**, **Gemini (`gemini` CLI)**, or a local **API key** (Anthropic / Gemini / OpenAI). Run the built-in **AI Meta-Research Agent** to fetch the latest patch comps from [TFTAcademy](https://tftacademy.com/tierlist/comps), with average place and hex layouts from `tft.build`, build fresh phase plans & pivot rules, download missing icons, and hot-reload the app live. With Claude the check runs on **Opus 5.6** (or Sonnet, your choice), separate from the faster live coach model, and it builds on the season-independent rules of the knowledge base. Pinned comps stay after every check.
- **Two Independent Windows:** The coach card and the round plan are separate windows. Click and drag **anywhere inside a window** to move it, drag the **left or right edge** or the corner grip to set its width. The height follows the content, so the text always keeps the size you chose and nothing gets cut off. Near the bottom of the screen a window moves up instead. Each window remembers its own position and width, and a narrow window switches to a vertical layout. With **Live Feedback** off only the plan stays on screen. `⌃⌥L` / `Alt+L` locks both windows for click-through, `⌃⌥H` / `Alt+H` hides both.
- **Live Coach With Its Own Knowledge Base:** `app/Resources/wissen.json` holds short, sourced rules on economy, leveling, items, positioning and pivots. For every request the app picks the rules that match the current round, level, gold, HP and comp. When a rule fits the situation for certain, it is shown right away while the AI is still thinking, and with the Claude CLI the advice itself appears before the full answer has finished. Rules that hold in any season are tagged, and only those are used once a new set is out.
- **Only the Game Is Sent to the AI:** The coach captures the TFT window, not your whole screen. If no TFT window is found, nothing is sent and the overlay says so.
- **API Keys Stay Encrypted:** Keys are stored in the macOS Keychain or with Windows DPAPI. Keys saved in plain text by older versions are moved over on first start.
- **Automatic Round & Shop OCR:** Detects current stage/round + highlights comp units in your shop with level & gold every ~1.5s locally on-device (`ScreenCaptureKit` + Apple `Vision` on macOS · GDI + `Windows.Media.Ocr` on Windows).
- **German / English (`DE | EN`) Switch:** Instant UI and AI coach output language switch in the main window.

## Global Hotkeys

| macOS | Windows | Action |
|---|---|---|
| `⌃⌥B` | `Alt+B` | Toggle 4×7 Hex Board Positioning Overlay |
| `⌃⌥F` | `Alt+F` | Run live coach analysis now |
| `⌃⌥L` | `Alt+L` | Lock / unlock both overlay windows (click-through mode) |
| `⌃⌥P` | `Alt+P` | Undo the coach's pivot, or switch to the pivot comp yourself / switch back |
| `⌃⌥A` | `Alt+A` | Change the augment the app has remembered |
| `⌃⌥→` / `⌃⌥←` | `Alt+→` / `Alt+←` | Next / previous phase manually |
| `⌃⌥↑` | `Alt+↑` | Return to automatic round tracking |
| `⌃⌥↓` | `Alt+↓` | Toggle compact narrow mode |
| `⌃⌥H` | `Alt+H` | Hide / show both overlay windows |

On Windows the `Alt` shortcuts work while TFT or the app is in front, so they stay free in your other programs. The old `Ctrl+Alt` shortcuts still work everywhere.

---

## Build from source on macOS

```zsh
./app/build.sh
mkdir -p app/build/pruefung
./app/build/TFT-Planer.app/Contents/MacOS/TFTPlaner --pruefen app/build/pruefung
```

The second command runs the self-tests and needs the `claude` CLI to be installed.

## Build from source on Windows

The code is in [`windows/`](windows/) and shares `app/Resources` with the Mac app. The setup script does everything: it installs the .NET 8 SDK for your user if it is missing (it asks first, no admin rights needed), runs the tests, builds the app and adds it to the Start menu.

```powershell
git clone https://github.com/Maximilian-Katlein/tft-planer.git
cd tft-planer
powershell -ExecutionPolicy Bypass -File windows\setup.ps1
```

By hand you need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). A .NET runtime alone is not enough: `dotnet --list-sdks` has to show a line that starts with `8.`.

```powershell
git clone https://github.com/Maximilian-Katlein/tft-planer.git
cd tft-planer
dotnet test windows/TFTPlaner.Tests/TFTPlaner.Tests.csproj -c Release
dotnet publish windows/TFTPlaner/TFTPlaner.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist/TFT-Planer-win-x64
.\dist\TFT-Planer-win-x64\TFT-Planer.exe
```

Every push also runs `windows/TFTPlaner.Probe` on GitHub's Windows machines: it opens a simulated TFT window, runs the real app against it with a scripted coach, checks the result and takes the Windows screenshots above. It does not replace a test in the real game.

---

## Updating Comps for a New Patch

Either click **Account & Meta Agent → Update Meta with AI now** directly inside the app, or update `data/plan.json` and regenerate the bundled dataset:

```zsh
python3 data/build_comps.py
python3 data/build_strategie.py
./app/build.sh
```

## Disclaimer

- Both the macOS and Windows apps only perform passive OS screen capture (`ScreenCaptureKit` / `CopyFromScreen` with capture-exclusion for the overlays). They do **not** read game memory, inject into the client, modify game files, or automate inputs.
- Please review Riot Games' Third-Party Application Policy before enabling live in-game coaching recommendations in live matches.
- TFT-Planer is a free fan project. The champion art in the banner and the pictures under *What it does* is © Riot Games, recolored for this project.
- *TFT-Planer isn't endorsed by Riot Games and doesn't reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games, Teamfight Tactics, and all associated properties are trademarks or registered trademarks of Riot Games, Inc.*
