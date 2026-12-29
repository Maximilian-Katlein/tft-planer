import json, os, re, html, datetime, urllib.parse, urllib.request
from concurrent.futures import ThreadPoolExecutor

H = os.path.dirname(os.path.abspath(__file__))
RES = os.path.join(H, "..", "app", "Resources")
BASE = "https://tft.build"
PATCH = "19.2b"
AKADEMIE = "https://tftacademy.com/tierlist/comps"
IDS = json.load(open(H + "/champion_ids_set19.json"))
PLAN = json.load(open(H + "/plan.json"))

def get(url):
    req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
    return urllib.request.urlopen(req, timeout=25).read()

def key(name):
    return re.sub(r"[^a-z0-9]", "", name.lower())

LOOKUP = {}
for k, v in IDS.items():
    LOOKUP[re.sub(r"^da_(19_)?|19(_indie)?$", "", k.lower())] = v

def code(board):
    assert len(board) <= 10
    return "02" + "".join("%03x" % LOOKUP[key(n)] for n in board).ljust(30, "0") + "TFTSet19"

with ThreadPoolExecutor(6) as pool:
    pages = dict(zip([c["slug"] for c in PLAN], pool.map(lambda c: get(f"{BASE}/comps/{c['slug']}/").decode(), PLAN)))

seite = get(AKADEMIE).decode()
roh = re.search(r'<script type="application/json"[^>]*data-url="/api/tierlist/comps[^"]*"[^>]*>(.*?)</script>', seite, re.S)
akademie = {g["compSlug"]: g for g in json.loads(json.loads(roh[1])["body"])["guides"]}
gelesen = re.search(r"Patch (\d+\.\d+[a-z]?)", seite)
if not gelesen or gelesen[1] != PATCH: print("ACHTUNG TFTAcademy steht auf Patch", gelesen and gelesen[1])

costs, faces, files = {}, {}, {}
for t in pages.values():
    for cost, src in re.findall(r'class="[^"]*cost-(\d)[^"]*"\s+src="([^"]*champions/[^"]+\.webp)"', t):
        n = re.sub(r"^da_(19_)?|19(_indie)?$", "", os.path.basename(src)[:-5])
        costs[n], faces[n] = int(cost), src

champions = get(f"{BASE}/champions/").decode()
ORDNER = os.path.dirname(next(iter(faces.values())))
for api, cost in re.findall(r'/art/(da_[a-z0-9_]+?)-wide-popart\.webp.*?grade cost-(\d)', champions, re.S):
    n = re.sub(r"^da_(19_)?|19(_indie)?$", "", api)
    costs.setdefault(n, int(cost))
    faces.setdefault(n, f"{ORDNER}/{api}.webp")

def kits(t):
    out = []
    for name, role, body in re.findall(r'<span class="who"><b>([^<]+)</b>(\w+).*?<span class="kit">(.*?)</span>', t, re.S):
        items = [(s, html.unescape(a)) for s, a in re.findall(r'src="([^"]*items/[^"]+\.webp)" alt="([^"]*)"', body)][:3]
        out.append((html.unescape(name), role, items))
    return out

COMPONENTS = {"B.F. Sword", "Recurve Bow", "Needlessly Large Rod", "Tear of the Goddess", "Chain Vest", "Negatron Cloak", "Giant's Belt", "Sparring Gloves"}

def item(name):
    file = ("da_component_" if name in COMPONENTS else "da_") + key(name)
    files[file + ".webp"] = f"{ITEM_BASE}/{file}.webp"
    return {"name": name, "bild": file}

ROW_MAP = {"front row": 0, "second row": 1, "third row": 2, "back row": 3}

