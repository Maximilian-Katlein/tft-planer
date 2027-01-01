import json
import tempfile
import unittest
from datetime import datetime, timezone
from pathlib import Path

import helpers
import beispiel
import bericht
import gemeinsam

NOW = datetime(2027, 1, 1, tzinfo=timezone.utc)


def loaded(rows):
    matches = []
    for row in rows:
        data = json.loads(json.dumps(row["data"]))
        data["synthetic"] = True
        matches.append(data)
    return matches


def differences(matches):
    text = bericht.report(matches, now=NOW)
    table = text.split("### Followed minus not followed")[1].split("| advice | partly followed")[0]
    found = {}
    for line in table.splitlines():
        cells = [cell.strip() for cell in line.strip("|").split("|")]
        if len(cells) == 4 and cells[0] in bericht.KINDS:
            found[(cells[0], cells[1])] = (cells[2], cells[3])
    return found


def claimed(matches):
    return {key for key, (_, verdict) in differences(matches).items() if "**clear" in verdict}


class Intervals(unittest.TestCase):
    def test_wilson_matches_the_textbook_value(self):
        share, low, high = bericht.wilson(8, 10)
        self.assertEqual(share, 0.8)
        self.assertAlmostEqual(low, 0.4902, places=3)
        self.assertAlmostEqual(high, 0.9433, places=3)
        self.assertEqual(bericht.wilson(0, 10)[1], 0.0)
        self.assertIsNone(bericht.wilson(0, 0))

    def test_bootstrap_is_by_match(self):
        same = bericht.bootstrap_mean([(6, 3), (4, 2)] * 20)
        self.assertEqual(same, (2.0, 2.0, 2.0))
        mean, low, high = bericht.bootstrap_mean([(100, 100), (0, 100)] * 15)
        self.assertEqual(mean, 0.5)
        self.assertLess(low, 0.4)
        self.assertGreater(high, 0.6)
        self.assertEqual(bericht.bootstrap_mean([(1, 1), (3, 1)] * 20), bericht.bootstrap_mean([(1, 1), (3, 1)] * 20))

    def test_small_numbers_show_no_value(self):
        self.assertEqual(bericht.share_text(5, 29), bericht.TOO_FEW)
        self.assertEqual(bericht.mean_text([(1, 1)] * 19), bericht.TOO_FEW)
        self.assertNotEqual(bericht.share_text(5, 30), bericht.TOO_FEW)


def entry(**values):
    base = {
        "round": "3-2",
        "gold": [30, 30],
        "level": [5, 5],
        "xp": 2,
        "hp": 80,
        "rolls": 0,
        "shopRead": True,
        "shops": [],
        "bought": [],
        "board": [{"u": "garen", "r": 0, "c": 1, "i": ["da_voidstaff"]}],
        "bench": [{"u": "lillia", "p": 2, "i": []}],
        "advice": [],
    }
    return {**base, **values}


def later(**values):
    return entry(round="3-3", xp=4, **values)


