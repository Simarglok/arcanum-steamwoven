"""ARC-DEV-4431: local-sweep moves only what the rules let go and never loses a file (synthetic folders only)."""
from __future__ import annotations

import contextlib
import errno
import fcntl
import io
import json
import os
from pathlib import Path
import runpy
import signal
import subprocess
import tempfile
import time
import unittest
from unittest import mock

from tools.local_dev import local_sweep, protected_data, tidy
from tools.local_dev.local_audit import Rule, Rules
from tools.local_dev.local_sweep import Issue, SweepError, World
from tools.steamwoven_ui import image_archive

NOW = 1_800_000_000.0
DAY = 86400
RULES = Rules((Rule("res2992", "keep", "a"), Rule("hd-font", "in use", "b"), Rule("steamwoven-ui", "in use", "c")), (), ())
UI = "steamwoven-ui"


class SweepCase(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.main = Path(temp.name).resolve() / "main"
        self.local = self.main / "local"
        self.rows: list[dict] = []
        self.issues = {n: Issue(False, NOW - 40 * DAY, "2026-11-20") for n in (2000, 2001, 2992, 3000, 3001)}
        self.texts: dict[int, str] = {}
        self.workspaces: tuple[str, ...] = ()
        self.tracked = ""
        self.held: set[str] | None = set()
        self.put(f"{UI}/archive/ARC-UI-2000/composite/a.png")
        self.put(f"{UI}/archive/ARC-UI-2000/final/a.png")
        self.put(f"{UI}/composites/ARC-UI-2000/a.png")
        self.put(f"{UI}/outbox/B-KIT-2001/a.png")
        self.put("res3000/a.bin")
        self.save()

    def put(self, rel: str, age: float = 50, text: str = "x" * 5000) -> Path:
        path = self.local / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)
        os.utime(path, (NOW - age * DAY,) * 2)
        return path

    def save(self, *rows: dict):
        self.rows += rows
        self.put(f"{UI}/archive/registry.jsonl", text="".join(json.dumps(row) + "\n" for row in self.rows))

    def world(self) -> World:
        return World(self.issues, self.texts, self.workspaces, lambda needles: self.tracked, lambda: self.held)

    def plan(self):
        return local_sweep.make_plan(self.main, RULES, self.world(), NOW)

    def planned(self) -> set[str]:
        return {move.item.rel for move in self.plan().moves}

    def reason(self, rel: str) -> str:
        plan = self.plan()
        self.assertNotIn(rel, {move.item.rel for move in plan.moves})
        return {path: why for path, _, why in plan.refused}.get(rel, "")

    def files(self) -> dict[str, str]:
        return {p.relative_to(self.local).as_posix(): p.read_text() for p in self.local.rglob("*") if p.is_file()}

    def run_sweep(self, apply: bool):
        return local_sweep.sweep(self.main, RULES, self.world(), NOW, apply)


