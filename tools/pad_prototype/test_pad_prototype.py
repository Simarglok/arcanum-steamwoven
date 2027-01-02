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
        run = subprocess.run([node, str(FOLDER / "check.mjs")], capture_output=True, text=True, timeout=480)  # about 50 s on a Mac; GitHub's machine draws without a graphics card and takes five times as long
        self.assertEqual(run.returncode, 0, run.stdout[-4000:] + run.stderr[-2000:])
        self.assertIn("PAD PROTOTYPE PASS", run.stdout)

    def test_only_our_own_pictures_are_tracked(self):
        files = subprocess.run(["git", "-C", str(prepare.ROOT), "ls-files", "--cached", "--others", "--exclude-standard", "--", str(prepare.HERE)], capture_output=True, text=True, check=True).stdout.split()
        self.assertGreater(len(files), 20)
        self.assertEqual([f for f in files if Path(f).suffix not in (".js", ".mjs", ".py", ".html", ".json") and not f.startswith(f"{prepare.HERE}/library/proposed/")],
                         [f"{prepare.HERE}/scenes/fight/coals.png", f"{prepare.HERE}/scenes/fight/wear.png"])
        ignored = subprocess.run(["git", "-C", str(prepare.ROOT), "check-ignore", "-q", "--no-index", str(prepare.LOCAL / "art/fight/ground.png")])
        self.assertEqual(ignored.returncode, 0)

    def test_the_page_names_files_that_are_there_and_no_module(self):
        page = (FOLDER / "index.html").read_text("utf-8")
        listed = re.search(r"for \(const name of \[([^\]]+)\]\)", page)[1]
        scripts = [name + ".js" for name in re.findall(r"'([^']+)'", listed)]
        folders = dict(re.findall(r"^  ([a-z-]+): '([^']*)',?$", (FOLDER / "scenes.js").read_text("utf-8"), re.M))
        scripts += [f"scenes/{folder}/{file}.js" for folder, files in folders.items() for file in files.split()]
        self.assertEqual(sorted(scripts), sorted(p.relative_to(FOLDER).as_posix() for p in FOLDER.rglob("*.js")))
        for name in scripts + re.findall(r"versioned\('([^']+)'\)", page):
            self.assertTrue((FOLDER / name).is_file(), name)
        # a file asked for without its version would show its older picture from the browser's memory
        self.assertEqual(page.count("url('"), page.count("url('${versioned("))
        self.assertNotRegex(page + (FOLDER / "scenes.js").read_text("utf-8"), r'src="(?!\$\{versioned\()')
        self.assertEqual(len(re.findall(r"\.src = (?!window\.versioned\()", "".join(p.read_text("utf-8") for p in FOLDER.rglob("*.js")))), 0)
        self.assertEqual(page.count("window.renewal = null;"), 1)
        self.assertNotRegex(page, r"https?:|type=\"module\"")

    def test_the_kit_of_the_page_is_that_of_the_game(self):
        self.assertEqual((prepare.ROOT / prepare.KIT_DATA).read_text("utf-8"), prepare.kit_data(), "the kit has changed: run ./arcanum pad-prototype and commit library/kit.data.js")

    def test_a_scene_touches_no_other(self):
        for file in FOLDER.glob("scenes/*/*.js"):
            others = [p.name for p in FOLDER.glob("scenes/*") if p.is_dir() and p != file.parent]
            self.assertNotRegex(file.read_text("utf-8"), rf"scenes/({'|'.join(others)})/", file.name)
            for other in others:  # nor what it puts on the page
                made = set(re.findall(r"\b(?:window|PP|PadPrototype)\.(\w+) = ", "".join(p.read_text("utf-8") for p in (FOLDER / "scenes" / other).glob("*.js"))))
                self.assertEqual(sorted(n for n in made if re.search(rf"\b{n}\b", file.read_text("utf-8"))), [], f"{file.parent.name} uses what {other} makes")

    def test_the_proposed_parts_are_those_the_page_knows(self):
        names = re.search(r"const proposed = \[([^\]]*)\]", (FOLDER / "library/registry.js").read_text("utf-8"))
        known = re.findall(r"'([^']+)'", names[1])
        self.assertEqual(sorted(p.name for p in (FOLDER / "library/proposed").iterdir()), sorted(f"{theme}.{name}.png" for theme in ("wood", "glass") for name in known))

    def test_the_command_brings_what_the_archive_has_and_says_what_is_missing(self):
        with tempfile.TemporaryDirectory() as folder:
            root, archive = Path(folder) / "checkout", Path(folder) / "archive"
            (root / prepare.HERE).mkdir(parents=True)
            shutil.copyfile(FOLDER / "sources.json", root / prepare.HERE / "sources.json")
            (root / prepare.KIT_DATA).parent.mkdir()
            shutil.copytree(prepare.ROOT / "assets/pad-kit/style", root / "assets/pad-kit/style")
            shutil.copyfile(prepare.ROOT / "assets/pad-kit/parts.json", root / "assets/pad-kit/parts.json")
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
            self.assertEqual(prepare.bring(archive, root)["fight"], [])
            shutil.rmtree(archive)  # what was brought once stays
            self.assertEqual(prepare.bring(archive, root)["fight"], [])
            self.assertTrue((root / prepare.LOCAL / prepare.MARKER).is_file())


if __name__ == "__main__":
    unittest.main()