def parse_hex_positions(t):
    """Extract exact 4x7 hex board positions from tft.build SVG aria-labels."""
    m = re.search(r'<svg[^>]*4 by 7 hex grid.*?</svg>', t, re.S)
    if not m:
        return {}
    pos = {}
    for label in re.findall(r'aria-label="([^"]+)"', m.group(0)):
        txt = html.unescape(label)
        # e.g. "Qiyana, Front row, hex 1. 2-cost, 3-star target, carry."
        pm = re.match(r'^([^,]+),\s*(Front row|Second row|Third row|Back row),\s*hex\s*(\d)\.\s*(.*)$', txt, re.I)
        if not pm:
            continue
        uname = pm.group(1).strip()
        row = ROW_MAP[pm.group(2).lower()]
        col = max(0, min(6, int(pm.group(3)) - 1))
        rest = pm.group(4).lower()
        role = "carry" if "carry" in rest else ("tank" if "tank" in rest else "support")
        sm = re.search(r'(\d)-star target', rest)
        stars = int(sm.group(1)) if sm else 2
        pos[key(uname)] = {"row": row, "col": col, "rolle": role, "sterne": stars}
    return pos

def all_kits(c):
    return c["items"] + c["itemplan"]["alternativen"] + [h for p in c["phasen"] for h in p["halter"]]

def gargoyle_vorne(plaetze, halter):
    traeger = {h["unit"]["bild"] for h in halter if any(i["bild"] == "da_gargoylestoneplate" for i in h["items"])}
    for u in [p for p in plaetze if p["bild"] in traeger and p["row"] > 0]:
        belegt = {p["col"]: p for p in plaetze if p["row"] == 0}
        frei = [c for c in (3, 2, 4) if c not in belegt]
        if frei:
            u["row"], u["col"] = 0, frei[0]
            continue
        weg = next((belegt[c] for c in (3, 2, 4) if belegt[c]["bild"] not in traeger), None)
        if weg:
            weg["row"], weg["col"], u["row"], u["col"] = u["row"], u["col"], 0, weg["col"]
    return plaetze

def fallback_positions(board_names, known_pos, carry_keys, tank_keys):
    """Assign clean Challenger-rule positions for early/mid phase units not on final board."""
    used = set()
    placed = []
    for n in board_names:
        k = key(n)
        if k in known_pos:
            p = known_pos[k]
            slot = (p["row"], p["col"])
            if slot not in used:
                used.add(slot)
                placed.append({"name": n, "bild": k, "kosten": costs.get(k, 0),
                               "row": p["row"], "col": p["col"], "rolle": p["rolle"], "sterne": p["sterne"]})
                continue
        # Role heuristic for transitional early units (e.g. Varus item-holder, Ziggs, Lillia)
        if k in carry_keys or k in {"varus", "ziggs", "karthus", "yunara", "zoe", "neeko"}:
            role = "carry"
            candidates = [(3, 6), (3, 0), (3, 5), (3, 1), (2, 6), (2, 0)]
        elif k in tank_keys or k in {"gnar", "olaf", "taric", "camille", "illaoi", "braum", "gragas", "kennen", "lillia", "nasus", "jax", "ksante", "leona", "swain", "galio", "zac", "yorick", "vi", "annie", "renekton"}:
            role = "tank"
            candidates = [(0, 3), (0, 2), (0, 4), (0, 1), (0, 5), (0, 0), (0, 6), (1, 3), (1, 2)]
        else:
            role = "support"
            candidates = [(3, 1), (3, 5), (2, 1), (2, 5), (1, 1), (1, 5), (0, 0), (0, 6)]
        chosen = next(s for s in candidates + [(r, c) for r in range(4) for c in range(7)] if s not in used)
        used.add(chosen)
        placed.append({"name": n, "bild": k, "kosten": costs.get(k, 0),
                       "row": chosen[0], "col": chosen[1], "rolle": role, "sterne": 2})
    return placed

sources = [s for t in pages.values() for x in kits(t) for s, _ in x[2]]
ITEM_BASE = os.path.dirname(sources[0])