class SweepTests(SweepCase):
    ALL = {f"{UI}/archive/ARC-UI-2000/composite", f"{UI}/composites/ARC-UI-2000", f"{UI}/outbox/B-KIT-2001", "res3000"}

    def test_dry_run_lists_size_and_rule_and_changes_nothing(self):
        before = self.files()
        code, lines = self.run_sweep(False)
        self.assertEqual((0, before, False), (code, self.files(), (self.local / "trash").exists()))
        for rel, rule in zip(sorted(self.ALL), ("R8", "R4", "R5", "R6")):
            self.assertTrue(any(f"MB  {rule}  local/{rel}  (" in line for line in lines), (rel, lines))
        self.assertIn("LOCAL-SWEEP 4 moves", lines[-1])
        self.assertNotIn(str(self.main), "\n".join(lines))

    def test_apply_moves_with_a_manifest_row_and_loses_no_file(self):
        before = self.files()
        code, lines = self.run_sweep(True)
        after = self.files()
        manifest = after.pop("trash/MANIFEST.tsv").splitlines()
        self.assertEqual(0, code)
        self.assertEqual(before, {name.removeprefix("trash/"): text for name, text in after.items()})
        self.assertIn(f"{UI}/archive/ARC-UI-2000/final/a.png", after)
        self.assertEqual(local_sweep.HEADER.rstrip("\n"), manifest[0])
        rows = [line.split("\t") for line in manifest[1:]]
        self.assertEqual({(f"local/{rel}", f"local/trash/{rel}") for rel in self.ALL}, {(row[0], row[1]) for row in rows})
        self.assertTrue(all(len(row) == 6 and int(row[2]) > 0 for row in rows))
        self.assertIn("moved 4, failed 0", lines[-1])

    def test_a_second_move_of_a_path_keeps_the_first(self):
        self.run_sweep(True)
        self.put("res3000/a.bin", text="second")
        self.run_sweep(True)
        self.assertEqual("second", (self.local / "trash/res3000~2/a.bin").read_text())
        self.assertEqual("x" * 5000, (self.local / "trash/res3000/a.bin").read_text())
        self.assertEqual(1, (self.local / "trash/MANIFEST.tsv").read_text().count("from\t"))

    def test_periods_run_from_the_close_and_from_the_last_write(self):
        self.issues[2000] = Issue(False, NOW - 13 * DAY, "2026-11-20")
        self.issues[2001] = Issue(False, NOW - 13 * DAY, "2026-11-20")
        self.put("res3000/new.bin", 13)
        self.assertEqual((set(), 4), (self.planned(), self.plan().waiting))
        self.issues[2000] = Issue(False, NOW - 14 * DAY, "2026-11-20")
        self.issues[2001] = Issue(False, NOW - 14 * DAY, "2026-11-20")
        self.assertEqual(self.ALL - {"res3000"}, self.planned())

    def test_an_open_unknown_or_old_code_issue_keeps_its_folder(self):
        self.issues[3000] = Issue(True, 0, "2026-11-20")
        self.issues[2001] = Issue(False, NOW - 90 * DAY, "2026-11-11")
        del self.issues[2000]
        plan = self.plan()
        self.assertEqual(([], 1), (plan.moves, plan.waiting))
        self.assertIn(f"{UI}/outbox/B-KIT-2001", plan.unknown)

    def test_a_path_open_in_a_process_is_refused(self):
        self.held = {str(self.local / "RES3000/a.bin"), str(self.local / f"{UI}/outbox/B-KIT-2001")}
        self.assertEqual("a process has it open", self.reason("res3000"))
        self.assertEqual("a process has it open", self.reason(f"{UI}/outbox/B-KIT-2001"))
        self.assertIn(f"{UI}/composites/ARC-UI-2000", self.planned())

    def test_a_path_an_open_issue_names_is_refused(self):
        self.texts = {9: "see `local/res3000/`", 10: "ARC-UI-2000 did it; keep archive/ARC-UI-2000/final/a.png", 11: "B-KIT-2001-b"}
        self.assertEqual("open issue #9 names it", self.reason("res3000"))
        self.assertEqual(self.ALL - {"res3000"}, self.planned())  # a task code in prose, final/ and a longer name hold nothing
        self.texts = {10: "archive/ARC-UI-2000/composite/a.png"}
        self.assertEqual("open issue #10 names it", self.reason(f"{UI}/archive/ARC-UI-2000/composite"))

    def test_a_path_of_an_open_workspace_is_refused(self):
        self.workspaces = ("arc-ui-3000-again", "arc-ui-20001")
        self.assertEqual("open workspace arc-ui-3000-again", self.reason("res3000"))
        self.assertEqual(self.ALL - {"res3000"}, self.planned())

    def test_a_path_a_tracked_file_names_is_refused(self):
        self.tracked = 'run local/res3000/tool.py\nDIR = ROOT / "ARC-UI-2000"\n'
        for rel in ("res3000", f"{UI}/archive/ARC-UI-2000/composite", f"{UI}/composites/ARC-UI-2000"):
            self.assertEqual("a tracked file on origin/main names it", self.reason(rel))

    def test_protected_data_is_refused(self):  # ARC-DEV-6941
        paths = {f"{UI}/archive/ARC-UI-2000/composite": "a path"}
        self.put("res3000/deep/Other-Service/a.bin")
        self.put(f"{UI}/outbox/B-KIT-2001/set/kept/a.png")
        listed = protected_data.ProtectedData({"other-service": "a name"}, {key.casefold(): why for key, why in {**paths, f"{UI}/outbox/B-KIT-2001/set/kept": "held"}.items()})
        world = self.world()
        world.protected = listed
        self.world = lambda: world
        self.assertEqual("holds deep/Other-Service/, which is protected (a name)", self.reason("res3000"))
        self.assertEqual("is protected (a path)", self.reason(f"{UI}/archive/ARC-UI-2000/composite"))
        self.assertEqual("holds set/kept/, which is protected (held)", self.reason(f"{UI}/outbox/B-KIT-2001"))
        self.assertEqual({f"{UI}/composites/ARC-UI-2000"}, self.planned())

    def test_protected_data_that_came_after_the_plan_stays(self):
        plan = self.plan()
        self.put("res3000/other-service/a.bin")
        lines, failed = local_sweep.apply_moves(self.main, plan, self.world(), NOW)
        self.assertEqual(0, failed)
        self.assertTrue(any(line.startswith("kept local/res3000: holds other-service/, which is protected") for line in lines), lines)
        self.assertTrue((self.local / "res3000/other-service/a.bin").is_file())

    def test_no_list_no_sweep(self):
        with mock.patch.object(protected_data, "LIST_PATH", self.main / "none.json"), self.assertRaises(protected_data.ProtectedDataError):
            self.run_sweep(True)
        self.assertEqual(self.ALL, self.planned())

    def test_links_are_refused(self):
        outside = self.main / "outside"
        outside.mkdir()
        (self.local / "res3001").symlink_to(outside)
        self.assertIn("link", self.reason("res3001"))
        (self.local / f"{UI}/composites").rename(self.main / "moved")
        (self.local / f"{UI}/composites").symlink_to(self.main / "moved")
        self.assertIn("link", self.reason(f"{UI}/composites/ARC-UI-2000"))

    def test_the_only_copy_of_a_final_image_stays(self):
        self.save({"task": "ARC-UI-2001", "file": "outbox/B-KIT-2001/a.png", "status": "final", "sha256": "1", "location": "pipeline"},
                  {"task": "ARC-UI-2000", "file": "composite/a.png", "status": "final", "sha256": "2", "location": "archive"})
        self.assertIn("(R3)", self.reason(f"{UI}/outbox/B-KIT-2001"))
        self.assertIn("(R3)", self.reason(f"{UI}/archive/ARC-UI-2000/composite"))
        self.save({"task": "ARC-UI-2000", "file": "final/a.png", "status": "final", "sha256": "2", "location": "archive"})
        self.assertIn(f"{UI}/archive/ARC-UI-2000/composite", self.planned())

    def test_a_composite_without_an_archive_copy_stays(self):
        self.put(f"{UI}/composites/ARC-UI-3001/a.png")
        self.assertIn("(R5)", self.reason(f"{UI}/composites/ARC-UI-3001"))

    def test_an_unreadable_registry_keeps_every_kit_path(self):
        self.put(f"{UI}/archive/registry.jsonl", text="{broken")
        self.assertEqual({"res3000"}, self.planned())

    def test_a_batch_belongs_to_every_task_that_holds_its_files(self):
        self.put(f"{UI}/inbox/B-PLAIN/batch.json")
        self.assertIn(f"{UI}/inbox/B-PLAIN", self.plan().unknown)
        self.save({"task": "ARC-UI-3001", "file": "outbox/B-PLAIN/a.png", "status": "intermediate", "sha256": "1", "location": "pipeline"})
        self.assertIn(f"{UI}/inbox/B-PLAIN", self.planned())
        self.issues[3001] = Issue(True, 0, "2026-11-20")
        self.assertNotIn(f"{UI}/inbox/B-PLAIN", self.planned())

    def test_kept_classes_work_folders_and_the_trash_are_no_candidates(self):
        for rel in ("res2992/a", "hd-font/a", f"{UI}/work/ARC-UI-2000/a", f"{UI}/masters/a", "trash/res3001/a"):
            self.put(rel)
        plan = self.plan()
        self.assertEqual(self.ALL, {move.item.rel for move in plan.moves})
        self.assertEqual(([], []), (plan.refused, plan.unknown))

    def test_a_task_code_decides_whose_a_batch_is(self):  # ARC-DEV-6951
        self.issues |= {n: Issue(False, NOW - 40 * DAY, "2026-11-20") for n in (2026, 2048, 2705, 2900)}
        self.issues[2900] = Issue(True, 0, "2026-11-20")
        for name in ("ARC-UI-3000-g9001", "ARC-UI-3000-g2705t", "arc-ui-3000-a", "surface-3000-look"):
            self.put(f"{UI}/outbox/{name}/a.png")
        held = ("ARC-UI-3000-g2900b",)
        nobody = ("captures-2026-12-25", "look-2048", "statue-9124", "g2705t")
        for name in (*held, *nobody):
            self.put(f"{UI}/outbox/{name}/a.png")
        plan = self.plan()
        moves = {move.item.rel.rpartition("/")[2]: move.item.issues for move in plan.moves}
        self.assertEqual({name: (3000,) for name in ("ARC-UI-3000-g9001", "ARC-UI-3000-g2705t", "arc-ui-3000-a", "surface-3000-look")},
                         {name: issues for name, issues in moves.items() if "3000" in name and name != "res3000"})
        self.assertEqual({f"{UI}/outbox/{name}" for name in nobody}, set(plan.unknown))
        self.assertEqual([f"{UI}/outbox/{name}" for name in held], [rel for rel, _, _ in plan.later])

    def test_work_and_pack_out_folders_without_a_task_are_only_listed(self):  # ARC-DEV-6951
        for rel in (f"{UI}/work/ARC-UI-2000/a", f"{UI}/work/item-pictures/a", f"{UI}/work/kit-install.lock", "res095/pack-out/interface-redraw-4x/a", "res095/pack-out/fonts-20261112-171/a",
                    "res095/pack-out/kit-pilot-3000/a"):
            self.put(rel)
        before = self.files()
        code, lines = self.run_sweep(apply=True)
        self.assertEqual([f"{UI}/work/item-pictures", "res095/pack-out/fonts-20261112-171"], self.plan().unknown)
        self.assertTrue(any(f"local/{UI}/work/item-pictures" in line and line.startswith("no known task") for line in lines))
        after = self.files()
        self.assertEqual({rel for rel in before if "/work/" in rel or "pack-out" in rel} - set(after), set())

    def test_no_lsof_answer_moves_nothing(self):
        self.held = None
        before = self.files()
        with self.assertRaises(SweepError):
            self.run_sweep(True)
        self.assertEqual(before, self.files())

    def test_a_path_opened_after_the_plan_stays(self):
        world, answers = self.world(), [set(), set(), {str(self.local / f"{UI}/archive/ARC-UI-2000/composite/a.png")}, set(), set()]
        world.open_paths = lambda: answers.pop(0)  # the plan, then once per move
        _, lines = local_sweep.sweep(self.main, RULES, world, NOW, True)
        self.assertTrue((self.local / f"{UI}/archive/ARC-UI-2000/composite/a.png").is_file())
        self.assertEqual([], answers)
        self.assertIn("moved 3, failed 0", lines[-1])

    def test_another_disk_fails_the_move_and_keeps_the_path(self):
        before = self.files()
        with mock.patch.object(local_sweep, "_rename", side_effect=OSError(errno.EXDEV, "Cross-device link")):
            code, lines = self.run_sweep(True)
        after = self.files()
        self.assertEqual(local_sweep.HEADER, after.pop("trash/MANIFEST.tsv"))
        self.assertEqual((1, before), (code, after))
        self.assertIn("moved 0, failed 4", lines[-1])

    def fail_fsync(self, before=lambda: None):
        """fsync works for the header and fails for the first row, after `before` ran."""
        calls = []

        def fsync(_):
            calls.append(1)
            if len(calls) == 2:
                before()
                raise OSError(errno.ENOSPC, "No space")
        return mock.patch.object(local_sweep.os, "fsync", fsync)

    def test_a_move_without_its_row_is_undone(self):
        before = self.files()
        with self.fail_fsync(), self.assertRaisesRegex(SweepError, "is back in place"):
            self.run_sweep(True)
        after = self.files()
        self.assertEqual(local_sweep.HEADER, after.pop("trash/MANIFEST.tsv"))
        self.assertEqual(before, after)

    def test_an_undo_never_replaces_a_path_made_anew(self):
        with self.fail_fsync(lambda: self.put("res3000/a.bin", text="anew")), self.assertRaisesRegex(SweepError, "is at local/trash/res3000"):
            self.run_sweep(True)
        after = self.files()
        self.assertEqual(("anew", "x" * 5000), (after["res3000/a.bin"], after["trash/res3000/a.bin"]))
        rows = after["trash/MANIFEST.tsv"].splitlines()
        self.assertEqual(2, len(rows))
        self.assertTrue(rows[1].startswith("local/res3000\tlocal/trash/res3000\t"))

    def test_an_interrupt_waits_for_the_row(self):
        # a job started with & inherits an ignored SIGINT
        self.addCleanup(signal.signal, signal.SIGINT, signal.signal(signal.SIGINT, signal.default_int_handler))
        real = local_sweep._rename

        def rename(source, target):
            real(source, target)
            os.kill(os.getpid(), signal.SIGINT)
        with mock.patch.object(local_sweep, "_rename", rename), self.assertRaises(KeyboardInterrupt):
            self.run_sweep(True)
        self.assertTrue((self.local / "trash/res3000/a.bin").is_file())
        self.assertEqual(2, len((self.local / "trash/MANIFEST.tsv").read_text().splitlines()))

    def test_a_target_made_at_the_last_moment_is_not_replaced(self):
        taken = self.put("trash/taken", text="other")
        with mock.patch.object(local_sweep, "_target", return_value=taken):
            code, lines = self.run_sweep(True)
        self.assertEqual((1, "other"), (code, taken.read_text()))
        self.assertIn("moved 0, failed 4", lines[-1])
        empty = self.local / "trash/empty"
        empty.mkdir()
        with self.assertRaises(FileExistsError):
            local_sweep._rename(self.local / "res3000", empty)

    def test_names_are_compared_as_the_disk_does(self):
        self.texts = {9: "local/RES3000/a.bin"}
        self.tracked = "archive/ARC-UI-2000/final-old/a.png"
        self.assertEqual("open issue #9 names it", self.reason("res3000"))
        self.assertIn("tracked file", self.reason(f"{UI}/archive/ARC-UI-2000/composite"))
        for text in ("archive/ARC-UI-2000/final/a.png", "archive/ARC-UI-2000/final", "`archive/ARC-UI-2000/final`"):
            self.tracked = text
            self.assertIn(f"{UI}/archive/ARC-UI-2000/composite", self.planned(), text)

    def test_a_foreign_manifest_a_linked_trash_and_a_running_sweep_stop_it(self):
        self.put("trash/MANIFEST.tsv", text="other\n")
        with self.assertRaises(SweepError):
            self.run_sweep(True)
        (self.local / "trash/MANIFEST.tsv").write_text(local_sweep.HEADER)
        with (self.local / "trash/MANIFEST.tsv").open("a") as other:
            fcntl.flock(other, fcntl.LOCK_EX)
            with self.assertRaises(SweepError):
                self.run_sweep(True)
        (self.local / "trash").rename(self.main / "elsewhere")
        (self.local / "trash").symlink_to(self.main / "elsewhere")
        with self.assertRaises(SweepError):
            self.run_sweep(True)
        self.assertTrue((self.local / "res3000/a.bin").is_file())

    def test_a_missing_local_is_a_normal_state(self):
        code, lines = local_sweep.sweep(self.main / "none", RULES, self.world(), NOW, True)
        self.assertEqual(0, code)
        self.assertIn("LOCAL-SWEEP 0 moves", lines[-1])


