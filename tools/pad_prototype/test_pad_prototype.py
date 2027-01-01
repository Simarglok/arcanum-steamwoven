"""ARC-DEV-7081: the prototype of the gamepad's interface. Its checks in headless Chrome, the script that brings the game's pictures, and that none of them is tracked."""
from __future__ import annotations

import contextlib
import io
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import unittest

from tools.pad_prototype import prepare

FOLDER = prepare.ROOT / prepare.HERE
PICTURE = prepare.PNG + b"rest"


class PadPrototypeTests(unittest.TestCase):
    def test_the_checks_in_headless_chrome(self):
        node = shutil.which("node")
        self.assertIsNotNone(node, "Node 22 or later is needed")
        run = subprocess.run([node, str(FOLDER / "check.mjs")], capture_output=True, text=True, timeout=300)
        self.assertEqual(run.returncode, 0, run.stdout[-4000:] + run.stderr[-2000:])
        self.assertIn("PAD PROTOTYPE PASS", run.stdout)

    def test_only_our_own_two_pictures_are_tracked(self):
        files = subprocess.run(["git", "-C", str(prepare.ROOT), "ls-files", "--cached", "--others", "--exclude-standard", "--", str(prepare.HERE)], capture_output=True, text=True, check=True).stdout.split()
        self.assertGreater(len(files), 8)
        self.assertEqual([f for f in files if Path(f).suffix not in (".js", ".mjs", ".py", ".html", ".json")], [f"{prepare.HERE}/pictures/coals.png", f"{prepare.HERE}/pictures/wear.png"])
        ignored = subprocess.run(["git", "-C", str(prepare.ROOT), "check-ignore", "-q", "--no-index", str(prepare.LOCAL / "art/fight/ground.png")])
        self.assertEqual(ignored.returncode, 0)

    def test_the_page_names_files_that_are_there_and_no_module(self):
        page = (FOLDER / "index.html").read_text("utf-8")
        scripts = re.findall(r'<script src="([^"]+)"></script>', page)
        self.assertEqual(page.count("<script"), len(scripts))
        self.assertEqual(sorted(scripts), sorted(p.relative_to(FOLDER).as_posix() for p in FOLDER.rglob("*.js")))
        for name in scripts + re.findall(r"url\('([^']+)'\)", page):
            self.assertTrue((FOLDER / name).is_file(), name)
        self.assertNotRegex(page, r"https?:|type=\"module\"")

    def test_the_command_brings_what_the_archive_has_and_says_what_is_missing(self):
        with tempfile.TemporaryDirectory() as folder:
            root, archive = Path(folder) / "checkout", Path(folder) / "archive"
            (root / prepare.HERE).mkdir(parents=True)
            shutil.copyfile(FOLDER / "sources.json", root / prepare.HERE / "sources.json")
            source = prepare.sources(root)["fight"]
            self.assertEqual(prepare.bring(archive, root)["fight"], source["names"])
            (archive / source["from"]).mkdir(parents=True)
            for name in source["names"][1:]:
                (archive / source["from"] / f"{name}.png").write_bytes(PICTURE)
            (archive / source["from"] / f"{source['names'][0]}.png").write_bytes(b"no picture")
            said = io.StringIO()
            with contextlib.redirect_stdout(said):
                self.assertEqual(prepare.run(archive, root), 0)
            self.assertEqual(said.getvalue().splitlines()[-1], str(root / prepare.HERE / "index.html"))
            self.assertIn("a simple scene of our own stands in", said.getvalue())
            art = root / prepare.LOCAL / "art/fight"
            self.assertEqual(sorted(p.name for p in art.iterdir()), sorted(f"{n}.png" for n in source["names"][1:]))
            (archive / source["from"] / f"{source['names'][0]}.png").write_bytes(PICTURE)
            self.assertEqual(prepare.bring(archive, root), {"fight": []})
            shutil.rmtree(archive)  # what was brought once stays
            self.assertEqual(prepare.bring(archive, root), {"fight": []})
            self.assertTrue((root / prepare.LOCAL / prepare.MARKER).is_file())


if __name__ == "__main__":
    unittest.main()
