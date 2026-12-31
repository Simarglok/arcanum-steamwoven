"""ARC-DEV-6949: `tidy --task` in every folder that holds a task's data (synthetic folders in a temporary directory only)."""
from __future__ import annotations

import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import time
import unittest
from unittest import mock

from tools.local_dev import local_sweep, protected_data, task_cleanup, tidy
from tools.local_dev.local_audit import Rule, Rules
from tools.local_dev.local_sweep import Issue, World
from tools.steamwoven_ui import image_archive

TASK, NUMBER, OTHER = "ARC-UI-7001", 7001, 7002
UI = "steamwoven-ui"
DAY = 86400
NOWHERE = "its content is nowhere else"


def sha(text: str) -> str:
    return hashlib.sha256(text.encode()).hexdigest()


class CleanupCase(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(temp.name).resolve()
        self.main, self.local = self.base / "main", self.base / "main/local"
        self.packs, self.backups = self.base / "game/hd-packs", self.base / "game/hd-pack-backups"
        self.main.mkdir()
        for command in (["init", "-q", "-b", "main"], ["-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "--allow-empty", "-m", "i"],
                        ["worktree", "add", "-q", "-b", "task-7001", str(self.base / "ws-7001")]):
            subprocess.run(["git", "-C", str(self.main), *command], check=True, capture_output=True)
        self.now = time.time()
        self.issues = {number: Issue(False, self.now - 60, "2026-12-20") for number in (NUMBER, OTHER)}
        self.texts: dict[int, str] = {}
        self.workspaces: tuple[str, ...] = ("ws-7001", "refs/heads/task-7001")
        self.tracked = ""
        self.held: set[str] = set()
        self.local.mkdir()

    def put(self, rel: str, text: str = "x") -> Path:
        path = self.local / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)
        return path

    def register(self, *rows: tuple[str, str, str, str]):
        """(location, task, file, status) of files that are there."""
        with image_archive.writing(self.local / UI / "archive") as registry:
            for location, task, file, status in rows:
                path = self.local / UI / file if location == "pipeline" else self.local / UI / "archive" / task / file
                registry.put(image_archive._row(task, file, "raw-codex", status, [], sha(path.read_text()), path.stat().st_size, None, 0.0, "", {}, location=location))

    def rows(self) -> set[str]:
        return {row["file"] for row in local_sweep.load_registry(self.local) or ()}

    def clean(self, apply: bool = False, strict: bool = False, task: str = TASK) -> tuple[int, str]:
        world = World(self.issues, self.texts, self.workspaces, lambda needles: self.tracked, lambda: self.held)
        code, lines = task_cleanup.tidy_task(self.base / "ws-7001", task, apply, strict, world=world, now=self.now, packs=self.packs, backups=self.backups,
                                             rules=Rules((Rule(UI, "in use", "a"),), (), ()))
        return code, "\n".join(lines)

    def files(self) -> set[str]:
        return {path.relative_to(self.local).as_posix() for path in self.local.rglob("*") if path.is_file() and "tidy-lists" not in path.parts and path.name != "registry.lock"}

    def removed(self, **arguments) -> set[str]:
        """What --apply takes away, after a dry run that takes nothing."""
        before = self.files()
        self.clean()
        self.assertEqual(before, self.files())
        self.report = self.clean(apply=True, **arguments)
        return before - self.files()

    def refused(self, folder: str, reason: str):
        """Every file of the folder stays and the reason is told, in the dry run and with --apply."""
        for apply in (False, True):
            before = {name for name in self.files() if name.startswith(folder + "/")}
            code, text = self.clean(apply)
            self.assertRegex(text, rf"REFUSED local/{folder}/ \([^)]*\): .*{reason}")
            self.assertEqual(before, {name for name in self.files() if name.startswith(folder + "/")})
            self.assertEqual(0, code)

    def item_batch(self, name: str = f"{TASK}-a", outcome: str = "ok", slot: str = "ORIGINAL"):
        inbox = f"{UI}/inbox/{name}"
        for file in ("originals/i.png", "refs/i/original.png"):
            self.put(f"{inbox}/{file}", file)
        self.put(f"{inbox}/prompts/i.txt", "prompt")
        self.put(f"{inbox}/batch.json", json.dumps({"items": [{"id": "i", "prompt_file": "prompts/i.txt", "prompt_sha256": sha("prompt"), "references": [
            {"slot": slot, "file": "refs/i/original.png", "sha256": sha("refs/i/original.png")}]}]}))
        self.put(f"{inbox}/layout.json", json.dumps({"sheets": [{"pictures": [{"original": "originals/i.png", "sha256": sha("originals/i.png")}]}]}))
        self.put(f"{UI}/outbox/{name}/i.provenance.json", json.dumps({"outcome": outcome}))
        return inbox

    def pack(self, folder: Path, **pictures: str) -> Path:
        for name, text in pictures.items():
            (folder / "interface").mkdir(parents=True, exist_ok=True)
            (folder / f"interface/{name}.png").write_text(text)
        (folder / "manifest.json").write_text(json.dumps({"kind": "arcanum-steamwoven-hd-pack", "entries": [], "note": folder.name}))
        return folder


class WhoseFolderTests(CleanupCase):
    def test_owners_by_name(self):
        self.issues |= {9138: Issue(True, 0, "2026-12-20"), 2026: self.issues[NUMBER], 2048: self.issues[NUMBER]}
        cases = {"ARC-UI-7001": ({7001}, set()), "ARC-UI-7001-i7002b": ({7001}, set()), "arc-ui-7001-f": ({7001}, set()), "interface-items-7001": ({7001}, set()),
                 "ARC-UI-7001-ARC-DEV-7002": ({7001, 7002}, set()), "7001-7002": ({7001, 7002}, set()), "ARC-UI-7001-i9138b": ({7001}, {9138}), "ARC-UI-7001-9138": ({7001}, {9138}),
                 "i7001b": (set(), set()), "statue-9999": (set(), set()), "fonts-20270011": (set(), set()), "ARC-UI-70010": ({70010}, set()),
                 "captures-2026-12-25": (set(), set()), "look-2048": (set(), set()), "ARC-UI-2048-a": ({2048}, set()), "7001-2026-12-25": ({7001}, set())}
        self.assertEqual(cases, {name: task_cleanup.owners(name, self.issues) for name in cases})

    def test_a_folder_of_two_tasks_waits_for_both(self):
        folder = f"{UI}/codex-work/{TASK}-ARC-UI-{OTHER}"
        self.put(f"{folder}/r/summary.json")
        self.issues[OTHER] = Issue(True, 0, "2026-12-20")
        self.refused(folder, f"#{OTHER} is open")
        self.issues[OTHER] = self.issues[NUMBER]
        self.assertEqual({f"{folder}/r/summary.json"}, self.removed())

    def test_the_registry_names_a_second_owner(self):
        self.put(f"{UI}/outbox/{TASK}-a/a.png", "a")
        self.put(f"{UI}/codex-work/{TASK}-a/r/summary.json")
        self.register(("pipeline", f"ARC-UI-{OTHER}", f"outbox/{TASK}-a/a.png", "intermediate"))
        self.issues[OTHER] = Issue(True, 0, "2026-12-20")
        self.refused(f"{UI}/codex-work/{TASK}-a", f"#{OTHER} is open")

    def test_a_date_makes_nobody_the_owner(self):
        self.issues[2026] = self.issues[NUMBER]
        path = self.put(f"{UI}/work/captures-2026-12-25/a.log")
        code, text = self.clean(True, task="ARC-UI-" + "2026")
        self.assertEqual((0, True), (code, path.is_file()))
        self.assertIn(f"keep local/{UI}/work/captures-2026-12-25", text)

    def test_an_unclear_folder_is_named_and_stays(self):
        self.put(f"{UI}/codex-work/x7001b/r/summary.json")
        self.assertEqual(set(), self.removed())
        self.assertIn(f"keep local/{UI}/codex-work/x7001b", self.report[1])

    def test_folders_of_others_are_not_touched(self):
        for name in ("ARC-UI-7002", "B-KIT", "ARC-UI-70010", "statue-9999"):
            self.put(f"{UI}/codex-work/{name}/r/summary.json")
            self.put(f"{UI}/work/{name}/a.log")
        self.assertEqual(set(), self.removed())

    def test_the_task_must_be_a_closed_issue(self):
        folder = f"{UI}/codex-work/{TASK}"
        self.put(f"{folder}/r/summary.json")
        for issue, reason in ((Issue(True, 0, "2026-12-20"), "is open"), (Issue(False, 1, "2026-10-01"), "older than the issue numbers"), (None, "is no issue")):
            self.issues[NUMBER] = issue
            if issue is None:
                del self.issues[NUMBER]
            self.refused(folder, reason)

    def test_names_that_are_no_task_code(self):
        self.put(f"{UI}/work/item-pictures/a.log")
        for name in ("item-pictures", "../x", "ARC-UI-1", "7001", "", "ARC-UI-7001-a"):
            self.assertEqual(2, self.clean(True, task=name)[0])
        self.assertTrue((self.local / UI / "work/item-pictures/a.log").is_file())


class BatchTests(CleanupCase):
    RUN = f"{UI}/codex-work/{TASK}-a/20270101T000000Z"

    def test_outbox_picture_goes_only_when_its_content_stays(self):
        out = f"{UI}/outbox/{TASK}-a"
        for name in "abcde":
            self.put(f"{out}/{name}.png", name)
        self.put(f"{out}/again.png", "e")
        self.put(f"{out}/e.provenance.json", '{"outcome": "ok"}')
        self.put(f"{UI}/masters/x.png", "a")
        self.put(f"{UI}/archive/{TASK}/raw-codex/y.png", "b")
        self.pack(self.packs / "p", c="c")
        self.put(f"{UI}/backup-pre-{TASK}/masters/d.png", "d")  # a copy that ages away proves nothing
        self.assertEqual({f"{out}/{name}.png" for name in ("a", "b", "c", "e")}, self.removed())  # one of two equal ones is enough
        for name in ("d.png", "again.png"):
            self.assertIn(f"stays {name}: {NOWHERE}", self.report[1])
        self.assertEqual(set(), self.removed())

    def test_equal_size_is_no_proof(self):
        self.put(f"{UI}/outbox/{TASK}-a/a.png", "aa")
        self.put(f"{UI}/masters/a.png", "bb")
        self.assertEqual(set(), self.removed())

    def test_empty_and_linked_files_prove_nothing(self):
        self.put(f"{UI}/outbox/{TASK}-a/empty.png", "")
        self.put(f"{UI}/masters/empty.png", "")
        mine = self.put(f"{UI}/outbox/{TASK}-a/a.png", "a")
        (self.local / UI / "masters/a.png").symlink_to(mine)
        (self.local / UI / f"outbox/{TASK}-a/link.png").symlink_to(mine)
        self.assertEqual(set(), self.removed())
        self.assertIn("stays link.png: a link or no plain file", self.report[1])

    def test_codex_work_goes_but_for_what_exists_nowhere_else(self):
        self.put(f"{UI}/outbox/{TASK}-a/a.png", "a")
        for name in ("a.png", "summary.json", "events-a.jsonl", "stderr-a.txt", "prompt-a.txt", "result-a.json"):
            self.put(f"{self.RUN}/{name}", "a" if name == "a.png" else name)
        for name in ("raw.png", "notes.txt", "refs/events-a.jsonl"):
            self.put(f"{self.RUN}/{name}", name)
        self.assertEqual(6, len(self.removed()))
        for name in ("raw.png", "notes.txt", "refs/events-a.jsonl"):
            self.assertTrue((self.local / self.RUN / name).is_file(), name)
        self.assertTrue((self.local / UI / f"outbox/{TASK}-a/a.png").is_file())

    def test_an_item_batch_goes_whole_with_its_copies(self):
        inbox = self.item_batch()
        self.put(f"{self.RUN}/refs/i/original.png", "refs/i/original.png")
        self.assertEqual({f"{inbox}/{name}" for name in ("batch.json", "layout.json", "prompts/i.txt", "originals/i.png", "refs/i/original.png")}
                         | {f"{self.RUN}/refs/i/original.png"}, self.removed())
        self.assertFalse((self.local / inbox).exists())

    def test_a_drawn_picture_that_was_changed_or_given_by_hand_stays(self):
        inbox = self.item_batch(slot="SKETCH")
        self.put(f"{inbox}/originals/i.png", "painted over")
        self.assertEqual(set(), self.removed())
        self.assertIn(f"stays refs/i/original.png: {NOWHERE}", self.report[1])
        self.assertIn("stay 3 files: describes the files that stay", self.report[1])

    def test_the_lists_stay_with_a_picture_the_registry_holds(self):
        inbox = self.item_batch()
        self.put(f"{UI}/archive/registry.jsonl", json.dumps({"location": "pipeline", "task": TASK, "file": f"inbox/{TASK}-a/originals/i.png", "status": "intermediate", "sha256": sha("originals/i.png")}) + "\n")
        self.assertEqual({f"{inbox}/refs/i/original.png"}, self.removed())
        self.assertIn("stay 3 files: describes the files that stay", self.report[1])

    def test_the_lists_stay_with_a_picture_that_changed_at_the_last_moment(self):
        inbox = self.item_batch()
        apply = task_cleanup._apply
        with mock.patch.object(task_cleanup, "_apply", lambda *arguments: (self.put(f"{inbox}/originals/i.png", "new"), apply(*arguments))[1]):
            self.assertEqual({f"{inbox}/refs/i/original.png"}, self.removed())
        self.assertEqual(1, self.report[0])

    def test_a_row_this_command_did_not_leave_is_told_and_no_failure(self):
        path = self.put(f"{UI}/outbox/{TASK}-a/a.png", "a")
        self.register(("pipeline", TASK, f"outbox/{TASK}-a/a.png", "final"))
        path.unlink()
        code, text = self.clean(True)
        self.assertEqual((0, {f"outbox/{TASK}-a/a.png"}), (code, self.rows()))
        self.assertIn("the registry row of a file that is gone stays", text)

    def test_the_inbox_of_a_refused_picture_stays(self):
        for outcome in ("refused", "failed"):
            self.refused(self.item_batch(outcome=outcome), "refused or failed")
        self.put(f"{UI}/outbox/{TASK}-a/i.provenance.json", "{broken")
        self.refused(f"{UI}/inbox/{TASK}-a", "refused or failed")

    def test_registered_files(self):
        out = f"outbox/{TASK}-a"
        for name in ("held", "kit"):
            self.put(f"{UI}/{out}/{name}.png", name)
        self.put(f"{UI}/archive/{TASK}/raw-codex/held.png", "held")
        self.put(f"{UI}/masters/kit.png", "kit")
        self.register(("pipeline", TASK, f"{out}/held.png", "intermediate"), ("pipeline", TASK, f"{out}/kit.png", "intermediate"), ("archive", TASK, "raw-codex/held.png", "rejected"))
        self.assertEqual({f"{UI}/{out}/held.png"}, self.removed())  # the row of the other one would point to nothing
        self.assertEqual({f"{out}/kit.png", "raw-codex/held.png"}, self.rows())
        self.assertIn("no archive file has its content", self.report[1])

    def test_a_stopped_run_is_finished_by_the_next(self):
        file = f"outbox/{TASK}-a/held.png"
        self.put(f"{UI}/{file}", "held")
        self.put(f"{UI}/archive/{TASK}/raw-codex/held.png", "held")
        self.register(("pipeline", TASK, file, "intermediate"), ("archive", TASK, "raw-codex/held.png", "rejected"))
        with mock.patch.object(task_cleanup, "_forget_rows", side_effect=KeyboardInterrupt), self.assertRaises(KeyboardInterrupt):
            self.clean(True)
        self.assertIn(file, self.rows())
        self.assertEqual(0, self.clean(True)[0])
        self.assertEqual({"raw-codex/held.png"}, self.rows())

    def test_an_accepted_picture_holds_its_folder_file(self):
        file = f"outbox/{TASK}-a/a.png"
        self.put(f"{UI}/{file}", "a")
        self.put(f"{UI}/archive/{TASK}/final/a.png", "a")
        self.register(("pipeline", TASK, file, "final"), ("archive", TASK, "final/a.png", "final"))
        self.assertEqual(set(), self.removed())
        self.assertIn("lists it here as final", self.report[1])

    def test_an_unreadable_registry_refuses(self):
        self.put(f"{UI}/codex-work/{TASK}-a/r/summary.json")
        self.put(f"{UI}/archive/registry.jsonl", "{broken")
        self.refused(f"{UI}/codex-work/{TASK}-a", "the image registry cannot be read")

    def test_who_still_needs_a_batch(self):
        for folder in BATCH_FOLDERS:
            with self.subTest(folder):
                rel = f"{UI}/{folder}/{TASK}-a"
                self.put(f"{rel}/r/summary.json")
                self.tracked = f"SOURCE = '{folder}/{TASK}-a/x.png'"
                self.refused(rel, "a tracked file on origin/main names it")
                self.tracked, self.texts = "", {5: f"see {TASK}-a"}
                self.refused(rel, "open issue #5 names it")
                self.texts, self.workspaces = {}, ("review-7001",)
                self.refused(rel, "open workspace review-7001")
                self.workspaces, self.held = (), {str(self.local / rel / "r/summary.json")}
                self.refused(rel, "a file is open: r/summary.json")
                self.held = set()
                self.put(f"{rel}/other-service/a.png")
                self.refused(rel, "holds other-service/, which is protected")
                (self.local / rel / "other-service/a.png").unlink()
                (self.local / rel / "other-service").rmdir()

    def test_a_linked_folder_is_refused(self):
        outside = self.base / "outside"
        (outside / "r").mkdir(parents=True)
        (outside / "r/summary.json").write_text("x")
        (self.local / UI / "codex-work").mkdir(parents=True)
        (self.local / UI / f"codex-work/{TASK}").symlink_to(outside)
        self.assertIn("is not a plain folder", self.clean(True)[1])
        self.assertTrue((outside / "r/summary.json").is_file())


BATCH_FOLDERS = task_cleanup.BATCHES


class WorkTests(CleanupCase):
    WORK = f"{UI}/work/{TASK}"
    DRAFTS = ("cap1/shot.png", "run.log", "metrics.json", "log.txt", "run-log-2.txt")

    def test_drafts_go_and_unknown_files_stay(self):
        self.put(f"{UI}/archive/{TASK}/composite/a.png", "a")
        for name in self.DRAFTS:
            self.put(f"{self.WORK}/{name}", name)
        for name in ("make.py", "photo.jpg", "notes.md", "notes.v1.json", "chosen.v2.json", "prompt.txt", "todo.txt", "a.provenance.json", "catalog.txt", "plate.log_but_hover.json", "state.log_on.json", "plate.log.json", "x.measure.provenance.json", "sizes-notes.txt", "render.png", "v2/cap/look.png", "cap.png"):
            self.put(f"{self.WORK}/{name}", name)
        self.put(f"{UI}/work/{TASK}-idol/look.log")
        self.assertEqual({f"{self.WORK}/{name}" for name in self.DRAFTS} | {f"{UI}/work/{TASK}-idol/look.log"}, self.removed(strict=True))
        self.assertEqual(0, self.report[0])
        for name in ("photo.jpg", "render.png", "notes.v1.json", "todo.txt", "a.provenance.json"):
            self.assertIn(f"stays {name}: {NOWHERE}", self.report[1])
        self.assertIn("1 of the captures are nowhere else", self.report[1])
        self.assertEqual(set(), self.removed(strict=True))

    def test_archive_drafts_wait_while_a_candidate_set_goes(self):
        draft = self.put(f"{UI}/archive/{TASK}/raw-codex/r.png", "r")
        self.register(("archive", TASK, "raw-codex/r.png", "rejected"))
        os.utime(draft, (self.now - 50 * DAY,) * 2)
        self.issues[NUMBER] = Issue(False, self.now - 40 * DAY, "2026-11-20")
        self.put(f"{self.WORK}/masters/r.png", "r")
        self.assertEqual({f"{self.WORK}/masters/r.png"}, self.removed())
        self.assertIn("R4 lets it go in the next run", self.report[1])
        with mock.patch.object(local_sweep, "_rename", os.rename):  # macOS alone has the rename that never replaces
            self.assertEqual({f"{UI}/archive/{TASK}/raw-codex/r.png"}, self.removed())

    def test_strict_fails_only_for_a_refused_work_folder(self):
        self.put(f"{UI}/codex-work/{TASK}/r/summary.json")
        self.tracked = f"codex-work/{TASK}/r"
        self.assertEqual(0, self.clean(strict=True)[0])
        self.put(f"{self.WORK}/cap/a.png", "a")
        self.assertEqual((0, 1), (self.clean()[0], self.clean(strict=True)[0]))

    def test_the_review_workspace_does_not_hold_the_work_folder(self):
        self.put(f"{self.WORK}/a.log")
        self.workspaces = ("review-7001",)
        self.assertEqual({f"{self.WORK}/a.log"}, self.removed())


class PackOutTests(CleanupCase):
    STAGE = "res095/pack-out/interface-fonts-7001"

    def setUp(self):
        super().setUp()
        self.pack(self.local / self.STAGE, a="a", b="b")
        self.put(f"{self.STAGE}/recipe.json", "{}")

    def backup(self, days: float, **pictures: str):
        folder = self.pack(self.backups / f"{TASK}-old", **pictures)
        own = sha((folder / "manifest.json").read_text())
        created = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime(self.now - days * DAY))
        (folder / "RECEIPT.json").write_text(json.dumps({"kind": "update", "status": "applied", "createdUtc": created, "oldManifestSha256": own, "newManifestSha256": "f" * 64}))

    def test_goes_when_every_picture_is_installed_or_in_a_backup_that_stays(self):
        self.pack(self.packs / "p", a="a")
        self.refused(self.STAGE, "1 of 4 files are neither installed nor in a pack backup that stays: interface/b.png")
        self.backup(1, b="b")
        self.assertEqual(4, len(self.removed()))
        self.assertFalse((self.local / self.STAGE).exists())
        self.assertEqual((0, set()), (self.clean(True)[0], self.removed()))

    def test_a_backup_that_may_go_proves_nothing(self):
        self.pack(self.packs / "p", a="a")
        self.backup(400, b="b")
        with mock.patch.object(task_cleanup.hd_pack, "KEEP_NEWEST", 0):
            self.refused(self.STAGE, "interface/b.png")

    def test_no_installed_pack_or_a_strange_file_refuses(self):
        self.refused(self.STAGE, "neither installed")
        self.pack(self.packs / "p", a="a", b="b")
        self.put(f"{self.STAGE}/plan.txt")
        self.refused(self.STAGE, "plan.txt")

    def test_a_copy_lost_before_the_removal_keeps_the_whole_pack(self):
        installed = self.pack(self.packs / "p", a="a", b="b")
        judged = task_cleanup._apply

        def late(*arguments):
            (installed / "interface/b.png").write_text("B")
            return judged(*arguments)
        with mock.patch.object(task_cleanup, "_apply", late):
            self.assertEqual(set(), self.removed())
        self.assertEqual(1, self.report[0])
        self.assertIn("the copy that keeps its content is gone or changed", self.report[1])


