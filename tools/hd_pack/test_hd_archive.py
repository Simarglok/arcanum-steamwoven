"""ARC-DEV-6660: the archive of the installed HD and its cloud folders, on synthetic packs, kits and folders."""
from __future__ import annotations

import argparse
import contextlib
import fcntl
import hashlib
import io
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest import mock
import zipfile

from tools.hd_pack import hd_archive as ha, hd_pack as hp
from tools.hd_pack.test_hd_pack import make_pack, tree


def make_kit(root: Path, parts: dict[str, bytes]) -> Path:
    for step in ha.STEPS:
        for part, data in parts.items():
            path = root / step / f"{part}.png"
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data + step.encode())
        rows = [{"id": part, "sha256": hashlib.sha256(data + step.encode()).hexdigest()} for part, data in parts.items()]
        (root / step / "manifest.json").write_text(json.dumps({"schema": 1, "parts": rows}))
    return root


class HdArchiveTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.tmp = Path(folder.name).resolve()
        self.pack = make_pack(self.tmp / "game" / "hd-packs" / hp.PACK_ID, [("a", "interface", "v1"), ("b", "interface", "v1")])
        (self.pack / "INDEX.md").write_text("index")
        (self.pack / ".DS_Store").write_text("finder")
        self.kit = make_kit(self.tmp / "ui" / "baked", {"plate.one": b"1", "strips/two": b"2"})
        (self.kit / ".bake.lock").write_text("1")
        self.settings = self.tmp / "set" / "targets.json"
        self.settings.parent.mkdir()
        self.one, self.two = self.tmp / "cloud1" / "Steamwoven", self.tmp / "cloud2" / "Steamwoven"
        self.one.mkdir(parents=True)
        self.two.parent.mkdir()  # the command makes the last folder
        self.targets(One=self.one, Two=self.two)
        self.start = {**tree(self.pack), **tree(self.kit)}

    def targets(self, **folders):
        rows = [{"name": name, "folder": str(folder)} for name, folder in folders.items()]
        self.settings.write_text(json.dumps({"schema": 1, "kind": ha.SETTINGS_KIND, "targets": rows}))

    def run_it(self, *arguments):
        parser = argparse.ArgumentParser()
        ha.configure(parser)
        out, err = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            code = ha.run(parser.parse_args([*map(str, arguments), "--installed", str(self.pack), "--kit", str(self.kit), "--settings", str(self.settings)]))
        return code, out.getvalue() + err.getvalue()

    def publish(self, *extra):
        return self.run_it("--publish", *extra)

    def test_the_archive_holds_every_file_and_its_description_stands_first(self):
        out = self.tmp / "hd.zip"
        code, said = self.run_it("--out", out, "--dry-run")
        self.assertEqual((code, out.exists()), (0, False), said)
        code, said = self.run_it("--out", out)
        self.assertEqual(code, 0, said)
        self.assertEqual({**tree(self.pack), **tree(self.kit)}, self.start, "pack and kit are only read")
        head = ha.read_head(out)
        with zipfile.ZipFile(out) as archive:
            self.assertIsNone(archive.testzip())
            names = archive.namelist()
            listing = archive.read(ha.LIST)
            self.assertEqual((names[:2], json.loads(archive.read(ha.HEAD))), ([ha.HEAD, ha.LIST], head))
            self.assertEqual(hashlib.sha256(listing).hexdigest(), head["files"]["listSha256"])
            rows = json.loads(listing)["files"]
            self.assertEqual([row["file"] for row in rows], names[2:])
            for row in rows:
                data = archive.read(row["file"])
                self.assertEqual((len(data), hashlib.sha256(data).hexdigest()), (row["bytes"], row["sha256"]))
        self.assertIn(f"hd-packs/{hp.PACK_ID}/INDEX.md", names)
        self.assertIn("steamwoven-ui/baked/x1-2/strips/two.png", names)
        self.assertFalse([name for name in names if "DS_Store" in name or "lock" in name])
        self.assertEqual((head["pack"]["id"], head["pack"]["fontsSha256"], len(head["kit"]["steps"]), head["files"]["count"]), (hp.PACK_ID, None, 4, len(rows)))
        self.assertEqual(self.run_it("--out", out)[0], 1, "a file that is there is not replaced")
        self.assertEqual(self.run_it("--out", self.pack / "x.zip")[0], 1)

    def test_a_source_that_changes_meanwhile_gives_no_archive(self):
        out, real = self.tmp / "hd.zip", ha.Sources.contents
        for change in (lambda: (self.kit / "x1" / "new.png").write_bytes(b"n"), lambda: (self.pack / "INDEX.md").write_text("other")):
            def contents(sources):
                yield from real(sources)
                change()
            with mock.patch.object(ha.Sources, "contents", contents):
                code, said = self.run_it("--out", out)
            self.assertEqual((code, sorted(p.name for p in self.tmp.iterdir() if "zip" in p.name)), (1, []), said)
            self.assertIn("changed meanwhile", said)

    def test_a_damaged_source_gives_no_archive(self):
        listed = next(self.pack.rglob("*.png"))
        for path in (listed, self.kit / "x1" / "plate.one.png"):
            was = path.read_bytes()
            path.write_bytes(bytes(len(was)))
            code, said = self.run_it("--out", self.tmp / "hd.zip")
            self.assertEqual((code, (self.tmp / "hd.zip").exists()), (1, False))
            self.assertIn("not the file its manifest names", said)
            path.write_bytes(was)
        (self.kit / "x2-3" / "plate.one.png").unlink()
        self.assertIn("lacks plate.one", self.run_it("--out", self.tmp / "hd.zip")[1])

    def test_a_name_another_device_cannot_hold_is_refused(self):
        for name in ("aux.txt", "a b.txt", "\u00e9.txt", "end."):
            path = self.pack / name
            path.write_text("x")
            self.assertIn("cannot hold", self.run_it("--out", self.tmp / "hd.zip")[1], name)
            path.unlink()
        real = hp.snapshot
        with mock.patch.object(hp, "snapshot", lambda folder: {**real(folder), "index.md": (1, 1)} if folder == self.pack else real(folder)):
            self.assertIn("differ only in capitals", self.run_it("--out", self.tmp / "hd.zip")[1])
        self.assertTrue(ha.portable("INDEX.md") and ha.portable("a/b-1.x_2.png"))
        self.assertFalse(ha.portable("../a") or ha.portable("/a") or ha.portable("a//b") or ha.portable("com1.png"))

    def test_publish_serves_every_target_once_and_then_leaves_them_alone(self):
        (self.one / "note.txt").write_text("mine")
        code, said = self.publish("--dry-run")
        self.assertEqual((code, self.two.exists(), os.listdir(self.settings.parent)), (0, False, ["targets.json"]), said)
        with mock.patch.object(ha, "write_archive", wraps=ha.write_archive) as made:
            code, said = self.publish()
            self.assertEqual((code, made.call_count), (0, 1), said)
            first = (self.one / ha.FILE_NAME).read_bytes()
            self.assertEqual(first, (self.two / ha.FILE_NAME).read_bytes())
            self.assertEqual(sorted(os.listdir(self.one)), ["note.txt", ha.NOTE_NAME, ha.FILE_NAME])
            code, said = self.publish()
            self.assertEqual((code, made.call_count, said.count("up to date")), (0, 1, 2), said)
            (self.two / ha.FILE_NAME).unlink()
            code, said = self.publish()
            self.assertEqual((code, made.call_count, said.count("up to date")), (0, 2, 1), "only the target that lost its archive: " + said)
        self.assertEqual(sorted(os.listdir(self.settings.parent)), ["publish.lock", "state.json", "targets.json"], "the built archive is gone")
        self.assertFalse((self.pack.parent / ".hd-pack.lock").exists())
        self.assertNotIn(str(self.tmp), said, "no path in the output")

    def test_the_same_content_with_another_time_leaves_the_target_alone(self):
        self.publish()
        before = (self.one / ha.FILE_NAME).stat().st_mtime_ns
        os.utime(self.pack / "INDEX.md", (1, 1))
        self.assertEqual(self.run_it("--status")[1].count("the installed HD, "), 2)
        code, said = self.publish()
        self.assertEqual((code, said.count("holds the same files"), (self.one / ha.FILE_NAME).stat().st_mtime_ns), (0, 2, before), said)
        self.assertEqual(self.publish()[1].count("is the installed HD"), 2)

    def test_the_description_beside_the_archive_speaks_of_it(self):
        self.publish()
        for folder in (self.one, self.two):
            note = json.loads((folder / ha.NOTE_NAME).read_text())
            self.assertEqual(note, {"schema": 1, "kind": ha.NOTE_KIND, "archive": {"file": ha.FILE_NAME, "bytes": (folder / ha.FILE_NAME).stat().st_size}, "description": ha.read_head(folder / ha.FILE_NAME)})
        self.assertEqual(self.run_it("--status")[1].count(f"{ha.NOTE_NAME} fits it"), 2)

    def test_an_archive_that_is_there_only_gets_its_description(self):
        self.publish()
        before = (self.one / ha.FILE_NAME).stat()
        right = (self.one / ha.NOTE_NAME).read_text()
        with mock.patch.object(ha, "write_archive", side_effect=AssertionError("the archive is not made again")):
            for wrong in (None, "{", "[]", right.replace('"bytes"', '"other"', 1), right.replace("Z", "", 1), "x" * 70_000):
                (self.one / ha.NOTE_NAME).unlink()
                if wrong is not None:
                    (self.one / ha.NOTE_NAME).write_text(wrong)
                self.assertIn("missing or of another archive", self.run_it("--status")[1])
                self.assertIn(f"One: would get {ha.NOTE_NAME}", self.publish("--dry-run")[1])
                code, said = self.publish()
                self.assertEqual((code, (self.one / ha.NOTE_NAME).read_text(), said.count("beside the archive")), (0, right, 1), said)
            (self.one / ha.NOTE_NAME).unlink()
            with mock.patch.object(ha, "DATALESS", -1), mock.patch.object(ha, "read_head", side_effect=AssertionError("read")):
                if getattr(before, "st_flags", 0):
                    self.assertEqual(self.publish()[0], 1)
            (self.one / ha.NOTE_NAME).mkdir()
            code, said = self.publish()
            self.assertEqual((code, said.count("not a plain file")), (1, 1), said)
            (self.one / ha.NOTE_NAME).rmdir()
        now = (self.one / ha.FILE_NAME).stat()
        self.assertEqual((now.st_ino, now.st_mtime_ns), (before.st_ino, before.st_mtime_ns))

    def test_the_description_comes_after_its_archive(self):
        real, seen = os.replace, []
        def replace(source, target):
            if Path(target).parent == self.one:
                seen.append(Path(target).name)
            real(source, target)
        with mock.patch.object(ha.os, "replace", replace):
            self.publish()
        self.assertEqual(seen, [ha.FILE_NAME, ha.NOTE_NAME])
        old = (self.one / ha.NOTE_NAME).read_text()
        (self.pack / "INDEX.md").write_text("newer")
        def refused(source, target):
            if Path(target).name == ha.NOTE_NAME:
                raise PermissionError(1, "Operation not permitted", str(target))
            real(source, target)
        with mock.patch.object(ha.os, "replace", refused):
            code, said = self.publish()
        self.assertEqual((code, (self.one / ha.NOTE_NAME).read_text(), said.count("FAIL ")), (1, old, 3), said)
        self.assertNotIn(str(self.tmp), said)
        with mock.patch.object(ha, "write_archive", side_effect=AssertionError("only the description is missing")):
            self.assertEqual(self.publish()[0], 0)
        self.assertEqual(sorted(os.listdir(self.one)), sorted([ha.NOTE_NAME, ha.FILE_NAME]))

    def test_a_target_that_fails_is_named_and_the_others_are_served(self):
        blocked = self.tmp / "cloud3" / "Steamwoven"
        blocked.mkdir(parents=True)
        (blocked / ha.FILE_NAME).mkdir()
        self.targets(Gone=self.tmp / "none" / "x", Blocked=blocked, One=self.one)
        code, said = self.publish()
        self.assertEqual((code, said.count("FAIL "), (self.one / ha.FILE_NAME).is_file()), (1, 3, True), said)
        self.assertIn("FAIL Gone: the cloud folder is not on this Mac", said)
        self.assertIn("FAIL Blocked: ", said)
        self.assertNotIn(str(self.tmp), said)

    def test_a_full_or_refused_target_keeps_the_old_archive(self):
        self.publish()
        old = (self.one / ha.FILE_NAME).read_bytes()
        (self.pack / "INDEX.md").write_text("newer")
        real = ha.shutil.disk_usage
        with mock.patch.object(ha.shutil, "disk_usage", lambda path: real(path)._replace(free=5) if Path(path) == self.one else real(path)):
            code, said = self.publish()
        self.assertEqual((code, (self.one / ha.FILE_NAME).read_bytes()), (1, old), said)
        self.assertIn("FAIL One: not enough free space", said)
        self.assertNotEqual((self.two / ha.FILE_NAME).read_bytes(), old)
        copy = ha.shutil.copyfile
        def torn(source, target):
            copy(source, target)
            with open(target, "r+b") as file:
                file.write(b"XX")
        def refused(source, target):
            Path(target).write_bytes(b"half")
            raise PermissionError(1, "Operation not permitted", str(target))
        for broken, reason in ((torn, "differs from the archive"), (refused, "Operation not permitted")):
            with mock.patch.object(ha.shutil, "copyfile", broken):
                code, said = self.publish()
            self.assertEqual((code, (self.one / ha.FILE_NAME).read_bytes(), sorted(os.listdir(self.one))), (1, old, sorted([ha.FILE_NAME, ha.NOTE_NAME])), said)
            self.assertIn(reason, said)
            self.assertNotIn(str(self.tmp), said)
        self.assertEqual(self.publish()[0], 0)

    def drive(self):
        """A target in a folder named as Google Drive's disk is, with things in its trash."""
        disk = self.tmp / "CloudStorage" / "GoogleDrive-someone"
        folder = disk / "My Drive" / "Steamwoven"
        folder.mkdir(parents=True)
        (disk / ".Trash" / "other").mkdir(parents=True)
        for name in (ha.FILE_NAME, ha.NOTE_NAME, ha.PART_NAME, "letter.txt", "other/deep.txt"):
            (disk / ".Trash" / name).write_text("keep " + name)
        (folder / "mine.txt").write_text("mine")
        self.targets(Drive=folder)
        return disk, folder

    def test_google_drive_gets_the_new_content_in_the_same_files_and_nothing_is_deleted(self):
        disk, folder = self.drive()
        trash, touched = tree(disk / ".Trash"), []
        self.assertTrue(ha.in_google_drive(folder))
        self.assertFalse(ha.in_google_drive(self.one) or ha.in_google_drive(self.tmp / "GoogleDrive-x") or ha.in_google_drive(self.tmp / "CloudStorage" / "Dropbox"))
        def watched(real):
            def call(path, *rest, **options):
                touched.extend(str(p) for p in (path, *rest) if isinstance(p, (str, os.PathLike)) and disk in Path(p).parents)
                return real(path, *rest, **options)
            return call
        with contextlib.ExitStack() as stack:
            for name in ("unlink", "remove", "rename", "replace", "rmdir"):
                stack.enter_context(mock.patch.object(os, name, watched(getattr(os, name))))
            self.assertEqual(self.publish()[0], 0)
            before = {name: (folder / name).stat().st_ino for name in (ha.FILE_NAME, ha.NOTE_NAME)}
            for text in ("newer " * 50_000, "short"):  # a longer and a shorter archive
                (self.pack / "INDEX.md").write_text(text)
                code, said = self.publish()
                self.assertEqual((code, {name: (folder / name).stat().st_ino for name in before}), (0, before), said)
                with zipfile.ZipFile(folder / ha.FILE_NAME) as archive:
                    self.assertIsNone(archive.testzip())
                    self.assertEqual(archive.read(f"hd-packs/{hp.PACK_ID}/INDEX.md").decode(), text)
                self.assertIn("the installed HD, ", self.run_it("--status")[1])
                self.assertIn("fits it", self.run_it("--status")[1])
        self.assertEqual(touched, [])
        self.assertEqual(tree(disk / ".Trash"), trash)
        self.assertEqual(sorted(os.listdir(folder)), ["mine.txt", ha.NOTE_NAME, ha.FILE_NAME])

    def test_a_write_into_google_drive_that_breaks_off_is_no_archive_and_is_repaired(self):
        _, folder = self.drive()
        for path in (self.pack / "big-1.txt", self.pack / "big-2.txt"):
            path.write_bytes(b"x" * ha.MAX_HEAD)  # an archive longer than its first block
        self.assertEqual(self.publish()[0], 0)
        whole, sizes = (folder / ha.FILE_NAME).stat().st_size, []
        copy, sha = ha.shutil.copyfileobj, hp.sha256
        def full(source, target, length):
            target.write(b"half")
            target.flush()
            sizes.append((folder / ha.FILE_NAME).stat().st_size)
            raise OSError(28, "No space left on device", str(folder))
        def killed(source, target, length):
            target.write(b"half")
            target.flush()
            raise KeyboardInterrupt
        def misread(path):
            return "0" * 64 if Path(path).parent == folder else sha(path)
        for number, (owner, name, broken) in enumerate(((ha.shutil, "copyfileobj", full), (hp, "sha256", misread), (ha.shutil, "copyfileobj", killed))):
            (self.pack / "INDEX.md").write_text(f"newer {number}")
            with mock.patch.object(owner, name, broken):
                if broken is killed:
                    with self.assertRaises(KeyboardInterrupt):
                        self.publish()
                else:
                    code, said = self.publish()
                    self.assertEqual((code, said.count("may be unfinished")), (1, 1), said)
                    self.assertNotIn(str(self.tmp), said)
            self.assertIsNone(ha.read_head(folder / ha.FILE_NAME))
            self.assertEqual(set((folder / ha.NOTE_NAME).read_bytes()), {0}, "no description of the old archive, whose size the torn file still has")
            self.assertNotIn("Drive", json.loads((self.settings.parent / "state.json").read_text()))
            self.assertIn("did not make", self.run_it("--status")[1])
            code, said = self.publish()
            self.assertEqual((code, ha.shutil.copyfileobj), (0, copy), said)
            with zipfile.ZipFile(folder / ha.FILE_NAME) as archive:
                self.assertIsNone(archive.testzip())
            self.assertIn("fits it", self.run_it("--status")[1])
        self.assertEqual(sizes, [whole])

    def test_a_copy_an_older_command_left_in_google_drive_is_named_and_stays(self):
        _, folder = self.drive()
        (folder / ha.PART_NAME).write_bytes(bytes(50_000))
        code, said = self.publish()
        self.assertEqual((code, (folder / ha.PART_NAME).stat().st_size), (0, 50_000), said)
        self.assertIn(f"Drive: {ha.PART_NAME} of an older version", said)
        with mock.patch.object(ha.shutil, "disk_usage", lambda path: mock.Mock(free=ha.SPARE + 10_000)):
            self.assertIn("not enough free space", ha.refusal(folder, 50_000), "it is not counted as space")

    def test_what_a_killed_run_left_does_not_count_as_used_space(self):
        size = 50_000
        (self.one / ha.PART_NAME).write_bytes(bytes(size))
        (self.settings.parent / f"{ha.FILE_NAME}.part").write_bytes(bytes(size))
        def usage(path):
            left = sum(p.stat().st_size for p in Path(path).iterdir() if p.is_file() and p.name.endswith((".tmp", ".part")))
            return mock.Mock(free=ha.SPARE + size - left)
        with mock.patch.object(ha.shutil, "disk_usage", usage):
            code, said = self.publish()
        self.assertEqual((code, sorted(os.listdir(self.one))), (0, sorted([ha.FILE_NAME, ha.NOTE_NAME])), said)

    def test_notes_that_cannot_be_kept_or_read_stop_no_target(self):
        real = hp.atomic_write
        def full(path, data):
            raise OSError(28, "No space left on device", str(path))
        with mock.patch.object(hp, "atomic_write", full):
            code, said = self.publish()
        self.assertEqual((code, said.count("could not be noted"), (self.two / ha.FILE_NAME).is_file()), (1, 2, True), said)
        self.assertNotIn(str(self.tmp), said)
        self.assertIs(hp.atomic_write, real)
        self.assertEqual(self.publish()[0], 0)
        state = self.settings.parent / "state.json"
        rows = json.loads(state.read_text())
        del rows["One"]["created"]
        state.write_text(json.dumps(rows))
        self.assertEqual(self.run_it("--status")[0], 0)
        self.assertEqual(self.publish()[0], 0)

    def test_no_run_beside_another_or_during_an_install(self):
        with open(self.settings.parent / "publish.lock", "a") as handle:
            fcntl.flock(handle, fcntl.LOCK_EX)
            self.assertIn("another run is publishing", self.publish()[1])
        with mock.patch.object(ha, "LOCK_WAIT_S", 0.0):
            with hp.Lock(self.pack.parent):
                self.assertIn("another hd_pack write is running", self.publish()[1])
            with ha.kit_install.kit_lock(self.kit.parent):
                self.assertIn("another install holds", self.publish()[1])
        self.assertFalse((self.one / ha.FILE_NAME).exists() or (self.pack.parent / ".hd-pack.lock").exists())
        self.assertEqual(self.publish()[0], 0)

    def test_status_names_each_state(self):
        self.targets(One=self.one, Two=self.two, Gone=self.tmp / "none" / "x")
        with mock.patch.object(ha, "upload_state", lambda path: "uploading"):
            said = self.run_it("--status")[1]
            self.assertIn("One: no archive\nTwo: no archive\nGone: the cloud folder is not on this Mac", said)
            self.targets(One=self.one, Two=self.two)
            self.publish()
            self.assertEqual(self.run_it("--status")[1].count("the installed HD, uploading"), 2)
            (self.settings.parent / "state.json").write_text("broken")
            self.assertEqual(self.run_it("--status")[1].count("Z, the installed HD, uploading"), 2, "without its notes the content tells")
            (self.one / ha.FILE_NAME).write_bytes(b"PK\x03\x04 by hand" + bytes(100))
            (self.pack / "INDEX.md").write_text("newer")
            said = self.run_it("--status")[1]
        self.assertIn("One: a file that this command did not make, uploading", said)
        self.assertIn("NOT the installed HD, run --publish", said)
        self.assertNotIn(str(self.tmp), said)

    def test_the_upload_words(self):
        for answer, words in (([True, True, False], "uploaded"), ([True, False, True], "uploading"), ([True, False, False], "not uploaded yet"),
                              ([False, None, None], "upload unknown (not a cloud file for macOS)")):
            with mock.patch.object(ha, "cloud_flags", return_value=answer):
                self.assertEqual(ha.upload_state(self.one), words)
        with mock.patch.object(ha, "cloud_flags", side_effect=OSError("no such library")):
            self.assertEqual(ha.upload_state(self.one), "upload unknown")
        self.assertTrue(ha.upload_state(self.one).startswith("upload unknown"), "a plain folder, asked of the real system")

    def test_a_wrong_settings_file_is_refused(self):
        for text in ("{", "[]", json.dumps({"schema": 1, "kind": ha.SETTINGS_KIND, "targets": []}),
                     json.dumps({"schema": 1, "kind": ha.SETTINGS_KIND, "targets": [{"name": "A", "folder": "relative"}]})):
            self.settings.write_text(text)
            self.assertEqual(self.publish()[0], 1)
        self.settings.unlink()
        self.assertIn("no settings file", self.publish()[1])


if __name__ == "__main__":
    unittest.main()
