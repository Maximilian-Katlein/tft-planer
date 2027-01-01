import json
import math
import re
import sys
import urllib.parse
from collections import Counter, defaultdict
from pathlib import Path

from build_strategie import bilder, eingebettet, key, lade

DATA = Path(__file__).resolve().parent
RES = DATA.parent / "app/Resources"
ZIEL = RES / "comps_alle.json"


def lies(name):
    return json.loads((RES / name).read_text())


STRATEGIE = lies("strategie.json")
ALT = lies("comps.json")
UNITS = STRATEGIE["units"]
ITEMS = {i["bild"]: i for i in lies("items.json")}
TRAITS = lies("traits.json")["units"]
FREI = {u["unit"]: u for u in lies("freischalt.json")["units"]}
IDS = {re.sub(r"^da_(19_)?|19(_indie)?$", "", k.lower()): v for k, v in json.loads((DATA / "champion_ids_set19.json").read_text()).items()}

ANTIHEAL = {"da_redbuff", "da_morellonomicon", "da_sunfirecape"}
GARGOYLE = "da_gargoylestoneplate"
ABWEHR = {"da_gargoylestoneplate", "da_warmogsarmor", "da_bramblevest", "da_dragonsclaw", "da_crownguard", "da_sunfirecape",
          "da_spiritvisage", "da_steadfastheart", "da_protectorsvow", "da_evenshroud",
          "da_artifact_theindomitable", "da_artifact_hullcrusher", "da_artifact_aegisofdawn", "da_artifact_aegisofdusk"}
ERSATZ_TANK = [GARGOYLE, "da_warmogsarmor", "da_dragonsclaw"]
KURZNAME = {"da_component_tearofthegoddess": "Tear", "da_component_needlesslylargerod": "Rod",
            "da_component_giantsbelt": "Belt", "da_component_negatroncloak": "Cloak"}


def guides(quelle=None):
    if quelle:
        text = Path(quelle).read_text()
        if text.lstrip().startswith(("[", "{")):
            roh = json.loads(text)
            return roh["guides"] if isinstance(roh, dict) else roh
    else:
        text = lade("/tierlist/comps")
    return eingebettet(text, "/api/tierlist/comps")["guides"]


def kosten(u):
    return UNITS.get(u, {}).get("kosten", 0)


def name(u):
    return UNITS[u]["name"]


def unit(u):
    return {"name": name(u), "bild": u, "kosten": kosten(u)}


def item(b):
    return {"name": ITEMS[b]["name"], "bild": b}


def stamm(b):
    return ITEMS[b].get("stamm", b)


def gegenstaende(u):
    return [i.lower() for i in u.get("items") or [] if i.lower() in ITEMS]


def herstellbar(b):
    return bool(ITEMS[b].get("aus"))


def abwehr(items):
    return sum(stamm(b) in ABWEHR for b in items)


def und(namen, wort="und"):
    namen = list(namen)
    return namen[0] if len(namen) == 1 else ", ".join(namen[:-1]) + f" {wort} " + namen[-1]


