import argparse
import math
import random
import sys
from collections import Counter, defaultdict
from datetime import datetime, timezone
from statistics import NormalDist

from gemeinsam import REAL_FOLDER, SYNTHETIC_MARK, outside_repo, read_json, write_atomic

MIN_MATCHES = 20
MIN_CASES = 30
MIN_CASE_MATCHES = 10
MIN_BIN = 20
RESAMPLES = 1000
WINDOW = 3
PASSIVE_XP = 2
EXPENSIVE = 20
KINDS = ("SAVE", "XP", "LEVEL", "ROLL", "LEVEL_ROLL", "buy", "place", "sell", "build")
TOO_FEW = "too few cases"

DEFINITIONS = {
    "SAVE": "no reroll was counted and no XP was bought in that round",
    "XP": "XP was bought: the level rose during the round, or XP at the start of the next round is more than "
    f"{PASSIVE_XP} higher",
    "LEVEL": "the level rose during the round to at least the advised level (rose, but not far enough: partial)",
    "ROLL": "at least one reroll was counted",
    "LEVEL_ROLL": "the level rose and at least one reroll was counted (only one of the two: partial)",
    "buy": "every advised unit is in the units bought that round (some of them: partial)",
    "place": "every advised unit stands on the advised hex in the board before the fight (some: partial)",
    "sell": "every advised unit is gone from its bench slot, or from bench and board when no slot was named",
    "build": "the advised item is on the advised unit (on any unit when none was named) on board or bench",
}


def stage_of(name):
    try:
        stage, number = str(name).split("-")
        return int(stage), int(number)
    except ValueError:
        return None


def load(folder):
    latest = {}
    unreadable = 0
    for path in sorted((folder / "matches").glob("*.json")):
        row = read_json(path)
        data = row.get("data") if isinstance(row, dict) else None
        if not isinstance(data, dict) or data.get("schema") != 1 or not isinstance(data.get("rounds"), list):
            unreadable += 1
            continue
        match = str(data.get("match", "")).lower()
        if match not in latest or latest[match].get("seq", 0) < row.get("seq", 0):
            latest[match] = row
    matches = []
    for identifier, row in sorted(latest.items()):
        data = dict(row["data"], match=identifier)
        data["rounds"] = sorted(
            (r for r in data["rounds"] if stage_of(r.get("round"))), key=lambda r: stage_of(r["round"])
        )
        data["synthetic"] = bool(row.get("synthetic"))
        matches.append(data)
    return matches, unreadable


def wilson(successes, cases, z=1.959964):
    if cases == 0:
        return None
    share = successes / cases
    bottom = 1 + z * z / cases
    middle = (share + z * z / (2 * cases)) / bottom
    half = z * math.sqrt(share * (1 - share) / cases + z * z / (4 * cases * cases)) / bottom
    return share, max(0.0, middle - half), min(1.0, middle + half)


def quantile(ordered, share):
    return ordered[min(len(ordered) - 1, max(0, int(round(share * (len(ordered) - 1)))))]


def bootstrap_mean(per_match, seed=1):
    sums = [total for total, count in per_match if count]
    counts = [count for _, count in per_match if count]
    if not counts:
        return None
    generator = random.Random(seed)
    indexes = range(len(counts))
    means = []
    for _ in range(RESAMPLES):
        picked = generator.choices(indexes, k=len(counts))
        means.append(sum(map(sums.__getitem__, picked)) / sum(map(counts.__getitem__, picked)))
    means.sort()
    return sum(sums) / sum(counts), quantile(means, 0.025), quantile(means, 0.975)


def bootstrap_difference(per_match, seed=2):
    rows = [row for row in per_match if row[1] or row[3]]
    columns = [list(column) for column in zip(*rows)] if rows else [[], [], [], []]
    first_sum, first_count, second_sum, second_count = columns
    if not sum(first_count) or not sum(second_count):
        return None
    generator = random.Random(seed)
    indexes = range(len(rows))
    differences = []
    for _ in range(RESAMPLES):
        picked = generator.choices(indexes, k=len(rows))
        a = sum(map(first_count.__getitem__, picked))
        b = sum(map(second_count.__getitem__, picked))
        if a and b:
            differences.append(
                sum(map(first_sum.__getitem__, picked)) / a - sum(map(second_sum.__getitem__, picked)) / b
            )
    differences.sort()
    middle = sum(differences) / len(differences)
    spread = math.sqrt(sum((d - middle) ** 2 for d in differences) / max(1, len(differences) - 1))
    value = sum(first_sum) / sum(first_count) - sum(second_sum) / sum(second_count)
    return value, quantile(differences, 0.025), quantile(differences, 0.975), spread


