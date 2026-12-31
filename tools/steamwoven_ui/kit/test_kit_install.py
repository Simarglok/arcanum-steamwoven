"""ARC-DEV-3475: the kit install step (bake what is missing, compare with kit.json) on synthetic masters; no game file."""
from __future__ import annotations

import json
from pathlib import Path
import contextlib
import fcntl
import io
import os
import shutil
import subprocess
import sys
import tempfile
import threading
import time
import unittest
from unittest import mock

from tools.steamwoven_ui.kit import bake, fixtures, kit_copies, kit_guard, kit_install
from tools.steamwoven_ui.shared import pngio


class KitInstallTests(unittest.TestCase):
    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        root = Path(temporary.name)
        self.masters, self.out, self.kit = root / "masters", root / "baked", root / "kit.json"
        self.masters.mkdir()
        self.parts: list[dict] = []

    def part(self, part_id: str, status: str = "master", master: bool = True, provenance: str | None = "fit:x", seed: int = 36) -> None:
        self.parts.append({"id": part_id, "size": [seed, 24], "size_basis": "units", "status": status, "provenance": provenance})
        if master:
            self.master(part_id, seed)
        self.kit.write_text(json.dumps({"parts": self.parts}))

    def master(self, part_id: str, width: int = 36) -> None:
        (self.masters / f"{part_id}.png").write_bytes(pngio.encode(bake._synthetic_master(width, 24)))

    def install(self, **options) -> tuple[bool, list[str]]:
        return kit_install.install(self.masters, self.out, self.kit, **options)

    def test_a_lost_fixture_master_with_nothing_baked_fails_and_is_named(self) -> None:
        passed, lines = kit_install.install(self.masters, self.out, bake.KIT)  # the real kit.json, no master and no baked set
        self.assertFalse(passed)
        for fixture in fixtures.FIXTURES:
            self.assertTrue(any(line.startswith(f"ERROR {fixture.ident}: no master file and not baked") for line in lines), fixture.ident)

    def test_what_is_missing_is_baked_in_every_step_and_a_second_run_bakes_nothing(self) -> None:
        self.part("plate.a")
        self.part("fixture.b", status="planned", provenance=None)  # a master on disk is accepted whatever its status says
        self.part("plate.later", status="planned", master=False, provenance=None)
        self.part("picture.pack", master=False, provenance="rule:icon_rule:picture.pack")  # HD pack art, not a kit master
        passed, lines = self.install()
        self.assertTrue(passed, lines)
        self.assertIn("2 accepted parts", lines[-1])
        self.assertIn("8 step files baked now", lines[-1])
        for step in bake.STEPS:
            self.assertEqual([p["id"] for p in bake.read_manifest(self.out / step)["parts"]], ["fixture.b", "plate.a"])
        passed, lines = self.install()
        self.assertTrue(passed, lines)
        self.assertIn("0 step files baked now", lines[-1])

    def test_a_new_step_picture_counts_as_not_installed(self) -> None:  # ARC-UI-4405
        self.part("plate.a")
        self.assertTrue(self.install()[0])
        bake.write_step_picture(self.masters, "x1-2", "plate.a", bake._synthetic_master(18, 12), bake.sha256((self.masters / "plate.a.png").read_bytes()))
        passed, lines = self.install(dry_run=True)
        self.assertFalse(passed)
        self.assertIn("ERROR plate.a: baked from an older master or bake (x1-2)", lines)
        self.assertTrue(self.install()[0])
        self.assertEqual(pngio.read(self.out / "x1-2" / "plate.a.png").data, bake._synthetic_master(18, 12).data)

    def test_a_new_master_and_a_lost_baked_file_are_baked_again(self) -> None:
        self.part("plate.a")
        self.assertTrue(self.install()[0])
        (self.out / "x1-2" / "plate.a.png").unlink()
        passed, lines = self.install(dry_run=True)
        self.assertFalse(passed)
        self.assertIn("ERROR plate.a: the baked file is missing or changed (x1-2)", lines)
        self.assertTrue(self.install()[0])
        image = bake._synthetic_master(36, 24)
        image.data[0] ^= 255
        image.data[3] = 255
        (self.masters / "plate.a.png").write_bytes(pngio.encode(image))
        passed, lines = self.install(dry_run=True)
        self.assertIn("baked from an older master", "\n".join(lines))
        self.assertTrue(self.install()[0])

    def test_an_extra_png_that_is_not_a_kit_part_is_warned_by_name_and_does_not_fail(self) -> None:
        self.part("plate.a")
        (self.masters / "plate.rejected.png").write_bytes(b"not even a png")
        passed, lines = self.install()
        self.assertTrue(passed, lines)
        self.assertIn(f"WARN {self.masters / 'plate.rejected.png'}: not a part of kit.json, not baked", lines)
        self.assertFalse((self.out / "x1" / "plate.rejected.png").exists())

    def test_parts_that_cannot_be_baked_fail_and_are_all_named_in_the_last_line(self) -> None:
        self.part("plate.a")
        self.part("plate.gone", master=False)
        self.part("plate.broken", master=False)
        (self.masters / "plate.broken.png").write_bytes(b"not a png")
        passed, lines = self.install()
        self.assertFalse(passed)
        self.assertEqual(lines[-1], "KIT install FAIL: 2 of 3 accepted parts are missing from the baked sets: plate.broken, plate.gone")
        self.assertIn("ERROR plate.gone: no master file and not baked (x1, x2-3, x1-2, x1-3)", lines)
        self.assertTrue((self.out / "x1" / "plate.a.png").is_file(), "the others are installed")

    def test_a_master_that_went_after_its_bake_is_a_warning(self) -> None:
        self.part("plate.a")
        self.part("plate.b")
        self.assertTrue(self.install()[0])
        (self.masters / "plate.b.png").unlink()
        passed, lines = self.install()
        self.assertTrue(passed, lines)
        self.assertIn("WARN plate.b: its master file is gone, the baked copy stays", lines)

    def test_a_size_kit_json_does_not_allow_fails_even_when_an_older_bake_is_there(self) -> None:
        self.part("plate.a")
        self.assertTrue(self.install()[0])
        self.parts[0]["size"] = [48, 24]
        self.kit.write_text(json.dumps({"parts": self.parts}))
        passed, lines = self.install()
        self.assertFalse(passed)
        self.assertIn("plate.a", lines[-1])

    def test_a_machine_without_a_kit_skips_and_says_so(self) -> None:
        self.part("plate.a", master=False)
        self.masters.rmdir()
        passed, lines = self.install()
        self.assertTrue(passed)
        self.assertTrue(lines[0].startswith("KIT install SKIP"), lines)
        self.assertFalse(self.out.exists())

    def test_the_repositorys_own_kit_names_its_hd_pack_arts_apart(self) -> None:
        parts = json.loads(bake.KIT.read_text(encoding="utf-8"))["parts"]
        accepted = set(kit_install.accepted_parts(parts, {}))
        self.assertIn("board.inttop", accepted)
        self.assertNotIn("picture.scroll_0", accepted)