def rollen(alle):
    reihen = defaultdict(list)
    for g in alle:
        for u in g["finalComp"]:
            reihen[key(u["apiName"])].append(u["boardIndex"] // 7)
    return {u: sorted(r)[len(r) // 2] <= 1 for u, r in reihen.items()}


class Bau:
    def __init__(self, g, vorn):
        self.g, self.vorn = g, vorn
        self.slug = g["compSlug"]
        self.hinweise = []
        final = {}
        for u in g["finalComp"]:
            k = key(u["apiName"])
            if kosten(k) == 0:
                continue
            alt = final.get(k)
            if alt is None or len(gegenstaende(u)) > len(alt["items"]):
                final[k] = {"items": gegenstaende(u), "platz": u["boardIndex"], "sterne": u.get("stars") or 2}
        self.final = final
        self.frueh = {key(u["apiName"]): {"items": gegenstaende(u), "sterne": u.get("stars") or 2}
                      for u in g.get("earlyComp") or [] if kosten(key(u["apiName"])) > 0}
        self.waehle_carry()
        self.waehle_tank()
        self.dritter = next((u for u in sorted(final, key=lambda u: (abwehr(final[u]["items"]), -kosten(u)))
                             if u not in (self.carry, self.tank) and len(final[u]["items"]) >= 3), None)
        self.board = list(final)
        while len(self.board) > 10:
            weg = min((u for u in self.board if not final[u]["items"]), key=lambda u: (kosten(u), u))
            self.board.remove(weg)
            self.hinweise.append(f"{name(weg)} fehlt im Endboard, mehr als zehn Units")
        self.plan_items()

    def waehle_carry(self):
        f = self.final
        haupt = key((self.g.get("mainChampion") or {}).get("apiName", ""))
        if haupt in f and f[haupt]["items"]:
            self.carry = haupt
        else:
            self.carry = max(f, key=lambda u: (len(f[u]["items"]) >= 3, -abwehr(f[u]["items"]), f[u]["platz"] // 7, kosten(u)))
            self.hinweise.append(f"Carry {name(self.carry)} statt Hauptfigur {haupt}")
        items = list(f[self.carry]["items"])[:3]
        if len(items) < 3:
            for b in STRATEGIE["items"].get(self.carry, []):
                if len(items) < 3 and b in ITEMS and b not in items and herstellbar(b) and b not in ANTIHEAL:
                    items.append(b)
            self.hinweise.append(f"Carry {name(self.carry)}: Items ergänzt")
        self.carry_items = items

    def waehle_tank(self):
        f = self.final
        rest = [u for u in f if u != self.carry]
        def wert(u):
            return (abwehr(f[u]["items"]) >= 2, f[u]["platz"] // 7 <= 1, abwehr(f[u]["items"]), len(f[u]["items"]), self.vorn.get(u, False), kosten(u))
        self.tank = max(rest, key=wert)
        items = list(f[self.tank]["items"])[:3]
        if len(items) < 3 or abwehr(items) < 2:
            if abwehr(items) < 2:
                items = [b for b in items if stamm(b) in ABWEHR]
            vorschlag = [b for b in STRATEGIE["items"].get(self.tank, []) if stamm(b) in ABWEHR] + ERSATZ_TANK
            for b in vorschlag:
                if len(items) < 3 and b in ITEMS and b not in items and herstellbar(b) and not (b in ANTIHEAL and ANTIHEAL & set(items + self.carry_items)):
                    items.append(b)
            self.hinweise.append(f"Tank {name(self.tank)}: Items ergänzt")
        self.tank_items = items

    def plan_items(self):
        karussell = [c["apiName"].lower() for c in self.g.get("carousel") or []]
        rang = lambda b: karussell.index(b) if b in karussell else len(karussell)
        c = sorted([b for b in self.carry_items if herstellbar(b)], key=rang)
        t = sorted([b for b in self.tank_items if herstellbar(b)], key=rang)
        folge = c[:2] + t[:1] + c[2:] + t[1:]
        if self.dritter:
            folge += [b for b in self.final[self.dritter]["items"] if herstellbar(b)]
        folge += [b for u in (self.carry, self.tank) for b in STRATEGIE["items"].get(u, []) if b in ITEMS and herstellbar(b)]
        folge += ERSATZ_TANK
        plan, heil = [], False
        for b in folge:
            if len(plan) == 5:
                break
            if b in ANTIHEAL:
                if heil:
                    continue
                heil = True
            plan.append(b)
        self.plan = plan
        teile = [t for b in plan for t in ITEMS[b]["aus"]]
        self.komponenten = sorted(teile, key=rang)[:6]
        start = [b for b in karussell if b in ITEMS and ITEMS[b]["art"] == "komponente"] + self.komponenten
        self.start = list(dict.fromkeys(start))[:3]

    def folge(self, items):
        return sorted(items, key=lambda b: self.plan.index(b) if b in self.plan else len(self.plan))

    def alternativen(self):
        aus = []
        for a in self.g.get("altBuilds") or []:
            u, items = key(a["apiName"]), gegenstaende(a)[:3]
            if u in self.board and len(items) == 3:
                aus.append((u, items))
        for u, eigene in ((self.carry, self.carry_items), (self.tank, self.tank_items)):
            if len(aus) >= 2:
                break
            andere = [b for b in STRATEGIE["items"].get(u, []) if b in ITEMS and herstellbar(b) and b not in eigene]
            gemischt = (andere + [b for b in eigene if herstellbar(b)])[:3]
            heil = [b for b in gemischt if b in ANTIHEAL]
            gemischt = [b for b in gemischt if b not in heil[1:]]
            if andere and len(gemischt) == 3 and sorted(gemischt) != sorted(eigene):
                aus.append((u, gemischt))
        return [{"unit": unit(u), "items": [item(b) for b in items]} for u, items in aus[:2]]

    def stufen(self):
        k = kosten(self.carry)
        reroll = "Reroll" in self.g["style"]
        if reroll and k == 1:
            return "reroll", 5, [("2-1", "Sammeln", 0), ("3-2", "Rollen", 5), ("4-2", "Leveln", 6), ("4-5", "Leveln", 7), ("5-1", "Leveln", 8)]
        if reroll and k == 2:
            return "reroll", 6, [("2-1", "Sammeln", 0), ("2-5", "Leveln", 5), ("3-2", "Rollen", 6), ("4-2", "Leveln", 7), ("5-1", "Leveln", 8)]
        if reroll and k == 3:
            return "reroll", 7, [("2-1", "Sammeln", 0), ("2-5", "Leveln", 5), ("3-2", "Leveln", 6), ("4-1", "Rollen", 7), ("5-1", "Leveln", 8)]
        if "9" in self.g["style"]:
            return "fast9", 9, [("2-1", "Sammeln", 0), ("2-5", "Leveln", 5), ("3-2", "Leveln", 6), ("4-1", "Leveln", 7), ("4-2", "Leveln", 8), ("5-2", "Rollen", 9)]
        return "fast8", 8, [("2-1", "Sammeln", 0), ("2-5", "Leveln", 5), ("3-2", "Leveln", 6), ("4-1", "Leveln", 7), ("4-2", "Rollen", 8), ("5-2", "Leveln", 9)]

    def erlaubt(self, u, level):
        k = kosten(u)
        if k == 0 or FREI.get(u, {}).get("level", 0) > level:
            return False
        return k <= 2 if level <= 4 else k <= 3 if level <= 6 else k <= 4 if level == 7 else True

    def ist_vorn(self, u):
        if u in self.final:
            return self.final[u]["platz"] // 7 <= 1
        return self.vorn.get(u, abwehr(STRATEGIE["items"].get(u, [])[:3]) >= 2)

    def brett(self, level, vorher):
        halter = [u for u, d in self.frueh.items() if d["items"]]
        traits = Counter(t for u in self.board for t in TRAITS.get(u, []))
        fueller = sorted((u for u in UNITS if kosten(u) > 0 and TRAITS.get(u) and u not in FREI and u != "tibbers"), key=lambda u: (-sum(traits[t] for t in TRAITS[u]), kosten(u), u))
        kern = [u for u in (self.tank, self.carry) if u in self.board]
        rest = sorted((u for u in self.board if u not in kern), key=lambda u: (kosten(u) >= 5, level <= 6 and u not in vorher, not self.final[u]["items"], u not in vorher, u not in self.frueh, kosten(u)))
        uebergang = [] if self.carry in vorher or (self.carry in self.board and self.erlaubt(self.carry, level)) else halter
        spaeter = [u for u in rest if level <= 6 and u not in vorher and kosten(u) >= (3 if level <= 5 else 4)]
        folge = kern + uebergang + [u for u in rest if u not in spaeter] + [u for u in vorher if u not in self.board] + list(self.frueh) + spaeter + fueller
        folge = [u for u in dict.fromkeys(folge) if self.erlaubt(u, level)]
        folge = self.ohne_doppelte(folge)
        wahl = folge[:level]
        for vorne, soll in ((True, math.ceil(level * 0.4)), (False, 2)):
            while sum(self.ist_vorn(u) == vorne for u in wahl) < soll:
                neu = next((u for u in folge if u not in wahl and self.ist_vorn(u) == vorne and (u in self.board or u in self.frueh)), None) \
                    or next((u for u in folge if u not in wahl and self.ist_vorn(u) == vorne), None)
                weg = next((u for u in reversed(wahl) if self.ist_vorn(u) != vorne and u not in kern), None)
                if not neu or not weg:
                    break
                wahl[wahl.index(weg)] = neu
        return wahl

    def ohne_doppelte(self, folge):
        namen, aus = set(), []
        for u in folge:
            if name(u) not in namen:
                namen.add(name(u))
                aus.append(u)
        return aus

    def aufstellung(self, brett, halter, sterne):
        plaetze, belegt = {}, set()
        for u in brett:
            if u in self.final:
                slot = divmod(self.final[u]["platz"], 7)
                if slot not in belegt:
                    plaetze[u] = slot
                    belegt.add(slot)
        for u in brett:
            if u in plaetze:
                continue
            reihen = (0, 1) if self.ist_vorn(u) else (3, 2)
            spalten = (3, 2, 4, 1, 5, 0, 6) if self.ist_vorn(u) else (1, 5, 0, 6, 2, 4, 3)
            slot = next((r, c) for r in reihen + (1, 2, 0, 3) for c in spalten if (r, c) not in belegt)
            plaetze[u] = slot
            belegt.add(slot)
        traeger = [u for u, items in halter.items() if any(stamm(b) == GARGOYLE for b in items)]
        for u in traeger:
            r, c = plaetze[u]
            if r == 0:
                continue
            vorn = {s: n for n, s in plaetze.items() if s[0] == 0}
            frei = next((s for s in (3, 2, 4, 1, 5) if (0, s) not in vorn), None)
            if frei is not None:
                plaetze[u] = (0, frei)
            else:
                tausch = next(n for s, n in sorted(vorn.items(), key=lambda x: abs(x[0][1] - 3)) if n not in traeger)
                plaetze[u], plaetze[tausch] = plaetze[tausch], plaetze[u]
        aus = []
        for u in brett:
            r, c = plaetze[u]
            traegt = len(halter.get(u, []))
            rolle = "carry" if u == self.carry or (r >= 2 and traegt >= 2 and abwehr(halter[u]) < 2) else "tank" if r <= 1 else "support"
            aus.append({**unit(u), "row": r, "col": c, "rolle": rolle, "sterne": sterne(u)})
        return aus

    def traeger(self, brett, vorne, belegt, wunsch):
        for u in wunsch:
            if u in brett and u not in belegt:
                return u
        frei = [u for u in brett if u not in belegt and u != self.carry]
        passend = [u for u in frei if self.ist_vorn(u) == vorne] or frei
        return max(passend, key=lambda u: (u in self.final, u in self.frueh, kosten(u)))

    def phasen(self):
        art, ziel_level, plan = self.stufen()
        roll = next((i for i, p in enumerate(plan) if p[1] == "Rollen"), len(plan) - 1)
        carry_vorn = self.ist_vorn(self.carry)
        aus, vorher, halt_c, halt_t, genannt = [], [], None, None, set()
        for i, (ab, aktion, level) in enumerate(plan):
            letzte = i == len(plan) - 1
            if i == 0:
                brett = self.ohne_doppelte([u for u in self.frueh if self.erlaubt(u, 6)])[:4]
                fest = bool(brett)
            if i and (letzte or level >= len(self.board) and all(self.erlaubt(u, level) for u in self.board)):
                brett = list(self.board)
            elif i:
                brett = self.brett(level, vorher)
            fruehe = [u for u in brett if self.frueh.get(u, {}).get("items")]
            c_neu = self.carry if self.carry in brett else self.traeger(brett, carry_vorn, {self.tank}, [halt_c] + sorted(fruehe, key=lambda u: abwehr(self.frueh[u]["items"])))
            t_neu = self.traeger(brett, True, {c_neu}, [self.tank, halt_t] + [u for u in fruehe if abwehr(self.frueh[u]["items"])])
            c_zahl = 2 if i < 2 else 3
            t_zahl = 1 if i < 3 and i < roll else 2 if i < roll else 3
            halter = {}
            if i == 0:
                for u in sorted(fruehe, key=lambda u: (u != self.carry, abwehr(self.frueh[u]["items"])))[:2]:
                    eigene = self.frueh[u]["items"]
                    ist_tank = u != self.carry and abwehr(eigene) >= 1 and abwehr(eigene) * 2 >= len(eigene)
                    ziel = self.tank_items if ist_tank else self.carry_items
                    halter[u] = self.folge([b for b in ziel if b in eigene] or ziel[:1])
                    if ist_tank:
                        t_neu = u
                    else:
                        c_neu = u
                if len(halter.get(c_neu, [])) < 2:
                    habe = halter.get(c_neu, [])
                    halter[c_neu] = habe + [b for b in self.folge(self.carry_items) if b not in habe][:2 - len(habe)]
                if t_neu == c_neu:
                    t_neu = self.traeger(brett, True, {c_neu}, [self.tank])
                if t_neu not in halter and not any(u != self.carry and abwehr(v) * 2 >= len(v) for u, v in halter.items()):
                    halter[t_neu] = self.folge(self.tank_items)[:1]
            else:
                halter[c_neu] = self.folge(self.carry_items)[:c_zahl]
                halter[t_neu] = self.folge(self.tank_items)[:t_zahl]
                if (i > roll or letzte) and self.dritter in brett and self.dritter not in halter:
                    halter[self.dritter] = self.folge(self.final[self.dritter]["items"])[:3]

            def sterne(u, i=i):
                if i == 0:
                    return self.frueh.get(u, {}).get("sterne", 2)
                ziel = self.final.get(u, {}).get("sterne", 2)
                if art == "reroll" and i > roll and ziel == 3 and kosten(u) <= kosten(self.carry):
                    return 3
                if i == len(plan) - 1:
                    return min(ziel, 2)
                return min(ziel, 2) if kosten(u) < 4 else 1

            aus.append({
                "ab": ab, "aktion": "Leveln" if aktion == "Rollen" and i == len(plan) - 1 and len(brett) > level else aktion,
                **self.texte(i, plan, art, level, brett, vorher, halter, c_neu, t_neu, halt_c, halt_t, roll, genannt),
                "board": [unit(u) for u in brett],
                "halter": [{"unit": unit(u), "items": [item(b) for b in items]} for u, items in halter.items() if items],
                "aufstellung": self.aufstellung(brett, halter, sterne),
            })
            vorher, halt_c, halt_t = brett, c_neu, t_neu
        return art, ziel_level, aus

    def texte(self, i, plan, art, level, brett, vorher, halter, c, t, alt_c, alt_t, roll, genannt):
        carry, tank = name(self.carry), name(self.tank)
        erstes = lambda u: ITEMS[halter[u][0]]["name"]
        neu = [name(u) for u in brett if u not in vorher]
        weg = [name(u) for u in vorher if u not in brett]
        letzte = i == len(plan) - 1
        if i == 0:
            andere = [name(u) for u in brett if u != self.carry]
            if self.carry in brett:
                kurz = ("Paare sammeln", "Collect pairs")
                ziel = (f"{carry} mit {und(andere)} spielen und Paare behalten", f"Field {carry} with {und(andere, 'and')} and keep your pairs")
            else:
                kurz = ("Paare sammeln", "Collect pairs") if art == "reroll" else ("Stark starten", "Start strong")
                ziel = (f"{und(andere)} spielen und aufwerten, HP schützen", f"Field and upgrade {und(andere, 'and')}, protect your HP")
            de = [f"{erstes(c)} zuerst, auf {name(c)}."]
            en = [f"{erstes(c)} first, on {name(c)}."]
            if t in halter and t != c:
                de.append(f"{erstes(t)} auf {name(t)}.")
                en.append(f"{erstes(t)} on {name(t)}.")
        else:
            voll = letzte and len(brett) != level
            zahl = len(brett) if len(brett) > level and letzte else level
            if voll and len(brett) < level:
                kurz = ("Endboard", "Final board")
            elif not letzte and level > len(brett):
                kurz = ("Sterne holen", "Upgrade units")
            else:
                kurz = (f"Level {zahl}", f"Level {zahl}")
            if i == roll and not (letzte and len(brett) > level):
                if art == "reroll":
                    sterne = list(dict.fromkeys(u for u in (self.carry, self.tank, self.dritter) if u in brett and (u == self.carry or kosten(u) <= kosten(self.carry) and self.final[u]["sterne"] == 3)))
                    kurz = (f"Level {level}, rollen", f"Level {level}, roll")
                    ziel = (f"{kurz[0].split(',')[0]}, über 50 Gold rollen bis {und(map(name, sterne))} drei Sterne {'haben' if len(sterne) > 1 else 'hat'}",
                            f"Level {level}, roll above 50 gold until {und(map(name, sterne), 'and')} {'are' if len(sterne) > 1 else 'is'} three-star")
                else:
                    sterne = [name(u) for u in (self.carry, self.tank, self.dritter) if u in brett and kosten(u) < 7]
                    if kurz[0].startswith("Level"):
                        kurz = (kurz[0] + ", rollen", kurz[1] + ", roll")
                    vorne = f"Level {level}, rollen" if len(brett) == level else "Rollen"
                    ziel = (f"{vorne} bis {und(sterne)} zwei Sterne {'haben' if len(sterne) > 1 else 'hat'}",
                            f"{f'Level {level}, roll' if len(brett) == level else 'Roll'} until {und(sterne, 'and')} {'are' if len(sterne) > 1 else 'is'} two-star")
            else:
                kopf = (kurz[0], kurz[1])
                if neu:
                    extra = (f", {und(neu[:4])} dazu", f", add {und(neu[:4], 'and')}")
                    if 0 < len(weg) <= 3:
                        extra = (extra[0] + f", {und(weg)} raus", extra[1] + f", drop {und(weg, 'and')}")
                    ziel = (kopf[0] + extra[0], kopf[1] + extra[1])
                else:
                    ziel = (f"{kopf[0]}, dasselbe Board aufwerten und Gold halten", f"{kopf[1]}, upgrade the same board and hold your gold")
            de, en = [], []
            if c != self.carry:
                de.append(f"{name(c)} trägt die Items für {carry}.")
                en.append(f"{name(c)} holds the items for {carry}.")
            elif alt_c not in (None, self.carry):
                de.append(f"{carry} da? Items von {name(alt_c)} auf {carry}.")
                en.append(f"{carry} found? Move the items from {name(alt_c)} to {carry}.")
            elif letzte:
                rest = [u for u in (self.dritter,) if u and u in brett]
                if t == self.tank:
                    de.append(f"{carry} und {tank} voll" + (f", Reste auf {name(rest[0])}." if rest else "."))
                    en.append(f"Fill up {carry} and {tank}" + (f", leftovers on {name(rest[0])}." if rest else "."))
            else:
                de.append(f"{carry} trägt den Schaden.")
                en.append(f"{carry} is your damage dealer.")
            if t != alt_t and alt_t in brett + vorher and alt_t != c:
                de.append(f"Tank-Items von {name(alt_t)} auf {name(t)}.")
                en.append(f"Move the tank items from {name(alt_t)} to {name(t)}.")
            elif not (letzte and c == self.carry and t == self.tank):
                de.append(f"Tank-Items auf {name(t)}.")
                en.append(f"Tank items on {name(t)}.")
        frei = [u for u in brett if u in FREI and u not in vorher and u not in genannt]
        if i == 0 and self.carry in FREI and self.carry not in brett:
            frei = [self.carry]
        ziel = list(ziel)
        frei.sort(key=lambda u: u != self.carry)
        if frei:
            u = frei[0]
            genannt.add(u)
            ziel[0] += f". {name(u)} freischalten: {FREI[u]['de']}"
            ziel[1] += f". Unlock {name(u)}: {FREI[u]['en']}"
        return {"kurz": kurz[0], "ziel": ziel[0], "en": {"kurz": kurz[1], "ziel": ziel[1]}, "itemText": {"de": " ".join(de), "en": " ".join(en)}}

    def titel(self):
        traits = Counter(t for u in self.board for t in TRAITS.get(u, []))
        eigene = sorted((t for t in TRAITS.get(self.carry, []) if traits[t] >= 2), key=lambda t: (-traits[t], t))
        partner = self.dritter if self.dritter and abwehr(self.final[self.dritter]["items"]) < 2 else None
        c, t = name(self.carry), name(self.tank)
        wahl = []
        if partner:
            wahl.append((f"{c} und {name(partner)}", f"{c} and {name(partner)}"))
        wahl += [(f"{e} {c}",) * 2 for e in eigene]
        if partner:
            wahl += [(f"{e} {c} und {name(partner)}", f"{e} {c} and {name(partner)}") for e in eigene]
        wahl.append((f"{c} mit {t}", f"{c} with {t}"))
        wahl += [(f"{c} mit {name(u)}", f"{c} with {name(u)}") for u in sorted(self.board, key=lambda u: -kosten(u)) if u not in (self.carry, self.tank)]
        return wahl

    def comp(self, titel):
        art, level, phasen = self.phasen()
        stil = (f"Reroll auf Level {level}", f"Reroll at level {level}") if art == "reroll" else (f"Fast {level}", f"Fast {level}")
        teile = [KURZNAME.get(b, ITEMS[b]["name"]) for b in self.start]
        fruehe = [name(u) for u in list(self.frueh)[:4]]
        halter = {self.carry: self.carry_items, self.tank: self.tank_items}
        if self.dritter:
            halter[self.dritter] = self.final[self.dritter]["items"][:3]
        return {
            "name": titel[0], "stil": stil[0],
            "start": f"{und(teile, 'oder')}. Frühe {und(fruehe)}.",
            "pivot": "", "pivotKurz": "", "pivotZu": 0, "schnitt": "",
            "code": "02" + "".join("%03x" % IDS[u] for u in self.board).ljust(30, "0") + "TFTSet19",
            "board": [unit(u) for u in self.board],
            "aufstellung": self.aufstellung(self.board, halter, lambda u: self.final[u]["sterne"]),
            "en": {"name": titel[1], "stil": stil[1], "start": f"{und(teile, 'or')}. Early {und(fruehe, 'and')}.", "pivot": "", "pivotKurz": ""},
            "quelle": self.slug,
            "items": [{"unit": unit(u), "items": [item(b) for b in items]} for u, items in halter.items()],
            "itemplan": {"reihenfolge": [item(b) for b in self.plan], "komponenten": [item(b) for b in self.komponenten], "alternativen": self.alternativen()},
            "phasen": phasen,
        }


def naechste(comps, i):
    eigene = {u["bild"]: u["kosten"] for u in comps[i]["board"]}
    carry = comps[i]["items"][0]["unit"]["name"]
    andere = [j for j, c in enumerate(comps) if j != i and c["items"][0]["unit"]["name"] != carry and STRATEGIE["comps"][c["quelle"]]["stufe"] in ("S", "A")]
    return max(andere, key=lambda j: (sum(eigene.get(u["bild"], 0) for u in comps[j]["board"]), -j))


def main():
    alle = [g for g in guides(sys.argv[1] if len(sys.argv) > 1 else None) if g.get("isPublic", True) and g.get("finalComp")]
    nach_slug = {g["compSlug"]: g for g in alle}
    fehlt = [s for s in STRATEGIE["comps"] if s not in nach_slug]
    neu = [s for s in nach_slug if s not in STRATEGIE["comps"]]
    if fehlt or neu:
        print("ACHTUNG ohne Guide:", fehlt, "nicht in strategie.json:", neu)
    alt = {c["quelle"]: c for c in ALT["comps"]}
    vorn = rollen(alle)
    namen = {c["name"] for c in alt.values()}
    comps, neue = [], []
    for slug in STRATEGIE["comps"]:
        if slug in alt:
            comps.append(json.loads(json.dumps(alt[slug])))
            continue
        if slug not in nach_slug:
            continue
        bau = Bau(nach_slug[slug], vorn)
        titel = next(t for t in bau.titel() if t[0] not in namen)
        namen.add(titel[0])
        comps.append(bau.comp(titel))
        neue.append(len(comps) - 1)
        for h in bau.hinweise:
            print(slug, h)
    index = {c["quelle"]: i for i, c in enumerate(comps)}
    for c in comps:
        if c["quelle"] in alt:
            c["pivotZu"] = index[ALT["comps"][alt[c["quelle"]]["pivotZu"]]["quelle"]]
    for i in neue:
        c = comps[i]
        j = naechste(comps, i)
        ziel, carry = comps[j], c["items"][0]["unit"]["name"]
        kurz = ziel["items"][0]["unit"]["name"]
        c["pivotZu"] = j
        c["pivot"] = f"Hält ein anderer Spieler {carry}, wechsle auf {ziel['name']}."
        c["pivotKurz"] = f"{carry} umkämpft: {kurz}"
        c["en"]["pivot"] = f"If another player holds {carry}, switch to {(ziel.get('en') or {}).get('name') or ziel['name']}."
        c["en"]["pivotKurz"] = f"{carry} contested: {kurz}"
    bilder(sorted({u["bild"] for c in comps for p in c["phasen"] for u in p["board"]} | {u["bild"] for c in comps for u in c["board"]}))
    kopf = {k: ALT[k] for k in ("patch", "stand", "basis", "quelle")}
    ZIEL.write_text(json.dumps({**kopf, "comps": comps}, ensure_ascii=False, indent=1) + "\n")
    print(len(comps), "Comps,", len(comps) - len(neue), "übernommen,", len(neue), "erzeugt")


if __name__ == "__main__":
    sys.exit(main())
