"""ARC-DEV-6950: `tidy --trash` lets go only old, known and unprotected files (synthetic folders in a temporary directory only)."""
from __future__ import annotations

import fcntl
import hashlib
import importlib.machinery
import importlib.util
import os
from datetime import date, timedelta
from pathlib import Path
import tempfile
import time
import unittest
from unittest import mock

from tools.local_dev import local_sweep, protected_data, task_cleanup, tidy, trash_cleanup
from tools.steamwoven_ui import image_archive

UI = "steamwoven-ui"
DAY = 86400
NOW = time.time() + 14 * DAY  # the files are made today, and the system's note of that cannot be set
TODAY = date.fromtimestamp(NOW)
OLD, YOUNG = str(TODAY - timedelta(14)), str(TODAY - timedelta(13))
FOLDER = f"{UI}/archive/ARC-UI-7001/composite"


def sha(text: str) -> str:
    return hashlib.sha256(text.encode()).hexdigest()


class TrashTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.main = Path(temp.name).resolve() / "main"
        self.local, self.packs = self.main / "local", self.main.parent / "packs"
        self.held: set[str] | None = set()
        self.moves: list[str] = []
        self.known()

    def put(self, rel: str, text: str) -> Path:
        path = self.local / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)
        os.utime(path, (NOW - 90 * DAY,) * 2)
        return path

    def known(self, *rows: tuple[str, str]):
        """Contents the image registry lists, each with its status, as files that left their place."""
        with image_archive.writing(self.local / UI / "archive") as registry:
            for text, status in rows:
                registry.put(image_archive._row("ARC-UI-7001", f"composite/{text}.png", "composite", status, [], sha(text), len(text), None, 0.0, "", {}))

    def move(self, rel: str, day: str = OLD, to: str | None = None):
        self.moves.append(f"local/{rel}\tlocal/trash/{to or rel}\t1\tR4\te\t{day}\n")
        self.put("trash/MANIFEST.tsv", local_sweep.HEADER + "".join(self.moves))

    def draft(self, text: str = "a", status: str = "intermediate", folder: str = FOLDER, day: str = OLD) -> Path:
        path = self.put(f"trash/{folder}/{text}.png", text)
        self.known((text, status))
        self.move(folder, day)
        return path

    def clean(self, apply: bool = False) -> tuple[int, str]:
        code, lines = trash_cleanup.tidy_trash(self.main, apply, now=NOW, packs=self.packs, open_paths=lambda: self.held)
        return code, "\n".join(lines)

    def stays(self, path: Path, reason: str):
        """The file is named with the reason, in the dry run and with --apply, and nothing went wrong."""
        for apply in (False, True):
            code, text = self.clean(apply)
            self.assertIn(f"stays {path.relative_to(self.main).as_posix()}: {reason}", text)
            self.assertEqual((0, True), (code, os.path.lexists(path)))

    def late(self, change) -> tuple[int, str]:
        """--apply with a change between the judgement and the removal."""
        empty = trash_cleanup.Trash.empty
        with mock.patch.object(trash_cleanup.Trash, "empty", lambda trash, plan: (change(), empty(trash, plan))[1]):
            return self.clean(True)

    def test_an_old_draft_goes_with_a_line_in_the_list(self):
        path = self.draft()
        code, text = self.clean()
        self.assertEqual((0, True, False), (code, path.is_file(), (self.local / "tidy-lists").exists()))
        self.assertIn(f"delete local/trash/{FOLDER}: 1 files", text)
        self.assertIn("would remove 1 files", text)
        manifest = (self.local / "trash/MANIFEST.tsv").read_bytes()
        code, text = self.clean(True)
        self.assertEqual((0, ["MANIFEST.tsv"]), (code, [item.name for item in (self.local / "trash").iterdir()]))  # the empty folders went too
        self.assertEqual(manifest, (self.local / "trash/MANIFEST.tsv").read_bytes())
        (listing,) = (self.local / "tidy-lists").glob("trash-*.tsv")
        self.assertEqual([task_cleanup.LIST_HEAD.rstrip("\n"), f"local/trash/{FOLDER}/a.png\t1\t{sha('a')}\ta draft the image registry knows (R10)"],
                         listing.read_text().splitlines())
        self.assertIn(listing.name, text)
        self.assertIn("removed 0 files", self.clean(True)[1])
        self.assertEqual(1, len(list((self.local / "tidy-lists").glob("*.tsv"))))

    def test_the_registry_notes_the_move_before_the_file_goes(self):
        self.draft()
        self.clean(True)
        (row,) = local_sweep.load_registry(self.local)
        self.assertTrue(image_archive.is_quarantined(row))

    def test_the_age_is_the_row_s_and_not_the_file_s(self):
        path = self.draft(day=YOUNG)  # the file itself is 90 days old
        code, text = self.clean(True)
        self.assertEqual((0, True), (code, path.is_file()))
        self.assertIn(f"1 files are not due; the first on {TODAY + timedelta(1)}", text)
        self.moves.clear()
        self.move(FOLDER)
        os.utime(path, (NOW, NOW))
        self.clean(True)
        self.assertFalse(path.exists())

    def test_the_newest_row_of_a_place_counts(self):
        path = self.draft()
        self.move(f"{UI}/archive/ARC-UI-7001".upper(), YOUNG)  # a folder above it, and the disk ignores case
        self.assertIn("1 not due", self.clean(True)[1])
        self.assertTrue(path.is_file())

    def test_a_file_without_a_row_stays(self):
        self.draft()
        self.known(("b", "intermediate"))
        self.stays(self.put(f"trash/{FOLDER}~2/b.png", "b"), "no row in MANIFEST.tsv")

    def test_a_file_put_at_an_old_place_later_stays(self):
        self.stays(self.draft(day=str(TODAY - timedelta(16))), "it came to the trash after its row")

    def test_a_picture_nobody_judged_is_told_apart(self):
        path = self.draft("a", "unknown")
        self.assertIn("1 files: known to the image registry, but nobody has judged it", self.clean()[1])
        self.clean(True)
        self.assertFalse(path.exists())

    def test_an_unknown_content_stays(self):
        self.draft()
        self.stays(self.put(f"trash/{FOLDER}/notes.txt", "notes"), "the image registry does not know")
        self.assertFalse((self.local / f"trash/{FOLDER}/a.png").exists())

    def test_an_accepted_picture_needs_a_copy_outside_the_trash(self):
        path = self.draft("a", "final")
        self.put(f"trash/{FOLDER}/copy.png", "a")
        self.put(f"{UI}/masters/other.png", "b")  # the same size
        self.stays(path, "an accepted picture (final) without a copy")
        self.put(f"{UI}/archive/ARC-UI-7001/final/a.png", "a")
        self.assertEqual(0, self.clean(True)[0])
        self.assertFalse(path.exists())

    def test_one_final_row_among_others_makes_it_accepted(self):
        path = self.draft()
        with image_archive.writing(self.local / UI / "archive") as registry:
            registry.put(image_archive._row("ARC-UI-7002", "composite/z.png", "composite", "final", [], sha("a"), 1, None, 0.0, "", {}))
        self.stays(path, "an accepted picture (final)")

    def test_protected_data_stays_by_name_and_by_where_it_came_from(self):
        listed = protected_data.ProtectedData({"other-service": "a name"}, {f"{UI}/archive/arc-ui-7003/last-try": "a path"})
        with mock.patch.object(protected_data, "load", lambda: listed):
            self.stays(self.draft("a", folder=f"{FOLDER}/Other-Service"), "is protected (a name)")
            path = self.put("trash/x~2/last-try/b.png", "b")
            self.known(("b", "intermediate"))
            self.move(f"{UI}/archive/ARC-UI-7003", to="x~2")
            self.stays(path, "is protected (a path)")

    def test_without_the_list_of_protected_data_nothing_starts(self):
        path = self.draft()
        with mock.patch.object(protected_data, "LIST_PATH", self.main / "none.json"), self.assertRaises(protected_data.ProtectedDataError):
            self.clean(True)
        self.assertTrue(path.is_file())

    def test_links_are_not_followed(self):
        self.draft()
        outside = self.put("elsewhere/a.png", "a")
        for name, target in (("link.png", outside), ("folder", outside.parent)):
            (self.local / f"trash/{FOLDER}/{name}").symlink_to(target)
            self.stays(self.local / f"trash/{FOLDER}/{name}", "a link")
        self.assertTrue(outside.is_file())

    def test_a_linked_trash_is_refused(self):
        self.draft()
        (self.local / "trash").rename(self.main / "real")
        (self.local / "trash").symlink_to(self.main / "real")
        with self.assertRaisesRegex(tidy.TidyError, "is a link"):
            self.clean(True)
        self.assertTrue((self.main / f"real/{FOLDER}/a.png").is_file())

    def test_an_open_file_stays(self):
        path = self.draft()
        self.held = {str(path)}
        self.stays(path, "it is open")
        self.held = None
        self.stays(path, "lsof cannot say")

    def test_what_changed_since_it_was_judged_stays(self):
        path, copy = self.draft("a", "final"), self.put(f"{UI}/masters/a.png", "a")
        draft = self.draft("b")
        for change, told in ((copy.unlink, "the copy that keeps its content is gone"), (lambda: path.write_text("z"), "changed since it was judged"),
                             (lambda: self.put(f"trash/{FOLDER}/a.png", "zz"), "changed since it was judged")):
            self.put(f"{UI}/masters/a.png", "a")
            self.put(f"trash/{FOLDER}/a.png", "a")
            code, text = self.late(change)
            self.assertEqual((1, True), (code, path.is_file()))
            self.assertIn(told, text)
        self.assertFalse(draft.exists())

    def test_a_draft_accepted_or_forgotten_since_stays(self):
        path = self.draft()
        code, text = self.late(lambda: self.known(("a", "final")))
        self.assertEqual((1, True), (code, path.is_file()))
        self.assertIn("accepted (final) since", text)
        self.known(("a", "intermediate"))
        code, text = self.late(lambda: (self.local / UI / "archive/registry.jsonl").write_text(""))
        self.assertEqual((1, True), (code, path.is_file()))

    def test_on_a_split_registry_too_a_draft_accepted_since_stays(self):
        path, archive = self.draft(), self.local / UI / "archive"
        image_archive.split(archive, apply=True)
        with image_archive.writing(archive) as registry:  # noted before the run: the late change writes the history file only
            image_archive.note_quarantined(registry)
        text = (archive / "registry.jsonl").read_text()
        code, told = self.late(lambda: self.known(("a", "final")))
        self.assertEqual((1, True, text), (code, path.is_file(), (archive / "registry.jsonl").read_text()))
        self.assertIn("accepted (final) since", told)
        self.known(("a", "intermediate"))
        self.assertEqual(0, self.clean(True)[0])
        self.assertFalse(path.exists())

    def test_no_file_goes_that_the_list_cannot_name(self):
        path = self.draft()
        add = local_sweep._add_row

        def full(listing, row):
            if row != task_cleanup.LIST_HEAD:
                raise OSError(28, "No space left on device")
            add(listing, row)
        with mock.patch.object(local_sweep, "_add_row", full), self.assertRaisesRegex(tidy.TidyError, "list of removed files cannot be written"):
            self.clean(True)
        self.assertTrue(path.is_file())

    def test_a_manifest_that_is_no_evidence_stops_it(self):
        path = self.draft()
        good = (self.local / "trash/MANIFEST.tsv").read_text()
        row = good.splitlines(keepends=True)[1]
        for text in ("other\n" + row, good[:-1], good + "x\ty\n", good + row.replace(OLD, "yesterday"), good + row.replace(OLD, "2027-02-30"),
                     good + row.replace("local/trash/", "local/trash/../"), good + row.replace("local/trash/", "local/"), good + "\n"):
            self.put("trash/MANIFEST.tsv", text)
            for apply in (False, True):
                with self.subTest(text[-60:]), self.assertRaises(tidy.TidyError):
                    self.clean(apply)
        (self.local / "trash/MANIFEST.tsv").unlink()
        with self.assertRaisesRegex(tidy.TidyError, "is missing"):
            self.clean(True)
        self.assertIn("no row in", self.clean()[1])
        self.assertTrue(path.is_file())

    def test_an_unreadable_registry_stops_it(self):
        path = self.draft()
        self.put(f"{UI}/archive/registry.jsonl", "{")
        for apply in (False, True):
            with self.assertRaisesRegex(tidy.TidyError, "registry cannot be read"):
                self.clean(apply)
        self.assertTrue(path.is_file())

    def test_no_move_and_no_other_clean_up_runs_meanwhile(self):
        path = self.draft()
        (self.local / "tidy-lists").mkdir()
        for name in ("tidy-lists/.lock", "trash/MANIFEST.tsv"):
            with (self.local / name).open("a") as lock:
                fcntl.flock(lock, fcntl.LOCK_EX)
                with self.subTest(name), self.assertRaisesRegex(tidy.TidyError, "another clean-up"):
                    self.clean(True)
        self.assertTrue(path.is_file())

    def test_no_trash_is_a_normal_state(self):
        for apply in (False, True):
            code, text = self.clean(apply)
            self.assertEqual((0, "TIDY trash: no local/trash/, nothing to remove"), (code, text))

    def test_the_launcher_is_a_dry_run_unless_apply(self):
        script = Path(__file__).resolve().parents[2] / "arcanum"
        loader = importlib.machinery.SourceFileLoader("arcanum_launcher_trash", str(script))
        launcher = importlib.util.module_from_spec(importlib.util.spec_from_loader(loader.name, loader))
        loader.exec_module(launcher)
        for words, apply in ((["tidy", "--trash"], False), (["tidy", "--trash", "--apply"], True)):
            arguments = launcher.parser().parse_args(words)
            with mock.patch.object(trash_cleanup, "tidy_trash", return_value=(0, ["row"])) as run, mock.patch("builtins.print"):
                self.assertEqual(0, arguments.func(arguments))
            self.assertEqual(mock.call(launcher.main_checkout(), apply), run.call_args)


if __name__ == "__main__":
    unittest.main()