class OtherPlacesTests(CleanupCase):
    def setUp(self):
        super().setUp()
        self.put(f"{UI}/archive/registry.jsonl", "")
        rename = mock.patch.object(local_sweep, "_rename", os.rename)  # macOS alone has the rename that never replaces
        rename.start()
        self.addCleanup(rename.stop)

    def test_old_archive_drafts_go_to_the_trash_and_final_stays(self):
        draft, final = self.put(f"{UI}/archive/{TASK}/composite/a.png", "a"), self.put(f"{UI}/archive/{TASK}/final/a.png", "a")
        other = self.put(f"{UI}/archive/ARC-UI-{OTHER}/composite/a.png", "o")
        for path in (draft, final, other):
            os.utime(path, (self.now - 50 * DAY,) * 2)
        self.assertEqual(set(), self.removed())
        self.assertIn("R4 lets it go to the trash, not before", self.report[1])
        self.issues = {number: Issue(False, self.now - 40 * DAY, "2026-11-20") for number in (NUMBER, OTHER)}
        self.assertEqual({f"{UI}/archive/{TASK}/composite/a.png"}, self.removed())
        self.assertEqual("a", (self.local / f"trash/{UI}/archive/{TASK}/composite/a.png").read_text())
        self.assertTrue(final.is_file() and other.is_file())
        self.assertEqual((set(), 0), (self.removed(), self.report[0]))

    def test_a_draft_that_leaves_in_the_same_run_keeps_nothing(self):
        path = self.put(f"{UI}/archive/{TASK}/composite/a.png", "a")
        os.utime(path, (self.now - 50 * DAY,) * 2)
        self.issues[NUMBER] = Issue(False, self.now - 40 * DAY, "2026-11-20")
        self.put(f"{UI}/outbox/{TASK}-a/a.png", "a")
        self.assertEqual({f"{UI}/archive/{TASK}/composite/a.png"}, self.removed())

    def test_kit_copies_and_unknown_places_are_named_and_stay(self):
        self.put(f"{UI}/backup-pre-{TASK}/masters/a.png")
        self.put(f"hd-maps/{TASK}/a.png")
        self.assertEqual(set(), self.removed())
        self.assertRegex(self.report[1], rf"keep local/{UI}/backup-pre-{TASK} .*tidy --kit-copies")
        self.assertRegex(self.report[1], rf"keep local/hd-maps/{TASK} .*no rule of this command")


