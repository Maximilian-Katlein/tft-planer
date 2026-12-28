# Comp research: Ahri and Draven, with TFTAcademy as main source

For the coding agent working on https://github.com/Maximilian-Katlein/tft-planer

- Date: 2026-12-28, Set 19, patch 19.2b
- App code checked: `main` at `8166092` (0.6.1)
- Nothing in the app was changed

## What to do

1. **Add Ahri Yuumi** as a built-in comp.
2. **Keep Draven Kai'Sa** and update it from TFTAcademy. It is already the first comp in `data/plan.json`.
3. **Make sure both stay in the app** after a meta check. Today the meta agent can drop them.
4. **Use TFTAcademy as the main source** for comp research, both in the app's meta agent and when you research comps yourself. Use other sites only for what TFTAcademy does not have, such as average placement.

## Where the two comps stand

| Source | Draven Kai'Sa | Ahri Yuumi (Jazz Ahri) |
|---|---|---|
| **TFTAcademy (main)** | **S tier, 2nd overall** | **A tier, 7th overall** |
| BunnyMuffins | A tier | A tier |
| TFT Analytics | S, avg 4.20, top 4 54.7% | A, avg 4.41, top 4 51.3% |
| mid.gg | S, avg 4.10 (listed as Braum reroll) | A, avg 4.23 (listed as Ahri & Galio) |
| tft.build (used by the app today) | avg 4.3 in `comps.json` | B, avg 4.5 (`jazz-ahri`, updated Dec 20) |

TFTAcademy shows no average placement. The other sites use different samples and ranks, so compare averages only within one site.

TFTAcademy S and A tier, in order: Samira Qiyana, Draven Kai'Sa (S); Jax DD, Jazz Pentakill, Backstage Access, Vayne Graves, Ahri Yuumi (A).

## Draven Kai'Sa

Source: https://tftacademy.com/tierlist/comps/set-19-draven-kaisa (3-cost reroll, medium, updated 2026-12-28)

| Unit | Stars | Position | Items |
|---|---|---|---|
| Draven (carry) | 3 | r3c5 | Infinity Edge, Spear of Shojin, Deathblade |
| Kai'Sa (carry) | 3 | r3c4 | Guinsoo's Rageblade, Kraken's Fury, Last Whisper |
| Braum (tank) | 3 | r0c4 | Gargoyle Stoneplate, Crownguard, Protector's Vow |
| Olaf | 2 | r0c3 | |
| Swain | 2 | r0c2 | |
| Illaoi | 2 | r0c1 | |
| Vayne | 2 | r3c0 | |
| Twisted Fate | 1 | r3c6 | |

- **Early board:** Gnar, Olaf, Taric, Draven (Infinity Edge, Spear of Shojin)
- **Carousel:** Infinity Edge, B.F. Sword, Tear of the Goddess, Recurve Bow
- **Augments:** All That Shimmers, Shimmerscale Essence, Sword Overflow, Champ Delivery Plus, Focused Fire, Solo Plate, Legion of Threes, Living Forge
- **Stage 2:** play for a win streak, put items on Draven or Kai'Sa right away.
- **Stage 3:** add Trickshot and Juggernaut frontline. Finish one carry and the tank before the second carry.
- **Stage 4:** Draven 2, Kai'Sa 2 and a 2-star tank by 4-1, then save up and slow roll for 3 stars. After that, level for 4 Trickshot.
- **Good to know:** outside of Braum the frontline is flexible. Twisted Fate brings anti-heal, without him build an anti-heal item.

**Compared with the app today**

- The eight units are the same.
- The items differ. The app has Blue Buff, Infinity Edge and Striker's Flail on Draven, and Red Buff instead of Kraken's Fury on Kai'Sa. TFT Analytics lists the same Draven items as the app, so keep them as the alternative.
- In `plan.json`, the phase at 2-5 has the board Gnar, Illaoi, Olaf, but its item holders are Draven and Braum, who are not on that board. "Level 5" also has only three units. TFTAcademy's early board has Draven on it.

## Ahri Yuumi

Source: https://tftacademy.com/tierlist/comps/set-19-ahri-yuumi (4-cost Fast 8, easy, updated 2026-12-28)

| Unit | Stars | Position | Items |
|---|---|---|---|
| Ahri (carry) | 2, see below | r3c6 | Spear of Shojin, Rabadon's Deathcap, Jeweled Gauntlet |
| Yuumi (second carry) | 2 | r3c5 | Void Staff, Morellonomicon, Spear of Shojin |
| Garen (tank) | 2 | r0c4 | Gargoyle Stoneplate, Sterak's Gage, Sterak's Gage |
| Leona | 1 | r2c6 | |
| K'Sante | 2 | r3c3 | |
| Galio | 2 | r3c2 | |
| Lucian | 2 | r3c1 | |
| Illaoi | 2 | r3c0 | |
| Smeech (level 9) | 2 | r3c4 | |