class ImageVerifyTests(SweepCase):
    """ARC-DEV-5378: `image_archive.py verify` tells an image the sweep moved from a lost one."""

    def setUp(self):
        super().setUp()
        self.root = self.local / UI / "archive"
        self.row("ARC-UI-2000", "composite/a.png")
        self.row("ARC-UI-2000", "final/a.png")
        self.row("ARC-UI-2001", "outbox/B-KIT-2001/a.png", "pipeline")

    def row(self, task: str, file: str, location: str = "archive", digest: str = "", registered: str = "2026-11-25"):
        base = self.local / UI if location == "pipeline" else self.root / task
        row = image_archive._row(task, file, "composite", "unknown", [], digest or image_archive.sha256_file(base / file),
                                 5000, None, NOW, "", {}, location)
        self.save({**row, "registered": registered})

    def tool(self, command: str) -> tuple[int, str]:
        out = io.StringIO()
        with mock.patch.object(image_archive, "archive_root", lambda *_: self.root), contextlib.redirect_stdout(out):
            return image_archive.main([command]), out.getvalue()

    def test_moved_images_are_counted_also_after_the_trash_left(self):
        self.assertEqual((0, "verify PASS: 3 rows, 0 problems, 0 quarantined\n"), self.tool("verify"))
        self.assertEqual(0, self.run_sweep(True)[0])
        expected = (0, "verify PASS: 3 rows, 0 problems, 2 quarantined\n")
        self.assertEqual(expected, self.tool("verify"))
        (self.local / "trash").rename(self.main / "elsewhere")
        self.assertEqual(expected, self.tool("verify"))
        self.assertEqual(0, self.run_sweep(True)[0])
        self.assertEqual(expected, self.tool("verify"))

    def test_an_image_lost_before_or_without_the_move_still_fails(self):
        self.row("ARC-UI-2000", "composite/lost.png", digest="0" * 64)  # its folder is moved, the file was gone before
        self.put(f"{UI}/archive/ARC-UI-2000/composite/other.png", text="changed")
        self.row("ARC-UI-2000", "composite/other.png", digest="1" * 64)  # moved with another content than registered
        self.run_sweep(True)
        (self.root / "ARC-UI-2000/final/a.png").unlink()
        code, text = self.tool("verify")
        self.assertEqual((1, 3), (code, text.count("MISSING")))
        for name in ("composite/lost.png", "composite/other.png", "final/a.png"):
            self.assertIn(f"MISSING ARC-UI-2000/{name}\n", text)
        self.assertIn("3 problems, 2 quarantined", text)

    def test_a_rewritten_batch_image_is_still_a_moved_one(self):
        self.put(f"{UI}/outbox/B-KIT-2001/a.png", text="baked again")
        self.run_sweep(True)
        self.assertIn("0 problems, 2 quarantined", self.tool("verify")[1])

    def test_a_batch_image_registered_on_the_day_of_the_move_and_rewritten_is_a_moved_one(self):
        self.put(f"{UI}/outbox/B-KIT-3001/a.png")
        self.row("ARC-UI-3001", "outbox/B-KIT-3001/a.png", "pipeline", "2" * 64, time.strftime("%Y-%m-%d", time.localtime(NOW)))
        self.assertEqual(0, self.run_sweep(True)[0])
        self.assertIn("0 problems, 3 quarantined", self.tool("verify")[1])

    def test_a_batch_image_lost_during_a_sweep_is_not_covered_by_an_older_move(self):
        day = time.strftime("%Y-%m-%d", time.localtime(NOW))
        self.put(f"{UI}/outbox/B-KIT-3001/b.png", text="never registered")
        self.run_sweep(True)
        self.rows = [json.loads(line) for line in (self.root / "registry.jsonl").read_text().splitlines()]
        self.put(f"{UI}/outbox/B-KIT-3001/a.png")
        lost = self.put(f"{UI}/outbox/B-KIT-3001/b.png", text="another image")
        self.row("ARC-UI-3001", "outbox/B-KIT-3001/b.png", "pipeline", registered=day)
        calls = []

        def held():
            calls.append(1)
            if len(calls) == 2:  # after the plan, right before the move
                lost.unlink()
                os.utime(lost.parent, (NOW - 50 * DAY,) * 2)
            return set()

        world = self.world()
        world.open_paths = held
        local_sweep.sweep(self.main, RULES, world, NOW, True)
        self.assertTrue((self.local / "trash" / UI / "outbox/B-KIT-3001~2/a.png").is_file())
        self.assertIn("MISSING ARC-UI-3001/outbox/B-KIT-3001/b.png", self.tool("verify")[1])

    def test_a_later_batch_image_is_not_covered_by_an_older_move(self):
        self.put(f"{UI}/outbox/B-KIT-3001/a.png", text="never registered")
        self.run_sweep(True)
        moved_on = (self.local / "trash/MANIFEST.tsv").read_text().split("\t")[-1].strip()
        self.assertTrue((self.local / "trash" / UI / "outbox/B-KIT-3001/a.png").is_file())
        self.rows = [json.loads(line) for line in (self.root / "registry.jsonl").read_text().splitlines()]
        self.row("ARC-UI-3001", "outbox/B-KIT-3001/a.png", "pipeline", "2" * 64, moved_on)  # another file, then lost
        self.assertIn("0 rows noted as moved", self.tool("quarantine")[1])
        self.assertIn("MISSING ARC-UI-3001/outbox/B-KIT-3001/a.png", self.tool("verify")[1])

    def test_a_linked_or_foreign_manifest_is_no_evidence(self):
        self.run_sweep(True)
        self.save()  # the registry again without the notes
        manifest = self.local / "trash/MANIFEST.tsv"
        good = manifest.read_text()
        for text in ("other\n" + good, good.rstrip("\n")):
            manifest.write_text(text)
            with self.assertRaises(ValueError), image_archive.writing(self.root) as registry:
                image_archive.note_quarantined(registry)
        manifest.unlink()
        manifest.symlink_to(self.put("elsewhere.tsv", text=good))
        self.put("res3000/a.bin")
        with self.assertRaisesRegex(SweepError, "link.*FAILED to note"):
            self.run_sweep(True)
        self.assertEqual(1, self.tool("verify")[0])

    def test_a_restored_image_loses_its_note(self):
        self.run_sweep(True)
        (self.local / "trash" / UI / "archive/ARC-UI-2000/composite").rename(self.root / "ARC-UI-2000/composite")
        self.assertIn("NOTE back in place", self.tool("verify")[1])
        self.assertIn("0 rows noted as moved, 1 back in place", self.tool("quarantine")[1])
        self.assertEqual((0, "verify PASS: 3 rows, 0 problems, 1 quarantined\n"), self.tool("verify"))
        (self.root / "ARC-UI-2000/composite/a.png").unlink()
        self.assertIn("MISSING ARC-UI-2000/composite/a.png", self.tool("verify")[1])

    def test_a_new_image_under_a_moved_name_is_not_covered_by_the_old_note(self):
        self.run_sweep(True)
        source = self.put("new/a.png", text="new")
        with image_archive.writing(self.root) as registry:
            row = image_archive.add_file(registry, "ARC-UI-2000", source, kind="composite")
        self.assertEqual("composite/a.png", row["file"])
        (self.root / "ARC-UI-2000/composite/a.png").unlink()
        self.assertIn("MISSING ARC-UI-2000/composite/a.png", self.tool("verify")[1])

    def test_a_sweep_that_stops_part_way_notes_what_it_moved(self):
        answers = iter([set(), set(), None])  # the plan, the first move, then no answer
        world = self.world()
        world.open_paths = lambda: next(answers)
        with self.assertRaises(SweepError):
            local_sweep.sweep(self.main, RULES, world, NOW, True)
        self.assertEqual(0, self.tool("verify")[0])

    def test_notes_that_were_not_written_fail_the_sweep_and_can_be_made_later(self):
        with mock.patch.object(image_archive.Registry, "_write", side_effect=OSError("full")):
            code, lines = self.run_sweep(True)
        self.assertEqual(1, code)
        self.assertTrue(any("image_archive.py quarantine" in line for line in lines))
        self.assertEqual(1, self.tool("verify")[0])
        self.assertIn("2 rows noted as moved, 0 back", self.tool("quarantine")[1])
        self.assertEqual(0, self.tool("verify")[0])


