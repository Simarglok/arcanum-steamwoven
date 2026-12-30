"""ARC-DEV-3277: the per-task image archive, its registry, the in-place pipeline rows and the out-path guard (synthetic images, temp folders)."""
from __future__ import annotations

import io
import json
import os
import shutil
import struct
import sys
import tempfile
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
from unittest import mock

from tools.steamwoven_ui.kit import fixtures
from tools.steamwoven_ui import image_archive as ia


def fake_png(width: int, height: int, tag: int = 0) -> bytes:
    return b"\x89PNG\r\n\x1a\n" + struct.pack(">I", 13) + b"IHDR" + struct.pack(">II", width, height) + b"\x08\x06\x00\x00\x00" + bytes([tag])


class ArchiveTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.tmp = Path(self._tmp.name)
        self.root = self.tmp / "archive"
        self.reg = ia.Registry(self.root)

    def tearDown(self) -> None:
        self._tmp.cleanup()

    def test_no_public_unlocked_write(self) -> None:
        # ARC-DEV-3500: `writing()` is the only way to write; no public method saves a stale load unlocked
        self.assertFalse(hasattr(ia.Registry, "save"))

    def image(self, name: str, tag: int = 0) -> Path:
        path = self.tmp / "src" / name
        path.parent.mkdir(exist_ok=True)
        path.write_bytes(fake_png(40, 30, tag))
        return path

    def test_task_names(self) -> None:
        for good in ("ARC-UI-3040", "ARC-UI-3101-b", "_unsorted/codex-2026-11"):
            self.assertEqual(good, ia.check_task(good))
        for bad in ("3040", "arc-ui-3040", "ARC-UI-3040/../x", "../ARC-UI-1", "_unsorted", "ARC-UI-1\n", "_unsorted/..", "_unsorted/."):
            with self.assertRaises(ValueError):
                ia.check_task(bad)

    def test_add_copies_registers_and_never_touches_the_source(self) -> None:
        src = self.image("a.png")
        before = src.read_bytes()
        row = ia.add_file(self.reg, "ARC-UI-3040", src, kind="composite", note="n")
        self.reg._write()
        self.assertEqual(before, src.read_bytes())
        self.assertEqual(before, (self.root / "ARC-UI-3040" / "composite" / "a.png").read_bytes())
        self.assertEqual([40, 30], row["size"])
        self.assertEqual("unknown", row["status"])
        again = ia.Registry(self.root)
        self.assertEqual(1, len(again.rows))
        self.assertEqual(ia.sha256_file(src), next(iter(again.rows.values()))["sha256"])

    def test_same_content_adds_a_source_not_a_copy_and_a_taken_name_gets_the_hash(self) -> None:
        a, b = self.image("a.png"), self.tmp / "src" / "b.png"
        b.write_bytes(a.read_bytes())
        ia.add_file(self.reg, "ARC-UI-1", a, kind="composite")
        row = ia.add_file(self.reg, "ARC-UI-1", b, kind="composite")
        self.assertEqual(1, len(self.reg.rows))
        self.assertEqual(2, len(row["sources"]))
        other = self.tmp / "other" / "a.png"
        other.parent.mkdir()
        other.write_bytes(fake_png(40, 30, 9))
        row2 = ia.add_file(self.reg, "ARC-UI-1", other, kind="composite")
        self.assertNotEqual("composite/a.png", row2["file"])
        self.assertTrue((self.root / "ARC-UI-1" / row2["file"]).is_file())

    def test_mark_final_copies_into_final_and_verify_detects_change(self) -> None:
        row = ia.add_file(self.reg, "ARC-UI-2", self.image("m.png"), kind="master")
        ia.mark(self.reg, "ARC-UI-2", row["file"], "final")
        self.assertEqual("final", self.reg.rows[("archive", "ARC-UI-2", row["file"])]["status"])
        self.assertTrue((self.root / "ARC-UI-2" / "final" / "m.png").is_file())
        self.assertIn(("archive", "ARC-UI-2", "final/m.png"), self.reg.rows)
        with self.assertRaises(KeyError):
            ia.mark(self.reg, "ARC-UI-2", "nope.png", "final")

    def test_mark_note_replaces_the_note_and_final_copy_carries_it(self) -> None:
        row = ia.add_file(self.reg, "ARC-UI-2", self.image("m.png"), kind="master", note="old")
        ia.mark(self.reg, "ARC-UI-2", row["file"], "final", "matches kit master x")
        self.assertEqual("matches kit master x", self.reg.rows[("archive", "ARC-UI-2", row["file"])]["note"])
        self.assertEqual("matches kit master x", self.reg.rows[("archive", "ARC-UI-2", "final/m.png")]["note"])
        ia.mark(self.reg, "ARC-UI-2", row["file"], "intermediate")  # no note given: the note stays
        self.assertEqual("matches kit master x", self.reg.rows[("archive", "ARC-UI-2", row["file"])]["note"])

    def test_mark_keeps_two_accepted_files_of_one_name_and_refuses_a_final_copy(self) -> None:
        a = ia.add_file(self.reg, "ARC-UI-2", self.image("A.png", 1), kind="composite")
        b = ia.add_file(self.reg, "ARC-UI-2", self.image("sub/A.png", 2) if False else self.image("A.png", 2), kind="collage")
        ia.mark(self.reg, "ARC-UI-2", a["file"], "final")
        ia.mark(self.reg, "ARC-UI-2", b["file"], "final")
        finals = [p for p in (self.root / "ARC-UI-2" / "final").iterdir()]
        self.assertEqual(2, len(finals))
        with self.assertRaises(ValueError):
            ia.mark(self.reg, "ARC-UI-2", "final/A.png", "final")

    def finals(self, task: str) -> list[str]:
        folder = self.root / task / "final"
        return sorted(p.name for p in folder.iterdir()) if folder.is_dir() else []

    def test_leaving_final_moves_the_copy_to_superseded_and_it_stays_gone_after_save(self) -> None:
        src = self.image("m.png")
        row = ia.add_file(self.reg, "ARC-UI-2", src, kind="master", status="final")
        self.assertEqual(["m.png"], self.finals("ARC-UI-2"))  # `add --status final` copies like `mark` does
        self.reg._write()  # the copy row is on disk: the next save must not read it back
        ia.mark(self.reg, "ARC-UI-2", row["file"], "intermediate", "superseded by ARC-UI-3")
        self.reg._write()
        self.assertEqual([], self.finals("ARC-UI-2"))
        self.assertEqual(src.read_bytes(), (self.root / "ARC-UI-2" / "superseded" / "m.png").read_bytes())
        again = ia.Registry(self.root)
        self.assertNotIn(("archive", "ARC-UI-2", "final/m.png"), again.rows)
        moved = again.rows[("archive", "ARC-UI-2", "superseded/m.png")]
        self.assertEqual(("intermediate", "superseded by ARC-UI-3"), (moved["status"], moved["note"]))
        with self.assertRaises(ValueError):
            ia.mark(again, "ARC-UI-2", "superseded/m.png", "final")

    def test_accept_replace_accept_again_never_overwrites_a_superseded_file(self) -> None:
        row = ia.add_file(self.reg, "ARC-UI-2", self.image("m.png"), kind="master")
        for status in ("final", "rejected", "final", "intermediate"):
            ia.mark(self.reg, "ARC-UI-2", row["file"], status)
        self.assertEqual([], self.finals("ARC-UI-2"))
        self.assertEqual(2, len(list((self.root / "ARC-UI-2" / "superseded").iterdir())))
        self.assertEqual(3, len(self.reg.rows))
        for r in self.reg.rows.values():
            self.assertTrue((self.root / r["task"] / r["file"]).is_file(), r["file"])

    def test_add_with_a_non_final_status_retires_the_copy_of_a_final_row(self) -> None:
        src = self.image("m.png")
        ia.add_file(self.reg, "ARC-UI-2", src, kind="master", status="final")
        ia.add_file(self.reg, "ARC-UI-2", src, kind="master", status="rejected")
        self.assertEqual([], self.finals("ARC-UI-2"))
        self.assertEqual(["rejected", "rejected"], [r["status"] for r in self.reg.rows.values()])

    def test_the_copy_stays_while_another_file_of_the_same_content_is_final(self) -> None:
        row = ia.add_file(self.reg, "ARC-UI-2", self.image("m.png"), kind="master", status="final")
        twin = self.root / "ARC-UI-2" / "composite" / "twin.png"
        twin.parent.mkdir()
        twin.write_bytes((self.root / "ARC-UI-2" / row["file"]).read_bytes())
        ia.scan(self.reg, "ARC-UI-2", kind="composite")
        ia.mark(self.reg, "ARC-UI-2", "composite/twin.png", "final")
        self.assertEqual(["m.png"], self.finals("ARC-UI-2"))  # one content, one copy
        ia.mark(self.reg, "ARC-UI-2", row["file"], "intermediate")
        self.assertEqual(["m.png"], self.finals("ARC-UI-2"))
        ia.mark(self.reg, "ARC-UI-2", "composite/twin.png", "intermediate")
        self.assertEqual([], self.finals("ARC-UI-2"))

    def test_a_final_file_without_an_original_row_is_marked_by_its_own_path(self) -> None:
        (self.root / "ARC-UI-9" / "final").mkdir(parents=True)
        (self.root / "ARC-UI-9" / "final" / "built.png").write_bytes(fake_png(8, 8))
        ia.scan(self.reg, kind="composite")
        with self.assertRaises(ValueError):
            ia.mark(self.reg, "ARC-UI-9", "final/built.png", "final")
        moved = ia.mark(self.reg, "ARC-UI-9", "final/built.png", "rejected", "superseded")
        self.assertEqual("superseded/built.png", moved["file"])
        self.assertEqual([], self.finals("ARC-UI-9"))
        self.assertEqual([("archive", "ARC-UI-9", "superseded/built.png")], list(self.reg.rows))

    def test_marking_final_again_never_overwrites_accepted_bytes(self) -> None:
        src = self.image("m.png")
        row = ia.add_file(self.reg, "ARC-UI-2", src, kind="master", status="final")
        original = self.root / "ARC-UI-2" / row["file"]
        original.write_bytes(fake_png(40, 30, 7))  # a tool rewrote the file in place
        ia.mark(self.reg, "ARC-UI-2", row["file"], "final")
        ia.add_file(self.reg, "ARC-UI-2", src, kind="master", status="final")
        self.assertEqual(src.read_bytes(), (self.root / "ARC-UI-2" / "final" / "m.png").read_bytes())
        (self.root / "ARC-UI-2" / "final" / "m.png").unlink()
        row["status"] = "intermediate"
        with self.assertRaises(ValueError):  # the registered bytes are gone: the new ones are not accepted in their place
            ia.mark(self.reg, "ARC-UI-2", row["file"], "final")
        self.assertEqual("intermediate", row["status"])

    def test_no_superseded_row_is_left_unknown(self) -> None:
        row = ia.add_file(self.reg, "ARC-UI-2", self.image("m.png"), kind="master", status="final")
        ia.mark(self.reg, "ARC-UI-2", row["file"], "unknown")
        self.assertEqual("intermediate", self.reg.rows[("archive", "ARC-UI-2", "superseded/m.png")]["status"])
        (self.root / "ARC-UI-3" / "superseded").mkdir(parents=True)
        (self.root / "ARC-UI-3" / "superseded" / "o.png").write_bytes(fake_png(8, 8, 3))
        ia.scan(self.reg, "ARC-UI-3", kind="master")
        orphan = self.reg.rows[("archive", "ARC-UI-3", "superseded/o.png")]
        self.assertEqual("intermediate", orphan["status"])
        ia.mark(self.reg, "ARC-UI-3", "superseded/o.png", "rejected")
        self.assertEqual("rejected", orphan["status"])
        self.assertTrue((self.root / "ARC-UI-3" / "superseded" / "o.png").is_file())

    def test_a_new_rejected_file_retires_a_final_file_of_its_content(self) -> None:
        (self.root / "ARC-UI-9" / "final").mkdir(parents=True)
        (self.root / "ARC-UI-9" / "final" / "x.png").write_bytes(self.image("x.png").read_bytes())
        ia.scan(self.reg, "ARC-UI-9", kind="composite")
        ia.add_file(self.reg, "ARC-UI-9", self.image("x.png"), kind="composite", status="rejected")
        self.assertEqual([], self.finals("ARC-UI-9"))

    def test_a_failed_move_keeps_the_copy_row(self) -> None:
        row = ia.add_file(self.reg, "ARC-UI-2", self.image("m.png"), kind="master", status="final")
        (self.root / "ARC-UI-2" / "superseded").write_bytes(b"in the way")
        with self.assertRaises(OSError):
            ia.mark(self.reg, "ARC-UI-2", row["file"], "rejected")
        self.assertIn(("archive", "ARC-UI-2", "final/m.png"), self.reg.rows)
        self.assertEqual(["m.png"], self.finals("ARC-UI-2"))

    def test_adding_bytes_whose_file_was_rewritten_makes_a_new_row(self) -> None:
        src = self.image("m.png")
        old = ia.add_file(self.reg, "ARC-UI-2", src, kind="master")
        (self.root / "ARC-UI-2" / old["file"]).write_bytes(fake_png(40, 30, 7))
        new = ia.add_file(self.reg, "ARC-UI-2", src, kind="master", status="final")
        self.assertNotEqual(old["file"], new["file"])
        self.assertEqual(src.read_bytes(), (self.root / "ARC-UI-2" / "final" / Path(new["file"]).name).read_bytes())
        self.assertEqual(new["file"], ia.add_file(self.reg, "ARC-UI-2", src, kind="master")["file"])

    def test_the_cli_takes_no_new_row_of_an_unknown_kind(self) -> None:
        for argv in (["add", "ARC-UI-1", "a.png"], ["add", "ARC-UI-1", "a.png", "--kind", "unknown"]):
            with self.assertRaises(SystemExit), redirect_stderr(io.StringIO()):
                ia.build_parser().parse_args(argv)

    def test_add_validates_the_task_and_restores_a_missing_copy(self) -> None:
        with self.assertRaises(ValueError):
            ia.add_file(self.reg, "../../x", self.image("a.png"), kind="composite")
        src = self.image("a.png")
        row = ia.add_file(self.reg, "ARC-UI-3", src, kind="composite")
        (self.root / "ARC-UI-3" / row["file"]).unlink()
        ia.add_file(self.reg, "ARC-UI-3", src, kind="composite", status="rejected")
        self.assertTrue((self.root / "ARC-UI-3" / row["file"]).is_file())
        self.assertEqual("rejected", row["status"])

    def test_save_keeps_rows_another_writer_added(self) -> None:
        other = ia.Registry(self.root)
        ia.add_file(other, "ARC-UI-4", self.image("x.png", 5), kind="composite")
        other._write()
        ia.add_file(self.reg, "ARC-UI-5", self.image("y.png", 6), kind="composite")
        self.reg._write()
        self.assertEqual(2, len(ia.Registry(self.root).rows))

    def stale_pair(self, status: str = "unknown") -> tuple[dict, ia.Registry]:
        """One saved row, then a second session that loaded the registry at that moment (`self.reg` is its stale peer)."""
        row = ia.add_file(self.reg, "ARC-UI-6", self.image("m.png"), kind="master", status=status)
        self.reg._write()
        return row, ia.Registry(self.root)

    def row(self, rel: str) -> dict | None:
        return ia.Registry(self.root).rows.get(("archive", "ARC-UI-6", rel))

    def test_a_stale_save_keeps_another_sessions_mark(self) -> None:
        row, other = self.stale_pair()
        ia.mark(other, "ARC-UI-6", row["file"], "final", "accepted")
        other._write()
        ia.add_file(self.reg, "ARC-UI-6", self.image("n.png", 1), kind="master")
        self.reg._write()
        self.assertEqual("final", self.row(row["file"])["status"])
        self.assertEqual("final", self.row("final/m.png")["status"])
        self.assertIsNotNone(self.row("master/n.png"))
        self.assertEqual("final", row["status"])  # the held row shows what is on disk now

    def test_a_stale_save_does_not_bring_back_a_row_another_session_removed(self) -> None:
        row, other = self.stale_pair("final")
        ia.mark(other, "ARC-UI-6", row["file"], "rejected")
        other._write()
        ia.add_file(self.reg, "ARC-UI-6", self.image("n.png", 1), kind="master")
        self.reg._write()
        self.assertIsNone(self.row("final/m.png"))
        self.assertEqual("rejected", self.row("superseded/m.png")["status"])

    def test_a_row_another_session_removed_is_not_put_back_without_its_file(self) -> None:
        row, other = self.stale_pair("final")
        ia.mark(other, "ARC-UI-6", row["file"], "rejected")
        other._write()
        self.reg.put(self.reg.rows[("archive", "ARC-UI-6", "final/m.png")])
        self.reg._write()
        self.assertIsNone(self.row("final/m.png"))

    def test_a_row_both_sessions_changed_keeps_both_changes(self) -> None:
        row, other = self.stale_pair()
        ia.mark(other, "ARC-UI-6", row["file"], "rejected", "owner")
        other._write()
        ia.add_file(self.reg, "ARC-UI-6", self.image("again.png"), kind="master")  # same bytes: only a source is added
        self.reg._write()
        held = self.row(row["file"])
        self.assertEqual(("rejected", "owner", 2), (held["status"], held["note"], len(held["sources"])))

    def test_a_row_both_sessions_added_keeps_the_marked_status(self) -> None:
        ia.add_file(self.reg, "ARC-UI-6", self.image("m.png"), kind="master")  # copied, not yet saved
        other = ia.Registry(self.root)
        ia.scan(other)
        ia.mark(other, "ARC-UI-6", "master/m.png", "final")
        other._write()
        self.reg._write()
        self.assertEqual("final", self.row("master/m.png")["status"])

    def test_a_second_save_does_not_repeat_the_first_one(self) -> None:
        row, _ = self.stale_pair()
        ia.mark(self.reg, "ARC-UI-6", row["file"], "intermediate")
        self.reg._write()
        other = ia.Registry(self.root)
        ia.mark(other, "ARC-UI-6", row["file"], "rejected")
        other._write()
        self.reg._write()
        self.assertEqual("rejected", self.row(row["file"])["status"])

    def test_a_row_another_session_removed_comes_back_when_put_with_its_file(self) -> None:
        row, other = self.stale_pair("final")
        ia.mark(other, "ARC-UI-6", row["file"], "rejected")
        other._write()
        (self.root / "ARC-UI-6" / "final" / "m.png").write_bytes((self.root / "ARC-UI-6" / row["file"]).read_bytes())
        self.reg.put(self.reg.rows[("archive", "ARC-UI-6", "final/m.png")])
        self.reg._write()
        self.assertIsNotNone(self.row("final/m.png"))

    def test_sources_both_sessions_added_are_kept(self) -> None:
        row, other = self.stale_pair()
        for reg, name in ((other, "b.png"), (self.reg, "c.png")):
            ia.add_file(reg, "ARC-UI-6", self.image(name), kind="master")
            reg._write()
        self.assertEqual(3, len(self.row(row["file"])["sources"]))

    def test_a_replaced_row_takes_no_sources_of_the_old_content(self) -> None:
        row, _ = self.stale_pair()
        (self.root / "ARC-UI-6" / row["file"]).unlink()
        ia.add_file(self.reg, "ARC-UI-6", self.image("new.png", 3), kind="master", name="m.png")
        self.reg._write()
        self.assertEqual([str(self.tmp / "src" / "new.png")], self.row(row["file"])["sources"])

    def test_a_status_marked_on_disk_beats_a_stale_sessions_status(self) -> None:
        for added_by_both in (False, True):
            with self.subTest(added_by_both=added_by_both):
                task, src = f"ARC-UI-{7 + added_by_both}", self.image(f"s{added_by_both}.png", added_by_both)
                row = ia.add_file(self.reg, task, src, kind="master", status="intermediate" if added_by_both else "unknown")
                if added_by_both:
                    other = ia.Registry(self.root)
                    ia.scan(other, task)
                else:
                    self.reg._write()
                    other = ia.Registry(self.root)
                    ia.add_file(self.reg, task, src, kind="master", status="intermediate")
                ia.mark(other, task, row["file"], "final", "accepted")
                other._write()
                self.reg._write()
                held = ia.Registry(self.root).rows[("archive", task, row["file"])]
                self.assertEqual(("final", "accepted"), (held["status"], held["note"]))

    def test_a_save_without_a_registry_file_keeps_the_loaded_rows(self) -> None:
        row, _ = self.stale_pair()
        (self.root / "registry.jsonl").unlink()
        self.reg._write()
        self.assertIsNotNone(self.row(row["file"]))

    def locked(self, root: Path | None = None) -> bool:
        import fcntl
        with ((root or self.root) / "registry.lock").open("a") as peer:
            try:
                fcntl.flock(peer, fcntl.LOCK_EX | fcntl.LOCK_NB)
            except BlockingIOError:
                return True
        return False

    @unittest.skipIf(sys.platform == "win32", "no flock")
    def test_writing_holds_the_lock_from_load_to_save_also_after_an_error(self) -> None:
        held: list[bool] = []
        write = ia.Registry._write

        def checked(reg: ia.Registry) -> None:
            held.append(self.locked())
            write(reg)

        with mock.patch.object(ia.Registry, "_write", checked), self.assertRaises(RuntimeError):
            with ia.writing(self.root) as reg:
                held.append(self.locked())
                ia.add_file(reg, "ARC-UI-6", self.image("m.png"), kind="master")
                raise RuntimeError
        self.assertEqual([True, True], held)
        self.assertFalse(self.locked())
        self.assertIsNotNone(self.row("master/m.png"))

    @unittest.skipIf(sys.platform == "win32", "no flock")
    def test_every_command_that_writes_does_so_under_the_lock(self) -> None:
        held: list[bool] = []

        def watch(function):
            def checked(registry, *args, **kwargs):
                held.append(self.locked(registry.root))
                return function(registry, *args, **kwargs)
            return checked

        src = str(self.image("m.png"))
        master = self.tmp / "masters" / "m.png"  # `self.tmp` is the local root of the archive root `self.tmp/archive`
        master.parent.mkdir()
        master.write_bytes(fake_png(8, 8))
        with mock.patch.object(ia, "archive_root", lambda *_: self.root), redirect_stdout(io.StringIO()), \
                mock.patch.object(ia, "add_file", watch(ia.add_file)), mock.patch.object(ia, "mark", watch(ia.mark)), \
                mock.patch.object(ia, "scan", watch(ia.scan)), mock.patch.object(ia, "register_pipeline", watch(ia.register_pipeline)), \
                mock.patch.object(ia, "mark_pipeline", watch(ia.mark_pipeline)), \
                mock.patch.object(ia, "retask", watch(ia.retask)), mock.patch.object(ia, "remove", watch(ia.remove)):
            self.assertEqual(0, ia.main(["add", "ARC-UI-6", src, "--kind", "master"]))
            self.assertEqual(0, ia.main(["mark", "ARC-UI-6", "master/m.png", "rejected"]))
            self.assertEqual(0, ia.main(["scan", "ARC-UI-6"]))
            self.assertEqual(0, ia.main(["pipeline", "ARC-UI-6", str(master)]))
            self.assertEqual(0, ia.main(["mark", "ARC-UI-6", "masters/m.png", "final", "--pipeline"]))
            self.assertEqual(0, ia.main(["retask", "ARC-UI-6", "master/m.png", "--to", "ARC-UI-7"]))
            ia.main(["add", "ARC-UI-8", src, "--kind", "master"])
            self.assertEqual(0, ia.main(["remove", "ARC-UI-7", "master/m.png"]))
        self.assertEqual([True] * 8, held)
        self.assertIsNotNone(ia.Registry(self.root).rows.get(("pipeline", "ARC-UI-6", "masters/m.png")))

    def test_scan_registers_hand_copied_files(self) -> None:
        (self.root / "ARC-UI-9" / "final").mkdir(parents=True)
        (self.root / "ARC-UI-9" / "final" / "x.png").write_bytes(fake_png(8, 8))
        (self.root / "ARC-UI-9" / "before-after.png").write_bytes(fake_png(8, 8, 1))
        skipped: list[str] = []
        self.assertEqual(1, ia.scan(self.reg, skipped=skipped))  # the folder and the name give x.png no kind
        self.assertEqual(["ARC-UI-9/final/x.png"], skipped)
        self.assertEqual(1, ia.scan(self.reg, kind="master"))
        self.assertEqual(0, ia.scan(self.reg))
        self.assertEqual("final", self.reg.rows[("archive", "ARC-UI-9", "final/x.png")]["status"])
        self.assertEqual("composite", self.reg.rows[("archive", "ARC-UI-9", "before-after.png")]["kind"])

    def test_guess_kind(self) -> None:
        self.assertEqual("screenshot", ia.guess_kind("cap-brass/x.png"))
        self.assertEqual("collage", ia.guess_kind("contact-sheet.png"))
        self.assertEqual("composite", ia.guess_kind("before-after.png"))
        self.assertEqual("master", ia.guess_kind("local/masters/a.png"))
        self.assertEqual("unknown", ia.guess_kind("zzz.png"))


class PipelineTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.ui = Path(self._tmp.name).resolve()
        self.reg = ia.Registry(self.ui / "archive")

    def tearDown(self) -> None:
        self._tmp.cleanup()

    def image(self, rel: str, tag: int = 0) -> Path:
        path = self.ui / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(fake_png(40, 30, tag))
        return path

    def fit(self, part: str, source: Path) -> None:
        record = self.ui / "provenance/fit" / f"{part}.json"
        record.parent.mkdir(parents=True, exist_ok=True)
        record.write_text(json.dumps({"part": part, "source": {"sha256": ia.sha256_file(source)}}), encoding="utf-8")

    def register(self, *rels: str, **kwargs) -> tuple[list[dict], int]:
        return ia.register_pipeline(self.reg, "ARC-UI-7", [self.ui / r for r in rels], **kwargs)

    def status(self, rel: str) -> str:
        return self.reg.rows[("pipeline", "ARC-UI-7", rel)]["status"]

    def test_files_are_registered_in_place_with_a_status_from_the_folder_and_the_fit_records(self) -> None:
        self.image("masters/fitted.png", 1)
        self.image("masters/sub/loose.png", 2)
        used = self.image("outbox/B-X-attempt2/used.png", 3)
        self.image("outbox/B-X-attempt2/unused.png", 4)
        self.image("outbox/B-X/pending.png", 5)
        self.image("codex-work/B-X-attempt2/run.png", 6)
        self.image("outbox/stray-v2.png", 7)  # a file name is no batch folder
        (self.ui / "outbox/B-X/notes.txt").write_text("x", encoding="utf-8")
        self.fit("fitted", used)
        added, left = self.register("masters", "outbox", "codex-work")
        self.assertEqual((7, 0), (len(added), left))
        self.assertEqual("final", self.status("masters/fitted.png"))
        self.assertEqual("intermediate", self.status("masters/sub/loose.png"))
        self.assertEqual("intermediate", self.status("outbox/B-X-attempt2/used.png"))
        self.assertEqual("rejected", self.status("outbox/B-X-attempt2/unused.png"))
        self.assertEqual("intermediate", self.status("outbox/B-X/pending.png"))
        self.assertEqual("intermediate", self.status("codex-work/B-X-attempt2/run.png"))
        self.assertEqual("intermediate", self.status("outbox/stray-v2.png"))
        row = self.reg.rows[("pipeline", "ARC-UI-7", "masters/fitted.png")]
        self.assertEqual(("pipeline", "master", [40, 30], {"task_basis": "given"}), (row["location"], row["kind"], row["size"], row["basis"]))
        self.assertEqual("raw-codex", self.reg.rows[("pipeline", "ARC-UI-7", "outbox/B-X/pending.png")]["kind"])
        self.assertFalse((self.ui / "archive/ARC-UI-7").exists())  # nothing is copied

    def test_a_registered_file_is_left_as_it_is_whatever_its_task_and_bytes(self) -> None:
        master = self.image("masters/a.png", 1)
        self.fit("a", master)
        self.register("masters/a.png")
        self.reg._write()
        before = (self.ui / "archive/registry.jsonl").read_text(encoding="utf-8")
        master.write_bytes(fake_png(40, 30, 2))
        for task in ("ARC-UI-7", "ARC-UI-8"):
            self.assertEqual(([], 1), ia.register_pipeline(self.reg, task, [master], status="rejected", note="again"))
        self.reg._write()
        self.assertEqual(before, (self.ui / "archive/registry.jsonl").read_text(encoding="utf-8"))

    def test_a_given_status_and_note_apply_to_the_new_rows(self) -> None:
        self.image("outbox/B-X/a.png")
        added, _ = self.register("outbox/B-X", "outbox/B-X/a.png", status="rejected", note="owner rejected")
        self.assertEqual([("rejected", "owner rejected")], [(r["status"], r["note"]) for r in added])

    def test_a_new_pipeline_row_is_never_unknown(self) -> None:
        self.image("masters/a.png")
        with self.assertRaises(ValueError):
            self.register("masters/a.png", status="unknown")
        with redirect_stderr(io.StringIO()), self.assertRaises(SystemExit):
            ia.main(["pipeline", "ARC-UI-7", "masters/a.png", "--status", "unknown"])
        self.assertEqual({}, self.reg.rows)

    def files(self) -> dict[str, bytes]:
        return {p.relative_to(self.ui).as_posix(): p.read_bytes() for p in self.ui.rglob("*.png")}

    def test_mark_changes_the_status_and_note_of_a_pipeline_row_and_touches_no_file(self) -> None:
        self.image("masters/a.png", 1)
        self.register("masters/a.png", note="registered before the fit record")
        self.reg._write()
        before, files = dict(self.reg.rows[("pipeline", "ARC-UI-7", "masters/a.png")]), self.files()
        with ia.writing(self.reg.root) as reg:
            ia.mark_pipeline(reg, "ARC-UI-7", "masters/a.png", "final")
        row = ia.Registry(self.reg.root).rows[("pipeline", "ARC-UI-7", "masters/a.png")]
        self.assertEqual({**before, "status": "final"}, row)  # no note given: it stays
        with ia.writing(self.reg.root) as reg:
            ia.mark_pipeline(reg, "ARC-UI-7", "masters/a.png", "intermediate", "superseded by ARC-UI-8")
        rows = ia.Registry(self.reg.root).rows
        self.assertEqual({**before, "status": "intermediate", "note": "superseded by ARC-UI-8"}, rows[("pipeline", "ARC-UI-7", "masters/a.png")])
        self.assertEqual(1, len(rows))
        self.assertEqual(files, self.files())

    def test_mark_pipeline_works_when_the_file_is_gone_or_rewritten(self) -> None:
        gone, rewritten = self.image("masters/gone.png", 1), self.image("masters/new.png", 2)
        self.register("masters")
        digest = self.reg.rows[("pipeline", "ARC-UI-7", "masters/new.png")]["sha256"]
        gone.unlink()
        rewritten.write_bytes(fake_png(40, 30, 3))
        for rel in ("masters/gone.png", "masters/new.png"):
            self.assertEqual("rejected", ia.mark_pipeline(self.reg, "ARC-UI-7", rel, "rejected")["status"])
        self.assertEqual(digest, self.reg.rows[("pipeline", "ARC-UI-7", "masters/new.png")]["sha256"])  # the row stays a snapshot
        self.assertFalse(gone.exists())

    def test_mark_pipeline_leaves_the_added_final_copy_to_its_archive_row(self) -> None:
        master = self.image("masters/a.png", 1)
        self.fit("a", master)
        self.register("masters/a.png")
        ia.add_file(self.reg, "ARC-UI-7", master, kind="master", status="final")
        ia.mark_pipeline(self.reg, "ARC-UI-7", "masters/a.png", "intermediate", "superseded by ARC-UI-8")
        self.assertEqual("final", self.reg.rows[("archive", "ARC-UI-7", "master/a.png")]["status"])
        self.assertTrue((self.reg.root / "ARC-UI-7/final/a.png").is_file())

    def test_a_pipeline_row_cannot_be_marked_unknown(self) -> None:
        self.image("masters/a.png")
        self.register("masters/a.png")
        self.reg._write()
        before = (self.reg.root / "registry.jsonl").read_text(encoding="utf-8")
        with self.assertRaises(ValueError):
            ia.mark_pipeline(self.reg, "ARC-UI-7", "masters/a.png", "unknown", "x")
        err = io.StringIO()
        with mock.patch.object(ia, "archive_root", lambda *_: self.reg.root), redirect_stderr(err):
            self.assertEqual(2, ia.main(["mark", "ARC-UI-7", "masters/a.png", "unknown", "--pipeline", "--note", "x"]))
        self.assertIn("'unknown' not in", err.getvalue())
        self.assertEqual(before, (self.reg.root / "registry.jsonl").read_text(encoding="utf-8"))

    def test_mark_takes_a_pipeline_row_only_with_the_flag_and_only_of_its_task(self) -> None:
        self.image("masters/a.png")
        self.register("masters/a.png")
        self.reg._write()
        before = (self.reg.root / "registry.jsonl").read_text(encoding="utf-8")
        err, out = io.StringIO(), io.StringIO()
        with mock.patch.object(ia, "archive_root", lambda *_: self.reg.root), redirect_stderr(err), redirect_stdout(out):
            self.assertEqual(2, ia.main(["mark", "ARC-UI-7", "masters/a.png", "rejected"]))  # no archive row
            self.assertEqual(2, ia.main(["mark", "ARC-UI-8", "masters/a.png", "rejected", "--pipeline"]))
            self.assertEqual(before, (self.reg.root / "registry.jsonl").read_text(encoding="utf-8"))
            self.assertEqual(0, ia.main(["mark", "ARC-UI-7", "masters/a.png", "rejected", "--pipeline", "--note", "owner rejected"]))
        self.assertIn("its row belongs to ARC-UI-7", err.getvalue())
        self.assertEqual("ARC-UI-7  masters/a.png  (pipeline) -> rejected\n", out.getvalue())
        row = ia.Registry(self.reg.root).rows[("pipeline", "ARC-UI-7", "masters/a.png")]
        self.assertEqual(("rejected", "owner rejected"), (row["status"], row["note"]))

    def test_a_path_outside_the_pipeline_folders_or_missing_registers_nothing(self) -> None:
        self.image("masters/a.png")
        self.image("composites/b.png")
        for bad in ("composites/b.png", "masters/none.png", "masters/../composites", "."):
            with self.assertRaises(ValueError, msg=bad):
                self.register("masters/a.png", bad)
        self.assertEqual({}, self.reg.rows)

    def test_the_cli_registers_and_verify_passes(self) -> None:
        master = self.image("masters/a.png")
        out = io.StringIO()
        with mock.patch.object(ia, "archive_root", lambda *_: self.ui / "archive"), redirect_stdout(out):
            self.assertEqual(0, ia.main(["pipeline", "ARC-UI-7", str(master)]))
            self.assertEqual(0, ia.main(["verify"]))
        self.assertIn("1 new rows, 0 already registered", out.getvalue())


