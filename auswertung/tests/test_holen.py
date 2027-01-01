import contextlib
import io
import json
import os
import tempfile
import threading
import unittest
import uuid
from datetime import datetime, timedelta, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from unittest import mock
from urllib.parse import parse_qs, urlsplit

import helpers
import gemeinsam
import holen

NOW = datetime(2027, 1, 1, tzinfo=timezone.utc)
KEY = "test-key-" + uuid.uuid4().hex


class Server(BaseHTTPRequestHandler):
    rows = []
    asked = []
    refuse = []
    elsewhere = None

    def log_message(self, *args):
        pass

    def do_GET(self):
        query = parse_qs(urlsplit(self.path).query)
        after, limit = int(query["after"][0]), int(query["limit"][0])
        Server.asked.append(after)
        if Server.elsewhere:
            self.send_response(302)
            self.send_header("Location", Server.elsewhere)
            self.end_headers()
            return
        status = Server.refuse.pop(0) if Server.refuse else None
        if self.headers["Authorization"] != f"Bearer {KEY}":
            status = 401
        if status:
            self.send_response(status)
            self.send_header("Retry-After", "7")
            self.end_headers()
            return
        page = sorted((r for r in Server.rows if r["seq"] > after), key=lambda r: r["seq"])[:limit]
        self.send_response(200)
        self.end_headers()
        self.wfile.write("".join(json.dumps(row) + "\n" for row in page).encode())


def row(seq, match=None, days_old=10, **data):
    return {
        "seq": seq,
        "received": (NOW - timedelta(days=days_old)).isoformat(),
        "data": {"schema": 1, "match": match or str(uuid.uuid4()), "rounds": [], **data},
    }


class Download(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.server = ThreadingHTTPServer(("127.0.0.1", 0), Server)
        threading.Thread(target=cls.server.serve_forever, daemon=True).start()
        cls.address = f"http://127.0.0.1:{cls.server.server_address[1]}"

    @classmethod
    def tearDownClass(cls):
        cls.server.shutdown()
        cls.server.server_close()

    def setUp(self):
        Server.rows, Server.asked, Server.refuse, Server.elsewhere = [], [], [], None
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.folder = Path(self.temporary.name) / "data"

    def run_once(self, now=NOW, **values):
        return holen.run(self.address, KEY, self.folder, now=now, **values)

    def files(self):
        return sorted(p.stem for p in (self.folder / "matches").glob("*.json"))

    def test_pages_and_remembers_the_last_seq(self):
        Server.rows = [row(i) for i in range(1, 121)]
        self.assertEqual(self.run_once()["new"], 120)
        self.assertEqual(Server.asked, [0, 50, 100, 120])
        Server.rows.append(row(121))
        Server.asked.clear()
        result = self.run_once()
        self.assertEqual((result["new"], result["full"]), (1, False))
        self.assertEqual(Server.asked, [120, 121])
        self.assertEqual(len(self.files()), 121)

    def test_a_newer_copy_replaces_the_older_one(self):
        match = str(uuid.uuid4())
        Server.rows = [row(1, match, placement=None)]
        self.run_once()
        Server.rows = [row(2, match.upper(), placement=4)]
        self.run_once()
        self.assertEqual(self.files(), [match])
        stored = json.loads((self.folder / "matches" / f"{match}.json").read_text())
        self.assertEqual((stored["seq"], stored["data"]["placement"]), (2, 4))

    def test_matches_deleted_on_the_server_disappear_with_the_weekly_full_download(self):
        Server.rows = [row(1), row(2)]
        self.run_once()
        gone = Server.rows.pop(0)["data"]["match"]
        self.assertEqual(self.run_once(now=NOW + timedelta(days=1))["deleted"], 0)
        self.assertIn(gone, self.files())
        result = self.run_once(now=NOW + timedelta(days=8))
        self.assertEqual((result["full"], result["deleted"]), (True, 1))
        self.assertNotIn(gone, self.files())

    def test_full_can_be_asked_for(self):
        Server.rows = [row(1)]
        self.run_once()
        Server.rows = []
        self.assertEqual(self.run_once(full=True)["deleted"], 1)

    def test_local_copies_expire_after_twelve_months(self):
        Server.rows = [row(1, days_old=400), row(2, days_old=300)]
        self.assertEqual(self.run_once()["expired"], 1)
        self.assertEqual(len(self.files()), 1)

    def test_a_failed_download_deletes_nothing(self):
        Server.rows = [row(1)]
        self.run_once()
        Server.rows, Server.refuse = [], [500]
        with self.assertRaises(SystemExit):
            self.run_once(full=True)
        self.assertEqual(len(self.files()), 1)

    def test_waits_when_the_server_says_too_many(self):
        Server.rows, Server.refuse = [row(1)], [429]
        waits = []
        self.assertEqual(self.run_once(wait=waits.append)["new"], 1)
        self.assertEqual(waits, [7.0])

    def test_bad_match_ids_never_become_file_names(self):
        Server.rows = [row(1, "../../escape"), row(2)]
        self.assertEqual(self.run_once()["new"], 1)
        self.assertFalse((Path(self.temporary.name) / "escape.json").exists())

    def test_the_key_is_never_printed(self):
        Server.rows = [row(1)]
        output = io.StringIO()
        environment = {"TFT_DATEN_KEY": KEY, "TFT_DATEN_URL": self.address}
        with mock.patch.dict(os.environ, environment), contextlib.redirect_stdout(output), contextlib.redirect_stderr(output):
            holen.main(["--folder", str(self.folder)])
            Server.refuse = [401]
            with self.assertRaises(SystemExit) as failure:
                holen.main(["--folder", str(self.folder)])
        self.assertNotIn(KEY, output.getvalue() + str(failure.exception))
        self.assertIn("401", str(failure.exception))
        for path in self.folder.rglob("*"):
            if path.is_file():
                self.assertNotIn(KEY, path.read_text())

    def test_redirects_are_not_followed(self):
        Server.elsewhere = f"{self.address}/other"
        with self.assertRaises(SystemExit) as failure:
            self.run_once()
        self.assertIn("302", str(failure.exception))
        self.assertEqual(Server.asked, [0])

    def test_refuses_plain_http_to_another_host(self):
        with self.assertRaises(SystemExit):
            holen.run("http://example.com", KEY, self.folder)

    def test_refuses_a_folder_inside_the_repository(self):
        link = Path(self.temporary.name) / "link"
        link.symlink_to(gemeinsam.REPO)
        for target in (gemeinsam.REPO, gemeinsam.REPO / "auswertung" / "x", link / "y"):
            with self.assertRaises(SystemExit):
                holen.run(self.address, KEY, target)
        self.assertFalse((gemeinsam.REPO / "y").exists())
        self.assertEqual(Server.asked, [])

    def test_refuses_synthetic_and_foreign_folders(self):
        Server.rows = [row(1)]
        self.run_once()
        with self.assertRaises(SystemExit):
            holen.run("https://example.invalid", KEY, self.folder)
        (self.folder / gemeinsam.SYNTHETIC_MARK).write_text("x")
        with self.assertRaises(SystemExit):
            self.run_once()


if __name__ == "__main__":
    unittest.main()
