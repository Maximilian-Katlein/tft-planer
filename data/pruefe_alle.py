import json
import re
import sys
from collections import Counter
from pathlib import Path

RES = Path(__file__).resolve().parent.parent / "app/Resources"
ANTIHEAL = {"da_redbuff", "da_morellonomicon", "da_sunfirecape"}


def lies(name):
    return json.loads((RES / name).read_text())


def texte(o, pfad=""):
    if isinstance(o, dict):
        for k, v in o.items():
            yield from texte(v, f"{pfad}.{k}")
    elif isinstance(o, list):
        for v in o:
            yield from texte(v, pfad)
    elif isinstance(o, str):
        yield pfad, o


def main():
    daten, alt, strategie = lies("comps_alle.json"), lies("comps.json"), lies("strategie.json")
    items = {i["bild"]: i for i in lies("items.json")}
    frei = {u["unit"]: u["level"] for u in lies("freischalt.json")["units"]}
    comps = daten["comps"]
    fehler, ausnahmen, zahl = [], [], Counter()

    def soll(ok, text):
        zahl["Prüfungen"] += 1
        if not ok:
            fehler.append(text)

    soll([c["quelle"] for c in comps] == list(strategie["comps"]), "Reihenfolge weicht von strategie.json ab")
    soll(len({c["name"] for c in comps}) == len(comps), "Namen doppelt")
    soll(len({c["en"]["name"] for c in comps}) == len(comps), "englische Namen doppelt")
    alte = {c["quelle"]: c for c in alt["comps"]}
    for c in comps:
        n, q = c["name"], c["quelle"]
        ziel = comps[c["pivotZu"]]
        soll(strategie["comps"][ziel["quelle"]]["stufe"] in ("S", "A"), f"{n}: Pivot unter A-Tier")
        if q in alte:
            a = alte[q]
            soll({**c, "pivotZu": 0} == {**a, "pivotZu": 0}, f"{n}: nicht unverändert übernommen")
            soll(ziel["quelle"] == alt["comps"][a["pivotZu"]]["quelle"], f"{n}: pivotZu zeigt woanders hin")
        else:
            soll(ziel["items"][0]["unit"]["name"] != c["items"][0]["unit"]["name"], f"{n}: Pivot hat denselben Carry")
        soll(len(c["board"]) <= 10 and len(c["code"]) == 40, f"{n}: Board oder Code")
        soll(len(c["items"]) >= 2 and all(len(k["items"]) == 3 for k in c["items"][:2]), f"{n}: Carry oder Tank ohne drei Items")
        plan = [i["bild"] for i in c["itemplan"]["reihenfolge"]]
        soll(len(plan) == 5 and all(items[b].get("aus") for b in plan), f"{n}: Reihenfolge")
        soll(sum(b in ANTIHEAL for b in plan) <= 1, f"{n}: zwei Anti-Heal-Items")
        soll(all(items[i["bild"]]["art"] == "komponente" for i in c["itemplan"]["komponenten"]), f"{n}: Komponenten")
        bretter = [("Endboard", c["board"], c["aufstellung"], c["items"])] + [(p["ab"], p["board"], p["aufstellung"], p["halter"]) for p in c["phasen"]]
        for wo, brett, auf, halter in bretter:
            units = [u["bild"] for u in brett]
            soll(len(units) == len(set(units)) and len(units) <= 10, f"{n} {wo}: Units doppelt oder zu viele")
            soll(sorted(units) == sorted(p["bild"] for p in auf), f"{n} {wo}: Aufstellung passt nicht zum Board")
            soll(len({(p["row"], p["col"]) for p in auf}) == len(auf) and all(0 <= p["row"] <= 3 and 0 <= p["col"] <= 6 for p in auf), f"{n} {wo}: Hexfelder")
            soll(all(k["unit"]["bild"] in units for k in halter), f"{n} {wo}: Halter nicht auf dem Board")
            garg = {k["unit"]["bild"] for k in halter if any(i["bild"] == "da_gargoylestoneplate" for i in k["items"])}
            soll(all(p["row"] == 0 for p in auf if p["bild"] in garg), f"{n} {wo}: Gargoyle nicht vorn")
        for p in c["phasen"]:
            lv = re.search(r"Level (\d+)", p["kurz"])
            units = p["board"]
            if lv and int(lv[1]) >= 5:
                soll(len(units) == int(lv[1]) or int(lv[1]) < 7 and q in alte, f"{n} {p['ab']}: {p['kurz']} mit {len(units)} Units")
            teuer = [u["name"] for u in units if u["kosten"] >= 4]
            if lv and int(lv[1]) < 7 or not lv and p["ab"] < "4":
                soll(not teuer, f"{n} {p['ab']}: {teuer} vor Level 7")
            if lv and q not in alte:
                gesperrt = [u["name"] for u in units if frei.get(u["bild"], 0) > int(lv[1])]
                soll(not gesperrt, f"{n} {p['ab']}: noch nicht freischaltbar {gesperrt}")
        soll(sorted(u["bild"] for u in c["phasen"][-1]["board"]) == sorted(u["bild"] for u in c["board"]) or q in alte, f"{n}: letzte Phase ist nicht das Endboard")
        for pfad, t in texte({k: v for k, v in c.items() if k not in ("code", "quelle")}):
            if not pfad.endswith((".bild", ".ab")):
                soll("\u2014" not in t and "\u2013" not in t, f"{n}{pfad}: Gedankenstrich")
        for u in {u["bild"] for _, b, _, _ in bretter for u in b}:
            soll((RES / "img" / f"{u}.webp").is_file(), f"Bild fehlt: {u}")
        for _, t in texte([c["items"], c["itemplan"], [p["halter"] for p in c["phasen"]]]):
            if t.startswith("da_"):
                soll(t in items and (RES / "img" / f"{t}.webp").is_file(), f"Item fehlt: {t}")
        carry = c["items"][0]["unit"]["bild"]
        reichweite = {"draven", "kaisa", "vayne", "kayle", "ahri", "yuumi", "jinx", "xayah", "jhin", "senna", "malzahar", "bard", "zeri", "sona", "aphelios", "ezreal", "ziggs", "karthus", "lulu", "gwen", "mordekaiser", "graves", "aurora"}
        for p in c["aufstellung"]:
            if p["bild"] == carry:
                zahl["Carrys"] += 1
                if p["row"] >= 2:
                    zahl["Carry hinten"] += 1
                else:
                    ausnahmen.append(f"{n}: Carry {p['name']} in Reihe {p['row']}" + (" (Fernkampf)" if carry in reichweite else ""))
            if p["bild"] == c["items"][-1 if q in alte else 1]["unit"]["bild"]:
                zahl["Tanks"] += 1
                if p["row"] <= 1:
                    zahl["Tank vorn"] += 1
                else:
                    ausnahmen.append(f"{n}: Tank {p['name']} in Reihe {p['row']}")
    print(dict(zahl))
    print("Ausnahmen Aufstellung:", *ausnahmen, sep="\n  ")
    print(len(fehler), "Fehler", *fehler[:60], sep="\n  ")
    return bool(fehler)


if __name__ == "__main__":
    sys.exit(main())