class RepairTests(unittest.TestCase):
    """ARC-DEV-3440: `remove` and `retask`."""
    setUp, tearDown, image = ArchiveTests.setUp, ArchiveTests.tearDown, ArchiveTests.image

    def add(self, task: str, name: str = "a.png", tag: int = 0, **kwargs) -> dict:
        return ia.add_file(self.reg, task, self.image(name, tag), kind=kwargs.pop("kind", "composite"), **kwargs)

    def files(self) -> list[str]:
        return sorted(p.relative_to(self.root).as_posix() for p in self.root.rglob("*.png"))

    def keys(self) -> list[str]:
        self.reg._write()
        return sorted(f"{t}/{f}" for _, t, f in ia.Registry(self.root).rows)

    def test_remove_takes_the_row_its_file_and_final_copy_and_leaves_the_other_task(self) -> None:
        self.add("ARC-UI-1", status="final")
        self.add("ARC-UI-2", status="final")
        self.reg._write()
        doomed, holder = ia.remove(self.reg, "ARC-UI-2", ["composite/a.png"])[0]
        self.assertEqual(["composite/a.png", "final/a.png"], [r["file"] for r in doomed])
        self.assertEqual("ARC-UI-1", holder["task"])
        self.assertEqual(["ARC-UI-1/composite/a.png", "ARC-UI-1/final/a.png"], self.keys())
        self.assertEqual(self.keys(), self.files())
        self.assertFalse((self.root / "ARC-UI-2").exists())

    def test_remove_refuses_content_no_other_task_holds_and_then_changes_nothing(self) -> None:
        self.add("ARC-UI-1")
        self.add("ARC-UI-2")
        self.add("ARC-UI-2", "only.png", 3)
        before = (self.keys(), self.files())
        with self.assertRaisesRegex(ValueError, "no other task"):
            ia.remove(self.reg, "ARC-UI-2", ["composite/a.png", "composite/only.png"])
        self.assertEqual(before, (self.keys(), self.files()))

    def test_remove_does_not_count_a_holder_whose_file_is_gone_or_changed(self) -> None:
        self.add("ARC-UI-1")
        self.add("ARC-UI-2")
        held = self.root / "ARC-UI-1" / "composite" / "a.png"
        held.write_bytes(fake_png(40, 30, 7))
        with self.assertRaises(ValueError):
            ia.remove(self.reg, "ARC-UI-2", ["composite/a.png"])
        held.unlink()
        with self.assertRaises(ValueError):
            ia.remove(self.reg, "ARC-UI-2", ["composite/a.png"])
        self.assertTrue((self.root / "ARC-UI-2" / "composite" / "a.png").is_file())

    def test_forget_drops_a_row_whose_file_moved_and_keeps_every_file(self) -> None:
        row = self.add("ARC-UI-2")
        moved = self.root / "ARC-UI-2" / "composite" / "old"
        moved.mkdir()
        (self.root / "ARC-UI-2" / "composite" / "a.png").rename(moved / "a.png")
        self.reg._write()
        self.assertEqual(1, ia.scan(self.reg, "ARC-UI-2"))
        before = self.files()
        plan = ia.forget(self.reg, "ARC-UI-2", ["composite/a.png"])
        self.assertEqual(("composite/a.png", "composite/old/a.png"), (plan[0][0]["file"], plan[0][1]["file"]))
        self.assertNotIn("ARC-UI-2/composite/a.png", self.keys())
        self.assertIn("ARC-UI-2/composite/old/a.png", self.keys())
        self.assertEqual(before, self.files())
        self.assertEqual(row["sha256"], plan[0][0]["sha256"])

    def test_forget_refuses_a_live_row_a_final_row_and_bytes_held_nowhere(self) -> None:
        self.add("ARC-UI-1")
        self.add("ARC-UI-2", "b.png", 3)
        self.reg._write()
        with self.assertRaisesRegex(ValueError, "not stale"):
            ia.forget(self.reg, "ARC-UI-1", ["composite/a.png"])
        (self.root / "ARC-UI-2" / "composite" / "b.png").unlink()
        with self.assertRaisesRegex(ValueError, "no other archive row"):
            ia.forget(self.reg, "ARC-UI-2", ["composite/b.png"])
        self.reg.rows[("archive", "ARC-UI-2", "composite/b.png")]["status"] = "final"
        with self.assertRaisesRegex(ValueError, "final"):
            ia.forget(self.reg, "ARC-UI-2", ["composite/b.png"])
        with self.assertRaises(KeyError):
            ia.forget(self.reg, "ARC-UI-2", ["composite/none.png"])

    def test_forget_takes_a_rewritten_file_row_when_another_row_holds_the_old_bytes(self) -> None:
        self.add("ARC-UI-1")
        self.add("ARC-UI-2")
        (self.root / "ARC-UI-2" / "composite" / "a.png").write_bytes(fake_png(40, 30, 9))
        self.reg._write()
        ia.forget(self.reg, "ARC-UI-2", ["composite/a.png"])
        self.assertNotIn("ARC-UI-2/composite/a.png", self.keys())
        self.assertTrue((self.root / "ARC-UI-2" / "composite" / "a.png").is_file())

    def test_replaced_notes_an_accepted_picture_and_keeps_it_final(self) -> None:  # ARC-UI-6090
        old = self.add("ARC-UI-1", status="final")
        for row in self.reg.rows.values():
            row["kind"] = "master"
        with self.assertRaisesRegex(ValueError, "holds no other `final` picture of a"):
            ia.replaced(self.reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2")
        self.add("ARC-UI-2", "a.png", 5)["kind"] = "master"
        with self.assertRaisesRegex(ValueError, "holds no other `final` picture of a"):  # there, but not accepted
            ia.replaced(self.reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2")
        ia.mark(self.reg, "ARC-UI-2", "composite/a.png", "final")
        with self.assertRaisesRegex(ValueError, "same task"):
            ia.replaced(self.reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-1")
        with self.assertRaisesRegex(ValueError, "picture of other"):
            ia.replaced(self.reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2", "other")
        before = self.files()
        ia.replaced(self.reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2")
        self.reg._write()
        kept = ia.Registry(self.root).rows[("archive", "ARC-UI-1", "composite/a.png")]
        self.assertEqual(("final", {"task": "ARC-UI-2", "part": "a"}, old["sha256"]), (kept["status"], kept["replaced_by"], kept["sha256"]))
        self.assertEqual(before, self.files())
        ia.mark(self.reg, "ARC-UI-1", "composite/a.png", "rejected")
        with self.assertRaisesRegex(ValueError, "only an accepted picture"):
            ia.replaced(self.reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2")
        self.assertIsNone(self.reg.rows[("archive", "ARC-UI-1", "composite/a.png")]["replaced_by"])

    def test_shows_part(self) -> None:
        for name, kind, shown in (("final/plate.a.png", "unknown", True), ("master/plate.a-installed.png", "master", True), ("master/plate.a_hover.png", "master", False),
                                  ("master/old-plate.a.png", "master", False), ("final/plate.a-before-after.png", "composite", False), ("final/plate.a-1.png", "screenshot", False)):
            self.assertEqual(ia.shows_part({"file": name, "kind": kind}, "plate.a"), shown, name)

    def verify(self) -> tuple[int, str]:
        out = io.StringIO()
        with mock.patch.object(ia, "archive_root", lambda *a: self.root), redirect_stdout(out):
            code = ia.main(["verify"])
        return code, out.getvalue()

    def test_close_explains_a_row_whose_bytes_are_gone(self) -> None:  # ARC-UI-5952
        self.add("ARC-UI-1")
        path = self.root / "ARC-UI-1" / "composite" / "a.png"
        old = path.read_bytes()
        path.write_bytes(fake_png(40, 30, 9))
        self.reg._write()
        self.assertEqual(1, self.verify()[0])
        with self.assertRaisesRegex(ValueError, "no other row records"):
            ia.close(self.reg, "ARC-UI-1", "composite/a.png", "cut-off copy")
        ia.add_file(self.reg, "ARC-UI-1", path, kind="composite", status="rejected")  # the present content under a name of its own
        stray = self.root / "ARC-UI-3" / "stray.png"  # an unregistered file still has the registered bytes
        stray.parent.mkdir()
        stray.write_bytes(old)
        with self.assertRaisesRegex(ValueError, "still exist in ARC-UI-3/stray.png"):
            ia.close(self.reg, "ARC-UI-1", "composite/a.png", "cut-off copy")
        stray.unlink()
        with self.assertRaisesRegex(ValueError, "with a reason"):
            ia.close(self.reg, "ARC-UI-1", "composite/a.png", " ")
        ia.close(self.reg, "ARC-UI-1", "composite/a.png", "cut-off copy")
        self.reg._write()
        code, text = self.verify()
        self.assertEqual(0, code, text)
        self.assertIn("1 closed", text)
        self.assertEqual("cut-off copy", ia.Registry(self.root).rows[("archive", "ARC-UI-1", "composite/a.png")]["closed"]["reason"])
        path.write_bytes(fake_png(40, 30, 11))  # a new change is not explained by the old reason
        self.assertEqual(1, self.verify()[0])

    def test_close_refuses_an_accepted_and_a_live_row(self) -> None:
        self.add("ARC-UI-1", status="final")
        self.add("ARC-UI-2", "b.png", 3)
        with self.assertRaisesRegex(ValueError, "final"):
            ia.close(self.reg, "ARC-UI-1", "composite/a.png", "why")
        with self.assertRaisesRegex(ValueError, "still exist"):
            ia.close(self.reg, "ARC-UI-2", "composite/b.png", "why")

    def test_remove_refuses_a_rewritten_file_and_a_copy_with_an_original(self) -> None:
        self.add("ARC-UI-1", status="final")
        self.add("ARC-UI-2", status="final")
        with self.assertRaisesRegex(ValueError, "name the original"):
            ia.remove(self.reg, "ARC-UI-2", ["final/a.png"])
        (self.root / "ARC-UI-2" / "final" / "a.png").write_bytes(fake_png(40, 30, 8))
        with self.assertRaisesRegex(ValueError, "changed"):
            ia.remove(self.reg, "ARC-UI-2", ["composite/a.png"])
        self.assertTrue((self.root / "ARC-UI-2" / "composite" / "a.png").is_file())
        with self.assertRaises(KeyError):
            ia.remove(self.reg, "ARC-UI-2", ["composite/none.png"])

    def test_remove_and_retask_leave_the_superseded_files_of_the_content(self) -> None:
        self.add("ARC-UI-1")
        for task, name in (("ARC-UI-2", "a.png"), ("ARC-UI-3", "b.png")):
            row = self.add(task, name, 0 if task == "ARC-UI-2" else 5, status="final")
            ia.mark(self.reg, task, row["file"], "rejected")
        ia.remove(self.reg, "ARC-UI-2", ["composite/a.png"])
        ia.retask(self.reg, "ARC-UI-3", ["composite/b.png"], "ARC-UI-4")
        self.assertEqual(["ARC-UI-1/composite/a.png", "ARC-UI-2/superseded/a.png", "ARC-UI-3/superseded/b.png", "ARC-UI-4/composite/b.png"], self.keys())
        self.assertEqual(self.keys(), self.files())

    def test_remove_keeps_the_final_copy_only_while_another_row_of_the_task_accepts_it(self) -> None:
        self.add("ARC-UI-1", status="final")
        self.add("ARC-UI-2", status="final")
        twin = self.root / "ARC-UI-2" / "screenshot" / "twin.png"
        twin.parent.mkdir()
        twin.write_bytes(fake_png(40, 30))
        ia.scan(self.reg, "ARC-UI-2")
        ia.remove(self.reg, "ARC-UI-2", ["composite/a.png"])
        self.assertEqual(["ARC-UI-1/composite/a.png", "ARC-UI-1/final/a.png", "ARC-UI-2/screenshot/twin.png"], self.keys())

    def twins(self) -> list[str]:
        """Content of ARC-UI-1, twice `final` in ARC-UI-2."""
        self.add("ARC-UI-1", status="final")
        self.add("ARC-UI-2", status="final")
        twin = self.root / "ARC-UI-2" / "screenshot" / "twin.png"
        twin.parent.mkdir()
        twin.write_bytes(fake_png(40, 30))
        ia.scan(self.reg, "ARC-UI-2")
        ia.mark(self.reg, "ARC-UI-2", "screenshot/twin.png", "final")
        return ["composite/a.png", "screenshot/twin.png"]

    def test_the_plan_of_a_batch_lists_what_the_run_removes(self) -> None:
        rels = self.twins()
        listed = [r["file"] for doomed, _ in ia.plan_remove(self.reg, "ARC-UI-2", rels) for r in doomed]
        self.assertEqual(["composite/a.png", "screenshot/twin.png", "final/a.png"], listed)
        self.assertEqual(listed, [r["file"] for doomed, _ in ia.remove(self.reg, "ARC-UI-2", rels) for r in doomed])
        self.assertEqual(["ARC-UI-1/composite/a.png", "ARC-UI-1/final/a.png"], self.keys())

    def test_a_batch_with_a_changed_copy_removes_nothing(self) -> None:
        rels = self.twins()
        (self.root / "ARC-UI-2" / "final" / "a.png").write_bytes(fake_png(40, 30, 8))
        before = (self.keys(), self.files())
        with self.assertRaisesRegex(ValueError, "changed"):
            ia.plan_remove(self.reg, "ARC-UI-2", rels)
        with self.assertRaisesRegex(ValueError, "changed"):
            ia.remove(self.reg, "ARC-UI-2", rels)
        self.assertEqual(before, (self.keys(), self.files()))

    def test_remove_of_a_final_row_needs_a_final_holder(self) -> None:
        self.add("ARC-UI-1")
        self.add("ARC-UI-2", status="final")
        with self.assertRaisesRegex(ValueError, "final"):
            ia.remove(self.reg, "ARC-UI-2", ["composite/a.png"])
        ia.mark(self.reg, "ARC-UI-1", "composite/a.png", "final")
        ia.remove(self.reg, "ARC-UI-2", ["composite/a.png"])
        self.assertEqual(["ARC-UI-1/composite/a.png", "ARC-UI-1/final/a.png"], self.keys())

    def test_a_link_to_the_removed_file_holds_nothing(self) -> None:
        self.add("ARC-UI-2")
        link = self.root / "ARC-UI-1" / "composite" / "a.png"
        link.parent.mkdir(parents=True)
        link.symlink_to(self.root / "ARC-UI-2" / "composite" / "a.png")
        ia.scan(self.reg, "ARC-UI-1")
        with self.assertRaises(ValueError):
            ia.remove(self.reg, "ARC-UI-2", ["composite/a.png"])
        self.assertTrue(link.resolve().is_file())

    def test_the_registry_is_written_after_each_named_file(self) -> None:
        self.add("ARC-UI-1")
        self.add("ARC-UI-1", "b.png", 2)
        self.reg._write()
        real, calls = ia.os.replace, []

        def second_move_dies(src, dst):
            if str(src).endswith("b.png"):
                calls.append(sorted(f for _, t, f in ia.Registry(self.root).rows if t == "ARC-UI-2"))
                raise OSError("disk")
            real(src, dst)

        with mock.patch.object(ia.os, "replace", second_move_dies), self.assertRaises(OSError):
            ia.retask(self.reg, "ARC-UI-1", ["composite/a.png", "composite/b.png"], "ARC-UI-2")
        self.assertEqual([["composite/a.png"]], calls)

    def link_folder(self, task: str, target: Path) -> None:
        """`composite/` of `task` is a link to `target`, with a row for each image there (`scan` follows no link, so the
        rows are registered on a real folder that the link then replaces)."""
        folder = self.root / task / "composite"
        shutil.copytree(target, folder)
        ia.scan(self.reg, task)
        shutil.rmtree(folder)
        folder.symlink_to(target, target_is_directory=True)

    def test_a_holder_reached_through_a_linked_folder_holds_nothing(self) -> None:
        self.add("ARC-UI-2")
        real = self.root / "ARC-UI-2" / "composite"
        (real / "b.png").write_bytes((real / "a.png").read_bytes())  # the same content twice
        ia.scan(self.reg, "ARC-UI-2")
        self.link_folder("ARC-UI-1", real)
        before = (self.keys(), self.files())
        for rels in (["composite/a.png"], ["composite/b.png"], ["composite/a.png", "composite/b.png"]):
            for task in ("ARC-UI-1", "ARC-UI-2"):
                if task == "ARC-UI-1" and len(rels) == 1:
                    continue  # the other real file of ARC-UI-2 keeps the content
                with self.assertRaisesRegex(ValueError, "no other task"):
                    ia.remove(self.reg, task, rels)
        self.assertEqual(before, (self.keys(), self.files()))

    def test_a_linked_folder_outside_the_archive_holds_nothing(self) -> None:
        self.add("ARC-UI-2")
        outside = self.tmp / "outside"
        outside.mkdir()
        (outside / "a.png").write_bytes((self.root / "ARC-UI-2" / "composite" / "a.png").read_bytes())
        self.link_folder("ARC-UI-1", outside)
        with self.assertRaisesRegex(ValueError, "no other task"):
            ia.remove(self.reg, "ARC-UI-2", ["composite/a.png"])

    def stopped_retask(self, rels: list[str], at: int, error: type[BaseException], *, moved: bool = False) -> None:
        """A `retask` of `rels` stopped at move number `at` (from 0), which happens only when `moved`: an error, or a kill
        that saves nothing more."""
        self.reg._write()
        real, moves = ia.os.replace, []

        def replace(src, dst):
            if str(src).endswith(".png"):
                moves.append(src)
                if len(moves) > at:
                    if moved:
                        real(src, dst)
                    raise error("stop")
            real(src, dst)

        with mock.patch.object(ia.os, "replace", replace), self.assertRaises(error):
            if error is OSError:
                with ia.writing(self.root) as reg:
                    ia.retask(reg, "ARC-UI-1", rels, "ARC-UI-2")
            else:  # outside `writing`: nothing is saved after the stop
                ia.retask(ia.Registry(self.root), "ARC-UI-1", rels, "ARC-UI-2")

    def check_completed(self, rels: list[str]) -> None:
        with mock.patch.object(ia, "archive_root", lambda *_: self.root), redirect_stdout(io.StringIO()) as out:
            self.assertEqual(0, ia.main(["retask", "ARC-UI-1", *rels, "--to", "ARC-UI-2"]), out.getvalue())
            self.assertEqual(0, ia.main(["verify"]), out.getvalue())
        self.reg = ia.Registry(self.root)
        self.assertEqual(self.keys(), self.files())
        self.assertFalse((self.root / "ARC-UI-1").exists())

    def test_a_retask_stopped_between_the_moves_of_a_file_is_completed_by_the_same_command(self) -> None:
        for error in (OSError, KeyboardInterrupt):
            for at in (0, 1):
                with self.subTest(error=error.__name__, at=at):
                    self.tearDown()
                    self.setUp()
                    self.add("ARC-UI-1", status="final")
                    self.stopped_retask(["composite/a.png"], at, error)
                    self.check_completed(["composite/a.png"])
                    self.assertEqual(["ARC-UI-2/composite/a.png", "ARC-UI-2/final/a.png"], self.keys())

    def test_a_rerun_finds_a_file_moved_under_a_hash_name_and_skips_the_files_already_done(self) -> None:
        self.add("ARC-UI-2", tag=9)  # takes composite/a.png of the target
        self.add("ARC-UI-1", "b.png", 2)
        self.add("ARC-UI-1", status="final")
        rels = ["composite/b.png", "composite/a.png"]
        self.stopped_retask(rels, 2, KeyboardInterrupt)  # b moved and saved, of a only the original
        self.check_completed(rels)
        digest = ia.sha256_file(self.root / "ARC-UI-2" / "final" / "a.png")
        self.assertEqual(["ARC-UI-2/composite/a-%s.png" % digest[:8], "ARC-UI-2/composite/a.png",
                          "ARC-UI-2/composite/b.png", "ARC-UI-2/final/a.png"], self.keys())
        self.assertEqual([str(self.root / "ARC-UI-2" / "composite" / f"a-{digest[:8]}.png")],
                         self.reg.rows[("archive", "ARC-UI-2", "final/a.png")]["sources"])

    def scan_target(self) -> None:
        with ia.writing(self.root) as reg:
            ia.scan(reg, "ARC-UI-2", kind="composite")

    def test_a_retask_is_completed_after_a_scan_of_the_target_registered_the_moved_files(self) -> None:
        for at, moved in ((1, False), (1, True)):  # only the original moved; both files moved, no row re-keyed
            with self.subTest(moved=moved):
                self.tearDown()
                self.setUp()
                self.add("ARC-UI-1", status="final")
                old = dict(self.reg.rows[("archive", "ARC-UI-1", "composite/a.png")])
                self.stopped_retask(["composite/a.png"], at, KeyboardInterrupt, moved=moved)
                self.scan_target()
                self.assertIn(("archive", "ARC-UI-2", "composite/a.png"), ia.Registry(self.root).rows)
                self.check_completed(["composite/a.png"])
                self.assertEqual(["ARC-UI-2/composite/a.png", "ARC-UI-2/final/a.png"], self.keys())
                new = self.reg.rows[("archive", "ARC-UI-2", "composite/a.png")]
                self.assertEqual([old[f] for f in ("status", "note", "kind", "sources")], [new[f] for f in ("status", "note", "kind", "sources")])
                self.assertEqual("ARC-UI-1", new["basis"]["retask_from"])
                self.assertNotIn(ia.MOVING, new["basis"])

    def test_a_rerun_after_a_scan_leaves_the_content_the_target_held_independently(self) -> None:
        self.add("ARC-UI-1", status="final")
        hand = self.root / "ARC-UI-2" / "composite" / "a.png"  # copied by hand before the move
        hand.parent.mkdir(parents=True)
        hand.write_bytes((self.root / "ARC-UI-1" / "composite" / "a.png").read_bytes())
        self.stopped_retask(["composite/a.png"], 1, KeyboardInterrupt)
        self.scan_target()
        independent = dict(ia.Registry(self.root).rows[("archive", "ARC-UI-2", "composite/a.png")])
        self.reg = ia.Registry(self.root)
        digest = independent["sha256"]
        with ia.writing(self.root) as reg:
            ia.retask(reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2")
        self.reg = ia.Registry(self.root)
        self.assertEqual(independent, self.reg.rows[("archive", "ARC-UI-2", "composite/a.png")])
        self.assertEqual("ARC-UI-1", self.reg.rows[("archive", "ARC-UI-2", f"composite/a-{digest[:8]}.png")]["basis"]["retask_from"])
        self.assertEqual(self.keys(), self.files())

    def test_a_rerun_refuses_a_scanned_row_that_was_marked_or_content_added_since(self) -> None:
        for change in ("mark", "add"):
            with self.subTest(change=change):
                self.tearDown()
                self.setUp()
                self.add("ARC-UI-1", status="final")
                self.stopped_retask(["composite/a.png"], 1, KeyboardInterrupt)
                self.scan_target()
                with ia.writing(self.root) as reg:
                    if change == "mark":
                        ia.mark(reg, "ARC-UI-2", "composite/a.png", "rejected")
                    else:
                        ia.add_file(reg, "ARC-UI-2", self.image("a.png"), kind="composite")
                reg = ia.Registry(self.root)
                before = (dict(reg.rows), self.files())
                with self.assertRaisesRegex(ValueError, "already holds"):
                    ia.retask(reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2")
                self.assertEqual(before, (dict(ia.Registry(self.root).rows), self.files()))

    def test_a_scanned_row_of_the_target_is_not_merged_when_no_move_was_started(self) -> None:
        self.add("ARC-UI-1")
        hand = self.root / "ARC-UI-2" / "composite" / "a.png"
        hand.parent.mkdir(parents=True)
        hand.write_bytes((self.root / "ARC-UI-1" / "composite" / "a.png").read_bytes())
        ia.scan(self.reg, "ARC-UI-2")
        (self.root / "ARC-UI-1" / "composite" / "a.png").unlink()  # lost by other means
        with self.assertRaisesRegex(ValueError, "already holds"):
            ia.retask(self.reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2")

    def test_a_retask_stopped_after_its_moves_saves_every_row_of_the_file(self) -> None:
        self.add("ARC-UI-1", status="final")
        self.reg._write()
        with mock.patch.object(ia, "_prune", side_effect=KeyboardInterrupt), self.assertRaises(KeyboardInterrupt):
            with ia.writing(self.root) as reg:
                ia.retask(reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2")
        self.reg = ia.Registry(self.root)
        self.assertEqual(["ARC-UI-2/composite/a.png", "ARC-UI-2/final/a.png"], self.keys())
        self.assertEqual(self.keys(), self.files())

    def test_a_rerun_takes_the_hash_name_over_a_same_content_file_that_was_there_before(self) -> None:
        self.add("ARC-UI-1", status="final")
        hand = self.root / "ARC-UI-2" / "composite" / "a.png"  # copied by hand, not registered
        hand.parent.mkdir(parents=True)
        hand.write_bytes((self.root / "ARC-UI-1" / "composite" / "a.png").read_bytes())
        self.stopped_retask(["composite/a.png"], 1, KeyboardInterrupt)
        self.reg = ia.Registry(self.root)
        digest = self.reg.rows[("archive", "ARC-UI-1", "composite/a.png")]["sha256"]
        ia.retask(self.reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2")
        self.assertIn(("archive", "ARC-UI-2", f"composite/a-{digest[:8]}.png"), self.reg.rows)
        self.assertEqual([f"ARC-UI-2/composite/a-{digest[:8]}.png", "ARC-UI-2/composite/a.png", "ARC-UI-2/final/a.png"], self.files())

    def test_a_rerun_takes_no_other_bytes_for_a_missing_file(self) -> None:
        self.add("ARC-UI-1")
        self.add("ARC-UI-2", tag=9)
        (self.root / "ARC-UI-1" / "composite" / "a.png").unlink()
        (self.root / "ARC-UI-2" / "composite" / "a-hand.png").write_bytes(fake_png(40, 30))
        with self.assertRaisesRegex(ValueError, "missing"):
            ia.retask(self.reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2")
        with self.assertRaisesRegex(KeyError, "not in the registry"):
            ia.retask(self.reg, "ARC-UI-1", ["composite/zzz.png"], "ARC-UI-2")

    def test_a_pipeline_row_of_another_task_does_not_hold_the_content(self) -> None:
        self.add("ARC-UI-2")
        master = self.tmp / "masters" / "m.png"
        master.parent.mkdir()
        master.write_bytes(fake_png(40, 30))
        ia.register_pipeline(self.reg, "ARC-UI-1", [master])
        with self.assertRaises(ValueError):
            ia.remove(self.reg, "ARC-UI-2", ["composite/a.png"])
        self.assertTrue((self.root / "ARC-UI-2" / "composite" / "a.png").is_file())

    def test_retask_moves_the_row_and_its_copy_and_changes_only_the_task(self) -> None:
        old = dict(self.add("ARC-UI-1", status="final", note="why"))
        self.add("ARC-UI-1", "b.png", 2)
        self.reg._write()
        ia.retask(self.reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2")
        self.assertEqual(["ARC-UI-1/composite/b.png", "ARC-UI-2/composite/a.png", "ARC-UI-2/final/a.png"], self.keys())
        self.assertEqual(self.keys(), self.files())
        rows = ia.Registry(self.root).rows
        new = rows[("archive", "ARC-UI-2", "composite/a.png")]
        for field in ("kind", "status", "note", "sources", "sha256", "date", "registered"):
            self.assertEqual(old[field], new[field])
        self.assertEqual("ARC-UI-1", new["basis"]["retask_from"])
        self.assertEqual([str(self.root / "ARC-UI-2" / "composite" / "a.png")], rows[("archive", "ARC-UI-2", "final/a.png")]["sources"])

    def test_retask_never_overwrites_a_taken_path(self) -> None:
        self.add("ARC-UI-1", tag=1)
        self.add("ARC-UI-2", tag=2)
        planned = ia.plan_retask(self.reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2")[0][0][1]["file"]
        ((_, new),) = ia.retask(self.reg, "ARC-UI-1", ["composite/a.png"], "ARC-UI-2")[0]
        self.assertEqual(planned, new["file"])
        self.assertEqual(f"composite/a-{new['sha256'][:8]}.png", new["file"])
        self.assertEqual(fake_png(40, 30, 2), (self.root / "ARC-UI-2" / "composite" / "a.png").read_bytes())
        self.assertEqual(2, len(self.keys()))

    def test_retask_refuses_held_content_the_same_task_and_a_missing_file_and_then_changes_nothing(self) -> None:
        self.add("ARC-UI-1", "b.png", 2)
        self.add("ARC-UI-1")
        self.add("ARC-UI-2")
        before = (self.keys(), self.files())
        with self.assertRaisesRegex(ValueError, "already holds"):
            ia.retask(self.reg, "ARC-UI-1", ["composite/b.png", "composite/a.png"], "ARC-UI-2")
        with self.assertRaisesRegex(ValueError, "already a row"):
            ia.retask(self.reg, "ARC-UI-1", ["composite/b.png"], "ARC-UI-1")
        with self.assertRaises(ValueError):
            ia.retask(self.reg, "ARC-UI-1", ["composite/b.png"], "../x")
        self.assertEqual(before, (self.keys(), self.files()))
        (self.root / "ARC-UI-1" / "composite" / "b.png").unlink()
        with self.assertRaisesRegex(ValueError, "missing"):
            ia.retask(self.reg, "ARC-UI-1", ["composite/b.png"], "ARC-UI-3")

    def test_dry_run_changes_nothing_and_verify_passes_after_both(self) -> None:
        self.add("ARC-UI-1", status="final")
        self.add("ARC-UI-2")
        self.add("ARC-UI-2", "b.png", 2)
        before = (self.keys(), self.files())
        out = io.StringIO()
        with mock.patch.object(ia, "archive_root", lambda *_: self.root), redirect_stdout(out), redirect_stderr(io.StringIO()):
            self.assertEqual(0, ia.main(["remove", "ARC-UI-2", "composite/a.png", "--dry-run"]))
            self.assertEqual(0, ia.main(["retask", "ARC-UI-2", "composite/b.png", "--to", "ARC-UI-3", "--dry-run"]))
            self.assertEqual(before, (self.keys(), self.files()))
            self.assertEqual(2, ia.main(["remove", "ARC-UI-2", "composite/b.png"]))
            self.assertEqual(0, ia.main(["remove", "ARC-UI-2", "composite/a.png"]))
            self.assertEqual(0, ia.main(["retask", "ARC-UI-2", "composite/b.png", "--to", "ARC-UI-3"]))
            self.assertEqual(0, ia.main(["verify"]))
        self.assertIn("would remove 1 rows", out.getvalue())


class GuardTests(unittest.TestCase):
    def test_worktree_temp_and_main_paths(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            main = Path(tmp) / "main"
            (main / ".claude/worktrees/w/local").mkdir(parents=True)
            (main / "local/steamwoven-ui/archive").mkdir(parents=True)
            self.assertEqual("worktree", ia.ephemeral_kind(main / ".claude/worktrees/w/local/out", main))
            self.assertIsNone(ia.ephemeral_kind(main / "local/steamwoven-ui/archive/ARC-UI-1", main))
            self.assertEqual("temp", ia.ephemeral_kind(Path(tmp) / "elsewhere", main))

    def test_warning_text_and_no_warning(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            out = io.StringIO()
            self.assertEqual("temp", ia.warn_if_ephemeral(Path(tmp) / "x", "tool.py", stream=out))
            self.assertIn("WARNING tool.py", out.getvalue())
            self.assertIn("image_archive.py add", out.getvalue())
        self.assertIsNone(ia.warn_if_ephemeral(None, "tool.py"))

    def test_fixtures_default_is_the_main_checkouts_masters(self) -> None:
        main = ia.prompt_library.main_checkout()
        self.assertEqual(main / "local/steamwoven-ui/masters", fixtures.default_out())


class ShowTests(unittest.TestCase):
    """ARC-DEV-3679: `show` opens a saved image in Orca; a fake `orca` on a PATH of its own stands for the CLI."""

    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.tmp = Path(self._tmp.name).resolve()
        self.root = self.tmp / "archive"
        self.saved = self.root / "ARC-UI-1" / "composite" / "a b.png"
        self.saved.parent.mkdir(parents=True)
        self.saved.write_bytes(fake_png(4, 4))
        self.bin = self.tmp / "bin"
        self.bin.mkdir()
        (self.bin / "git").symlink_to(shutil.which("git"))  # the main checkout path still comes from git
        self.log = self.tmp / "orca-args"

    def tearDown(self) -> None:
        self._tmp.cleanup()

    def fake_orca(self, exit_code: int) -> None:
        script = self.bin / "orca"
        script.write_text(f'#!/bin/sh\nprintf \'%s\\n\' "$@" > "{self.log}"\necho "renderer_unavailable" >&2\nexit {exit_code}\n')
        script.chmod(0o755)

    def show(self, rel: str = "composite/a b.png") -> tuple[int, str, str]:
        out, err = io.StringIO(), io.StringIO()
        with mock.patch.dict(os.environ, {"PATH": str(self.bin)}), mock.patch.object(ia, "archive_root", lambda local_root=None: self.root), \
                redirect_stdout(out), redirect_stderr(err):
            code = ia.main(["show", "ARC-UI-1", rel])
        return code, out.getvalue(), err.getvalue()

    def test_show_opens_the_absolute_path_in_the_main_checkouts_workspace_without_focus(self) -> None:
        self.fake_orca(0)
        code, out, _ = self.show()
        self.assertEqual(0, code)
        self.assertEqual(["file", "open", str(self.saved), "--worktree", f"path:{ia.prompt_library.main_checkout()}"],
                         self.log.read_text().splitlines())
        self.assertEqual(str(self.saved), out.splitlines()[0])
        self.assertIn("opened as an Orca tab", out)

    def test_show_without_a_working_orca_prints_the_path_and_succeeds(self) -> None:
        for exit_code, why in ((None, "no `orca` command"), (1, "exited 1: renderer_unavailable")):
            if exit_code is not None:
                self.fake_orca(exit_code)
            code, out, _ = self.show()
            self.assertEqual(0, code)
            self.assertEqual(str(self.saved), out.splitlines()[0])
            self.assertIn(why, out)

    def test_show_names_no_missing_file_and_none_outside_the_task(self) -> None:
        self.fake_orca(0)
        (self.root / "other.png").write_bytes(fake_png(4, 4))
        for rel in ("composite/none.png", "../other.png", "composite"):
            code, _, err = self.show(rel)
            self.assertEqual(2, code)
            self.assertIn("has no file", err)
        self.assertFalse(self.log.exists())


if __name__ == "__main__":
    unittest.main()
