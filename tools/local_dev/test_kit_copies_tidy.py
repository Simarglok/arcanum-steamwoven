"""ARC-DEV-6405: which copies of a synthetic kit `./arcanum tidy --kit-copies` keeps, thins and removes."""
from __future__ import annotations

import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time
import unittest
import unittest.mock

from tools.local_dev import kit_copies_tidy, local_audit, protected_data
from tools.steamwoven_ui.kit import bake, kit_copies, kit_install

DAY = 86400.0
PARTS = ("plate.a", "plate.b")


class KitCopiesTidyTests(unittest.TestCase):
    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.main = Path(temporary.name).resolve() / "main"
        self.root = self.main / "local/steamwoven-ui"
        self.root.mkdir(parents=True)
        for command in (["init", "-q", "-b", "main"], ["-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "--allow-empty", "-m", "x"]):
            subprocess.run(["git", "-C", str(self.main), *command], check=True)
        self.start = time.time()  # a new folder's birth is now, so the days of the tests lie ahead
        self.kit(self.root, "now")

    def kit(self, root: Path, shade: str) -> None:
        for part_id in PARTS:
            self.put(root / f"masters/{part_id}.png", f"{shade} {part_id}")
            self.put(root / f"provenance/rule/{part_id}.json", f"{shade} record {part_id}")
        for step in bake.STEPS:
            rows = []
            for part_id in PARTS:
                self.put(root / f"baked/{step}/{part_id}.png", f"{shade} {step} {part_id}")
                rows.append({"id": part_id, "bake_version": bake.BAKE_VERSION, "master": {"size": [36, 24], "sha256": hashlib.sha256(f"{shade} {part_id}".encode()).hexdigest()},
                             "size": [36, 24], "bytes": 1, "sha256": "0" * 64, "pixels_sha256": "0" * 64})
            (root / f"baked/{step}/manifest.json").write_bytes(bake.manifest_bytes(step, rows))

    @staticmethod
    def put(path: Path, text: str) -> None:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)

    def age(self, name: str, day: float) -> Path:
        """The copy was made on that day of the test."""
        for path in (self.root / name).rglob("*"):
            if path.is_file():
                os.utime(path, (self.start + day * DAY,) * 2)
        return self.root / name

    def full(self, day: int, shade: str = "now") -> str:
        name = f"backup-full-2099-01-{day:02}"
        self.kit(self.root / name, shade)
        kit_copies.write_hashes(self.root / name / "kit.sha", kit_copies.tree(self.root / name))
        self.age(name, day)
        return name

    def old_full(self, task: str, day: float, shade: str = "now") -> str:
        name = f"backup-pre-{task}"
        self.kit(self.root / name, shade)
        self.age(name, day)
        return name

    def partial(self, task: str, day: float, files: dict[str, str]) -> str:
        name = f"backup-pre-{task}"
        for file, text in {"kit-before.sha": "", "copy.json": "{}", **files}.items():
            self.put(self.root / name / file, text)
        self.age(name, day)
        return name

    def run_tidy(self, day: float, apply: bool = False, held: set[str] | None = frozenset(), named: set[str] = frozenset()) -> tuple[int, str]:
        code, lines = kit_copies_tidy.tidy_kit_copies(self.main, apply, now=self.start + day * DAY, open_paths=lambda: held, named=named)
        return code, "\n".join(lines)

    def copies(self) -> list[str]:
        return sorted(path.name for path in self.root.glob("backup-*"))

    def test_the_last_three_full_copies_stay_under_the_old_name_too(self) -> None:
        old = [self.old_full("ARC-UI-1", 1), self.old_full("ARC-UI-2", 2)]
        new = [self.full(day) for day in (3, 4, 5)]
        code, text = self.run_tidy(6)
        self.assertEqual((code, self.copies()), (0, sorted(old + new)), "a dry run removes nothing")
        for name in old:
            self.assertIn(f"would remove {name}/", text)
        self.assertEqual(self.run_tidy(6, True)[0], 0)
        self.assertEqual(self.copies(), new)
        self.run_tidy(4000, True)
        self.assertEqual(self.copies(), new, "however old, the last ones stay")

    def test_the_copy_of_a_run_stays_fourteen_days(self) -> None:
        name = self.partial("ARC-UI-7", 0, {"masters/plate.a.png": "now plate.a"})
        self.run_tidy(13.9, True)
        self.assertEqual(self.copies(), [name])
        self.run_tidy(14.1, True)
        self.assertEqual(self.copies(), [])

    def test_a_master_or_record_that_exists_nowhere_else_is_named_and_stays(self) -> None:
        archived = "kept in the archive"
        self.put(self.root / "archive/ARC-UI-7/final/old.png", archived)
        self.put(self.root / "archive/ARC-UI-7/draft.png", "lost")
        row = {"task": "ARC-UI-7", "file": "final/old.png", "sha256": hashlib.sha256(archived.encode()).hexdigest(), "status": "final"}
        gone = {"task": "ARC-UI-7", "file": "draft.png", "sha256": hashlib.sha256(b"lost").hexdigest(), "status": "intermediate"}  # goes to the trash with the archive's other drafts
        self.put(self.root / "archive/registry.jsonl", json.dumps(row) + "\n" + json.dumps(gone) + "\n")
        self.partial("ARC-UI-7", 1, {"masters/a.png": "now plate.a", "masters/b.png": archived, "masters/c.png": "lost", "provenance/rule/c.json": "only here",
                                     "baked/x1/c.png": "a picture with no manifest", "baked/x1/plate.a.png": "now x1 plate.a", "install.py": "a script of the task"})
        self.partial("ARC-UI-6", 0.5, {"masters/c.png": "lost", "masters/d.png": "in a copy that stays"})
        self.partial("ARC-UI-8", 19, {"masters/d.png": "in a copy that stays"})
        code, text = self.run_tidy(20, True)
        self.assertEqual(code, 0, text)
        self.assertEqual(self.copies(), ["backup-pre-ARC-UI-7", "backup-pre-ARC-UI-8"], "one copy of the lost master is enough")
        left = sorted(path.relative_to(self.root / "backup-pre-ARC-UI-7").as_posix() for path in (self.root / "backup-pre-ARC-UI-7").rglob("*") if path.is_file())
        self.assertEqual(left, ["baked/x1/c.png", "copy.json", "install.py", "kit-before.sha", "masters/c.png", "provenance/rule/c.json"])
        for line in ("stays masters/c.png (a master)", "stays provenance/rule/c.json (a record)", "stays install.py (no file of the kit)"):
            self.assertIn(line, text)
        self.assertIn("only files that exist nowhere else are left", self.run_tidy(20, True)[1])

    def test_a_thinned_full_copy_is_no_longer_one_of_the_last_three(self) -> None:
        self.old_full("ARC-UI-1", 1, "before")
        new = [self.full(day) for day in (3, 4, 5)]
        self.run_tidy(6, True)
        self.assertEqual(sorted(path.name for path in (self.root / "backup-pre-ARC-UI-1").rglob("*.png")), ["plate.a.png", "plate.b.png"])
        shutil.rmtree(self.root / new[0])
        self.assertIn("copy of one run", next(line for line in self.run_tidy(6)[1].splitlines() if "ARC-UI-1/" in line))

    def test_what_is_never_touched(self) -> None:
        kit = {"masters/plate.a.png": "now plate.a"}
        names = [self.partial("2026-12-25-old-masters", 0, kit), self.partial("ARC-UI-1", 0, {**kit, "masters/other-service/x.png": "now plate.a"}),
                 self.partial("ARC-UI-2", 0, {"notes/a.txt": "x"}), self.partial("ARC-UI-3", 0, kit), self.partial("ARC-UI-4", 0, kit), self.partial("ARC-UI-5", 0, kit)]
        (self.root / "backup-pre-ARC-UI-5/masters/link.png").symlink_to(self.root / "masters/plate.a.png")
        broken = self.full(1)
        (self.root / broken / "masters/plate.a.png").unlink()
        self.put(self.root / "backup of me/masters/plate.a.png", "now plate.a")
        self.put(self.root / "backup-mine/masters/plate.a.png", "now plate.a")
        code, text = self.run_tidy(4000, True, {str(self.root / "backup-pre-ARC-UI-3/masters/plate.a.png")}, {"backup-pre-ARC-UI-4"})
        self.assertEqual((code, self.copies()), (0, sorted([*names, broken, "backup-mine"])), text)
        for reason in ("old-masters/ (copy of one run", "is protected (", "holds masters/other-service/, which is protected (", "no copy of the kit's folders", "in use:", "a tracked file names it", "holds a link", "not complete", "skipped backup-mine"):
            self.assertIn(reason, text)
        self.assertTrue((self.root / "backup of me/masters/plate.a.png").is_file())

    def test_protected_data_stays_when_it_came_after_the_plan(self) -> None:  # ARC-DEV-6941
        name = self.partial("ARC-UI-7", 0, {"masters/plate.a.png": "now plate.a"})
        judge = kit_copies_tidy._judge

        def late(copy, *rest) -> None:
            judge(copy, *rest)
            self.put(copy.path / "other-service/a.png", "x")
        with unittest.mock.patch.object(kit_copies_tidy, "_judge", late):
            code, text = self.run_tidy(20, True)
        self.assertEqual(1, code)
        self.assertIn("holds other-service/, which is protected (", text)
        self.assertTrue((self.root / name / "masters/plate.a.png").is_file())

    def test_it_refuses_without_the_protected_list(self) -> None:
        name = self.partial("ARC-UI-7", 0, {"masters/plate.a.png": "now plate.a"})
        with unittest.mock.patch.object(protected_data, "LIST_PATH", self.main / "none.json"), self.assertRaises(protected_data.ProtectedDataError):
            self.run_tidy(20, True)
        self.assertEqual(self.copies(), [name])

    def test_it_refuses_without_lsof_and_waits_for_an_install(self) -> None:
        self.partial("ARC-UI-7", 0, {"masters/plate.a.png": "now plate.a"})
        self.assertEqual(self.run_tidy(20, True, None)[0], 1)
        with kit_install.kit_lock(self.root), unittest.mock.patch.object(kit_install.kit_lock.__wrapped__, "__defaults__", (0.2,)):
            code, text = self.run_tidy(20, True)
        self.assertEqual((code, self.copies()), (1, ["backup-pre-ARC-UI-7"]), text)
        self.assertIn("REFUSED kit copies: another install holds", text)

    def test_the_names_of_tracked_files_are_read_from_main(self) -> None:
        (self.main / "tool.py").write_text('SOURCE = "backup-pre-ARC-UI-5988/masters"\n# see `backup-full-2027-01-02`.\n')
        for command in (["add", "tool.py"], ["-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "x"], ["update-ref", "refs/remotes/origin/main", "HEAD"]):
            subprocess.run(["git", "-C", str(self.main), *command], check=True)
        (self.main / "src").mkdir()
        for start in (self.main, self.main / "src"):
            self.assertEqual(kit_copies_tidy.named_in_tracked_files(start), {"backup-pre-ARC-UI-5988", "backup-full-2027-01-02"})

    def test_the_audit_knows_both_names(self) -> None:
        rules = local_audit.load_rules()
        for name in ("backup-pre-ARC-UI-1", "backup-full-2027-01-02"):
            self.assertEqual("keep", local_audit.classify(f"steamwoven-ui/{name}", rules.local)[0])


if __name__ == "__main__":
    unittest.main()
