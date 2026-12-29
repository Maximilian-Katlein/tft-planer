import json
import re
import sys
import urllib.parse
import urllib.request
from collections import defaultdict
from pathlib import Path

DATA = Path(__file__).resolve().parent
ZIEL = DATA.parent / "app/Resources/strategie.json"
BASIS = "https://tftacademy.com"
STUFEN = "SABCX"


def lade(pfad):
    req = urllib.request.Request(BASIS + pfad, headers={"User-Agent": "Mozilla/5.0"})
    return urllib.request.urlopen(req, timeout=40).read().decode()


def eingebettet(html, teil):
    m = re.search(r'<script type="application/json"[^>]*data-url="[^"]*' + re.escape(teil) + r'[^"]*"[^>]*>(.*?)</script>', html, re.S)
    return json.loads(json.loads(m[1])["body"])


def key(api):
    return re.sub(r"^da_(19_)?|19(_indie)?$", "", api.lower())


def bilder(units):
    seite = urllib.request.urlopen(urllib.request.Request("https://tft.build/champions/", headers={"User-Agent": "Mozilla/5.0"}), timeout=40).read().decode()
    comp = urllib.request.urlopen(urllib.request.Request("https://tft.build/comps/", headers={"User-Agent": "Mozilla/5.0"}), timeout=40).read().decode()
    quellen = re.findall(r'src="([^"]*champions/[^"]+\.webp)"', comp + seite)
    ordner = quellen[0].rsplit("/", 1)[0]
    apis = {key(a): a for a in re.findall(r"/art/(da_[a-z0-9_]+?)-wide-popart", seite)}
    for u in units:
        ziel = ZIEL.parent / "img" / f"{u}.webp"
        if ziel.exists() or u not in apis:
            continue
        roh = urllib.request.urlopen(urllib.request.Request(urllib.parse.urljoin("https://tft.build/", f"{ordner}/{apis[u]}.webp"), headers={"User-Agent": "Mozilla/5.0"}), timeout=40).read()
        if roh[:4] == b"RIFF" and roh[8:12] == b"WEBP":
            ziel.write_bytes(roh)


def main():
    comps_html = lade("/tierlist/comps")
    patch = re.search(r"Patch (\d+\.\d+[a-z]?)", comps_html)[1]
    guides = [g for g in eingebettet(comps_html, "/api/tierlist/comps")["guides"] if g.get("isPublic") and g.get("finalComp")]
    guides.sort(key=lambda g: (STUFEN.index(g["tier"]), g["displayIndex"]))
    neu = lade("/learn/new-set")
    champions = [c for c in eingebettet(neu, "/api/assets/champions")["champions"] if c["role"]]
    augments = eingebettet(neu, "/api/assets/augments")["augments"]
    listen = json.loads(lade("/api/tierlist/augments?set=19"))["augments_tierlists"]
    buch = {i["bild"]: i for i in json.loads((ZIEL.parent / "items.json").read_text())}
    urteil = {u["key"]: u for u in json.loads((DATA / "augment_urteil.json").read_text())}

    raenge = defaultdict(dict)
    for l in listen:
        for stufe, namen in l["tier"].items():
            for n in namen:
                raenge[n][l["stage"]] = stufe
    nennt = defaultdict(list)
    for g in guides:
        for a in (g.get("augments") or []) + (g.get("overlayAugments") or []) + [g.get("mainAugment") or {}]:
            if a.get("apiName") and g["compSlug"] not in nennt[a["apiName"]]:
                nennt[a["apiName"]].append(g["compSlug"])

    slugs = {g["compSlug"] for g in guides}
    aus = []
    for a in augments:
        u = urteil.get(a["apiName"])
        if u is None:
            print("ohne Urteil:", a["name"])
            continue
        aus.append({
            "key": a["apiName"], "name": a["name"], "stufe": a["tier"], "runden": a["stages"],
            "rang": raenge.get(a["apiName"], {}), "art": u["art"], "richtung": u["richtung"], "meiden": u["meiden"],
            "comps": [c for c in dict.fromkeys(u["comps"] + nennt[a["apiName"]]) if c in slugs][:6],
            "braucht": u["braucht"], "schlecht": u.get("schlecht", False), "text": {"de": u["de"], "en": u["en"]},
        })

    starts = defaultdict(list)
    for g in guides:
        starts[tuple(sorted(key(u["apiName"]) for u in g.get("earlyComp") or []))].append(g)
    openers = []
    for units, gs in starts.items():
        if len(units) < 3:
            continue
        halter = {}
        for g in gs:
            for u in g["earlyComp"]:
                items = [i.lower() for i in u.get("items") or [] if i.lower() in buch]
                if items:
                    halter.setdefault(key(u["apiName"]), items)
        openers.append({"units": list(units), "halter": halter, "comps": [g["compSlug"] for g in gs], "stufe": gs[0]["tier"]})

    items = defaultdict(list)
    def merke(champion, bilder):
        for b in bilder:
            b = b.lower()
            b = buch.get(b, {}).get("stamm", b)
            if b in buch and buch[b]["art"] == "fertig" and b not in items[champion]:
                items[champion].append(b)
    for g in guides:
        for u in g["finalComp"]:
            merke(key(u["apiName"]), u.get("items") or [])
    for c in champions:
        merke(key(c["apiName"]), c["recommendedItems"])

    namen = {c["apiName"]: c["name"] for c in champions}
    comps = {g["compSlug"]: {"board": [namen[u["apiName"]] for u in g["finalComp"] if u["apiName"] in namen], "titel": (g.get("metaTitle") or g["title"]).strip(), "stufe": g["tier"],
                             "stil": "reroll" if "Reroll" in g["style"] else "fast9" if "9" in g["style"] else "fast8",
                             "haupt": key((g.get("mainChampion") or {}).get("apiName", ""))} for g in guides}
    ZIEL.write_text(json.dumps({
        "patch": patch, "quelle": BASIS, "augments": aus, "openers": openers, "comps": comps,
        "units": {key(c["apiName"]): {"name": c["name"], "kosten": c["cost"]} for c in champions}, "items": items,
    }, ensure_ascii=False, indent=1) + "\n")
    bilder(sorted({u for o in openers for u in o["units"]}))
    print(patch, len(aus), "Augments,", len(openers), "Eröffnungen,", len(items), "Champions mit Items")
    for o in openers:
        print(o["stufe"], o["units"], o["halter"], len(o["comps"]))
    print("Vayne:", items["vayne"], "Gunblade erlaubt:", [c for c, l in items.items() if "da_hextechgunblade" in l])


if __name__ == "__main__":
    sys.exit(main())
