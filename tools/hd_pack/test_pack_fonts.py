"""ARC-UI-6531: the player's font files in the HD pack, on synthetic packs and synthetic fonts; and no restricted font in git."""
from __future__ import annotations

import hashlib
import json
import os
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

from tools.hd_pack import hd_pack as hp, pack_fonts as pf
from tools.hd_pack.test_hd_pack import make_pack, run, tree

ROOT = Path(__file__).resolve().parents[2]


def sfnt(seed: int = 0, version: bytes = b"\x00\x01\x00\x00", outline: tuple[bytes, ...] = (b"glyf", b"loca"), magic: int = 0x5F0F3CF5) -> bytes:
    tags = (b"cmap", b"head", b"hhea", b"hmtx", b"maxp", *outline)
    start, size = 12 + 16 * len(tags), 56
    rows = b"".join(struct.pack(">4sIII", tag, 0, start + size * i, size) for i, tag in enumerate(tags))
    body = b"".join(struct.pack(">12xI", magic).ljust(size, b"\0") if tag == b"head" else bytes([seed]) * size for tag in tags)
    return version + struct.pack(">H6x", len(tags)) + rows + body


def row(source: str, file: str, data: bytes) -> dict:
    return {"from": source, "file": file, "sha256": hashlib.sha256(data).hexdigest(), "bytes": len(data)}


class PackFontsTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.tmp = Path(self._tmp.name)
        self.inst = make_pack(self.tmp / "game" / "hd-packs" / "p", [("a", "interface", "v1")])
        self.backups, self.src = self.tmp / "game" / "hd-pack-backups", self.tmp / "src"
        (self.src / "One").mkdir(parents=True)
        self.font, self.terms = sfnt(), b"free for the player\n"
        (self.src / "One" / "A Font.TTF").write_bytes(self.font)
        (self.src / "One" / "README.TXT").write_bytes(self.terms)
        self.entry = {"arts": [27, 327], **row("One/A Font.TTF", "fonts/one/a.ttf", self.font), "name": "One", "version": "1", "author": "Nobody",
                      "source": "https://example.org/one", "terms": "none", "termsFiles": [row("One/README.TXT", "fonts/one/readme.txt", self.terms)]}
        self.start = tree(self.inst)

    def install(self, *extra, entries=None, raw: bytes | None = None):
        path = self.tmp / "list.json"
        path.write_bytes(raw if raw is not None else json.dumps({"schema": 1, "kind": pf.KIND, "fonts": [self.entry] if entries is None else entries}).encode())
        return run("fonts-install", "--fonts", self.src, "--list", path, "--installed", self.inst, "--backup-root", self.backups, "--task", "ARC-TEST-001", *extra)

    def one_backup(self) -> Path:
        return max(self.backups.iterdir(), key=lambda p: p.stat().st_mtime_ns)

    def test_a_dry_run_writes_nothing_and_an_install_adds_only_the_fonts(self):
        rc, out, err = self.install("--dry-run")
        self.assertEqual((rc, tree(self.inst), self.backups.exists()), (0, self.start, False), err)
        self.assertIn("DRY-RUN", out)
        rc, out, err = self.install()
        self.assertEqual(rc, 0, out + err)
        after = tree(self.inst)
        self.assertEqual({k: v for k, v in after.items() if k in self.start}, self.start)
        self.assertEqual(sorted(set(after) - set(self.start)), ["fonts/fonts.json", "fonts/one/a.ttf", "fonts/one/readme.txt"])
        self.assertNotIn("from", (self.inst / pf.LIST).read_text())
        self.assertEqual(run("verify", "--installed", self.inst)[0], 0)
        out = run("status", "--installed", self.inst)[1]
        self.assertIn("font of art 27, 327: One 1", out)
        self.assertNotIn("fonts/one", out.split("files not in the manifest")[1])
        self.assertIn("up to date", self.install()[1])
        self.assertEqual(json.loads((self.one_backup() / "RECEIPT.json").read_text())["status"], "applied")

    def test_a_rollback_restores_the_pack_also_after_a_later_pack_change(self):
        self.assertEqual(self.install()[0], 0)
        backup = self.one_backup()
        manifest = (self.inst / "manifest.json").read_text() + "\n"
        (self.inst / "manifest.json").write_text(manifest)
        self.assertIn("DRY-RUN", run("rollback", backup, "--installed", self.inst, "--dry-run")[1])
        rc, out, err = run("rollback", backup, "--installed", self.inst)
        self.assertEqual(rc, 0, out + err)
        after = tree(self.inst)
        self.assertEqual({k for k in after}, set(self.start))
        self.assertFalse((self.inst / "fonts").exists())
        self.assertEqual((self.inst / "manifest.json").read_text(), manifest)

    def test_another_font_for_an_art_needs_replace_and_goes_to_the_backup(self):
        other = dict(self.entry, arts=[171], **{k: v for k, v in row("One/A Font.TTF", "fonts/two/b.ttf", self.font).items()}, termsFiles=[], name="Two")
        self.assertEqual(self.install(entries=[self.entry, other])[0], 0)
        before = tree(self.inst)
        new = sfnt(7)
        (self.src / "New.otf").write_bytes(new)
        entry = dict(self.entry, arts=[27], **row("New.otf", "fonts/new/new.otf", new), termsFiles=[], name="New")
        rc, _, err = self.install(entries=[entry])
        self.assertEqual((rc, tree(self.inst)), (2, before))
        self.assertIn("--replace", err)
        with mock.patch.object(hp.time, "strftime", side_effect=lambda f, t=None: "LATER"):
            rc, out, err = self.install("--replace", entries=[entry])
        self.assertEqual(rc, 0, out + err)
        self.assertEqual([f["name"] for f in pf.installed(self.inst)], ["New", "Two"])
        self.assertFalse((self.inst / "fonts/one").exists())
        backup = next(p for p in self.backups.iterdir() if p.name.endswith("LATER"))
        self.assertEqual((backup / "fonts/one/a.ttf").read_bytes(), self.font)
        self.assertEqual(run("rollback", backup, "--installed", self.inst)[0], 0)
        self.assertEqual(tree(self.inst), before)

    def test_an_interrupted_install_can_be_rolled_back(self):
        real = hp.atomic_write

        def fail(dst, data):
            if Path(dst) == self.inst / pf.LIST:
                raise OSError("disk full")
            real(dst, data)
        with mock.patch.object(hp, "atomic_write", fail):
            rc, _, err = self.install()
        self.assertEqual(rc, 2)
        rc, _, again = self.install()
        self.assertEqual(rc, 2)
        self.assertIn("did not finish; roll it back first", again)
        (self.inst / "fonts/one/.a.ttf.part").write_bytes(b"half")
        self.assertIn("Roll back with", err)
        self.assertEqual(run("rollback", self.one_backup(), "--installed", self.inst)[0], 0)
        self.assertEqual(tree(self.inst), self.start)

    def refused(self, reason: str, **change):
        rc, out, err = self.install(entries=[{**self.entry, **change}])
        self.assertEqual((rc, tree(self.inst), self.backups.exists()), (2, self.start, False), out + err)
        self.assertIn(f"FAIL {reason}:", err)

    def test_untrusted_paths_are_refused(self):
        for bad in ("/etc/passwd", "../x.ttf", "One/../x.ttf", "", "One//x.ttf", "C:\\x.ttf", ".hidden/x.ttf"):
            self.refused("BadPath", **{"from": bad})
        for bad in ("/fonts/a.ttf", "fonts/../a.ttf", "fonts/A.ttf", "a.ttf", "fonts/a.woff", "fonts\\a.ttf", "fonts/nul.ttf", "fonts/a.ttf\n"):
            self.refused("BadPath", file=bad)

    def test_a_link_a_missing_a_large_a_foreign_and_a_changed_file_are_refused(self):
        self.refused("Missing", **{"from": "One/none.ttf"})
        self.refused("HashMismatch", sha256="0" * 64)
        self.refused("SizeMismatch", bytes=3)
        self.refused("TooLarge", bytes=pf.MAX_FONT + 1)
        for text in (b"#!/bin/sh\n" * 40, sfnt(version=b"ttcf"), sfnt(version=b"wOF2"), sfnt(outline=()), sfnt(magic=1), sfnt()[:-1], sfnt()[:20]):
            (self.src / "bad.ttf").write_bytes(text)
            self.refused("NotAFont", **row("bad.ttf", "fonts/one/a.ttf", text))
        with mock.patch.object(pf, "MAX_FONT", 100):
            self.refused("TooLarge", bytes=100)
        os.symlink(self.src / "One" / "A Font.TTF", self.src / "link.ttf")
        self.refused("Link", **{"from": "link.ttf"})
        os.symlink(self.src / "One", self.src / "folder")
        self.refused("Link", **{"from": "folder/A Font.TTF"})
        os.mkfifo(self.src / "pipe.ttf")
        self.refused("Missing", **{"from": "pipe.ttf"})

    def test_a_bad_list_is_refused(self):
        self.refused("BadList", arts=[])
        self.refused("BadList", arts=[27, 27])
        self.refused("BadList", arts=[True])
        self.refused("BadList", source="file:///x")
        self.refused("BadList", name="a\x1b[31m")
        self.refused("BadList", extra=1)
        self.refused("BadList", termsFiles=[row("One/README.TXT", "fonts/one/readme.txt", self.terms)] * 2)
        for raw in (b"", b"[]", b'{"schema":1,"schema":1}', b'{"schema":1,"kind":"x","fonts":[-0]}', b'{"schema":2,"kind":"x","fonts":[]}', b"[" * 100_000, b" " * (pf.MAX_LIST + 1)):
            self.assertEqual(self.install(raw=raw)[0], 2)
        self.assertEqual(tree(self.inst), self.start)

    def test_a_damaged_font_is_reported_and_an_install_repairs_it(self):
        self.assertEqual(self.install()[0], 0)
        whole = tree(self.inst)
        (self.inst / "fonts/one/a.ttf").write_bytes(sfnt(3))
        rc, out, _ = run("verify", "--installed", self.inst)
        self.assertEqual(rc, 1)
        self.assertIn("HashMismatch", out)
        with mock.patch.object(hp.time, "strftime", side_effect=lambda f, t=None: "LATER"):
            self.assertEqual(self.install()[0], 0)
        self.assertEqual(tree(self.inst), whole)

    def test_a_damaged_list_is_replaced_only_when_asked(self):
        self.assertEqual(self.install()[0], 0)
        whole = tree(self.inst)
        (self.inst / pf.LIST).write_text("{")
        broken = tree(self.inst)
        rc, _, err = self.install()
        self.assertEqual((rc, tree(self.inst)), (2, broken))
        self.assertIn("--replace", err)
        with mock.patch.object(hp.time, "strftime", side_effect=lambda f, t=None: "LATER"):
            rc, out, err = self.install("--replace")
        self.assertEqual((rc, tree(self.inst)), (0, whole), out + err)
        backup = next(p for p in self.backups.iterdir() if p.name.endswith("LATER"))
        self.assertEqual(run("rollback", backup, "--installed", self.inst)[0], 0)
        self.assertEqual(tree(self.inst), broken)

    def test_a_repair_can_be_rolled_back_and_made_again(self):
        self.assertEqual(self.install()[0], 0)
        whole = tree(self.inst)
        for step, damage in enumerate((lambda p: p.write_bytes(sfnt(3)), lambda p: p.unlink())):
            damage(self.inst / "fonts/one/a.ttf")
            with mock.patch.object(hp.time, "strftime", side_effect=lambda f, t=None: f"LATER{step}"):
                self.assertEqual(self.install()[0], 0)
            backup = next(p for p in self.backups.iterdir() if p.name.endswith(f"LATER{step}"))
            rc, out, err = run("rollback", backup, "--installed", self.inst)
            self.assertEqual(rc, 0, out + err)
            self.assertEqual("note: as before the install," in out, step == 0)
            with mock.patch.object(hp.time, "strftime", side_effect=lambda f, t=None: f"AGAIN{step}"):
                self.assertEqual(self.install()[0], 0)
            self.assertEqual(tree(self.inst), whole)

    def test_a_missing_folder_is_a_typed_refusal(self):
        self.src = self.tmp / "none"
        rc, _, err = self.install()
        self.assertEqual(rc, 2)
        self.assertIn("FAIL Missing:", err)

    def test_mirror_stops_when_the_fonts_change_while_it_plans(self):
        self.assertEqual(self.install()[0], 0)
        lock = hp.Lock.__enter__

        def enter(this):
            (self.inst / pf.LIST).write_text((self.inst / pf.LIST).read_text() + "\n")
            return lock(this)
        with mock.patch.object(hp.Lock, "__enter__", enter):
            rc, _, err = run("mirror", "--src", self.inst, "--dst", self.tmp / "copy", "--with-fonts")
        self.assertEqual((rc, (self.tmp / "copy").exists()), (2, False))
        self.assertIn("changed while planning", err)

    def test_mirror_leaves_the_fonts_unless_asked(self):
        self.assertEqual(self.install()[0], 0)
        dst = self.tmp / "copy"
        rc, out, _ = run("mirror", "--src", self.inst, "--dst", dst)
        self.assertEqual((rc, tree(dst)), (0, self.start))
        self.assertIn("3 files of the player's own fonts are not copied", out)
        self.assertEqual(run("mirror", "--src", self.inst, "--dst", dst, "--with-fonts")[0], 0)
        self.assertEqual(tree(dst), tree(self.inst))

    def test_the_backup_is_one_that_prune_knows(self):
        self.assertEqual(self.install()[0], 0)
        out = run("backups", "prune", "--installed", self.inst)[1]
        self.assertIn("[the installed manifest names it]", out)

    def test_the_tool_starts_isolated(self):
        done = subprocess.run([sys.executable, "-I", "-B", str(ROOT / "tools/hd_pack/hd_pack.py"), "status", "--installed", str(self.inst)], cwd=self.tmp, capture_output=True, text=True)
        self.assertEqual(done.returncode, 0, done.stderr)


