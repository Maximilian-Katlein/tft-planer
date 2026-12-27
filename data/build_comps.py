import json, os, re, html, datetime, urllib.request
from concurrent.futures import ThreadPoolExecutor

H = os.path.dirname(os.path.abspath(__file__))
RES = os.path.join(H, "..", "app", "Resources")
BASE = "https://tft.build"
PATCH = "19.2"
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

costs, faces, files = {}, {}, {}
for t in pages.values():
    for cost, src in re.findall(r'class="[^"]*cost-(\d)[^"]*"\s+src="([^"]*champions/[^"]+\.webp)"', t):
        n = re.sub(r"^da_(19_)?|19(_indie)?$", "", os.path.basename(src)[:-5])
        costs[n], faces[n] = int(cost), src

def kits(t):
    out = []
    for name, role, body in re.findall(r'<span class="who"><b>([^<]+)</b>(\w+).*?<span class="kit">(.*?)</span>', t, re.S):
        items = [(s, html.unescape(a)) for s, a in re.findall(r'src="([^"]*items/[^"]+\.webp)" alt="([^"]*)"', body)][:3]
        out.append((html.unescape(name), role, items))
    return out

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
        if k in carry_keys or k in {"varus", "ziggs", "karthus", "yunara"}:
            role = "carry"
            candidates = [(3, 6), (3, 0), (3, 5), (3, 1), (2, 6), (2, 0)]
        elif k in tank_keys or k in {"gnar", "olaf", "taric", "camille", "illaoi", "braum", "gragas", "kennen", "lillia", "nasus", "jax", "ksante", "leona", "swain", "galio", "zac", "yorick", "vi"}:
            role = "tank"
            candidates = [(0, 3), (0, 2), (0, 4), (0, 1), (0, 5), (0, 0), (0, 6), (1, 3), (1, 2)]
        else:
            role = "support"
            candidates = [(3, 1), (3, 5), (2, 1), (2, 5), (1, 1), (1, 5), (0, 0), (0, 6)]
        chosen = next((s for s in candidates if s not in used), (0, 0))
        used.add(chosen)
        placed.append({"name": n, "bild": k, "kosten": costs.get(k, 0),
                       "row": chosen[0], "col": chosen[1], "rolle": role, "sterne": 2})
    return placed

comps, missing = [], set()
for c in PLAN:
    t = pages[c["slug"]]
    found = re.search(r"patch (\d+\.\d+)", t)
    if not found or found[1] != PATCH:
        print("ACHTUNG", c["name"], "Guide steht auf Patch", found and found[1])
    stat = re.search(r'([\d.]+) avg place', re.sub(r"<[^>]+>|<!--.*?-->", "", t))
    k = [x for x in kits(t) if x[2]][:2]
    assert len(k) == 2, c["name"]
    hex_pos = parse_hex_positions(t)
    carry_keys = {key(k[0][0])}
    tank_keys = {key(k[1][0])}
    for n in {u for p in c["phasen"] for u in p["board"]} | set(c["board"]) | {x[0] for x in k}:
        if key(n) not in faces: missing.add(n)
        else: files[key(n) + ".webp"] = faces[key(n)]
    for x in k:
        for s, _ in x[2]: files[os.path.basename(s)] = s
    unit = lambda n: {"name": n, "bild": key(n), "kosten": costs.get(key(n), 0)}
    aufstellung = fallback_positions(c["board"], hex_pos, carry_keys, tank_keys)
    phasen_out = []
    for p in c["phasen"]:
        p_copy = dict(p)
        p_copy["board"] = [unit(n) for n in p["board"]]
        p_copy["aufstellung"] = fallback_positions(p["board"], hex_pos, carry_keys, tank_keys)
        phasen_out.append(p_copy)
    comps.append({"name": c["name"], "stil": c["stil"], "start": c["start"], "pivot": c["pivot"], "pivotKurz": c["pivotKurz"], "pivotZu": c["pivotZu"],
        "schnitt": stat[1] if stat else "", "code": code(c["board"]), "board": [unit(n) for n in c["board"]],
        "aufstellung": aufstellung,
        "items": [{"unit": unit(n), "items": [{"name": a, "bild": os.path.basename(s)[:-5]} for s, a in i]} for n, _, i in k],
        "phasen": phasen_out})
print("ohne Bild:", sorted(missing) or "keine")

def load(e):
    p = os.path.join(RES, "img", e[0])
    if not os.path.exists(p): open(p, "wb").write(get(BASE + e[1]))
with ThreadPoolExecutor(8) as pool: list(pool.map(load, files.items()))
json.dump({"patch": PATCH, "stand": datetime.date.today().strftime("%d.%m.%Y"), "comps": comps}, open(RES + "/comps.json", "w"), ensure_ascii=False, indent=1)
for c in comps:
    pts = [(u["name"], f"r{u['row']}c{u['col']}:{u['rolle']}") for u in c["aufstellung"]]
    print(c["name"], c["schnitt"], pts)