comps, missing = [], set()
for c in PLAN:
    t = pages[c["slug"]]
    found = re.search(r"patch (\d+\.\d+)", t)
    if not found or found[1] != PATCH.rstrip("abc"):
        print("ACHTUNG", c["name"], "Guide steht auf Patch", found and found[1])
    stat = re.search(r'([\d.]+) avg place', re.sub(r"<[^>]+>|<!--.*?-->", "", t))
    k = [x for x in kits(t) if x[2]][:2]
    assert len(k) == 2, c["name"]
    hex_pos = parse_hex_positions(t)
    guide = akademie[c["quelle"]]
    final = {re.sub(r"^da_(19_)?|19(_indie)?$", "", u["apiName"].lower()): u for u in guide["finalComp"]}
    fehlt = [n for n in c["board"] if key(n) not in final]
    if guide["tier"] not in "SA" or fehlt: print("PRÜFEN", c["name"], "Tier", guide["tier"], "nicht im Board von TFTAcademy:", fehlt)
    for h in c["items"]:
        soll = sorted(re.sub(r"^da_", "", i.lower()) for i in final.get(key(h["unit"]), {}).get("items", []))
        if soll != sorted(key(i) for i in h["items"]): print("PRÜFEN", c["name"], h["unit"], "Items laut TFTAcademy:", soll)
    carry_keys = {key(k[0][0])}
    tank_keys = {key(k[1][0])}
    for n in {u for p in c["phasen"] for u in p["board"]} | set(c["board"]) | {x[0] for x in k} | {h["unit"] for h in all_kits(c)}:
        if key(n) not in faces: missing.add(n)
        else: files[key(n) + ".webp"] = faces[key(n)]
    unit = lambda n: {"name": n, "bild": key(n), "kosten": costs.get(key(n), 0)}
    kit = lambda h: {**h, "unit": unit(h["unit"]), "items": [item(i) for i in h["items"]]}
    aufstellung = fallback_positions(c["board"], hex_pos, carry_keys, tank_keys)
    phasen_out = []
    for p in c["phasen"]:
        lv = re.search(r"Level (\d+)", p["kurz"])
        assert not lv or int(lv[1]) < 7 or len(p["board"]) == int(lv[1]), f"{c['name']} {p['ab']}: {len(p['board'])} Units auf {lv[0]}"
        p_copy = dict(p)
        p_copy["board"] = [unit(n) for n in p["board"]]
        p_copy["halter"] = [kit(h) for h in p["halter"]]
        p_copy["aufstellung"] = gargoyle_vorne(fallback_positions(p["board"], hex_pos, carry_keys, tank_keys), p_copy["halter"] or [kit(h) for h in c["items"]])
        phasen_out.append(p_copy)
    comps.append({"name": c["name"], "stil": c["stil"], "start": c["start"], "pivot": c["pivot"], "pivotKurz": c["pivotKurz"], "pivotZu": c["pivotZu"],
        "schnitt": stat[1] if stat else "", "code": code(c["board"]), "board": [unit(n) for n in c["board"]],
        "aufstellung": aufstellung, "en": c.get("en"), "quelle": c["quelle"],
        "items": [kit(h) for h in c["items"]], "raenge": c["raenge"],
        "itemplan": {"reihenfolge": [item(i) for i in c["itemplan"]["reihenfolge"]], "komponenten": [item(i) for i in c["itemplan"]["komponenten"]], "alternativen": [kit(h) for h in c["itemplan"]["alternativen"]]},
        "phasen": phasen_out})
print("ohne Bild:", sorted(missing) or "keine")

def is_webp(d): return len(d) > 12 and d[:4] == b"RIFF" and d[8:12] == b"WEBP"

def load(e):
    p = os.path.join(RES, "img", e[0])
    if os.path.exists(p):
        with open(p, "rb") as f:
            if is_webp(f.read(16)): return
    data = get(urllib.parse.urljoin(BASE + "/", e[1]))
    if not is_webp(data): raise ValueError(f"{e[1]} ist kein WebP-Bild")
    with open(p + ".tmp", "wb") as f: f.write(data)
    os.replace(p + ".tmp", p)
with ThreadPoolExecutor(8) as pool: list(pool.map(load, files.items()))
heute = datetime.date.today().strftime("%d.%m.%Y")
json.dump({"patch": PATCH, "stand": heute, "basis": f"{PATCH} {heute}", "quelle": "TFTAcademy", "comps": comps}, open(RES + "/comps.json", "w"), ensure_ascii=False, indent=1)
for c in comps:
    pts = [(u["name"], f"r{u['row']}c{u['col']}:{u['rolle']}") for u in c["aufstellung"]]
    print(c["name"], c["schnitt"], pts)
