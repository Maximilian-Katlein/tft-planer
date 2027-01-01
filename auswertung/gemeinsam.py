import json
import os
import tempfile
from datetime import datetime, timezone
from pathlib import Path

REPO = Path(__file__).resolve().parent.parent
REAL_FOLDER = Path.home() / "Library" / "Application Support" / "TFT-Planer-Auswertung"
SYNTHETIC_MARK = "SYNTHETIC"


def same(a, b):
    try:
        return os.path.samefile(a, b)
    except OSError:
        return False


def inside(path, folder):
    path = Path(path).expanduser().resolve()
    folder = Path(folder).expanduser().resolve()
    if path == folder or folder in path.parents:
        return True
    return any(same(part, folder) for part in (path, *path.parents))


def inside_repo(path):
    path = Path(path).expanduser().resolve()
    if inside(path, REPO):
        return True
    return any(
        (part / ".git").exists() and (part / "auswertung" / "gemeinsam.py").exists()
        for part in (path, *path.parents)
    )


def outside_repo(path):
    path = Path(path).expanduser().resolve()
    if inside_repo(path):
        raise SystemExit("Refused: match data and reports must not be written inside the repository.")
    return path


def write_atomic(path, text):
    path = Path(path)
    handle, temporary = tempfile.mkstemp(dir=path.parent, suffix=".tmp")
    try:
        with os.fdopen(handle, "w", encoding="utf-8") as file:
            file.write(text)
        os.replace(temporary, path)
    finally:
        if os.path.exists(temporary):
            os.unlink(temporary)


def read_json(path):
    try:
        return json.loads(Path(path).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None


def parse_time(text):
    try:
        moment = datetime.fromisoformat(str(text).replace("Z", "+00:00"))
    except ValueError:
        return None
    return moment if moment.tzinfo else moment.replace(tzinfo=timezone.utc)


def year_before(moment):
    try:
        return moment.replace(year=moment.year - 1)
    except ValueError:
        return moment.replace(year=moment.year - 1, month=3, day=1)
