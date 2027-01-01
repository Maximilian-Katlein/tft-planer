import argparse
import json
import os
import re
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from datetime import datetime, timedelta, timezone

from gemeinsam import (
    REAL_FOLDER,
    SYNTHETIC_MARK,
    outside_repo,
    parse_time,
    read_json,
    write_atomic,
    year_before,
)

PAGE = 50
FULL_EVERY = timedelta(days=7)
MATCH_ID = re.compile(r"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}")
LOCAL_HOSTS = {"127.0.0.1", "localhost", "::1"}


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        return None


def check_address(address):
    parts = urllib.parse.urlsplit(address)
    if parts.scheme == "https" and parts.hostname:
        return address.rstrip("/")
    if parts.scheme == "http" and parts.hostname in LOCAL_HOSTS:
        return address.rstrip("/")
    raise SystemExit("Refused: TFT_DATEN_URL must start with https:// (http only for localhost).")


def fetch_page(address, key, after, wait):
    request = urllib.request.Request(
        f"{address}/v1/matches?after={after}&limit={PAGE}",
        headers={"Authorization": f"Bearer {key}", "User-Agent": "tft-planer-auswertung"},
    )
    opener = urllib.request.build_opener(NoRedirect)
    for attempt in range(6):
        try:
            with opener.open(request, timeout=60) as response:
                return [json.loads(line) for line in response.read().split(b"\n") if line.strip()]
        except urllib.error.HTTPError as error:
            if error.code == 429 and attempt < 5:
                wait(float(error.headers.get("Retry-After") or 60))
                continue
            raise SystemExit(f"The server answered {error.code}. Nothing more was downloaded.") from None
        except (urllib.error.URLError, OSError) as error:
            reason = getattr(error, "reason", error)
            raise SystemExit(f"Could not reach the server: {type(reason).__name__}") from None
        except ValueError:
            raise SystemExit("The server sent something that is not one JSON object per line.") from None


def prune(matches, now):
    cutoff = year_before(now)
    removed = 0
    for path in matches.glob("*.json"):
        row = read_json(path)
        received = parse_time(row.get("received")) if isinstance(row, dict) else None
        if received and received < cutoff:
            path.unlink()
            removed += 1
    return removed


def run(address, key, folder, full=False, now=None, wait=time.sleep):
    now = now or datetime.now(timezone.utc)
    folder = outside_repo(folder)
    if (folder / SYNTHETIC_MARK).exists():
        raise SystemExit("Refused: this folder holds synthetic data. Choose another --folder.")
    address = check_address(address)
    matches = folder / "matches"
    matches.mkdir(parents=True, exist_ok=True)
    os.chmod(folder, 0o700)
    state_path = folder / "state.json"
    state = read_json(state_path) or {}
    if state.get("address") not in (None, address):
        raise SystemExit("Refused: this folder was filled from another address. Choose another --folder.")
    last_full = parse_time(state.get("full"))
    full = full or last_full is None or now - last_full >= FULL_EVERY
    after = 0 if full else int(state.get("after", 0))
    seen = set()
    new = 0
    while True:
        page = fetch_page(address, key, after, wait)
        if not page:
            break
        for row in page:
            data = row.get("data") or {}
            match = str(data.get("match", "")).lower()
            seq = row.get("seq")
            if not MATCH_ID.fullmatch(match) or not isinstance(seq, int):
                continue
            seen.add(match)
            path = matches / f"{match}.json"
            old = read_json(path)
            if old and old.get("seq") == seq:
                continue
            write_atomic(path, json.dumps({"seq": seq, "received": row.get("received"), "data": data}))
            new += 1
        highest = max((row["seq"] for row in page if isinstance(row.get("seq"), int)), default=after)
        if highest <= after:
            raise SystemExit("The server did not move forward. Nothing more was downloaded.")
        after = highest
        if not full:
            write_atomic(state_path, json.dumps({**state, "address": address, "after": after}))
    gone = 0
    if full:
        for path in matches.glob("*.json"):
            if path.stem not in seen:
                path.unlink()
                gone += 1
        state["full"] = now.isoformat()
    write_atomic(state_path, json.dumps({**state, "address": address, "after": after}))
    return {"new": new, "deleted": gone, "expired": prune(matches, now), "full": full}


def main(arguments=None):
    parser = argparse.ArgumentParser(description="Download match data for the analysis.")
    parser.add_argument("--folder", default=str(REAL_FOLDER))
    parser.add_argument("--full", action="store_true", help="download everything again and drop deleted matches")
    options = parser.parse_args(arguments)
    key = os.environ.get("TFT_DATEN_KEY")
    address = os.environ.get("TFT_DATEN_URL")
    if not key or not address:
        raise SystemExit("Set TFT_DATEN_URL and TFT_DATEN_KEY in the environment.")
    result = run(address, key, options.folder, options.full)
    print(
        f"{result['new']} new or changed, {result['deleted']} removed because the server no longer has them, "
        f"{result['expired']} removed after 12 months ({'full' if result['full'] else 'incremental'} download)."
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