def percent(value):
    return f"{value * 100:.1f} %"


def share_text(successes, cases, minimum=MIN_CASES):
    if cases < minimum:
        return TOO_FEW
    share, low, high = wilson(successes, cases)
    return f"{percent(share)} [{percent(low)} to {percent(high)}]"


def mean_text(per_match, minimum=MIN_MATCHES, digits=2):
    if sum(1 for _, count in per_match if count) < minimum:
        return TOO_FEW
    mean, low, high = bootstrap_mean(per_match)
    return f"{mean:.{digits}f} [{low:.{digits}f} to {high:.{digits}f}]"


def table(head, rows):
    if not rows:
        return ["No data.", ""]
    lines = ["| " + " | ".join(head) + " |", "|" + "---|" * len(head)]
    lines += ["| " + " | ".join(str(cell) for cell in row) + " |" for row in rows]
    return lines + [""]


def coach_of(match):
    coaches = match.get("coach") or []
    if not coaches:
        return "unknown"
    return coaches[0] if len(coaches) == 1 else "mixed"


def comp_of(match):
    seen = Counter(r["comp"] for r in match["rounds"] if r.get("comp"))
    return sorted(seen.items(), key=lambda item: (-item[1], item[0]))[0][0] if seen else "unknown"


def placements(matches):
    lines = ["## 1. Placement and top 4", ""]
    lines += [
        "One case is one match with a known placement. A match with more than one coach counts as `mixed`. "
        "The comp of a match is the one named in most of its rounds. "
        f"Groups under {MIN_MATCHES} matches show no numbers.",
        "",
    ]
    known = [m for m in matches if m.get("placement")]
    for title, group_of in (("coach", coach_of), ("app version", lambda m: m.get("app") or "unknown"), ("comp", comp_of)):
        groups = defaultdict(list)
        for match in known:
            groups[group_of(match)].append(match["placement"])
        rows = []
        for name, places in sorted(groups.items(), key=lambda item: (-len(item[1]), item[0])):
            rows.append(
                [
                    f"`{name}`",
                    len(places),
                    mean_text([(place, 1) for place in places]),
                    share_text(sum(place <= 4 for place in places), len(places), MIN_MATCHES),
                ]
            )
        lines += [f"### By {title}", ""] + table([title, "matches", "average placement", "top 4"], rows)
    return lines


def follows_on(first, second):
    a, b = stage_of(first["round"]), stage_of(second["round"])
    return (b[0] == a[0] and b[1] == a[1] + 1) or (b[0] == a[0] + 1 and b[1] == 1)


def pair_of(entry, name):
    value = entry.get(name) or [None, None]
    return value[0], value[1]


def has_next(rounds, index):
    return index + 1 < len(rounds) and follows_on(rounds[index], rounds[index + 1])


def xp_bought(rounds, index):
    if not has_next(rounds, index):
        return None
    entry = rounds[index]
    start, end = pair_of(entry, "level")
    if start is None or end is None:
        return None
    if end > start:
        return True
    following = rounds[index + 1]
    later_level = pair_of(following, "level")[0]
    if entry.get("xp") is None or following.get("xp") is None or later_level != end:
        return None
    return following["xp"] - entry["xp"] > PASSIVE_XP


def rolled(entry):
    if (entry.get("rolls") or 0) > 0:
        return True
    return False if entry.get("shopRead") else None


def verdict(results):
    if not results or any(result is None for result in results):
        return "unknown"
    if all(results):
        return "followed"
    return "partial" if any(results) else "ignored"


def gold_followed(rounds, index, gold):
    entry = rounds[index]
    kind = gold.get("do")
    start, end = pair_of(entry, "level")
    level_rose = None if start is None or end is None else end > start
    if kind == "SAVE":
        if not has_next(rounds, index):
            return "unknown"
        spent = (rolled(entry), xp_bought(rounds, index))
        if True in spent:
            return "ignored"
        return "unknown" if None in spent else "followed"
    if kind == "XP":
        return verdict([xp_bought(rounds, index)])
    if kind == "LEVEL":
        if level_rose is None:
            return "unknown"
        if not level_rose:
            return "ignored"
        return "partial" if gold.get("level") and end < gold["level"] else "followed"
    if kind == "ROLL":
        return verdict([rolled(entry)])
    if kind == "LEVEL_ROLL":
        return verdict([level_rose, rolled(entry)])
    return "unknown"