class InstallPartsTests(unittest.TestCase):
    """ARC-UI-6065: named parts of a task into a synthetic kit, under the lock."""

    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        base = Path(temporary.name)
        self.root, self.kit = base / "kit", base / "kit.json"
        self.ids = ["plate.a", "plate.b", "plate.c"]
        self.kit.write_text(json.dumps({"parts": [{"id": i, "size": [36, 24], "size_basis": "units", "status": "master"} for i in self.ids]}))
        for part_id in self.ids:
            self.picture(self.root / "masters", part_id, 0)
        self.assertEqual(bake.bake(self.root / "masters", self.root / "baked", list(bake.STEPS), kit=self.kit).errors, [])
        self.source = base / "task"

    @staticmethod
    def picture(folder: Path, part_id: str, shade: int, width: int = 36) -> None:
        image = bake._synthetic_master(width, 24)
        image.data[0::4] = bytes([shade]) * (len(image.data) // 4)
        (folder / part_id).parent.mkdir(parents=True, exist_ok=True)
        (folder / f"{part_id}.png").write_bytes(pngio.encode(image))

    def run_parts(self, ids: list[str], task: str = "ARC-UI-1", expected: dict | None = None, source: Path | None = None, **options) -> list[str]:
        expected = kit_install.part_hashes(self.root, ids) if expected is None else expected
        return kit_install.install_parts(self.root, task, source or self.source, ids, expected, kit=self.kit, **options)

    def master(self, part_id: str) -> bytes:
        return (self.root / f"masters/{part_id}.png").read_bytes()

    def test_installs_the_part_with_a_backup_and_leaves_the_rest(self) -> None:
        self.picture(self.source, "plate.a", 9)
        (self.source / "provenance/rule").mkdir(parents=True)
        (self.source / "provenance/rule/plate.a.json").write_text("{}")
        before, old = kit_install.tree(self.root), self.master("plate.a")
        lines = self.run_parts(["plate.a"])
        self.assertIn("KIT parts PASS: 1 parts installed", lines[-1])
        after = kit_install.tree(self.root)
        changed = {name for name in after if after[name] != before.get(name)}
        self.assertEqual(changed, {"masters/plate.a.png", "provenance/rule/plate.a.json", *(f"baked/{s}/{n}" for s in bake.STEPS for n in ("plate.a.png", "manifest.json"))})
        self.assertEqual((self.root / "backup-pre-ARC-UI-1/masters/plate.a.png").read_bytes(), old)
        self.assertEqual(bake.verify(self.root / "masters", self.root / "baked", list(bake.STEPS)).errors, [])
        self.picture(self.source, "plate.a", 10)  # a second round keeps the first backup
        self.run_parts(["plate.a"])
        self.assertEqual((self.root / "backup-pre-ARC-UI-1/masters/plate.a.png").read_bytes(), old)
        self.assertTrue((self.root / "backup-pre-ARC-UI-1-2/masters/plate.a.png").is_file())

    def refused(self, text: str, ids: list[str], **options) -> None:
        before = kit_install.tree(self.root)
        with self.assertRaisesRegex(kit_install.InstallError, text):
            self.run_parts(ids, **options)
        self.assertEqual(kit_install.tree(self.root), before)
        self.assertEqual(list(self.root.glob("backup-pre-*")), [])

    def test_a_part_that_changed_since_its_hash_stops_before_writing(self) -> None:
        self.picture(self.source, "plate.a", 9)
        self.picture(self.source, "plate.b", 9)
        expected = kit_install.part_hashes(self.root, ["plate.a", "plate.b"])
        self.picture(self.root / "masters", "plate.b", 5)
        self.refused("since the expected hashes were taken, nothing written: plate.b$", ["plate.a", "plate.b"], expected=expected)
        self.refused("no expected hashes of plate.b", ["plate.b"], expected={})

    def test_a_bad_candidate_stops_before_writing(self) -> None:
        self.refused("no .*plate.a.png", ["plate.a"])
        self.picture(self.source, "plate.a", 9, width=42)
        self.refused("do not bake.*42 x 24", ["plate.a"])
        self.picture(self.source, "plate.zz", 9)
        self.refused("do not bake.*not a part of the kit", ["plate.zz"])

    def test_old_step_pictures_are_not_dropped_silently(self) -> None:
        size = bake.baked_size(36, 24, "x1-3")
        master = bake.sha256(self.master("plate.a"))
        bake.write_step_picture(self.root / "masters", "x1-3", "plate.a", bake._synthetic_master(*size), master)
        self.assertEqual(bake.bake(self.root / "masters", self.root / "baked", list(bake.STEPS), kit=self.kit).errors, [])
        self.picture(self.source, "plate.a", 9)
        self.refused("step pictures of the old master", ["plate.a"])
        self.run_parts(["plate.a"], drop_step_pictures=True)
        self.assertFalse((self.root / "masters/steps/x1-3/plate.a.png").exists())
        self.assertTrue((self.root / "backup-pre-ARC-UI-1/masters/steps/x1-3/plate.a.png").is_file())

    def test_a_failed_bake_puts_the_tasks_files_back(self) -> None:
        self.picture(self.source, "plate.a", 9)
        before, real = kit_install.tree(self.root), bake.bake

        def failing(masters, out, *args, **options):
            report = real(masters, out, *args, **options)
            if out == self.root / "baked":
                report.errors.append("disk full")
            return report
        with mock.patch.object(bake, "bake", failing), self.assertRaisesRegex(kit_install.InstallError, "disk full.*back as they were"):
            self.run_parts(["plate.a"])
        self.assertEqual(kit_install.tree(self.root), before)

    def test_a_restore_keeps_what_another_bake_wrote(self) -> None:
        self.picture(self.source, "plate.a", 9)
        old, real, calls = self.master("plate.a"), bake.bake, []

        def blocked(masters, out, *args, **options):
            if out != self.root / "baked":
                return real(masters, out, *args, **options)
            calls.append(1)
            self.picture(self.root / "masters", "plate.b", 5)  # a bake.py by hand bakes another part, and ours finds its lock
            self.assertEqual(real(masters, out, list(bake.STEPS), {"plate.b"}, kit=self.kit).errors, [])
            return bake.Report(errors=["another bake holds the lock"])
        with mock.patch.object(bake, "bake", blocked), self.assertRaisesRegex(kit_install.InstallError, "back as they were"):
            self.run_parts(["plate.a"])
        self.assertEqual((calls, self.master("plate.a")), ([1], old))
        report = bake.verify(self.root / "masters", self.root / "baked", list(bake.STEPS))
        self.assertEqual((report.errors, report.warnings), ([], []))

    def test_an_unfinished_restore_goes_on_and_is_named(self) -> None:
        self.picture(self.source, "plate.a", 9)
        self.picture(self.source, "plate.b", 9)
        old, real_bake, real_write, broken = self.master("plate.b"), bake.bake, bake._write_atomic, []

        def failing(masters, out, *args, **options):
            report = real_bake(masters, out, *args, **options)
            if out == self.root / "baked":
                report.errors.append("disk full")
                broken.append(1)
            return report

        def write(path, data):
            if broken and path == self.root / "masters/plate.a.png":
                raise OSError("no space")
            real_write(path, data)
        with mock.patch.object(bake, "bake", failing), mock.patch.object(bake, "_write_atomic", write), \
                self.assertRaisesRegex(kit_install.InstallError, "HALF INSTALLED, not put back: masters/plate.a.png .no space.*backup-pre-ARC-UI-1"):
            self.run_parts(["plate.a", "plate.b"])
        self.assertEqual(self.master("plate.b"), old)

    def test_a_candidate_changed_during_the_wait_is_not_installed(self) -> None:
        self.picture(self.source, "plate.a", 9)
        checked, real = (self.source / "plate.a.png").read_bytes(), kit_install.kit_lock

        def late(root, timeout):
            self.picture(self.source, "plate.a", 50)
            return real(root, timeout)
        with mock.patch.object(kit_install, "kit_lock", late):
            self.run_parts(["plate.a"])
        self.assertEqual(self.master("plate.a"), checked)

    def test_hashes_of_a_held_kit_fail_in_words(self) -> None:
        out, err = io.StringIO(), io.StringIO()
        with kit_install.kit_lock(self.root, 1), contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            self.assertEqual(kit_install.main(["hashes", "--root", str(self.root), "--parts", "plate.a", "--timeout", "0"]), 1)
        self.assertEqual(out.getvalue(), "")
        self.assertIn("another install holds", err.getvalue())

    def test_a_changed_file_that_is_not_on_the_list_is_named(self) -> None:
        self.picture(self.source, "plate.a", 9)
        real = bake.bake

        def meddling(masters, out, *args, **options):
            if out == self.root / "baked":
                self.picture(self.root / "masters", "plate.c", 77)
            return real(masters, out, *args, **options)
        with mock.patch.object(bake, "bake", meddling), self.assertRaisesRegex(kit_install.InstallError, "not on the list: masters/plate.c.png"):
            self.run_parts(["plate.a"])

    def test_two_installs_at_once_both_end_with_their_parts(self) -> None:
        results: dict[str, list[str]] = {}
        sources = {}
        for number, part_id in enumerate(("plate.a", "plate.b"), 1):
            sources[part_id] = self.root.parent / f"task{number}"
            self.picture(sources[part_id], part_id, 40 + number)
        expected = kit_install.part_hashes(self.root, ["plate.a", "plate.b"])
        inside, most = [], []
        real = kit_install.tree

        def slow(root):
            inside.append(1)
            most.append(len(inside))
            time.sleep(0.1)
            try:
                return real(root)
            finally:
                inside.pop()

        def work(number: int, part_id: str) -> None:
            results[part_id] = self.run_parts([part_id], f"ARC-UI-{number}", expected, sources[part_id], timeout=30)
        with mock.patch.object(kit_install, "tree", slow):
            threads = [threading.Thread(target=work, args=item) for item in enumerate(sources, 1)]
            for thread in threads:
                thread.start()
            for thread in threads:
                thread.join()
        self.assertEqual(max(most), 1, "one run waited while the other wrote")
        for part_id, source in sources.items():
            self.assertIn("PASS", results[part_id][-1])
            self.assertEqual(self.master(part_id), (source / f"{part_id}.png").read_bytes())
        self.assertEqual(kit_install.compare(self.ids, bake.find_masters(self.root / "masters"), self.root / "baked", self.root / "masters"), ({}, []))

    def test_the_wait_has_a_limit(self) -> None:
        self.picture(self.source, "plate.a", 9)
        lock = self.root / kit_install.LOCK
        lock.parent.mkdir()
        with open(lock, "a") as held:
            fcntl.flock(held, fcntl.LOCK_EX)
            self.refused("another install holds", ["plate.a"], timeout=0.3)
        self.run_parts(["plate.a"], timeout=0.3)

    def test_a_lock_file_removed_by_its_holder_is_taken_anew(self) -> None:  # lockf without -k removes the file when it ends
        lock = self.root / kit_install.LOCK
        lock.parent.mkdir()
        held = open(lock, "a")
        fcntl.flock(held, fcntl.LOCK_EX)

        def end() -> None:
            os.unlink(lock)
            held.close()
        timer = threading.Timer(0.3, end)
        timer.start()
        with kit_install.kit_lock(self.root, 10):
            with open(lock) as other, self.assertRaises(BlockingIOError):
                fcntl.flock(other, fcntl.LOCK_EX | fcntl.LOCK_NB)
        timer.join()

    @unittest.skipUnless(shutil.which("lockf"), "no lockf on this machine")
    def test_it_is_the_lock_lockf_takes(self) -> None:
        with kit_install.kit_lock(self.root, 1):
            done = subprocess.run(["lockf", "-k", "-s", "-t", "0", str(self.root / kit_install.LOCK), "true"])
        self.assertEqual(done.returncode, 75)
        self.assertEqual(subprocess.run(["lockf", "-k", "-s", "-t", "0", str(self.root / kit_install.LOCK), "true"]).returncode, 0)

    @unittest.skipUnless(shutil.which("lockf") and shutil.which("lsof"), "no lockf or lsof on this machine")
    def test_inside_a_lockf_on_the_same_file_it_stops_at_once(self) -> None:
        lock = self.root / kit_install.LOCK
        lock.parent.mkdir()
        command = [sys.executable, "-B", kit_install.__file__, "hashes", "--root", str(self.root), "--parts", "plate.a", "--timeout", "60"]
        for wrapped in (command, ["/bin/sh", "-c", 'before=1; "$@"; exit $?', "sh", *command]):  # directly, and through a script
            start = time.monotonic()
            done = subprocess.run(["lockf", "-k", str(lock), *wrapped], capture_output=True, text=True)
            self.assertEqual((done.returncode, done.stdout), (1, ""), done.stderr)
            self.assertIn("its own caller holds", done.stderr)
            self.assertLess(time.monotonic() - start, 30)

    def test_the_command_line(self) -> None:
        self.picture(self.source, "plate.a", 9)
        out = io.StringIO()
        common = ["--root", str(self.root), "--kit", str(self.kit), "--parts", "plate.a"]
        with contextlib.redirect_stdout(out):
            self.assertEqual(kit_install.main(["hashes", *common]), 0)
        expect = self.root.parent / "expect.json"
        expect.write_text(out.getvalue())
        command = ["parts", "ARC-UI-1", "--from", str(self.source), "--expect", str(expect), *common]
        with contextlib.redirect_stdout(out):
            self.assertEqual(kit_install.main([*command, "--dry-run"]), 0)
            self.assertEqual(kit_install.main(command), 0)
            self.assertEqual(kit_install.main(command), 1)  # the kit is no longer what the file says
        self.assertIn("KIT parts FAIL: changed in the kit", out.getvalue())

    # ARC-DEV-6405: the copies made before a write, and the way back
    def test_a_day_gets_one_full_copy_and_none_means_no_install(self) -> None:
        before = kit_install.tree(self.root)
        self.picture(self.source, "plate.a", 9)
        with mock.patch.object(kit_copies, "_copy_folder", side_effect=OSError("No space left on device")):
            self.refused("full copy of the day cannot be made, nothing written: No space left", ["plate.a"])
        real = kit_copies._copy_folder

        def damaged(source: Path, target: Path) -> None:
            real(source, target)
            if source.name == "masters":
                (target / "plate.b.png").write_bytes(b"torn")
        with mock.patch.object(kit_copies, "_copy_folder", damaged):
            self.refused("differs from the kit in 1 files, the first: masters/plate.b.png", ["plate.a"])
        self.assertEqual([path.name for path in self.root.glob("*backup*")], [])
        lines = self.run_parts(["plate.a"])
        (full,) = self.root.glob("backup-full-*")
        self.assertEqual((kit_install.tree(full), kit_copies.read_hashes(full / "kit.sha")), (before, before))
        self.assertTrue(any(line.startswith("full copy of the day") for line in lines))
        self.picture(self.source, "plate.b", 9)
        self.assertFalse(any(line.startswith("full copy of the day") for line in self.run_parts(["plate.b"], "ARC-UI-2")))
        self.assertEqual((list(self.root.glob("backup-full-*")), kit_install.tree(full)), ([full], before), "the second install of the day makes none and leaves it")
        self.assertEqual(kit_copies.daily_full_copy(self.root, kit_install.tree(self.root), "2099-01-01"), "backup-full-2099-01-01")

    def test_the_full_copy_can_be_made_alone(self) -> None:
        def command() -> tuple[int, str]:
            out = io.StringIO()
            with contextlib.redirect_stdout(out):
                return kit_install.main(["full-copy", "--root", str(self.root)]), out.getvalue()
        before = kit_install.tree(self.root)
        self.assertIn("equal to the kit", command()[1])
        (full,) = self.root.glob("backup-*")
        self.assertEqual((kit_install.tree(full), kit_install.tree(self.root)), (before, before))
        code, text = command()
        self.assertEqual((code, "there already and is whole" in text), (0, True), text)
        (full / "masters/plate.a.png").write_bytes(b"torn")
        code, text = command()
        self.assertEqual((code, text.startswith("KIT full-copy FAIL: ")), (1, True), text)

    def test_restore_puts_the_kit_back_and_takes_away_what_was_added(self) -> None:
        self.kit.write_text(json.dumps({"parts": [{"id": i, "size": [36, 24], "size_basis": "units", "status": "master"} for i in [*self.ids, "plate.new"]]}))
        before = kit_install.tree(self.root)
        self.picture(self.source, "plate.a", 9)
        self.picture(self.source, "plate.new", 9)
        (self.source / "provenance/rule").mkdir(parents=True)
        (self.source / "provenance/rule/plate.new.json").write_text("{}")
        self.run_parts(["plate.a", "plate.new"])
        record = json.loads((self.root / "backup-pre-ARC-UI-1/copy.json").read_text())
        self.assertEqual(record["added"], sorted([*(f"baked/{step}/plate.new.png" for step in bake.STEPS), "masters/plate.new.png", "provenance/rule/plate.new.json"]))
        self.assertIn("masters/plate.a.png", record["replaced"])
        installed = kit_install.tree(self.root)
        self.assertIn("(dry run)", kit_install.restore_copy(self.root, "backup-pre-ARC-UI-1", dry_run=True)[-1])
        self.assertEqual(kit_install.tree(self.root), installed)
        self.assertIn("KIT restore PASS", kit_install.restore_copy(self.root, "backup-pre-ARC-UI-1")[-1])
        self.assertEqual(kit_install.tree(self.root), before)
        kit_install.restore_copy(self.root, "backup-pre-restore-ARC-UI-1")  # the restore is a write too: it has its own copy and way back
        self.assertEqual(kit_install.tree(self.root), installed)

    def test_restore_leaves_what_later_runs_installed(self) -> None:
        for number, part_id in enumerate(("plate.a", "plate.b"), 1):
            self.picture(self.source, part_id, 9)
            self.run_parts([part_id], f"ARC-UI-{number}")
        first, later = "backup-pre-ARC-UI-1", self.master("plate.b")
        kit_install.restore_copy(self.root, first)
        self.assertNotEqual(self.master("plate.a"), (self.source / "plate.a.png").read_bytes())
        self.assertEqual(self.master("plate.b"), later)
        self.assertEqual(bake.verify(self.root / "masters", self.root / "baked", list(bake.STEPS)).errors, [])
        self.picture(self.source, "plate.b", 77)
        self.run_parts(["plate.b"], "ARC-UI-3")
        now = kit_install.tree(self.root)
        with self.assertRaisesRegex(kit_install.InstallError, "changed in the kit since the run of backup-pre-ARC-UI-2, nothing written: .*masters/plate.b.png"):
            kit_install.restore_copy(self.root, "backup-pre-ARC-UI-2")
        self.assertEqual(kit_install.tree(self.root), now)

    def test_restore_after_a_killed_install_and_from_a_full_copy(self) -> None:
        before = kit_install.tree(self.root)
        self.picture(self.source, "plate.a", 9)
        self.run_parts(["plate.a"])
        backup = self.root / "backup-pre-ARC-UI-1"
        (backup / "kit-after.sha").unlink()  # what a kill between the first write and the end leaves
        self.picture(self.root / "masters", "plate.c", 5)
        with self.assertRaisesRegex(kit_install.InstallError, "was killed and others wrote since, nothing written: masters/plate.c.png"):
            kit_install.restore_copy(self.root, backup.name)
        (full,) = self.root.glob("backup-full-*")
        kit_install.restore_copy(self.root, full.name)
        self.assertEqual(kit_install.tree(self.root), before)
        self.run_parts(["plate.a"], "ARC-UI-2")
        (self.root / "backup-pre-ARC-UI-2/kit-after.sha").unlink()
        kit_install.restore_copy(self.root, "backup-pre-ARC-UI-2")
        self.assertEqual(kit_install.tree(self.root), before)
        (self.root / "backup-pre-ARC-UI-2/kit-before.sha").unlink()
        for name, text in (("backup-pre-ARC-UI-2", "nobody recorded"), ("backup-pre-none", "no copy of the kit"), ("../kit", "no copy of the kit"), ("masters", "no copy of the kit")):
            with self.assertRaisesRegex(kit_install.InstallError, text):
                kit_install.restore_copy(self.root, name)

    def test_the_plain_run_copies_what_it_bakes_and_nothing_when_all_is_baked(self) -> None:
        def plain() -> tuple[int, str]:
            out = io.StringIO()
            with mock.patch.object(kit_install.prompt_library, "default_local_root", return_value=self.root), contextlib.redirect_stdout(out):
                return kit_install.main(["--kit", str(self.kit)]), out.getvalue()
        self.assertEqual(plain()[0], 0)
        self.assertEqual(list(self.root.glob("backup-*")), [])
        self.picture(self.root / "masters", "plate.a", 9)
        before = kit_install.tree(self.root)
        with mock.patch.object(kit_copies, "_copy_folder", side_effect=OSError("disk")):
            code, text = plain()
        self.assertEqual((code, kit_install.tree(self.root)), (1, before), text)
        code, text = plain()
        self.assertEqual(code, 0, text)
        (copy,), (full,) = self.root.glob("backup-pre-bake-*"), self.root.glob("backup-full-*")
        self.assertEqual(kit_install.tree(full), before)
        self.assertEqual({name for name in kit_install.tree(copy)}, {f"baked/{step}/{name}" for step in bake.STEPS for name in ("plate.a.png", "manifest.json")})
        kit_install.restore_copy(self.root, copy.name)
        self.assertEqual(kit_install.tree(self.root), before)

    def test_restore_puts_back_the_row_of_a_part_baked_again_to_the_same_picture(self) -> None:
        for later in (False, True):
            before = kit_install.tree(self.root)
            old = kit_install._manifest_rows(self.root)
            with mock.patch.object(kit_install.time, "strftime", return_value=f"2099-01-0{1 + later}"), mock.patch.object(bake, "BAKE_VERSION", bake.BAKE_VERSION + 1):
                self.assertTrue(kit_install.install_shared(self.root, self.root / "masters", self.kit)[0])
                self.assertNotEqual(kit_install._manifest_rows(self.root), old)
                name = f"backup-pre-bake-2099-01-0{1 + later}"
                if later:
                    self.kit.write_text(json.dumps({"parts": [{"id": i, "size": [36, 24], "size_basis": "units", "status": "master"} for i in [*self.ids, "plate.new"]]}))
                    self.picture(self.source, "plate.new", 9)
                    self.run_parts(["plate.new"], "ARC-UI-9")
                kit_install.restore_copy(self.root, name)
            rows = kit_install._manifest_rows(self.root)
            self.assertEqual({key: row for key, row in rows.items() if key[1] != "plate.new"}, old)
            self.assertEqual(kit_install.tree(self.root) == before, not later)
            self.assertEqual(("x1", "plate.new") in rows, later)

    def test_restore_leaves_the_row_of_a_part_only_a_later_run_changed(self) -> None:
        self.picture(self.source, "plate.a", 0)  # the same bytes the kit holds
        self.picture(self.source, "plate.b", 9)
        self.run_parts(["plate.a", "plate.b"])
        self.picture(self.source, "plate.a", 50)
        self.run_parts(["plate.a"], "ARC-UI-2")
        kit_install.restore_copy(self.root, "backup-pre-ARC-UI-1")
        self.assertEqual(self.master("plate.a"), (self.source / "plate.a.png").read_bytes())
        self.assertNotEqual(self.master("plate.b"), (self.source / "plate.b.png").read_bytes())
        self.assertEqual(kit_install.compare(self.ids, bake.find_masters(self.root / "masters"), self.root / "baked", self.root / "masters"), ({}, []))

    def test_no_other_tool_writes_the_shared_kit(self) -> None:
        shared = self.root.parent / "main/local/steamwoven-ui"
        (shared / "work/T").mkdir(parents=True)
        master = shared / "masters/plate.a.png"
        master.parent.mkdir()
        master.write_bytes(b"old")
        image = bake._synthetic_master(36, 24)
        writes = [lambda: pngio.write(master, image), lambda: bake._write_atomic(master, b"x"), lambda: master.unlink(), lambda: shutil.rmtree(master.parent), lambda: master.write_text("x"),
                  lambda: (shared / "work/T/new.png").replace(master), lambda: (shared / "masters/new.png").touch()]
        (shared / "work/T/new.png").write_bytes(b"new")
        with mock.patch.object(kit_guard, "_main_checkout", return_value=os.path.realpath(self.root.parent / "main")):
            for write in writes:
                with self.assertRaisesRegex(kit_guard.SharedKitError, "kit_install.py parts"):
                    write()
            self.assertEqual((master.read_bytes(), os.listdir(master.parent)), (b"old", ["plate.a.png"]))
            pngio.write(shared / "work/T/plate.a.png", image)
            (shared / "provenance/surface").mkdir(parents=True)
            (shared / "provenance/surface/run.json").write_text("{}")
            with kit_install.kit_lock(shared):
                bake._write_atomic(master, b"installed")
        self.assertEqual(master.read_bytes(), b"installed")

    def test_no_tool_makes_a_working_folder_without_a_task(self) -> None:  # ARC-DEV-6951
        local = self.root.parent / "main/local"
        ui, pack_out = local / "steamwoven-ui", local / "res095/pack-out"
        for name in ("work/B-OLD", "inbox/B-OLD", "outbox/B-OLD-2", "work/new", "archive"):
            (ui / name).mkdir(parents=True)
        pack_out.mkdir(parents=True)
        with mock.patch.object(kit_guard, "_main_checkout", return_value=os.path.realpath(self.root.parent / "main")):
            for make in (lambda: (ui / "work/item-pictures/x").mkdir(parents=True), lambda: (ui / "inbox/B-NEW").mkdir(), lambda: os.makedirs(ui / "outbox/B-NEW/run", exist_ok=True),
                         lambda: (ui / "work/new").rename(ui / "codex-work/captures-2026-12-25"), lambda: (pack_out / "interface-items").mkdir(exist_ok=True),
                         lambda: shutil.copytree(ui / "work/new", ui / "work/statue-9124")):
                with self.assertRaisesRegex(kit_guard.FolderNameError, "task code"):
                    make()
            self.assertEqual((["B-OLD", "new"], ["B-OLD"], []), (sorted(os.listdir(ui / "work")), os.listdir(ui / "inbox"), os.listdir(pack_out)))
            for good in ("work/ARC-UI-7001/baked", "inbox/ARC-UI-7001-a", "outbox/arc-ui-7001-a", "work/B-OLD/fitted", "outbox/B-OLD", "codex-work/B-OLD/run", "work/B-OLD-2/placed", "archive/_new", "refs/new"):
                (ui / good).mkdir(parents=True)
            (pack_out / "ARC-UI-7001-items").mkdir()
            (pack_out / "interface-redraw-4x").mkdir()
            (ui / "inbox/.B-OLD.part").mkdir()
            shutil.rmtree(ui / "inbox/B-OLD")
            (ui / "inbox/.B-OLD.part").rename(ui / "inbox/B-OLD")  # an old batch written anew
            shutil.rmtree(ui / "work/B-OLD")
            (ui / "work/B-OLD").mkdir()
        (ui / "work/of-another-checkout").mkdir()

    def test_a_bake_by_hand_does_not_write_the_shared_kit(self) -> None:
        self.picture(self.root / "masters", "plate.a", 9)
        before, out = kit_install.tree(self.root), io.StringIO()
        with mock.patch.object(bake.prompt_library, "default_local_root", return_value=self.root), contextlib.redirect_stdout(out):
            self.assertEqual(bake.main(["bake", "--no-kit"]), 1)
        self.assertIn("kit_install.py", out.getvalue())
        self.assertEqual(kit_install.tree(self.root), before)
