import io, json, os, re, urllib.request
from concurrent.futures import ThreadPoolExecutor

from PIL import Image

H = os.path.dirname(os.path.abspath(__file__))
RES = os.path.join(H, "..", "app", "Resources")
BASE = "https://tft.build"
NAMEN = "https://raw.communitydragon.org/latest/cdragon/tft/en_us.json"
CDRAGON = "https://raw.communitydragon.org/latest/game/"
WERKZEUGE = ["DA_Consumable_ItemRemover", "DA_Reforger", "DA_Consumable_GoldenItemRemover", "DA_Consumable_ChampionDuplicator", "DA_Consumable_LesserChampionDuplicator"]
SONDER = {
    "da_component_spatula": "Spatula", "da_component_fryingpan": "Frying Pan",
    "da_demonvision19_emblem": "Demon Vision Emblem", "da_ionicspark19_emblem": "Ionic Spark Emblem", "da_kda19_emblem": "K/DA Emblem",
    "da_oceansong19_emblem": "Ocean Song Emblem", "da_truedamage19_emblem": "True Damage Emblem",
    "da_chaliceofpower": "Chalice of Power", "da_randuinsomen": "Randuin's Omen", "da_zekesherald": "Zeke's Herald", "da_zzrotportal": "Zz'Rot Portal",
}


def get(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"}), timeout=60).read()


def art(k):
    if "_component_" in k: return "komponente"
    if "emblem" in k: return "emblem"
    if "artifact" in k: return "artefakt"
    return "radiant" if k.endswith("radiant") else "fertig"


seite = get(f"{BASE}/items").decode()
quellen = {os.path.basename(s)[:-5]: s for s in re.findall(r'src="([^"]*items/[^"]+\.webp)"', seite) if "changeme" not in s}
ordner = os.path.dirname(next(iter(quellen.values())))
roh = {i["apiName"].lower(): i for i in json.loads(get(NAMEN))["items"] if i["apiName"].startswith("DA_")}
for k in {c.lower() for i in roh.values() for c in i["composition"] if c.startswith("DA_Component_")}:
    quellen.setdefault(k, f"{ordner}/{k}.webp")


def lade(e):
    k, src = e
    ziel = os.path.join(RES, "img", k + ".webp")
    if not os.path.exists(ziel):
        try:
            daten = get(BASE + src)
        except Exception as f:
            return k, str(f)
        if daten[:4] != b"RIFF": return k, "kein WebP"
        open(ziel, "wb").write(daten)
    return k, None


with ThreadPoolExecutor(8) as pool:
    fehlt = {k: f for k, f in pool.map(lade, sorted(quellen.items())) if f}
print("ohne Bild:", fehlt)

items = []
for k in sorted(quellen):
    if k in fehlt: continue
    r, a = roh.get(k), art(k)
    stamm = re.sub(r"_?radiant$", "", k)
    name = SONDER.get(k) or (r or {}).get("name") or re.sub(r"^da_(item_)?(artifact_)?", "", k).replace("19_", " ").replace("_", " ").title()
    e = {"bild": k, "name": name.replace("Tear Of The", "Tear of the").strip(), "art": a}
    if a == "fertig" and r and len(r["composition"]) == 2: e["aus"] = sorted(c.lower() for c in r["composition"])
    if a == "radiant" and stamm in quellen: e["stamm"] = stamm
    items.append(e)
for w in WERKZEUGE:
    r, k = roh[w.lower()], w.lower()
    ziel = os.path.join(RES, "img", k + ".webp")
    if not os.path.exists(ziel):
        Image.open(io.BytesIO(get(CDRAGON + r["icon"]))).convert("RGBA").resize((128, 128), Image.LANCZOS).save(ziel, "WEBP", quality=90)
    items.append({"bild": k, "name": r["name"], "art": "werkzeug"})
json.dump(items, open(os.path.join(RES, "items.json"), "w"), ensure_ascii=False, indent=1)
print(len(items), "Items,", sum("aus" in i for i in items), "Rezepte")