def list_followed(entry, kind, advised):
    board = entry.get("board") or []
    bench = entry.get("bench") or []
    if kind == "buy":
        bought = set(entry.get("bought") or [])
        return verdict([True if a["u"] in bought else (False if entry.get("shopRead") else None) for a in advised])
    if kind == "place":
        if not board:
            return "unknown"
        standing = {(f.get("u"), f.get("r"), f.get("c")) for f in board}
        return verdict([(a["u"], a.get("r"), a.get("c")) in standing for a in advised])
    if not board and not bench:
        return "unknown"
    if kind == "sell":
        results = []
        for a in advised:
            if a.get("p") is None:
                results.append(all(f.get("u") != a["u"] for f in board + bench))
            else:
                results.append(all(f.get("u") != a["u"] or f.get("p") != a["p"] for f in bench))
        return verdict(results)
    return verdict(
        [
            any(
                a["item"] in (f.get("i") or []) and (a.get("u") is None or f.get("u") == a["u"])
                for f in board + bench
            )
            for a in advised
        ]
    )


def judged(rounds, index):
    advice = rounds[index].get("advice") or []
    result = {}
    if advice:
        gold = advice[0].get("gold") or {}
        if gold.get("do") in KINDS:
            detail = " ".join(str(gold[k]) for k in ("do", "n", "level", "until") if gold.get(k) is not None)
            result[gold["do"]] = (gold_followed(rounds, index, gold), detail)
    for kind in ("buy", "place", "sell", "build"):
        for entry in advice:
            advised = entry.get(kind)
            if not advised:
                continue
            advised = advised if isinstance(advised, list) else [advised]
            names = ", ".join(str(a.get("item") or a.get("u")) for a in advised)
            result[kind] = (list_followed(rounds[index], kind, advised), f"{kind} {names}")
            break
    return result


def hp_after(match, index):
    rounds = match["rounds"]
    if index < len(rounds):
        return rounds[index].get("hp")
    return match.get("hp")


def outcome(match, index):
    rounds = match["rounds"]
    window = rounds[index : index + WINDOW]
    fights = [r["won"] for r in window if r.get("won") is not None]
    before = rounds[index].get("hp")
    after = hp_after(match, index + WINDOW)
    lost = None if before is None or after is None else before - after
    return sum(fights), len(fights), lost


def advice_effects(matches):
    cases = {kind: defaultdict(list) for kind in KINDS}
    skipped = {kind: Counter() for kind in KINDS}
    expensive = []
    for number, match in enumerate(matches):
        rounds = match["rounds"]
        for index, entry in enumerate(rounds):
            found = judged(rounds, index)
            if not found:
                continue
            result = outcome(match, index)
            for kind, (state, _) in found.items():
                if state in ("followed", "ignored"):
                    cases[kind][state].append((number, *result))
                else:
                    skipped[kind][state] += 1
            followed = [detail for state, detail in found.values() if state == "followed"]
            before, after = entry.get("hp"), hp_after(match, index + 1)
            if followed and entry.get("won") is False and before is not None and after is not None and before > after:
                expensive.append((before - after, match["match"], entry["round"], "; ".join(followed)))
    expensive.sort(key=lambda item: (-item[0], item[1], stage_of(item[2])))
    return cases, skipped, expensive[:EXPENSIVE]


def per_match(cases, value, weight):
    sums = defaultdict(lambda: [0, 0])
    for case in cases:
        if weight(case):
            sums[case[0]][0] += value(case)
            sums[case[0]][1] += weight(case)
    return sums


def enough(cases, sums):
    return sum(count for _, count in sums.values()) >= MIN_CASES and len(sums) >= MIN_CASE_MATCHES and bool(cases)


def compare(followed, ignored, value, weight):
    first, second = per_match(followed, value, weight), per_match(ignored, value, weight)
    if not enough(followed, first) or not enough(ignored, second):
        return None
    rows = [(*first.get(m, (0, 0)), *second.get(m, (0, 0))) for m in sorted(set(first) | set(second))]
    return bootstrap_difference(rows)


