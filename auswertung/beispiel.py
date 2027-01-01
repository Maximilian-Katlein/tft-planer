import argparse
import json
import random
import sys
import uuid
from datetime import datetime, timedelta, timezone

from gemeinsam import REAL_FOLDER, SYNTHETIC_MARK, inside, outside_repo, write_atomic

UNITS = ("garen", "darius", "draven", "olaf", "taric", "kennen", "gragas", "qiyana", "ekko", "braum")
ITEMS = ("da_voidstaff", "da_gargoylestoneplate", "da_hextechgunblade", "da_component_sparringgloves")
COMPS = ("synthetic-comp-a", "synthetic-comp-b", "synthetic-comp-c")
GOLD = ("SAVE", "XP", "LEVEL", "ROLL", "LEVEL_ROLL")
PLANTED = {"ROLL": 0.22, "place": 0.18}
COACH_BONUS = {"engine": 0.14, "normal": 0.0, "sologesang": 0.0}
PLANTED_FIX = ("garen", "darius")


def round_names():
    for number in range(1, 5):
        yield f"1-{number}"
    for stage in range(2, 8):
        for number in range(1, 8):
            yield f"{stage}-{number}"


def unit(name, **where):
    return {"u": name, "s": where.pop("s", 2), "r": None, "c": None, "p": None, "i": [], **where}


