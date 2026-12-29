# In-game pictures from real matches

Eight moments from two real matches (set 19, played on Windows), with the overlay rebuilt for each of them. Use them for new in-game pictures in the README, the release notes or the website.

| Folder | What it is | Size |
|---|---|---|
| `clean/` | The match frame without any overlay | 1920x1080 JPEG |
| `overlay/` | The same frame with the overlay on top, ready to use | 2560x1440 JPEG |
| `layers/` | Only the overlay, transparent background | 2560x1440 PNG |
| `scenes.json` | The data for every scene: round, gold, shop, items, coach answer, board positions | |

The overlay is not drawn by hand. `windows/TFTPlaner.Szenen` creates the app's real windows (coach card, plan card, board hexes, sell markers) from version 0.15.0 and renders them off screen. Nothing is shown and no coach is called.

## Render them again

After a design change, or with your own texts in `scenes.json`:

```
dotnet run --project windows/TFTPlaner.Szenen -c Release -- docs/ingame
```

It needs Windows and the .NET 8 SDK, and rewrites `overlay/` and `layers/`. The project sets private `AppState` fields through reflection, so a renamed field stops it with a `MissingFieldException`. It is not part of the release build.

## The scenes

| File | Round | Shows |
|---|---|---|
| `01-augment-2-1` | 2-1 | Augment choice ranked by the app, opening board |
| `02-buy-evelynn-2-3` | 2-3 | Buy and field one unit, 2-loss streak |
| `03-ekko-level-5-2-5` | 2-5 | Buy, then level |
| `04-buy-kayle-3-5` | 3-5 | Swap the carry: sell Gnar, field Kayle on the same hex |
| `05-kayle-economy-4-1` | 4-1 | Rich economy, item to build, missing units |
| `06-buy-gragas-ksante-4-2` | 4-2 | Two buys, unlock hint, 3-win streak |
| `07-roll-for-evelynn-5-3` | 5-3 | Roll down at 24 HP, two sell markers on the bench |
| `08-roll-to-zero-5-7` | 5-7 | Late roll, full level 8 board |

`07` shows the most features at once. `04` tells the clearest story.

## What is original and what was rebuilt

These are reconstructions, not screenshots of the overlay as it looked during the match. The recorder does not store the overlay, and the matches were played with older versions.

- **From the match:** the frame, round, level, gold, HP, streak, shop, items, and the coach's action, headline and steps.
- **Read off the frame:** the board hexes in `02`, `03`, `04`, `06`, `07` and `08`. They mark where the units stand or where the recommended unit goes. The coach's own positions are not recorded. `05` uses the hexes of the comp plan.
- **Sell markers in `07`:** the coach said "sell Aurora". The slots (8 and 9) and the reason "spare copy" were added from the frame.
- **`01`:** there is no coach answer in it. The ranking is what the 0.15.0 logic returns for this offer with Annie, Zoe and Lucian (units worked out from the trait list). The player took High Rolling, which the app ranks last here.
- **`04`:** the plan card is set to the 4-1 phase, because the player was already level 7. Automatically the app would show the level 6 plan, which still contains Gnar.

Coach texts that were changed because they did not match the frame:

| Scene | Original | Change |
|---|---|---|
| `02` | "... keeps your win streak going." | Removed, the flame is blue (2 losses) |
| `03` | "... to protect your 3-win streak." | Removed, the flame is blue (3 losses) |
| `05` | "Gnar's items move to Kayle." plus the steps sell Gnar and field Kayle | Removed, already done in the frame |
| `07` | "Still missing: Samira" | Removed, the plan says "Samira out" for this phase |

Player names are covered in every picture ("Player 2" and so on, "You"). The numbers follow the list from top to bottom, so the same number can be a different player in another picture. Please keep names covered if you add frames. The champions, icons and the game itself belong to Riot Games.

## Things noticed along the way

1. **Win and loss streak mixed up.** In 2-3 and 2-5 the coach praised a win streak during a loss streak. 0.15.0 now reads the flame, so this should be fixed. Both frames are good test images for it.
2. **The plan card can trail behind the player's level.** At 3-5 and level 7 it still shows the level 6 plan and lists Gnar while the coach says to sell him. The phase depends on the round only.
3. **The recorder's match pictures are often labelled one round early.** For example, a file named `r2-4` shows round 2-5. The frames here were cut from the match videos instead.
4. **The coach's board positions and sell slots are not saved in the match record.** Saving them would make exact reconstructions possible.
5. **Small text bug:** the English start card says "1 Unit" with a capital U but "2 units" in lower case (`Start.cs`, line 42).