class Followed(unittest.TestCase):
    def gold(self, kind, first, second=None, level=None):
        rounds = [first] + ([second] if second else [])
        return bericht.gold_followed(rounds, 0, {"do": kind, "level": level})

    def test_level_and_xp(self):
        self.assertEqual(self.gold("LEVEL", entry(level=[5, 6]), level=6), "followed")
        self.assertEqual(self.gold("LEVEL", entry(level=[5, 6]), level=7), "partial")
        self.assertEqual(self.gold("LEVEL", entry(), level=6), "ignored")
        self.assertEqual(self.gold("LEVEL", entry(level=[5, None])), "unknown")
        self.assertEqual(self.gold("XP", entry(), later()), "ignored")
        self.assertEqual(self.gold("XP", entry(), entry(round="3-3", xp=8)), "followed")
        self.assertEqual(self.gold("XP", entry(level=[5, 6]), later()), "followed")
        self.assertEqual(self.gold("XP", entry(level=[5, 6])), "unknown")
        self.assertEqual(self.gold("XP", entry()), "unknown")
        self.assertEqual(self.gold("XP", entry(), entry(round="4-5", xp=20)), "unknown")

    def test_rolls_and_saving(self):
        self.assertEqual(self.gold("ROLL", entry(rolls=2)), "followed")
        self.assertEqual(self.gold("ROLL", entry()), "ignored")
        self.assertEqual(self.gold("ROLL", entry(shopRead=False)), "unknown")
        self.assertEqual(self.gold("SAVE", entry(), later()), "followed")
        self.assertEqual(self.gold("SAVE", entry(rolls=1), later()), "ignored")
        self.assertEqual(self.gold("SAVE", entry(level=[5, 6]), later()), "ignored")
        self.assertEqual(self.gold("SAVE", entry(shopRead=False), later()), "unknown")
        self.assertEqual(self.gold("SAVE", entry(rolls=1)), "unknown")
        self.assertEqual(self.gold("LEVEL_ROLL", entry(level=[5, 6], rolls=3)), "followed")
        self.assertEqual(self.gold("LEVEL_ROLL", entry(level=[5, 6])), "partial")
        self.assertEqual(self.gold("LEVEL_ROLL", entry()), "ignored")

    def test_units_and_items(self):
        check = bericht.list_followed
        self.assertEqual(check(entry(bought=["garen"]), "buy", [{"u": "garen"}]), "followed")
        self.assertEqual(check(entry(bought=["garen"]), "buy", [{"u": "garen"}, {"u": "olaf"}]), "partial")
        self.assertEqual(check(entry(), "buy", [{"u": "garen"}]), "ignored")
        self.assertEqual(check(entry(shopRead=False), "buy", [{"u": "garen"}]), "unknown")
        self.assertEqual(check(entry(), "place", [{"u": "garen", "r": 0, "c": 1}]), "followed")
        self.assertEqual(check(entry(), "place", [{"u": "garen", "r": 1, "c": 1}]), "ignored")
        self.assertEqual(check(entry(board=[]), "place", [{"u": "garen", "r": 0, "c": 1}]), "unknown")
        self.assertEqual(check(entry(), "sell", [{"u": "lillia", "p": 2}]), "ignored")
        self.assertEqual(check(entry(bench=[]), "sell", [{"u": "lillia", "p": 2}]), "followed")
        self.assertEqual(check(entry(), "sell", [{"u": "garen", "p": None}]), "ignored")
        self.assertEqual(check(entry(board=[], bench=[]), "sell", [{"u": "lillia", "p": 2}]), "unknown")
        self.assertEqual(check(entry(), "build", [{"item": "da_voidstaff", "u": "garen"}]), "followed")
        self.assertEqual(check(entry(), "build", [{"item": "da_voidstaff", "u": None}]), "followed")
        self.assertEqual(check(entry(), "build", [{"item": "da_voidstaff", "u": "lillia"}]), "ignored")

    def test_the_first_advice_of_a_round_counts(self):
        advice = [
            {"gold": {"do": "ROLL"}, "buy": [], "place": [], "sell": [], "build": None},
            {"gold": {"do": "SAVE"}, "buy": [{"u": "garen"}], "place": [], "sell": [], "build": None},
        ]
        found = bericht.judged([entry(rolls=2, bought=["garen"], advice=advice)], 0)
        self.assertEqual(sorted(found), ["ROLL", "buy"])
        self.assertEqual(found["ROLL"][0], "followed")