def one_match(generator, effects, index, now):
    coach = generator.choice(("engine", "normal", "sologesang"))
    app = generator.choice(("0.27.0", "0.28.0"))
    comp = generator.choice(COMPS)
    skill = generator.uniform(-0.08, 0.08) + (COACH_BONUS[coach] if effects else 0)
    hp, level, xp, gold, streak = 100, 3, 0, 4, 0
    boosts = []
    rounds = []
    for position, name in enumerate(round_names()):
        stage, number = (int(part) for part in name.split("-"))
        do = generator.choice(GOLD)
        if level >= 10 and do in ("LEVEL", "LEVEL_ROLL"):
            do = "SAVE"
        follows = {kind: generator.random() < 0.5 for kind in (do, "buy", "place", "sell", "build")}
        if effects:
            boosts += [(position, PLANTED[k]) for k in (do, "place") if k in PLANTED and follows.get(k)]
        bonus = sum(value for start, value in boosts if position - start < 3)
        if effects:
            bonus -= 0.18
        chance = min(0.97, max(0.03, 0.5 + skill + bonus))
        fights = stage >= 2 and number != 4
        won = (generator.random() < chance) if fights else None

        wanted, placed, sold, item = generator.sample(UNITS, 4)
        row, column = generator.randrange(4), generator.randrange(7)
        built = generator.choice(ITEMS)
        up = follows[do] and do in ("LEVEL", "LEVEL_ROLL")
        bought_xp = 8 if follows[do] and do == "XP" else 0
        rolls = 0
        if do in ("ROLL", "LEVEL_ROLL") and follows[do]:
            rolls = generator.randint(1, 8)
        if do == "SAVE" and not follows[do]:
            rolls = generator.randint(1, 4)
        shop_read = generator.random() > 0.05
        seen_rolls = rolls if shop_read else 0
        end_gold = max(0, gold - 2 * rolls - (4 if up or bought_xp else 0))
        bought = [wanted] if follows["buy"] else []
        board = [
            unit(placed, r=row if follows["place"] else (row + 1) % 4, c=column, i=[built] if follows["build"] else []),
            unit(item, r=(row + 2) % 4, c=(column + 1) % 7),
        ]
        bench = [] if follows["sell"] else [unit(sold, p=2)]
        fixes = []
        if generator.random() < 0.06:
            if app == "0.27.0" and generator.random() < 0.7:
                was, real = PLANTED_FIX
            else:
                was, real = generator.sample(UNITS, 2)
            fixes.append({"was": was, "is": real, "s": 1, "at": "board"})
        entry = {
            "round": name,
            "comp": comp,
            "gold": [gold, end_gold],
            "level": [level, level + 1 if up else level],
            "xp": xp,
            "hp": hp,
            "streak": streak,
            "rolls": seen_rolls,
            "shopRead": shop_read,
            "shops": [[wanted, placed]] if shop_read else [],
            "bought": bought,
            "augments": ["da_synthetic_augment"],
            "board": board,
            "bench": bench,
            "items": [],
            "enemy": [unit(generator.choice(UNITS), r=0, c=0)] if fights else [],
            "advice": [
                {
                    "t": 5,
                    "gold": {"do": do, "n": 10, "level": level + 1 if up or do == "LEVEL" else None, "until": None, "stars": None},
                    "buy": [{"u": wanted, "s": 1, "field": False}],
                    "place": [{"u": placed, "r": row, "c": column, "bench": None, "for": None}],
                    "sell": [{"u": sold, "p": 2}],
                    "build": {"item": built, "u": placed},
                    "hold": None,
                    "share": 0.5,
                }
            ],
            "ai": None,
            "odds": {
                "top4": None,
                "win": None,
                "fight": round(chance, 3),
            },
            "won": won,
            "fixes": fixes,
        }
        rounds.append(entry)
        xp = 0 if up else xp + 2 + bought_xp
        level += 1 if up else 0
        gold = min(80, end_gold + 5 + min(5, end_gold // 10))
        if fights:
            streak = max(1, streak + 1) if won else min(-1, streak - 1)
            if not won:
                hp = max(0, hp - (stage + generator.randint(0, 6)))
        if hp == 0:
            break
    score = len(rounds) + hp / 10 + 25 * skill + generator.uniform(-6, 6)
    day = now - timedelta(days=generator.randrange(60))
    data = {
        "schema": 1,
        "match": str(uuid.UUID(int=generator.getrandbits(128), version=4)),
        "install": str(uuid.UUID(int=generator.getrandbits(128), version=4)),
        "app": app,
        "os": "windows",
        "lang": "en",
        "rank": "gold",
        "patch": "19.2b",
        "coach": [coach],
        "day": day.strftime("%Y-%m-%d"),
        "minutes": 30,
        "placement": None,
        "lastRound": rounds[-1]["round"],
        "level": level,
        "hp": hp,
        "rounds": rounds,
    }
    return score, {"seq": index + 1, "received": day.isoformat(), "synthetic": True, "data": data}


def make(count, seed=1, effects=True, now=None):
    generator = random.Random(seed)
    now = now or datetime.now(timezone.utc)
    played = [one_match(generator, effects, index, now) for index in range(count)]
    ranking = sorted(range(count), key=lambda index: -played[index][0])
    for rank, index in enumerate(ranking):
        data = played[index][1]["data"]
        share = (rank + 0.5) / count
        data["placement"] = 1 + rank * 8 // count
        for entry in data["rounds"]:
            top4 = 0.5 + 0.8 * (0.5 - share) + generator.uniform(-0.1, 0.1)
            entry["odds"]["top4"] = round(min(1.0, max(0.0, top4)), 3)
    return [row for _, row in played]


def write(folder, rows):
    if inside(folder, REAL_FOLDER):
        raise SystemExit("Refused: synthetic data never goes into the real data folder.")
    folder = outside_repo(folder)
    matches = folder / "matches"
    if not (folder / SYNTHETIC_MARK).exists() and (matches.exists() or (folder / "state.json").exists()):
        raise SystemExit("Refused: this folder already holds data that is not marked synthetic.")
    matches.mkdir(parents=True, exist_ok=True)
    write_atomic(folder / SYNTHETIC_MARK, "Made up by beispiel.py. Not real games.\n")
    for row in rows:
        write_atomic(matches / f"{row['data']['match']}.json", json.dumps(row))
    return folder


def main(arguments=None):
    parser = argparse.ArgumentParser(description="Make up match data to try the report on.")
    parser.add_argument("--folder", required=True)
    parser.add_argument("--matches", type=int, default=300)
    parser.add_argument("--seed", type=int, default=1)
    parser.add_argument("--no-effects", action="store_true", help="pure chance: following advice changes nothing")
    options = parser.parse_args(arguments)
    folder = write(options.folder, make(options.matches, options.seed, not options.no_effects))
    print(f"SYNTHETIC: {options.matches} made-up matches in {folder}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
