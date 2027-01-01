# Match data analysis

Three scripts, Python 3 with the standard library only. Run them from the repository root.

## Download

```sh
export TFT_DATEN_URL=https://tft-planer-data.YOUR-NAME.workers.dev
read -rs TFT_DATEN_KEY && export TFT_DATEN_KEY
python3 auswertung/holen.py
```

`read -rs` waits for you to paste the key, so that it does not end up in the shell history.

The files go to `~/Library/Application Support/TFT-Planer-Auswertung/`, or to `--folder`. Each run asks for what is new since the last one. A newer copy of a match replaces the older one.

Deleting has to reach these copies too. The server cannot announce a deletion, so once every 7 days (or with `--full`) the script downloads everything and removes local matches the server no longer has. Every run also removes copies older than 12 months. After someone asks for deletion, run `holen.py --full`. Do not copy the files elsewhere, because copies are not cleaned up.

The script refuses a folder inside the repository, refuses plain `http` except to this computer, does not follow redirects and never prints the key.

## Report

```sh
python3 auswertung/bericht.py
```

Writes `report.md` into the data folder (or `--out`), never inside the repository. It answers:

1. Placement and top 4 by coach, app version and comp.
2. For each kind of Engine advice: how often it was followed, and fights and HP in the next three rounds with and without. The report lists what counts as followed.
3. Gold at the start of each stage, missed interest, HP lost per stage.
4. Unreadable rounds and the most frequent right-click corrections per app version.
5. Whether the predicted chances for fights and top 4 come true.
6. The 20 most expensive moments.

Every number comes with its number of cases and a 95 % interval (Wilson for shares, bootstrap by match for averages). Small groups show "too few cases": fewer than 20 matches for match figures, fewer than 30 cases from 10 matches for advice, fewer than 20 cases in a calibration bin.

Two things to keep in mind. The advice comparison is a correlation, not proof. And with 18 comparisons some would look real by chance, so "clear difference" needs the stricter Bonferroni threshold. That keeps false alarms rare, not impossible.

## Try it on made-up data

```sh
python3 auswertung/beispiel.py --folder /tmp/tft-made-up
python3 auswertung/bericht.py --folder /tmp/tft-made-up
```

Following `ROLL` and `place` advice helps in these made-up games. With `--no-effects` nothing helps. The folder gets a `SYNTHETIC` marker, the report says so at the top, and `beispiel.py` refuses the real data folder, the repository and any folder that holds other data.

## Tests

```sh
python3 -m unittest discover -s auswertung/tests
```