class PlantedEffects(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.matches = loaded(beispiel.make(300, seed=1, now=NOW))
        cls.text = bericht.report(cls.matches, now=NOW)

    def test_planted_effects_are_found_and_nothing_else(self):
        found = claimed(self.matches)
        expected = {(kind, measure) for kind in beispiel.PLANTED for measure in ("fights won", "HP lost")}
        self.assertEqual(found, expected)
        table = differences(self.matches)
        self.assertTrue(table[("ROLL", "fights won")][0].startswith("+"))
        self.assertTrue(table[("ROLL", "HP lost")][0].startswith("-"))

    def test_engine_coach_places_better(self):
        average = {}
        for coach in ("engine", "normal"):
            places = [m["placement"] for m in self.matches if m["coach"] == [coach]]
            average[coach] = sum(places) / len(places)
        self.assertLess(average["engine"], average["normal"] - 0.5)

    def test_planted_correction_leads_its_version(self):
        section = self.text.split("### Most frequent right-click corrections")[1]
        first = next(line for line in section.splitlines() if line.startswith("| `0.27.0`"))
        self.assertIn("| `garen` | `darius` |", first)

    def test_the_report_is_labelled_and_complete(self):
        self.assertIn("SYNTHETIC DATA: 300 of 300", self.text)
        for number in range(1, 7):
            self.assertIn(f"\n## {number}. ", self.text)
        self.assertIn("correlation, not proof", self.text)
        for kind in bericht.KINDS:
            self.assertIn(f"- `{kind}`: ", self.text)

    def test_follow_rates_come_with_cases_and_an_interval(self):
        section = self.text.split("### How often the advice was followed")[1].split("### What happened next")[0]
        rows = {}
        for line in section.splitlines():
            cells = [cell.strip() for cell in line.strip("|").split("|")]
            if len(cells) == 5 and cells[0] in bericht.KINDS:
                rows[cells[0]] = cells[1:]
        self.assertEqual(sorted(rows), sorted(bericht.KINDS))
        cases, _, _ = bericht.advice_effects(self.matches)
        for kind, (total, _, followed, rate) in rows.items():
            self.assertEqual(int(total), len(cases[kind]["followed"]) + len(cases[kind]["ignored"]))
            self.assertEqual(int(followed), len(cases[kind]["followed"]))
            self.assertAlmostEqual(float(rate.split(" %")[0]), 100 * int(followed) / int(total), delta=0.06)
            self.assertIn("[", rate)

    def test_expensive_moments(self):
        _, _, expensive = bericht.advice_effects(self.matches)
        self.assertEqual(len(expensive), 20)
        losses = [item[0] for item in expensive]
        self.assertEqual(losses, sorted(losses, reverse=True))
        by_id = {m["match"]: m for m in self.matches}
        for _, match, name, _ in expensive:
            self.assertIs(next(r for r in by_id[match]["rounds"] if r["round"] == name)["won"], False)


class NoEffects(unittest.TestCase):
    def test_chance_data_gets_no_claim(self):
        for seed in (1, 2, 3, 4, 5):
            with self.subTest(seed=seed):
                self.assertEqual(claimed(loaded(beispiel.make(120, seed=seed, effects=False, now=NOW))), set())


class SmallAndBroken(unittest.TestCase):
    def test_few_matches_give_no_trend(self):
        matches = loaded(beispiel.make(5, seed=1, now=NOW))
        text = bericht.report(matches, now=NOW)
        placement = text.split("## 2.")[0]
        self.assertIn(bericht.TOO_FEW, placement)
        self.assertNotIn(" to ", "".join(line for line in placement.splitlines() if line.startswith("| `")))
        self.assertTrue(all(value == bericht.TOO_FEW for value, _ in differences(matches).values()))

    def test_no_data(self):
        self.assertIn("No data", bericht.report([], now=NOW))

    def test_matches_with_only_unknown_values(self):
        data = {"schema": 1, "match": "x", "rounds": [{"round": "1-2", "gold": [None, None], "odds": None}]}
        data["synthetic"] = False
        text = bericht.report([data], now=NOW)
        self.assertNotIn("SYNTHETIC", text)

    def test_loading_skips_broken_files_and_keeps_the_newest_copy(self):
        with tempfile.TemporaryDirectory() as folder:
            matches = Path(folder) / "matches"
            matches.mkdir()
            data = {"schema": 1, "match": "AA", "rounds": [], "placement": 2}
            (matches / "a.json").write_text(json.dumps({"seq": 1, "data": data}))
            (matches / "b.json").write_text(json.dumps({"seq": 2, "data": {**data, "match": "aa", "placement": 5}}))
            (matches / "c.json").write_text("{broken")
            found, unreadable = bericht.load(Path(folder))
            self.assertEqual((len(found), found[0]["placement"], unreadable), (1, 5, 1))


class WhereFilesMayGo(unittest.TestCase):
    def test_synthetic_data_stays_out_of_real_folder_and_repository(self):
        for target in (gemeinsam.REAL_FOLDER, gemeinsam.REAL_FOLDER / "inner", gemeinsam.REPO / "auswertung" / "x"):
            with self.assertRaises(SystemExit):
                beispiel.write(target, [])
        self.assertFalse((gemeinsam.REPO / "auswertung" / "x").exists())

    def test_synthetic_data_is_not_mixed_into_other_data(self):
        with tempfile.TemporaryDirectory() as folder:
            (Path(folder) / "matches").mkdir()
            with self.assertRaises(SystemExit):
                beispiel.write(folder, [])

    def test_report_is_marked_and_kept_outside_the_repository(self):
        with tempfile.TemporaryDirectory() as folder:
            beispiel.write(folder, beispiel.make(3, now=NOW))
            self.assertEqual(bericht.main(["--folder", folder]), 0)
            self.assertIn("SYNTHETIC", (Path(folder) / "report-SYNTHETIC.md").read_text())
            with self.assertRaises(SystemExit):
                bericht.main(["--folder", folder, "--out", str(gemeinsam.REPO / "report.md")])
            self.assertFalse((gemeinsam.REPO / "report.md").exists())


if __name__ == "__main__":
    unittest.main()