def advice_section(cases, skipped):
    measures = (
        ("fights won", lambda c: c[1], lambda c: c[2], 100, " points"),
        ("HP lost", lambda c: c[3], lambda c: 0 if c[3] is None else 1, 1, " HP"),
    )
    results = {
        (kind, name): compare(cases[kind]["followed"], cases[kind]["ignored"], value, weight)
        for kind in KINDS
        for name, value, weight, _, _ in measures
    }
    tests = sum(1 for result in results.values() if result)
    threshold = NormalDist().inv_cdf(1 - 0.025 / max(1, tests))
    rows, differences = [], []
    for kind in KINDS:
        for state, label in (("followed", "followed"), ("ignored", "not followed")):
            group = cases[kind][state]
            wins, fights = sum(c[1] for c in group), sum(c[2] for c in group)
            lost = per_match(group, lambda c: c[3], lambda c: 0 if c[3] is None else 1)
            enough_fights = len({c[0] for c in group if c[2]}) >= MIN_CASE_MATCHES
            rows.append(
                [
                    kind,
                    label,
                    len(group),
                    len({c[0] for c in group}),
                    fights,
                    share_text(wins, fights) if enough_fights else TOO_FEW,
                    mean_text([tuple(v) for v in lost.values()], MIN_CASE_MATCHES, 1)
                    if sum(v[1] for v in lost.values()) >= MIN_CASES
                    else TOO_FEW,
                ]
            )
        for name, _, _, scale, unit in measures:
            result = results[(kind, name)]
            if not result:
                differences.append([kind, name, TOO_FEW, ""])
                continue
            value, low, high, spread = result
            clear = spread > 0 and abs(value) / spread > threshold
            differences.append(
                [
                    kind,
                    name,
                    f"{value * scale:+.1f}{unit} [{low * scale:+.1f} to {high * scale:+.1f}]",
                    "**clear difference**" if clear else "no clear difference",
                ]
            )
    lines = ["## 2. Was the Engine's advice followed, and what happened next", ""]
    lines += [
        "**This is a correlation, not proof.** People follow advice more often in some situations than in others, "
        "and that alone can make the two groups differ.",
        "",
        "A case is one round with advice of that kind. For gold advice the first advice of the round counts; for "
        "buy, place, sell and build the first advice of the round that names one. Partly followed and unknowable "
        "cases are left out and counted below.",
        "",
        "Followed means:",
        "",
    ]
    lines += [f"- `{kind}`: {DEFINITIONS[kind]}." for kind in KINDS]
    lines += [
        "",
        "`SAVE` and `XP` need the following round to be recorded. Without it the case is unknowable for both "
        "groups, so that the last round of a match cannot count on one side only.",
        "",
        f"The next {WINDOW} rounds are the round of the advice (its fight comes after the advice) and the "
        f"{WINDOW - 1} after it. HP lost is HP at the start of the advice round minus HP {WINDOW} rounds later, or "
        "the last known HP when the match ended sooner.",
        "",
        f"A group needs {MIN_CASES} cases from {MIN_CASE_MATCHES} matches. The Wilson intervals for follow rates "
        "and fights treat rounds as independent, which they are not fully, so they are a little too narrow. The "
        "differences use a bootstrap by match.",
        "",
    ]
    rates = []
    for kind in KINDS:
        followed, ignored = cases[kind]["followed"], cases[kind]["ignored"]
        judged_cases = len(followed) + len(ignored)
        spread = len({c[0] for c in followed + ignored})
        rates.append(
            [
                kind,
                judged_cases,
                spread,
                len(followed),
                share_text(len(followed), judged_cases) if spread >= MIN_CASE_MATCHES else TOO_FEW,
            ]
        )
    lines += ["### How often the advice was followed", ""]
    lines += table(["advice", "cases", "matches", "followed", "follow rate"], rates)
    lines += ["### What happened next", ""]
    lines += table(["advice", "group", "cases", "matches", "fights", "fights won", "HP lost"], rows)
    lines += [
        f"### Followed minus not followed ({tests} comparisons)",
        "",
        "The brackets are 95 % intervals. Because many comparisons are made at once, `clear difference` asks for "
        f"more: the difference must be at least {threshold:.2f} bootstrap standard errors from zero (Bonferroni).",
        "",
    ]
    lines += table(["advice", "measure", "difference", "verdict"], differences)
    lines += table(
        ["advice", "partly followed (left out)", "unknowable (left out)"],
        [[kind, skipped[kind]["partial"], skipped[kind]["unknown"]] for kind in KINDS],
    )
    return lines


