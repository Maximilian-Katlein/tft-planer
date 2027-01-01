# Changelog

Every update of TFT-Planer is a numbered patch. The first two digits change with new features, the last one with fixes and smaller improvements. Numbers from 0.3.1 to 0.4.7 were assigned afterwards from the Git history, except 0.4.0. TFT-Planer patches are not the patches of Teamfight Tactics itself.

## Patch 0.28.0 (2027-01-02)

### New
- **The Engine recognizes your champions far more reliably.** We retrained the picture recognition with about 20,000 figures from recorded matches. Champions it used to mix up, such as Yone and Kayn, Shyvana and Elise or Yuumi and Lucian, are now told apart.
- **The Engine remembers your champions.** It follows every champion on your board and bench over the whole match. An unclear look, a move to another hex or something covering the champion no longer changes the name. What you bought in the shop helps to decide when a look is unclear.
- **Pivots respect the items you already built.** With two finished AP damage items the coach no longer sends you into an AD comp, and the other way around. Tank items and items that suit both never block a comp. This counts for the Engine, for the written AI advice and for the comp named in a rival warning.
- **Placement looks at the whole board.** The **Engine** now places all units together instead of one by one. It follows the guide board of your comp, accepts the mirrored version, keeps tanks in front of your carry and leaves a Gargoyle holder alone in the front row. It asks for at most two moves of units that already stand on the board, and picks the two that help most.

### Fixed
- **Right-click works on the first try.** Short clicks were often missed, and the app gave up when the info window opened a little late. It now catches short clicks too, waits longer for the window and marks the champion while it is reading. If it cannot read the window, it says so.
- **A right-click is not forgotten.** The name you corrected stays until the champion is really gone. It also works on champions the app had not seen at all, and while the info window covers the player list.

### Good to know
- We checked 392 champions on boards and benches from three recorded matches by eye. For each match we used a model that had not been trained on it. From a single picture, the old recognition got 281 right and 34 wrong, the new one 357 right and 2 wrong. With the new memory it is 380 right, 3 wrong and 9 left open. The model in this patch was trained on all recordings, including these three.
- The recordings are streams in 1080p. We have not measured it on other resolutions or in a live match yet.
- For Sona, the K/DA Akali and Baron Nashor we found no pictures for the training, so they may be read wrong more often. Right-click them if that happens.

## Patch 0.27.1 (2027-01-01)

### New
- **The Engine is now the standard coach.** New installations start with it. If you were on **Normal**, this patch switches you to the **Engine** once. Choose **Normal** again in the sidebar and it stays that way. **Sologesang** is not touched.
- **See the finished board without a match.** Start the overlay while TFT is closed and the **Engine** marks where every unit of your comp goes. The marks give way to the real orders as soon as the app sees your game.

### Fixed
- **The old board markers are gone.** The **Normal** and **Sologesang** coaches still drew the old orange, blue and green hexes and the red sell light. All three coaches now use the same yellow and pink marks.

## Patch 0.27.0 (2027-01-01)