- **Level 8 board:** the same without Smeech.
- **Early board:** Taric, Zoe (Spear of Shojin, Jeweled Gauntlet), Annie, Renekton
- **Carousel:** Jeweled Gauntlet, Gargoyle Stoneplate, Tear of the Goddess, Recurve Bow
- **Augments:** Glass Cannon, Staffsmith, Caster Apprentice, Cybernetic Uplink, Commerce Core, Wand Overflow, Cry Me a River, Hold the Line
- **Stage 2:** open with any upgraded AP board, put items on a holder for Ahri or Mel.
- **Stage 3:** add Arcanists and frontline while levelling.
- **Stage 4:** go to 8 and roll for Ahri 2, Yuumi 2 and a 2-star frontliner. Once stable, go 9 for Smeech.
- **Level 10:** Dr. Mundo, Nidalee, Rakan.
- **When to play it:** when you hit Yuumi copies instead of Mel. Hold one Illaoi and one Lucian early.
- **Level timing (BunnyMuffins):** 8 at 4-1 or 4-2, 9 between 5-2 and 5-5. Smeech needs 9 or more non-unique traits to unlock.

**Check before you use the positions and stars**

- TFTAcademy puts Garen alone in front and Galio, K'Sante and Illaoi in the back row. tft.build puts all tanks in the front row. I did not find the reason, so check it before drawing hexes in the overlay.
- TFTAcademy's board data has Ahri at 1 star, but its stage 4 text says to roll for Ahri 2. Use 2 as the target.

TFTAcademy has two weaker Ahri versions: Ahri Alune (B) and Foxtrot Ahri (C). Both use the same three Ahri items.

## Why the app does not give both comps reliably

`MetaResearchAgent` in `windows/TFTPlaner/ClaudeCoach.cs`, and the same logic in `app/Coach.swift`:

- It reads only https://tft.build/comps/ and takes the **first 6** comps on the page (line 787).
- The prompt then asks for the **5 best** of these (line 873). No comp is fixed, so Ahri only appears by chance and Draven can drop out.

**Suggestion**

- Read TFTAcademy first and fall back to tft.build when TFTAcademy cannot be loaded or parsed.
- Let the player pin comps, with Ahri Yuumi and Draven Kai'Sa pinned by default. Always load pinned comps, always keep them in the result, and fill the other places by tier.
- Show the source and its patch in the meta status.

## How to read TFTAcademy

https://tftacademy.com/tierlist/comps returned all 57 comps with full details in one request, without a login. The data is JSON inside a script string with escaped quotes. Each comp object starts with `{"altBuilds"` once unescaped.

| Field | Content |
|---|---|
| `compSlug`, `title`, `metaTitle` | Slug and names |
| `tier` | S, A, B, C or X (situational) |
| `displayIndex`, `isPublic` | Order; skip comps where `isPublic` is false |
| `style`, `difficulty`, `updated` | For example "3-Cost Reroll", "MEDIUM", timestamp |
| `mainChampion` | Carry and its cost |
| `finalComp` | Units with `stars`, `items` and `boardIndex` |
| `earlyComp`, `maxCap`, `levelUpUnits` | Early board and late upgrades |
| `carousel`, `augments`, `altBuilds` | Priorities and alternatives |
| `tips`, `augmentsTip` | Text per stage |

- **Position:** row = `boardIndex / 7` rounded down, column = `boardIndex % 7`. Row 0 is the front, as in the app. I derived this from the boards (Braum in row 0, Draven in row 3), it is not documented.
- **Champion IDs** use the same names as `data/champion_ids_set19.json`, for example `DA_19_Ahri` and `DA_Draven19`. All units of both comps are in that file.
- **Not every entry is a champion:** Draven's `finalComp` also contains `TFT19_Demonvision_InfernalIdol`. Filter against the ID file.
- **Patch:** in the page title, "(Patch 19.2b)". The current pattern `patch (\d+\.\d+)` would drop the "b".
- **Not in the data:** average placement, champion images, unit costs except for the carry, and level timings. Keep tft.build for images and costs.
- **Be careful with the site:** this is an internal page format and can change without notice. `robots.txt` allows these pages, but I did not check the terms of use. Load the page only during a meta check, cache it, and link to TFTAcademy as the source. Write your own plan texts instead of copying the tips.

## Done when

- The app lists Ahri Yuumi and Draven Kai'Sa in German and English, with phases, items, hexes and team code.
- Both are still there after a meta check, also when they are not among the top comps.
- With TFTAcademy unreachable, the meta check uses tft.build or keeps the old plan and says so.
- Tests cover the TFTAcademy parser with a saved sample, unknown units, private comps and pinned comps.
- Windows and Mac behave the same.

## Limits of this research

- Read on one day. Tiers change with every patch, and 19.3 is expected on January 6.
- Bamboo and Mobalytics blocked automated access.
- Neither comp was tested in a match.

Other sources: https://bunnymuffins.lol/meta/ · https://tftanalytics.com/en/ · https://mid.gg/tft/comps · https://tft.build/comps/jazz-ahri/