def gold_section(matches):
    start_gold = defaultdict(list)
    missing, spent, lost_hp = (defaultdict(lambda: defaultdict(lambda: [0, 0])) for _ in range(3))
    for number, match in enumerate(matches):
        firsts = {}
        for index, entry in enumerate(match["rounds"]):
            stage = stage_of(entry["round"])[0]
            firsts.setdefault(stage, index)
            start, end = pair_of(entry, "gold")
            if stage >= 2 and end is not None:
                missing[stage][number][0] += 5 - min(5, end // 10)
                missing[stage][number][1] += 1
                if start is not None:
                    spent[stage][number][0] += max(0, min(5, start // 10) - min(5, end // 10))
                    spent[stage][number][1] += 1
        stages = sorted(firsts)
        for position, stage in enumerate(stages):
            entry = match["rounds"][firsts[stage]]
            if stage_of(entry["round"])[1] == 1 and pair_of(entry, "gold")[0] is not None:
                start_gold[stage].append((pair_of(entry, "gold")[0], 1))
            before = entry.get("hp")
            if position + 1 < len(stages):
                if stages[position + 1] != stage + 1:
                    continue
                after = match["rounds"][firsts[stages[position + 1]]].get("hp")
            else:
                after = match.get("hp")
            if before is not None and after is not None:
                lost_hp[stage][number] = [before - after, 1]
    rows = []
    for stage in sorted(set(start_gold) | set(missing) | set(lost_hp)):
        cells = [stage, len(start_gold[stage]), mean_text(start_gold[stage], digits=1)]
        for source in (missing, spent, lost_hp):
            values = [tuple(v) for v in source[stage].values()]
            cells += [sum(v[1] for v in values), mean_text(values)]
        rows.append(cells)
    lines = ["## 3. Gold, interest and HP by stage", ""]
    lines += [
        "Gold at stage start is the gold in round 1 of the stage. Missing interest is how far each round ended below "
        "the 5 interest of 50 gold (a round ending on 32 gold misses 2). Interest given up is how much interest the "
        "spending of one round cost, from start to end of that round. HP lost is per match and stage. Averages need "
        f"{MIN_MATCHES} matches. Spending below 50 gold is often right, so missing interest is not a mistake by itself.",
        "",
    ]
    return lines + table(
        [
            "stage",
            "matches",
            "gold at stage start",
            "rounds",
            "missing interest per round",
            "rounds",
            "interest given up per round",
            "matches",
            "HP lost in the stage",
        ],
        rows,
    )


def recognition(matches):
    fixes = defaultdict(Counter)
    rounds = defaultdict(lambda: [0, 0, 0])
    for match in matches:
        version = match.get("app") or "unknown"
        for entry in match["rounds"]:
            for fix in entry.get("fixes") or []:
                fixes[version][(fix.get("was") or "(nothing)", fix.get("is"))] += 1
            if stage_of(entry["round"])[0] >= 2:
                rounds[version][0] += 1
                rounds[version][1] += not entry.get("shopRead")
                rounds[version][2] += not entry.get("board")
    lines = ["## 4. Recognition", "", "### Rounds that could not be read (from stage 2)", ""]
    lines += table(
        ["app version", "rounds", "no readable shop", "no readable board"],
        [
            [f"`{version}`", total, share_text(shop, total), share_text(board, total)]
            for version, (total, shop, board) in sorted(rounds.items())
        ],
    )
    lines += [
        "### Most frequent right-click corrections",
        "",
        "The share is the part of all corrections of that version.",
        "",
    ]
    rows = []
    for version, counts in sorted(fixes.items()):
        total = sum(counts.values())
        for (was, real), count in sorted(counts.items(), key=lambda item: (-item[1], str(item[0])))[:10]:
            rows.append([f"`{version}`", f"`{was}`", f"`{real}`", f"{count} of {total}", share_text(count, total)])
    return lines + table(["app version", "was", "is", "cases", "share"], rows)


def calibration(title, points):
    lines = [f"### {title}", ""]
    errors = defaultdict(lambda: [0, 0])
    bins = [[0, 0.0, 0] for _ in range(10)]
    for number, predicted, happened in points:
        errors[number][0] += (predicted - happened) ** 2
        errors[number][1] += 1
        bucket = bins[min(9, int(predicted * 10))]
        bucket[0] += 1
        bucket[1] += predicted
        bucket[2] += happened
    brier = mean_text([tuple(v) for v in errors.values()], MIN_MATCHES, 3)
    lines += [f"Brier score (0 is perfect, 0.25 is a coin toss): {brier}. Cases: {len(points)} from {len(errors)} matches.", ""]
    rows = []
    for index, (count, total, hits) in enumerate(bins):
        rows.append(
            [
                f"{index * 10} to {index * 10 + 10} %",
                count,
                percent(total / count) if count >= MIN_BIN else TOO_FEW,
                share_text(hits, count, MIN_BIN),
            ]
        )
    return lines + table(["predicted", "cases", "average prediction", "really happened"], rows)


def calibration_section(matches):
    fights, top = [], []
    for number, match in enumerate(matches):
        for entry in match["rounds"]:
            odds = entry.get("odds") or {}
            if odds.get("fight") is not None and entry.get("won") is not None:
                fights.append((number, odds["fight"], int(entry["won"])))
            if odds.get("top4") is not None and match.get("placement"):
                top.append((number, odds["top4"], int(match["placement"] <= 4)))
    lines = ["## 5. Are the predicted chances right", ""]
    lines += [
        f"A bin needs {MIN_BIN} cases. Rounds of one match share their result, above all for top 4, so the "
        "intervals in the tables are too narrow. The Brier interval is a bootstrap by match.",
        "",
    ]
    return lines + calibration("`odds.fight` against the fight result", fights) + calibration(
        "`odds.top4` against the final placement", top
    )


def report(matches, unreadable=0, now=None):
    now = now or datetime.now(timezone.utc)
    synthetic = sum(m["synthetic"] for m in matches)
    lines = ["# TFT-Planer match data report", ""]
    if synthetic:
        lines += [
            f"**SYNTHETIC DATA: {synthetic} of {len(matches)} matches are made up. "
            "Nothing here says anything about real games.**",
            "",
        ]
    days = sorted(m["day"] for m in matches if m.get("day"))
    lines += [
        f"Made on {now:%Y-%m-%d}. {len(matches)} matches, "
        f"{sum(len(m['rounds']) for m in matches)} rounds, "
        f"{len({m.get('install') for m in matches})} installations"
        + (f", played {days[0]} to {days[-1]}" if days else "")
        + ".",
        "",
    ]
    if unreadable:
        lines += [f"{unreadable} files could not be read and were skipped.", ""]
    if not matches:
        return "\n".join(lines + ["No data, so there is nothing to say yet.", ""])
    cases, skipped, expensive = advice_effects(matches)
    lines += placements(matches)
    lines += advice_section(cases, skipped)
    lines += gold_section(matches)
    lines += recognition(matches)
    lines += calibration_section(matches)
    lines += [f"## 6. The {EXPENSIVE} most expensive moments", ""]
    lines += [
        "Advice was followed, the fight was lost, and HP was gone. These are single cases to look at, "
        "not evidence that the advice was wrong.",
        "",
    ]
    lines += table(
        ["HP lost", "match", "round", "followed advice"],
        [[loss, f"`{match}`", name, detail] for loss, match, name, detail in expensive],
    )
    return "\n".join(lines)


def main(arguments=None):
    parser = argparse.ArgumentParser(description="Write the report from the downloaded match data.")
    parser.add_argument("--folder", default=str(REAL_FOLDER))
    parser.add_argument("--out", help="report file, default: report.md in the folder")
    options = parser.parse_args(arguments)
    folder = outside_repo(options.folder)
    matches, unreadable = load(folder)
    name = "report-SYNTHETIC.md" if (folder / SYNTHETIC_MARK).exists() else "report.md"
    out = outside_repo(options.out or folder / name)
    out.parent.mkdir(parents=True, exist_ok=True)
    write_atomic(out, report(matches, unreadable))
    print(f"{len(matches)} matches, report written to {out}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