### New
- **Only S and A tier comps.** The **Engine** coach no longer leads you into a low tier comp. It picks and pivots only to comps that are S or A tier on [TFT Academy](https://tftacademy.com/tierlist/comps). If you choose a lower comp yourself, it stays with your choice. The written pivot tips of all 50 comps now lead to S or A tier too.
- **Help make the coach better.** The app can now send your match data to the developer after each match. This lets us see where the advice of the **Engine** coach wins fights and where it loses them. The app asks you once in the main window, and nothing is sent until you say yes. You can change your mind at any time in the settings under **Match data**.
- **See and delete what you shared.** **Show my data** saves your latest matches as readable files and opens the folder, even before you decide. **Delete my data** removes everything you sent from the server and turns sharing off.
- **A full record of every match.** For each round the app now also saves your board, bench and shops, every advice the Engine gave, the enemy board and how the fight ended. This record stays on your computer unless you share it.

### Fixed
We went through every wish from the past weeks and checked it against the code. These gaps in the **Engine** coach are closed:
- **With 20 health or less you spend your gold.** The Engine almost ignored your health when it chose between saving and rolling. It could tell you to keep 45 gold with 2 health left. From stage 4 on, at 20 health or less, it now levels up or rolls until the gold is gone.
- **No rolling for a locked champion.** If Vayne or another champion still has to be unlocked, the coach tells you how to unlock them and rolls for a different unit meanwhile. Only when nothing else is left does it still name the locked one.
- **Units you may still need are not sold.** While your comp is still open, units of the three leading comps stay on the bench. So do units you need for an unlock and units you just bought. They are only marked when the bench is full.
- **A late augment no longer throws out your comp.** An augment on 3-2 or 4-2 still counts, but less than the first one, and it no longer causes an instant switch. Two augments that contradict each other no longer make the coach jump between comps.
- **The board is clear during a fight.** Position and item arrows disappear when the fight starts.
- **Rivals, augments and tools show up on the card.** You now also see when another player holds your reroll units and you should roll or hold, when the app is not sure which augment you took, and when an Item Remover or Reforger helps. The card shows up to two of these hints.
- **The planned item appears before your board is read.**
- **Armor or magic resist shred is not forgotten.** From stage 4 on, an item that lowers armor or magic resist comes first if your board has none and your components allow it.

The **Normal** and **Sologesang** coaches now mark every spare unit on the bench. Before, they stopped at three.

### Good to know
- Sent are units, items, gold, level, health, augments, the advice, the corrections you made by right-click and your placement. Your name, other players' names, pictures, videos and texts written by the AI are never sent. The full list is in [docs/match-data.md](docs/match-data.md).
- Only matches you start after saying yes are sent. The server deletes them after 12 months.
- We replayed five recorded full matches with the new tier rule. Before, the Engine was on a comp below A tier in 89 of 237 steps, now in none, and it does not switch more often (9 times in both runs). This does not tell us yet whether you place higher.
- We compared the tier list with TFT Academy on January 1, 2027. It is still patch 19.2b, and the S and A tier comps are the same as before.
- Improvements from the shared match data come in later patches.

## Patch 0.26.0 (2027-01-01)

### New
- **Right-click a champion to correct the coach.** When the **Engine** coach mixes up one of your champions, right-click it on your board or bench. The app reads name, stars and items from the info window the game opens on the right and uses them from then on. A short label on the champion shows what it read. It keeps the name when you move the champion, and drops it when the champion is gone. You can turn this off in the settings.
- **Shorter shortcuts on Windows.** Every shortcut now needs only `Alt`, for example `Alt+F` to ask the coach and `Alt+H` to hide the overlay. They work while TFT or the app is in front, so `Alt+←` still goes back in your browser. The old `Ctrl+Alt` shortcuts keep working. Nothing changes on the Mac.

### Fixed
- **Match reviews no longer complain about black pictures.** The review AI got black pictures when the video had none for a round or came out black, and then wrote that it could not check your positioning. The app now saves one picture of your board and one of the fight each round as a backup. The review uses those when the video has nothing to show, and never gets a black picture. On Windows the app also tests the recording before it starts and switches to another way of recording when the picture stays black.

### Good to know
- The app only reads the screen for this. It does not click or type anything in the game.
- We checked the reading on 289 recorded pictures of the info window from five players. It found the window in 284 of them, with the right stars every time.
- We could not reproduce the black video ourselves, so please tell us if a review still mentions missing pictures. The patch has not been tested in a real match yet.

## Patch 0.25.1 (2027-01-01)

### Fixed
- **The Engine coach knows when your main unit is done.** It kept telling you to roll for a two-star unit you already had. It now remembers every unit it has seen at two or three stars, even when a later look at the board misreads it. When your main unit is finished, the card names the next unit that is worth rolling for. When nothing is left to roll for, it tells you to save.
- **Every unit you can sell is named.** On stages 2 and 3 the coach only named bench units when the gold took you to the next ten, and never more than three. Now it marks all units your comp does not use, on every stage. That includes spare copies of an expensive unit that already has two stars. Copies of cheap units stay for three stars, and pairs stay unless the gold or the space on the bench is needed.
- Several copies of the same unit on the sell line are shown once with their number, and more than four units go on a second row.

### Good to know
- We checked both on 3,352 situations from recorded games of strong players. The advice to roll for a unit that was already finished dropped from 41 cases to 17. In some of those the player had sold the unit in between.
- On stages 2 and 3 the coach now names 43 percent of the bench units these players sold by the next round, up from 9 percent. About half of the units it marks are ones they sold right away, and about a quarter were played later.
- The patch is the same on Windows and Mac. It has not been tested in a real match yet.

## Patch 0.25.0 (2027-01-01)

### New
- **The new app window on the Mac.** Comps with large artwork and a round path you can click, the coach choice and your comps in the sidebar, and all switches on one settings page behind the gear. It looks and works like the Windows app.
- **The calmer match history on the Mac.** One row per match, filters on one line, and one screenshot per match that opens all of them. Odds, reviews and the account window have the new look too.
- **A window you can resize.** Until now the Mac window had a fixed size.

### Good to know
- Nothing changes for the coaches, the overlay or your saved matches. On Windows this patch brings nothing new.

## Patch 0.24.1 (2026-12-31)

### New
- **The AI player on the Mac.** The **Engine** coach on the Mac now has everything from 0.24.0: an AI follows your whole match and fills the line **Next round**, components your carry still needs are held, and units step back behind the one that carries Gargoyle Stoneplate.

### Good to know
- We compared Mac and Windows on 16,208 orders and 1,083 briefings for the AI from recorded games and found no difference.
- On neither system has the AI player been tested in a real match yet.

## Patch 0.24.0 (2026-12-31)

### New
- **An AI player follows your whole match.** With the **Engine** coach on Windows, an AI now plays along from the first round to the last. It remembers its plan, looks a few rounds ahead and checks again when your items or your board change. The new line **Next round** on the card tells you what to prepare, for example which component to take from the carousel, who inherits an item later or which unit replaces a weak one.
- **Hold what your carry needs.** The coach no longer spends a component that your carry still needs for its best items. The card then says **Hold** and shows the part you have, the part that is missing and who gets the item. With four loose components, with less than 40 health or from stage 5 on, it builds anyway.
- **Room for Gargoyle Stoneplate.** The unit that carries it goes to the front row, and the coach moves your other units behind it, up to three moves at once. Moves that would put another unit next to it are gone.

### Good to know
- **Who decides what.** The engine decides your gold, your comp, your shop and which item to build. In our test on recorded games of strong players it matched their gold decision in 90 percent of rounds, the AI in about 76 percent. The AI can stop a build when it wants to hold the components, and it plans the next round.
- **What this changes for items.** We let the AI play through 46 recorded games. It stopped 9 of 133 builds, and the strong players had not built in any of those rounds either. When the AI wanted a different item than the engine, it was not right more often, so the engine keeps that choice.
- In 487 recorded boards with a Gargoyle carrier, it stood alone in the front row in 60 percent. We found no clear effect on the result of the fight.
- The AI player uses the AI account and model you picked. It asks at most three times per round, and an answer took about three seconds in our tests. Without an AI account the engine works on its own as before.
- The AI player has not been tested in a real match yet. The Mac app gets all of this in the next patch.

## Patch 0.23.1 (2026-12-31)

### New
- **A calmer match history.** Smaller type, less text, and every match takes one row of the same height. If you changed your comp during a match, small portraits show the earlier ones. Round and length of the match appear when you hover over the row.
- **Filters on one line.** Your comps are portraits now, and the name shows on the one you picked. Comps that do not fit sit behind the last button.
- **One screenshot per match.** Click it to see all of them.
- **The coach from 0.23.0 on the Mac.** Gold and level timing, slow rolls, selling with the gold you get, moves for units in the wrong place and better items now work on the Mac too. The Engine coach there no longer shows the old overlay between two orders.

### Good to know
- The calmer match history is on Windows for now. The Mac app window keeps its old look until its redesign.
- We compared the orders on Mac and Windows on 16,352 situations and found no difference. On the Mac, the marks have not been tested in a real match yet.

## Patch 0.23.0 (2026-12-31)

### New
- **Gold advice that follows a plan.** While you save, the **Engine** coach now also names the next level and when to buy it, for example "Save 50, then level 7 at 3-5". The rounds come from recorded games of very strong players and differ for reroll, fast 8 and fast 9 comps.
- **Slow rolling for reroll comps.** On its reroll level and with 54 gold or more, the coach now tells you to roll down to 50 until your carry has three stars. That starts at stage 3 for 2-cost carries on level 6 and at stage 4 for 3-cost carries on level 7. Before, it almost always said save. In 79 such rounds, strong players rolled in about 55.
- **Selling made clear.** Units to sell stand in a pink beam of light on your bench. The card shows their names and what you get, for example "+2 gold, then 30". While you save, the coach only sells what you need to reach the next ten.
- **It tells you when a unit stands in the wrong place.** From stage 3 on, a dashed hex and an arrow show which of your units to move and where. Hexes for new units now come from counted boards too, and depend on the items a unit carries.
- **Better item advice.** The coach now weighs which item fits which unit, how strong the carrier is and what it already holds. Finished items on your item bench come first. It also speaks up with only two components when the item is a good fit.

### Fixed
- **No more "roll everything" just because your health is low.** From stage 5 on with 20 health or less, the coach used to tell you to spend all your gold on rolling, almost every time. Strong players rolled in only 13 of 90 such rounds. Now it levels when you can afford it and rolls only when the situation calls for it.
- **Leveling comes on time.** The coach used to miss many rounds in which strong players level.
- **Weak cards no longer cost you interest.** While saving, the coach skips cards that would drop you below a ten, unless they are really worth it.
- **Only one antiheal item.** The coach never builds a second one.

### Good to know
- **Checked against recorded games.** On 2,320 comparable rounds, the coach now finds 104 of the 188 rounds in which strong players leveled, before it was 72. It tells you to level a little more often than they do.
- Rolling is harder to call. Counting small rolls too, strong players rolled in 320 of these rounds. The coach finds 64 of them, before it was 46, and about one in three of its roll calls matches theirs.
- For items, unit and item both match in 39 of 124 cases, before it was 22. The item tables were counted from the same games, so expect a bit less in your own matches.
- Choosing a hex improved only slightly. Front or back row matches in 79 percent of cases, before it was 77. The coach does not look at your opponent for this.

## Patch 0.22.0 (2026-12-31)

### New
- **A new app window on Windows.** It now has the look of the new overlay: big champion art, large type and strong colors. The sidebar holds the four pages, the coach and your comps as picture cards, each with its average place.
- **Click through a comp round by round.** The **Comps** page shows the carry in large, with the start button right there. Pick a round below it and you see the board and the items for that round. Looking ahead does not change what the coach is doing.
- **Settings have their own page.** Language, rank, live feedback, board marks, text size, calibration, shortcuts and updates are behind the gear at the top of the sidebar. Every switch from before is still there.
- **Odds, History and Reviews redrawn.** Odds leads with your top 4 chance and shows the next opponents as cards. In the history, the color of the place tells you at a glance how a match went: yellow for first, violet for top 4, gray below.
- **Marks in the game are on from the start.** With the **Engine** coach, the marks for buying, placing and selling now appear on your shop, bench and board without switching anything on. Before, they hung on a setting that was off, so many of you never saw which unit to sell. Turn them off in the settings or with Ctrl+Alt+B.
- **The new overlay on the Mac.** The Engine coach on the Mac now gives the same short orders as on Windows, marks the shop, the bench and the board, and shows the golden path.

### Fixed
- **The old overlay no longer comes back.** On Windows the old card and the old plan showed up for a moment at every new round, and stayed when you had paged through the rounds by hand. Now the new card stays, says that it is reading shop and gold, and gives the next orders as soon as it has them.

### Good to know
- **Mac and Windows give the same orders.** We compared both on 12,856 situations from recorded games and found no difference. On the Mac, the marks have not been tested in a real match yet.
- The app window on the Mac keeps its old look for now. The new one follows in a later patch, and so do the fix for the old overlay and the marks that are on from the start.
- Better advice on gold, selling, items and positions is in the works and comes with the next patch.

## Patch 0.21.0 (2026-12-31)

### New
- **One clear move instead of a page of advice.** The **Engine** coach on Windows now gives you orders in the sequence you carry them out: buy, place, sell, build, then what to do with your gold. Each order has its own color and shows portraits. The long reasons and the ranked alternatives are gone from the overlay.
- **It shows you where.** Cards to buy get a yellow frame in the shop. The hex for a unit lights up on your board with its portrait and name, and an arrow leads there from your bench. Units to sell get a pink ring on the bench. The gold target stands next to your gold.
- **It knows your own board.** The app now reads your board and your bench, so it tells you to fill an empty slot, takes a unit from the bench or the shop for it and does not send you to a hex that is taken.
- **The golden path to victory.** A track shows the way from your board now to the finished one: which units you have, which are missing, on which level each step comes, and how many of the final units you already own. Below it you can click another path, and the coach plans for that comp.
- **Items when parts pile up.** With three loose components on your bench, the coach names an item you can build right now and the unit on your board that should carry it.
- **A new look for the overlay.** New type, bigger numbers, strong colors, and nothing on the card that is not an order or a number you need.

### Fixed
- **Orders you could not pay for.** The coach never lists more cards than your gold allows, after the gold it plans to keep.
- **Free slots are read from the game.** The app reads the sign the game shows above the shop when your board has room, instead of only counting units.

### Good to know
- **Checked against recorded games.** We ran the new orders on 3,352 shops from recorded games of very strong players. No order pointed to a wrong shop card or a taken hex, and none told you to buy and sell the same unit.
- **It does not play like a professional.** Of the units it wanted to sell, about half were gone from the player's board and bench at the next look. Of the units it wanted to place from the bench, about a third stood on the board. Often there is more than one good move, but do not follow it blindly.
- The app names about 9 of 10 units on your board and slightly fewer on the bench. When it is not sure what stands there, it leaves out orders for placing and selling.
- The **Normal** and **Sologesang** coaches keep their advice. The Mac version follows in a later patch.

## Patch 0.20.0 (2026-12-31)

### New
- **Win chance, live on the coach card.** A bar like in a chess engine shows your chance to finish in the top 4 and your chance to win the match. An arrow shows how it changed since the last round.
- **Your odds in the next fight.** The card lists the players you can meet next with your chance to beat each of them, the hardest one first. Once the fight starts, the app compares both boards and updates the chance against the player you actually face.
- **What the fight is worth.** You see your top 4 chance after a win and after a loss, and about how much health a loss costs. If you can be knocked out in the next fight, a red line says how likely that is.
- **The whole lobby on one page.** The new **Odds** tab shows all eight players with health, level, strength, chance for top 4 and first place, and the risk of going out in the next fight.
- **Your match as a curve.** Every match in your history now shows how your top 4 chance moved from round to round, and the up to three fights that changed it most.
- **The app checks itself.** After ten fights the Odds tab shows how many it called right in your own matches.
- **A new reader for the player list.** It reads health, level and the win or loss mark of all eight players. The old text recognition often missed health below 10.

### Fixed
- **Match review on Windows: a second try for missing pictures.** Now and then Windows did not return a picture from the recording, and the review went on without it. The app now opens the video again and asks once more.
- **No wrong picture when the recording ended early.** For a round after the end of the video, the review on Windows could get the last picture of the video. It now goes without a picture for that round, and no longer spends time searching for one.

### Good to know
- **How good it is.** The model learned from 158 recorded games of very strong players with more than 22,000 fight results. We tested it on games it had not seen. It called 67 of 100 fights right. When it was sure, with 70% or more for one side, it was right in 80 of 100. Your lobby may differ.
- **Match odds start at 3-1.** Before that, nobody can tell from health and level who finishes in the top 4. In our test the top 4 chance matched reality from stage 3 on. Of the players it gave about 75%, 75 of 100 finished in the top 4.
- **No AI and no connection needed.** The app plays the rest of your match 20,000 times on your computer, in a fraction of a second.
- **It does not tell you to level or roll.** We could not show from the recorded games that such advice would be right, so it is not there.
- The calculation needs the player list on the right side of the screen. It has its own switch, **Win chances** in the main window.
- To know who you are fighting and to compare both boards, the app uses **Remember opponent boards**. With that switch off you still get the odds from health, level and streaks.

## Patch 0.19.0 (2026-12-31)

### New
- **See your next opponent's board before the fight.** The app remembers the board of every player you fight. When the game marks who you can meet next, the coach card draws the last board you saw of them: every unit on its hex, the way it looks on your screen, with the carry in red, its items and the round you saw it. You see at a glance which corner their carry stands in.
- **It is there right away.** The card needs no AI and no connection. It appears with the first look at the player list in the planning phase and disappears when the fight starts.
- **A reader for units.** A small image recognizer, trained on 93 champions and summoned figures, runs on your computer and reads units, stars, items and hexes at the moment both boards stand still.
- **Simulated moves, an experiment, off by default.** A fight simulator can play your board against the remembered boards in about two seconds and draw up to three moves as gold arrows. Read *Good to know* before you switch it on.

### Good to know
- **Riot's developer site says apps may not track opponents' champions.** This feature does that. It has its own switch, **Remember opponent boards** in the main window. Switch it off and the app neither reads nor remembers opponents' boards for this card. The boards stay on your computer and are forgotten after the match.
- **The simulated moves are not proven to help.** We checked the simulator against 396 real fights from recorded games. Between a won and a lost fight it rated the won one higher in about 61 of 100 pairs, where guessing gives 50. But the advantage it saw in a placement did not predict who won. That is why the arrows are off and why the app shows no win chance.
- The recognizer is not perfect. In 593 recorded fights it got a usable picture of the start in 544. It names about 86 of 100 opponent units it sees, and about 96 of 100 names it was sure of were right in a hand check. Units it saw but could not name appear as a question mark.
- A board only counts when the app knows whose it is. It keeps looking for the name tag above the opponent's Little Legend during the whole fight. If the tag stays hidden or off screen, that board is lost. In a replay of 98 short clips from recorded games the app kept 64 boards. The clips end after 6 to 10 seconds, and in most of the clips without a name the tag showed up later in the fight.
- A board is as old as the round written next to it. Opponents move their units and buy new ones.
- Early on you mostly meet players you have not fought yet, so the card stays empty. In the recorded games the next opponent had been fought before in 43 of 77 cases from stage 4 on.

## Patch 0.18.0 (2026-12-31)

### New
- **Engine, a third coach that calculates.** Below your rank you can now pick **Engine** next to Normal and Sologesang. Each round it works out on your computer whether to save, level or roll, how far to roll, which cards to buy and which comp your units point to. The advice is there in a fraction of a second and does not wait for the AI.
- **Built from real games.** The engine is based on 146 recorded games of five top players in Set 19, with 3,225 measured situations. On games it had not seen it makes the same leveling decision as the player in 88 of 100 cases. From round 4-5 on it names the final comp in 94 of 100 cases.
- **50 comps instead of 6.** The engine compares your units, traits, items and augments with 50 comps. In stage 2 it shows three directions with their chances instead of forcing one. Click a direction to lock it, click again to release it.
- **It says why.** The card gives the reasons with numbers, for example your chance to hit a unit before your gold runs out, and how often top players did the same in similar spots.
- **It stays calm.** One unclear picture of your board does not change the direction. In stage 2 it follows your units quickly. From stage 3 on a switch needs a clear lead or two rounds that point the same way, and going back to a comp you left needs even more. We replayed 21 full games through the app to tune this.
- **It holds a plan for the round.** While you roll or buy XP the card counts down and stops at the right gold. It only changes its mind for a real reason, such as lost health.
- **It spends when the next fight can be your last.** From stage 5 on, with 20 health or less and at least 20 gold, it tells you to roll instead of saving. This is a fixed rule, not something measured.
- **Works without an AI account.** With an AI connected, Engine also marks units to sell and names who carries which item. The AI cannot change the engine's decision.

### Fixed
- **Gold is read correctly down to zero.** The coin next to the number was sometimes read as a digit, so 7 gold became 87, and 0 gold was often not read at all, so the app kept the old amount. We checked the new reading on 3,200 game images. On the Mac 2/6 XP could also turn into 216 gold. This helps all three coaches.
- Health and streak no longer jump when the game cuts off a digit or draws something over it, for example 80 to 8 health or a streak of 3 to 31.
- **K/DA counts stars.** The number next to the K/DA trait is the sum of the stars, not the number of units. The app now knows that and recognizes these boards instead of guessing an emblem.

### Good to know
- Normal and Sologesang get the same instructions as before, so you can compare all three.
- Whether to roll at all is the engine's weakest call. In nine out of ten measured rounds the players did not roll, so there are few examples to learn from.
- A unit you sold can still be counted as bought.
- Start the app at the beginning of the match. The engine learns your units from your purchases and your board.

## Patch 0.17.0 (2026-12-30)

### New
- **The coach sees when your board is weak.** The app counts the units on your board, their stars and their finished items straight from the game image and compares them with what is usual for the stage. If you are behind, the card says **Weak board, play this** and the coach puts upgrades before the end comp.
- **Strongest board until the comp is ready.** While your comp still lacks key units, the card shows the strongest board you can field right now from what you bought and what is in the shop.
- **Stand-ins for missing champions.** No Zoe for Ahri? The card shows up to three replacements that can hold the same items or do the same job, for example Karthus, Ziggs or Neeko, and whether you already bought them or can buy them in the shop.
- **Faster advice.** In our replay test with 14 game situations the recommendation came after about 3 to 4 seconds instead of about 4 to 4.5. A blind comparison of the answers showed no loss in quality.
- After a round change the coach starts as soon as gold and shop have settled instead of always waiting a full second.

### Fixed
- Bank and item details no longer get lost when that part of the answer takes longer than 15 seconds.

### Good to know
- What counts as a weak board is our own rule of thumb, based on recorded games.
- A unit you sold can still be listed as bought.
- Stand-ins and the strongest board need the app to run from the start of the match, because it learns your units from your purchases.

## Patch 0.16.0 (2026-12-29)

### New
- **The Sologesang coach learned from a coached game.** 17 new rules come from what an experienced player explained live during a match, for example when to sell, when to push to level 9, which component to take for Ahri, where to put Zoe and Smeech, and that only the main tank stands in the very first row. The normal coach does not use these rules, so you can still compare the two.
- **Both coaches now understand how Smeech is unlocked.** The app counts the active traits of your end board and shows from level 8 on which units bring it to nine for one fight, and which ones to bench for it. The coach now takes the unit that completes the missing trait instead of the stronger one.
- The coach knows which traits are one unit short on your board and that an emblem often fills one of the gaps.
- The coach knows that Annie burns and wounds enemies herself, so an antiheal item can wait while she is on the board.

### Good to know
- The Ahri end board has seven active traits without Smeech. Without an emblem you need to swap units for one fight, with a fitting emblem one extra unit is enough.
- Trait data comes from the public game files for Set 19.

## Patch 0.15.0 (2026-12-29)

### New
- **The coach reads your streak.** The app now reads the flame next to your gold: red is a win streak, blue is a loss streak, grey means none. It also reads the number beside it.
- **The advice follows the streak.** Rules for win streaks only reach the coach while the flame is red, rules for ending a loss streak only while it is blue. A single win or loss does not count as a streak yet. The coach is told the exact value instead of guessing it from the picture.
- The card shows the flame and the number in its header, next to level, gold and health.
- The streak at the start of each round goes into the match review.

### Good to know
- This works with both coaches. While the game dims the bar with level and gold, the app keeps the last value it read.

## Patch 0.14.0 (2026-12-29)

### New
- **The coach now gets your champions unlocked.** Vayne, Zac, Kayle, Yasuo and 24 others start locked and only enter the shop after you meet a condition. From about 3-5 on, the card shows which champion of your plan is still locked, which units you need for it and what to do, for example "Reach level 7 and fight a round with 5 total stars across different Rock or Trickshot champions". The section disappears once the champion shows up in your shop.
- The app no longer marks units for sale while you need them for an unlock, and it no longer tells you to roll for a champion that is still locked.
- The coach knows the conditions of all 28 champions and says what is still missing on your board.

### Fixed
- **The Juggernaut Vayne plan made Vayne impossible to unlock.** Its level 7 board dropped Camille and Varus and already contained Vayne. The board now has Olaf, Gnar and Camille for Vayne plus five Beach Pop and Juggernaut champions for Zac, so one fight at level 7 unlocks both.
- A Gargoyle Stoneplate holder now stands in the front row in every built-in plan.

### Good to know
- This works with both coaches. The conditions come from Riot's public game data for Set 19.
- If you changed the comps with the Meta Agent, this patch loads the new built-in comps once. Your old list is kept as `comps.alt.json`.

## Patch 0.13.0 (2026-12-29)

### New
- **One anti-heal, not two.** Red Buff, Morellonomicon and Sunfire Cape apply the same healing reduction, and it does not stack. Once your team has one of them, the app stops asking for a second and suggests another item that fits the champion, if you have the components. If the AI still recommends a second one, the app removes that advice.
- **A resistance cut in every game.** The coach now checks every round whether your team can lower armor or magic resist, depending on the damage your comp deals. Last Whisper and Void Staff go on a damage dealer, Evenshroud and Ionic Spark on a tank. If your comp has no such item planned and you hold the components, the app shows which one to build and who gets it.
- **Gargoyle Stoneplate in the right spot.** It gets stronger with every enemy that targets the holder. The coach places the holder in the middle of the front row and keeps other tanks to the side or one row behind. If the AI places the holder further back, the app corrects it.

### Changed
- **The coach no longer writes its own instructions after every 5 games.** It uses only the knowledge that ships with the app. The review after each match stays, and the **Training** page is now called **Reviews**.
- The Swiftstriker Kayle plan had two anti-heal items. Mel now gets Adaptive Helm instead of Morellonomicon.
- Ending a loss streak early no longer applies when a trait pays you for losses.

### Good to know
- All of this works with both coaches.
- If you changed the comps with the Meta Agent, this patch loads the new built-in comps once. Your old list is kept as `comps.alt.json`.

## Patch 0.12.0 (2026-12-29)

### New
- **The normal coach learned from four top players.** We went through public videos and streams of Robinsongz, Setsuko, Dishsoap and Wasian and kept only what at least two of them do the same way. That gives the coach twelve new rules and one new principle:
  - Take the augment, item or last unit that fills the gap: damage, frontline or gold.
  - On 2-1, gold now beats gold later. On 3-2, slow payoffs are only for healthy boards with gold.
  - No pivot without items that fit the new carry.
  - Count who wants the same carry before you commit, and let your items decide between two open comps.
  - The second-best item now beats the ideal one later if it wins the next fight.
  - Do not roll while a healthy board still wins, and end a loss streak before your health runs out.
  - Only chase the three-stars that carry the board. With little gold, build around what you already hit.
  - Hold a copy a rival needs, and place your carry on the side the most dangerous opponent reaches last.

### Good to know
- The Sologesang coach is unchanged, so you can still compare the two.
- This is not an official product of these players. Every rule links the moments it comes from, in `app/Resources/wissen.json`.

## Patch 0.11.0 (2026-12-29)

### New
- **Advice in pictures.** The coach card draws the next steps as icons with arrows, for example roll, find Mel, save to 50, level 9. Items show both components, the finished item and the unit that gets it. Components to keep have their own row, and units to sell show their portrait next to the bench slot.
- **Much less text.** Below the pictures there is only the reason or a condition. The extra note that the comp is fine is gone.

### Fixed
- The plan window moves aside when the coach card grows, and returns to its place afterwards.

### Good to know
- Works with both coaches and takes as long as before.
- If the app cannot turn an item tip into a picture without losing something, the tip stays text.

## Patch 0.10.0 (2026-12-29)

### New
- **Choose your coach: Normal or Sologesang.** The second coach follows the way Challenger player [Sologesang](https://www.youtube.com/@Sologesang) thinks about the game. It is based on 38 of his public videos, tournament days and coaching sessions included, and mostly on what he explains himself. It has no fixed level plan, asks what each roll or level is for, avoids half-strong boards, builds items early and keeps a second path open. It does not copy single games or his comps.
- **Compare both coaches.** The **History** tab remembers which coach you played with and shows the average placement for each. A match in which you switched counts for neither.

### Good to know
- The normal coach works exactly as before and stays the default. You find the switch under your rank.
- Comps, item lists, augment ratings and the pivot check are the same for both coaches.
- This is not an official Sologesang product. Every rule links the video and the second it comes from, in `app/Resources/coach_sologesang.json`.

## Patch 0.9.0 (2026-12-29)

### New
- **Item Remover, Reforger and Champion Duplicator.** The app looks for them on your item bench and tells the coach. The card says when to use an Item Remover to move items to your carry, and when a Reforger is worth it. It also says when selling the unit is the better way.

### Fixed
- **No more random pivots.** A single coach answer no longer throws away a good start. The app compares the units, components and augments you already have for both comps. If they do not clearly favor the new comp, the pivot has to be confirmed in a second or third round. A rival who is ahead on your reroll comp still counts at once, and `Ctrl+Alt+P` (`⌃⌥P` on the Mac) works as before.
- **Updates arrive sooner.** The app looks for a patch every 30 minutes instead of every six hours, on Windows also between matches while the overlay is open. **Check again** is always there. If Windows shuts down before a downloaded patch was installed, the next start installs it.
- New screenshots in the README.

### Good to know
- Your current version still has the old search. Close and reopen the app, wait until the patch is loaded, then close it once more.
- Of these tools, only the Champion Duplicator has been recognised in pictures from real matches so far. Item Remover and Reforger still need that test.

## Patch 0.8.0 (2026-12-29)

### New
- **Augments decide the comp.** On 2-1, 3-2 and 4-2 the app reads the augments on screen, rates them for your comp and names the one to take. It remembers your choice for the whole match. Investment Strategy leads to a reroll comp, Dummify is never recommended. `Ctrl+Alt+A` (`⌃⌥A` on the Mac) corrects a wrong one.
- **Whole opening boards.** The coach knows 32 openers from TFTAcademy with item holders and the comps they lead to, shows the one your units fit and buys toward it.

### Fixed
- **Wrong items.** Each champion only gets items that work on it. Hextech Gunblade on Vayne is gone, the card names the best item you can build instead.
- The coach no longer switches to a comp that a taken augment hurts, until stage 5.

### Good to know
- Reading augments was tested with simulated screens, not yet in a live match.

## Patch 0.7.0 (2026-12-29)

### New
- **Ahri and Yuumi** is a built-in comp, with a plan for every stage, items, positions and team code.
- The built-in comps now follow [TFTAcademy](https://tftacademy.com/tierlist/comps), patch 19.2b. Draven and Kai'Sa has new items and a stronger board for stage 2. Qiyana, Vayne and Kayle got new items too.
- The meta check reads TFTAcademy first and uses tft.build for average placement, positions and pictures. If TFTAcademy cannot be read, it uses tft.build and says so.
- **Pin comps** with the pin next to their name. Pinned comps stay after every meta check. Ahri and Yuumi and Draven and Kai'Sa are pinned at the start.

### Changed
- When a patch brings newly checked comps, they replace the result of an older meta check. The old plan is kept as `comps.alt.json` in the app's data folder.
- The meta check builds six comps instead of five and no longer invents an average placement when none is known.

## Patch 0.6.1 (2026-12-29)

### Fixed
- `windows/setup.ps1` works in PowerShell 7 too. Before, it stopped while publishing the app.
- If a patch cannot be installed, the app says so and why at the next start, keeps the old version and does not load the same patch again by itself. **Try again** repeats it.

## Patch 0.6.0 (2026-12-29)

### New
- **Automatic updates.** The app looks for new patches on GitHub, never while the overlay runs. Windows downloads the patch and checks it against the checksum from GitHub. The Mac builds it from the source of the release. The patch is installed when you close the app, or right away with **Install patch**. Turn it off with **Update automatically**. If you have 0.5.2 or older, download this patch once by hand.
- **Your last game** on the **Training** page shows the verdict and what to do better, with a button to the full review. Before, the page only showed a count of mistakes.

### Improved
- **Faster coach.** A new round is noticed sooner, the coach decides first and explains second, and the card shows the action and the units to buy while the explanation is still being written.
- From stage 6 on the coach works with the board you have instead of asking for a late change of plan.

## Patch 0.5.2 (2026-12-28)

### Improved
- While your comp is still open, the coach names core units for both comps that fit. Other shop units that keep a second comp possible are listed under **Keeps comps open**, each with the name of its comp. The list is gone once the comp is decided or the coach says to buy nothing.

## Patch 0.5.1 (2026-12-28)

### Fixed
- The coach card shows champion icons under **Buy** only for units the coach wants. Before, units from the plan were mixed in, even when the coach was playing another comp.
- Icons disappear once you bought the unit. After a reroll the card shows matches for the comp the coach is playing, under **In shop**.
- **Still missing** no longer lists units of the old comp while the coach suggests a pivot.
- Possible comps in the first rounds are shown as text, so they no longer look like units to buy.

## Patch 0.5.0 (2026-12-28)

### New
- **Match recording:** records the game window with the game's sound, only on your computer. Keeps the newest 5 videos, adjustable from 1 to 20.
- **Review after every match:** a high-reasoning model goes through your rounds, gold, items and fights and names your mistakes with the round they happened in. Turn off **Review games automatically** on the **Training** page to save tokens. Games played while it is off are not reviewed later, but you can still review a single game by hand.
- **Personal training:** after every 5 matches the live coach gets instructions made for your recurring mistakes. You see each one with its evidence and can switch it off.
- **Start helper:** looks at purchases, shop and item components up to 2-5, finds the comp your start fits best, and says whether to play your strongest board, save, or stay flexible.
- **Rival warning:** checks the board of your opponent during fights when you play a reroll comp, and tells you to roll now, switch or hold when someone plays the same comp.
- This changelog.

## Patch 0.4.7 (2026-12-28)

### Fixed
- Windows: image library with known vulnerabilities replaced, all images decode identically
- Windows: a one-step setup script, `windows/setup.ps1`, and a package source in the repo

## Patch 0.4.6 (2026-12-28)

### Improved
- Both overlay windows grow with their content, the text keeps the size you chose

## Patch 0.4.5 (2026-12-28)

### New
- Coach card and round plan are two windows that you move and resize separately

## Patch 0.4.4 (2026-12-28)

### New
- The next click in large type, with units to buy, units still missing and units to sell
- Overlay text size from 75 to 200 percent, background from solid to see-through

### Improved
- The coach keeps naming a unit your target board still lacks
- Less CPU: text recognition only runs when the screen has changed
- Kayle's level 8 board lists Mel as the eighth unit

## Patch 0.4.3 (2026-12-28)

### New
- Reads the items your champions already wear and shows the next build step
- Icon for both apps

### Fixed
- The coach no longer asks for items that are already finished

## Patch 0.4.2 (2026-12-28)

### Fixed
- A pivot now changes the whole plan and stays until the end of the match
- The sell marker on the bench works

## Patch 0.4.1 (2026-12-27)

### Fixed
- Crash on round change when the level could not be read

## Patch 0.4.0 (2026-12-27)

### New
- Rank setting, item plans and match history
- Red marker on the bench for units to sell
- Windows app on the same feature level as the Mac app, with a modern look and a startup guide

### Improved
- Faster coach answers
- Reliable recognition of round, level and gold on Windows

### Fixed
- Crash on every Windows start

## Patch 0.3.1 (2026-12-27)

### Improved
- Resize the overlay freely in width and height and drag it anywhere

## Patch 0.3.0 (2026-12-27)

### New
- Board positions drawn on the hexes in the game
- Meta update through your own AI subscription
- German and English

## Patch 0.2.0 (2026-12-27)

### New
- Windows app

## Patch 0.1.0 (2026-12-27)

### New
- Mac overlay with round detection and live coach
