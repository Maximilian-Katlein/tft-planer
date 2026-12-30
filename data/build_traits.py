import json
import sys
import urllib.request
from pathlib import Path

ORDNER = Path(__file__).resolve().parent.parent / "app/Resources"
QUELLE = "https://raw.communitydragon.org/latest/cdragon/tft/en_us.json"
SET = "19"
EINZIGARTIG = 4


def rolle(c):
    r, fern = c["role"], c["stats"]["range"] >= 4
    if r.endswith("Tank"):
        return "tank"
    if r.startswith("AP"):
        return "magie" if fern else "nahap"
    return "schuss" if fern else "nahad"


def main():
    roh = Path(sys.argv[1]).read_bytes() if len(sys.argv) > 1 else urllib.request.urlopen(QUELLE, timeout=120).read()
    daten = json.loads(roh)["sets"][SET]
    keys = {u["name"]: k for k, u in json.loads((ORDNER / "strategie.json").read_text())["units"].items()}
    traits = {t["name"]: min(e["minUnits"] for e in t["effects"]) for t in daten["traits"] if any(e["style"] != EINZIGARTIG for e in t["effects"])}
    traits = {t: n for t, n in traits.items() if n > 0}
    units, rollen, fremd = {}, {}, []
    for c in daten["champions"]:
        if not c["traits"]:
            continue
        if c["name"] not in keys:
            fremd.append(c["name"])
            continue
        units[keys[c["name"]]] = sorted(t for t in set(c["traits"]) if t in traits)
        rollen[keys[c["name"]]] = rolle(c)
    if fremd:
        print("ohne Schlüssel:", ", ".join(sorted(set(fremd))))
    aus = {"patch": SET, "quelle": QUELLE, "traits": dict(sorted(traits.items())), "units": dict(sorted(units.items())), "rollen": dict(sorted(rollen.items()))}
    (ORDNER / "traits.json").write_text(json.dumps(aus, ensure_ascii=False, indent=1) + "\n")
    print(len(traits), "Traits,", len(units), "Units")


main()
