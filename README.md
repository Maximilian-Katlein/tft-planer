![TFT-Planer: Know your next move.](docs/brand/banner.jpg)

# TFT-Planer

A free overlay for **Teamfight Tactics** on **Windows and macOS**. It tells you each round what to buy, place, sell and build, and what to do with your gold. In English and German.

**New here?** Start with the guide for [Windows](#get-started-on-windows) or [macOS](#get-started-on-macos).

## What you see in a match

![Buy Olaf and Taric, place Camille, sell two units, build Last Whisper, save 50, with the golden path at the top right](docs/engine-in-game.jpg)

One card tells you what to do this round, in the order you do it. The same orders are marked in the game:

- **Buy** (yellow): the units to take, framed in the shop.
- **Place** (yellow): the unit and its hex, with an arrow from where it stands now.
- **Sell** (pink): every bench unit you no longer need.
- **Build** (aqua): the components, the finished item and the champion who gets it.
- **Save, level or roll** (violet): what to do with your gold, and when to stop.

The picture shows the simulated match that tests every patch. Opponents and numbers are made up.

Your way to the final comp:

![Steps from round 2-5 to the final comp on level 9](docs/engine-path.png)

Your odds in this fight:

<img src="docs/engine-fight.png" width="420" alt="34 percent against the opponent, and what a win or a loss changes for the top 4">

![Guinsoo's done, Kraken's next: Vayne with her item plan](docs/brand/items.jpg)

The app reads which items your champions already carry and names the next one to build.

![Draven contested? Go Vayne.](docs/brand/pivot.jpg)

If another comp is clearly better for you, the coach says so, and plan, items and hexes switch with it. The Engine coach only pivots to comps that are S or A tier. It also leaves out comps that do not fit the damage items you already built.

## Before and after the match

Pick a comp and see its plan for every stage, the board, the items and the team code:

![Comps page with the plan for Juggernaut Vayne](docs/windows-comps.png)

See your chance for the top 4, your next opponents and the whole lobby (sample data):

![Odds page with all eight players](docs/odds-tab.png)

After the match an AI goes through the recording and names your mistakes with the round and the better play (sample data):

![Match review with video, timeline and mistakes](docs/match-review.png)

Every match is saved with comp, pictures and placement (sample data):

![Match history with average place, top 4 rate and wins](docs/windows-history.png)

What is new in each patch is in the [changelog](CHANGELOG.md).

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

### Three coaches

The app starts with the Engine. You choose the coach in the sidebar, above the comps.

| Coach | How it works | Needs an AI account |
|---|---|---|
| **Engine** | Calculates every order on your computer in a fraction of a second. It is based on 3,225 measured situations from 146 recorded games of top players. With an AI account, an AI player also follows your match and plans the next round. | No |
| **Normal** | Asks an AI each round. Uses rules that at least two of Robinsongz, Setsuko, Dishsoap and Wasian share in their public videos and streams. | Yes |
| **Sologesang** | Asks an AI each round and decides the way Challenger player [Sologesang](https://www.youtube.com/@Sologesang) explains it in his public videos. | Yes |

None of these players has anything to do with this app. The sources are in `app/Resources/wissen.json` and `app/Resources/coach_sologesang.json`.

### During the match

- **Your start:** The app compares your first units, shop and components with every comp. It names a comp when the signs agree and otherwise tells you to play your strongest board or to save.
- **Augments:** It rates the three augments on screen and says which to take and which to reroll. Your choice then steers the comp. Wrong one remembered? Press `Alt+A` (`⌃⌥A`).
- **Items:** It reads the items on your board and bench, builds only what fits the champion, plans one anti-heal item and makes sure you get armor or magic resist shred.
- **Positions:** Hexes and arrows show where each unit goes. Around a Gargoyle Stoneplate holder the other tanks step back.
- **Unlocks:** Champions such as Vayne, Zac and Kayle only enter the shop after a condition. The card names it in time.
- **Pivots:** The plan only switches when the new comp is clearly better, and then it stays switched. `Alt+P` (`⌃⌥P`) takes it back.
- **Rivals:** When an opponent plays your reroll comp, you learn whether to roll now, switch or hold. This needs an AI account.
- **Streaks:** It tells the red flame of a win streak from the blue one of a loss streak and plans your gold around it.
- **Win chance:** From round 3-1 you see your chance for the top 4 and for first place, and later your odds against the next opponents. In recorded games it had not seen, it called 67 of 100 fights right.
- **Opponent boards:** With the Normal and Sologesang coach, the card draws the last boards of the players you can meet next. It has its own switch, because Riot's developer site says apps may not track opponents' champions.
- **Right-click to correct:** If the Engine coach mixes up a champion, right-click it. The app reads the name, stars and items from the info window of the game. It keeps that name until the champion is gone.

### After the match

- **Recording:** The app records the game window with sound. Videos stay on your computer, the newest five are kept.
- **Review:** An AI names your mistakes with round, reason and better play. Click one to jump to that moment in the video. You can switch reviews off to save tokens.
- **History:** Average place, top 4 rate and wins for every comp and every coach.

### The app itself

- **Two windows:** Coach card and plan move on their own. Text size (75 to 200 percent) and background are up to you, and the height follows the text.
- **Meta check:** An AI agent updates comps, items and positions from [TFT Academy](https://tftacademy.com/tierlist/comps) and `tft.build`. Pinned comps stay.
- **Private by default:** Only the TFT window goes to the AI provider you chose. API keys are encrypted, in the macOS Keychain or with Windows DPAPI.
- **Match data, only if you agree:** The app asks once whether it may send your match data to the developer, so the Engine coach learns from real matches. Names, pictures and videos are never sent. [What exactly is sent](docs/match-data.md).
- **English and German:** One click switches the app and the coach.

An experiment, off by default: a fight simulator can suggest up to three moves against the remembered boards. In 396 real fights we could not show that they help. The fight mechanics come from [tft-simulator](https://github.com/hao511/tft-simulator) (MIT).

## Global Hotkeys

| macOS | Windows | Action |
|---|---|---|
| `⌃⌥B` | `Alt+B` | Show / hide the marks in the game |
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
- TFT-Planer is a free fan project. The champion art in the banner and in the two pictures of Vayne and Draven is © Riot Games, recolored for this project.
- *TFT-Planer isn't endorsed by Riot Games and doesn't reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games, Teamfight Tactics, and all associated properties are trademarks or registered trademarks of Riot Games, Inc.*
