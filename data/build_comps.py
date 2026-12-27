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

comps, missing = [], set()
for c in PLAN:
    t = pages[c["slug"]]
    found = re.search(r"patch (\d+\.\d+)", t)
    if not found or found[1] != PATCH:
        print("ACHTUNG", c["name"], "Guide steht auf Patch", found and found[1])
    stat = re.search(r'([\d.]+) avg place', re.sub(r"<[^>]+>|<!--.*?-->", "", t))
    k = [x for x in kits(t) if x[2]][:2]
    assert len(k) == 2, c["name"]
    for n in {u for p in c["phasen"] for u in p["board"]} | set(c["board"]) | {x[0] for x in k}:
        if key(n) not in faces: missing.add(n)
        else: files[key(n) + ".webp"] = faces[key(n)]
    for x in k:
        for s, _ in x[2]: files[os.path.basename(s)] = s
    unit = lambda n: {"name": n, "bild": key(n), "kosten": costs.get(key(n), 0)}
    comps.append({"name": c["name"], "stil": c["stil"], "start": c["start"], "pivot": c["pivot"], "pivotKurz": c["pivotKurz"], "pivotZu": c["pivotZu"],
        "schnitt": stat[1] if stat else "", "code": code(c["board"]), "board": [unit(n) for n in c["board"]],
        "items": [{"unit": unit(n), "items": [{"name": a, "bild": os.path.basename(s)[:-5]} for s, a in i]} for n, _, i in k],
        "phasen": [dict(p, board=[unit(n) for n in p["board"]]) for p in c["phasen"]]})
print("ohne Bild:", sorted(missing) or "keine")

def load(e):
    p = os.path.join(RES, "img", e[0])
    if not os.path.exists(p): open(p, "wb").write(get(BASE + e[1]))
with ThreadPoolExecutor(8) as pool: list(pool.map(load, files.items()))
json.dump({"patch": PATCH, "stand": datetime.date.today().strftime("%d.%m.%Y"), "comps": comps}, open(RES + "/comps.json", "w"), ensure_ascii=False, indent=1)
for c in comps: print(c["name"], c["schnitt"], c["code"], [(i["unit"]["name"], [x["name"] for x in i["items"]]) for i in c["items"]])