class GatherTests(unittest.TestCase):
    def test_facts_come_from_github_git_and_the_tracked_files_of_main(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder).resolve() / "repo"
            (root / "docs/workflow").mkdir(parents=True)
            (root / "reader.txt").write_text("uses res3000\n")
            (root / "docs/workflow/local-data.md").write_text("lists res3001\n")

            def git(*args):
                subprocess.run(["git", "-C", str(root), "-c", "user.name=t", "-c", "user.email=t", *args], check=True, capture_output=True)
            git("init", "-q")
            git("add", ".")
            git("commit", "-qm", "a")
            git("update-ref", "refs/remotes/origin/main", "HEAD")
            git("worktree", "add", "-q", "-b", "arc-ui-3000-x", str(root.parent / "space"))

            def issues(state, fields):
                if state == "open":
                    return [{"number": 1, "title": "t", "body": None, "comments": [{"body": "res3000"}]}]
                return [{"number": 1, "state": "OPEN", "closedAt": None, "createdAt": "2026-12-01T00:00:00Z"},
                        {"number": 2, "state": "CLOSED", "closedAt": "1970-01-02T00:00:00Z", "createdAt": "2026-12-01T00:00:00Z"}]
            with mock.patch.object(local_sweep, "_issues", issues):
                world = local_sweep.gather(root, False)
            self.assertEqual({1: Issue(True, 0.0, "2026-12-01"), 2: Issue(False, DAY, "2026-12-01")}, world.issues)
            self.assertIn("res3000", world.open_issue_texts[1])
            self.assertEqual(("space", "refs/heads/arc-ui-3000-x"), world.workspaces)
            self.assertEqual("uses res3000\n", world.tracked({"RES3000", "res3001"}))
            self.assertEqual("", world.tracked({"nothing-here"}))

    def test_an_lsof_that_was_killed_is_no_answer(self):
        for code, answer in ((0, {"/a"}), (1, {"/a"}), (2, None), (-9, None)):
            with mock.patch.object(tidy.subprocess, "run", return_value=subprocess.CompletedProcess([], code, "n/a\n", "")):
                self.assertEqual(answer, tidy.open_paths(), code)

    def test_an_open_non_ascii_name_is_seen_in_a_c_locale(self):
        with tempfile.TemporaryDirectory() as folder, mock.patch.dict(os.environ, {"LC_ALL": "C"}):
            path = Path(folder).resolve() / "k\u00edt"
            with path.open("w"):
                self.assertIn(str(path), tidy.open_paths())

    def test_a_failed_command_stops_the_sweep(self):
        for command in (["false"], ["/no/such/tool"]):
            with self.subTest(command), self.assertRaises(SweepError):
                local_sweep._run(command)


class LauncherTests(unittest.TestCase):
    def test_the_launcher_is_a_dry_run_unless_apply(self):
        project = runpy.run_path(str(Path(__file__).resolve().parents[2] / "arcanum"), run_name="arcanum")
        for words, apply in ((["local-sweep"], False), (["local-sweep", "--apply"], True)):
            arguments = project["parser"]().parse_args(words)
            with mock.patch.object(local_sweep, "gather", return_value="world") as gather, \
                    mock.patch.object(local_sweep, "sweep", return_value=(0, ["row"])) as sweep, mock.patch("builtins.print"):
                self.assertEqual(0, arguments.func(arguments))
            self.assertEqual((project["main_checkout"](), apply), gather.call_args.args)
            self.assertEqual((project["main_checkout"](), "world", apply), (sweep.call_args.args[0], sweep.call_args.args[2], sweep.call_args.args[4]))


if __name__ == "__main__":
    unittest.main()