class RestrictedFontsTests(unittest.TestCase):
    def test_the_list_holds_the_owners_three_fonts_with_their_terms(self):
        fonts = pf.parse(pf.RESTRICTED.read_bytes(), source=True)
        self.assertEqual({f["name"]: f["arts"] for f in fonts}, {"Morpheus": [27, 327], "Cloister Black": [171], "Caslon Antique": [371]})
        notices = (ROOT / "THIRD-PARTY-NOTICES.md").read_text(encoding="utf-8")
        for font in fonts:
            self.assertTrue(font["termsFiles"], font["name"])
            self.assertTrue(any(line.startswith(f"| **{font['name']}") and "**NON-COMMERCIAL ONLY**" in line for line in notices.splitlines()), font["name"])

    def test_no_restricted_font_is_tracked_in_git(self):
        names = subprocess.run(["git", "ls-files", "-z"], cwd=ROOT, capture_output=True, check=True).stdout.decode().split("\0")
        self.assertGreater(len(names), 1000)
        self.assertEqual(pf.carried(ROOT, filter(None, names)), [])

    def test_a_carried_font_is_found_under_any_name(self):
        font = sfnt()
        listed = {"schema": 1, "kind": pf.KIND, "fonts": [{"arts": [1], **row("a.ttf", "fonts/a.ttf", font), "name": "a", "version": "1", "author": "a",
                                                           "source": "https://example.org", "terms": "a", "termsFiles": []}]}
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "list.json").write_text(json.dumps(listed))
            (root / "image.bin").write_bytes(font)
            (root / "other.ttf").write_bytes(sfnt(1))
            with mock.patch.object(pf, "RESTRICTED", root / "list.json"):
                self.assertEqual(pf.carried(root, ["image.bin", "other.ttf", "list.json", "gone"]), ["image.bin"])


if __name__ == "__main__":
    unittest.main()