class RemovalTests(CleanupCase):
    RUN = f"{UI}/codex-work/{TASK}/r"

    def late(self, change):
        """--apply with a change between the judgement and the removal."""
        apply = task_cleanup._apply
        with mock.patch.object(task_cleanup, "_apply", lambda *arguments: (change(), apply(*arguments))[1]):
            return self.clean(True)

    def test_a_list_of_what_was_removed(self):
        self.put(f"{self.RUN}/summary.json", "text")
        code, text = self.clean(True)
        (listing,) = (self.local / "tidy-lists").glob("*.tsv")
        self.assertEqual([task_cleanup.LIST_HEAD.rstrip("\n"), f"local/{self.RUN}/summary.json\t4\t{sha('text')}\ta log of the Codex run"], listing.read_text().splitlines())
        self.assertIn(listing.name, text)
        self.assertEqual((0, True), (code, "nothing to remove" in self.clean(True)[1]))
        self.assertEqual(1, len(list((self.local / "tidy-lists").glob("*.tsv"))))

    def test_a_dry_run_writes_nothing(self):
        self.put(f"{self.RUN}/summary.json")
        self.clean()
        self.assertFalse((self.local / "tidy-lists").exists())

    def test_changed_new_and_opened_files_stay(self):
        path = self.put(f"{self.RUN}/summary.json", "text")
        code, text = self.late(lambda: (path.write_text("next"), self.put(f"{self.RUN}/new.png")))
        self.assertEqual((1, "next", True), (code, path.read_text(), (path.parent / "new.png").is_file()))
        self.assertIn("changed since it was judged", text)
        code, text = self.late(lambda: self.held.add(str(path)))
        self.assertEqual((1, True), (code, path.is_file()))
        self.assertIn("a file is open", text)

    def test_a_file_opened_between_two_removals_stays(self):
        paths = [self.put(f"{self.RUN}/events-{name}.jsonl", name) for name in "ab"]
        answers = iter([set(), set(), set(), set(), {str(paths[1])}])  # sweep, survey, the folder, the first file, the second
        with mock.patch.object(task_cleanup, "OPEN_FILES_AGE", -1.0):
            world = World(self.issues, {}, (), lambda needles: "", lambda: next(answers))
            code, _ = task_cleanup.tidy_task(self.base / "ws-7001", TASK, True, world=world, now=self.now, packs=self.packs, backups=self.backups, rules=Rules((), (), ()))
        self.assertEqual((1, [False, True]), (code, [path.exists() for path in paths]))

    def test_protected_data_that_came_since_keeps_the_folder(self):
        path = self.put(f"{self.RUN}/summary.json")
        code, text = self.late(lambda: self.put(f"{self.RUN}/other-service/a.png"))
        self.assertEqual((1, True), (code, path.is_file()))
        self.assertIn("which is protected", text)

    def test_a_lost_copy_keeps_the_file(self):
        path, copy = self.put(f"{UI}/outbox/{TASK}/a.png", "a"), self.put(f"{UI}/masters/a.png", "a")
        code, _ = self.late(copy.unlink)
        self.assertEqual((1, True), (code, path.is_file()))

    def test_no_file_goes_that_the_list_cannot_name(self):
        path = self.put(f"{self.RUN}/summary.json", "text")
        add = local_sweep._add_row

        def full(listing, row):
            if row != task_cleanup.LIST_HEAD:
                os.write(listing, row[:5].encode())
                raise OSError(28, "No space left on device")
            add(listing, row)
        with mock.patch.object(local_sweep, "_add_row", full), self.assertRaisesRegex(tidy.TidyError, "list of removed files cannot be written"):
            self.clean(True)
        self.assertTrue(path.is_file())
        (listing,) = (self.local / "tidy-lists").glob("*.tsv")
        self.assertEqual(task_cleanup.LIST_HEAD, listing.read_text())

    def test_a_folder_that_vanished_since_is_no_crash(self):
        path = self.put(f"{self.RUN}/summary.json")
        code, text = self.late(lambda: (path.unlink(), path.parent.rmdir(), path.parent.parent.rmdir()))
        self.assertEqual(1, code)
        self.assertIn("is not a plain folder", text)

    def test_only_one_run_at_a_time(self):
        import fcntl
        path = self.put(f"{self.RUN}/summary.json")
        (self.local / "tidy-lists").mkdir()
        with (self.local / "tidy-lists/.lock").open("a") as lock:
            fcntl.flock(lock, fcntl.LOCK_EX)
            with self.assertRaisesRegex(tidy.TidyError, "another clean-up"):
                self.clean(True)
        self.assertTrue(path.is_file())

    def test_without_the_list_of_protected_data_nothing_starts(self):
        path = self.put(f"{self.RUN}/summary.json")
        with mock.patch.object(protected_data, "LIST_PATH", self.base / "none.json"), self.assertRaises(protected_data.ProtectedDataError):
            self.clean(True)
        self.assertTrue(path.is_file())


if __name__ == "__main__":
    unittest.main()
