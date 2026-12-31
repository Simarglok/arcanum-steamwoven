"""ARC-DEV-4427: tidy removes only ignored bin/ and obj/ of a task worktree."""
from __future__ import annotations

import hashlib
import json
from pathlib import Path
import subprocess
import tempfile
import time
import unittest
from unittest import mock

from tools.local_dev import protected_data, task_cleanup, tidy
from tools.local_dev.local_audit import Rules
from tools.local_dev.local_sweep import Issue, World
from tools.steamwoven_ui import image_archive


def git(cwd, *args):
    subprocess.run(["git", "-C", str(cwd), "-c", "user.name=t", "-c", "user.email=t@t", *args], check=True, capture_output=True)


def put(path: Path, text="x"):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text)


class TidyTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        base = Path(self.temp.name).resolve()
        self.main = base / "main"
        self.main.mkdir()
        git(self.main, "init", "-q", "-b", "main")
        put(self.main / ".gitignore", "bin/\nobj/\nartifacts/\nlocal/\ntoolkit/\n__pycache__/\n.pytest_cache/\n.godot/\n/.claude/settings.json\n.venv/\nscratch/\n")
        put(self.main / "src/A/A.cs")
        put(self.main / "src/A/binary/keep.txt")
        git(self.main, "add", "-A")
        git(self.main, "commit", "-q", "-m", "init")
        self.wt = base / "wt"
        git(self.main, "worktree", "add", "-q", "-b", "task", str(self.wt))
        for rel in ["src/A/bin/x.dll", "src/A/obj/y.o", "bin/z", "artifacts/bin/keep", "local/obj/keep",
                    "toolkit/bin/keep", "src/B/bin/only.dll", "untracked-keep.txt"]:
            put(self.wt / rel)
        put(self.wt / "src/A/new.cs")
        put(self.wt / "src/B/B.csproj")

    def tearDown(self):
        self.temp.cleanup()

    def test_dry_run_lists_without_removing(self):
        code, lines = tidy.tidy(self.wt, False)
        self.assertEqual(code, 0)
        text = "\n".join(lines)
        for rel in ["src/A/bin/", "src/A/obj/", "bin/", "src/B/bin/"]:
            self.assertIn(rel, text)
        self.assertIn("dry run", text)
        self.assertTrue((self.wt / "src/A/bin/x.dll").exists())

    def test_apply_removes_only_build_outputs(self):
        code, _ = tidy.tidy(self.wt, True)
        self.assertEqual(code, 0)
        for rel in ["src/A/bin", "src/A/obj", "bin", "src/B/bin"]:
            self.assertFalse((self.wt / rel).exists(), rel)
        for rel in ["artifacts/bin/keep", "local/obj/keep", "toolkit/bin/keep", "untracked-keep.txt", "src/A/new.cs",
                    "src/A/A.cs", "src/A/binary/keep.txt"]:
            self.assertTrue((self.wt / rel).exists(), rel)
        status = subprocess.run(["git", "-C", str(self.wt), "status", "--ignored", "--porcelain"], capture_output=True, text=True).stdout
        self.assertNotRegex(status, r"(^|/)(bin|obj)/")

    def test_tracked_files_inside_bin_survive(self):
        put(self.wt / "src/A/bin/tracked.txt")
        git(self.wt, "add", "-f", "src/A/bin/tracked.txt")
        tidy.tidy(self.wt, True)
        self.assertTrue((self.wt / "src/A/bin/tracked.txt").exists())

    def test_refuses_in_main_checkout(self):
        put(self.main / "bin/z")
        code, lines = tidy.tidy(self.main, True)
        self.assertEqual(code, 2)
        self.assertIn("REFUSED", lines[0])
        self.assertTrue((self.main / "bin/z").exists())

    def test_collapsed_ignored_parents_are_not_searched_blindly(self):
        ignore = self.wt / ".gitignore"
        ignore.write_text(ignore.read_text() + ".venv/\n.claude/worktrees/\nresearch-private/\n.worktrees/\nbuilds/\n")
        for rel in [".venv/bin/python", ".claude/worktrees/o/bin/x", "sub/.venv/bin/python", "research-private/bin/k",
                    ".worktrees/w/bin/k", "builds/P/P.csproj", "builds/P/bin/ok.dll", "builds/other/bin/keep"]:
            put(self.wt / rel)
        tidy.tidy(self.wt, True)
        for rel in [".venv/bin/python", ".claude/worktrees/o/bin/x", "sub/.venv/bin/python", "research-private/bin/k",
                    ".worktrees/w/bin/k", "builds/other/bin/keep"]:
            self.assertTrue((self.wt / rel).exists(), rel)
        self.assertFalse((self.wt / "builds/P/bin").exists())

    def test_symlink_not_followed(self):
        outside = Path(self.temp.name) / "outside"
        put(outside / "keep")
        (self.wt / "src/C").mkdir()
        (self.wt / "src/C/obj").symlink_to(outside)
        (self.wt / ".gitignore").write_text((self.wt / ".gitignore").read_text() + "src/C/obj\n")
        tidy.tidy(self.wt, True)
        self.assertTrue((outside / "keep").exists())

    def _caches(self):
        for rel in ["src/G/project.godot", "src/G/.godot/imported/x", "src/H/.godot/y", "tools/p/__pycache__/m.pyc", ".pytest_cache/v",
                    "local/original-oracle/venv/pyvenv.cfg", "local/original-oracle/venv/bin/python3", "local/hd-font/venv/pyvenv.cfg",
                    "local/ffmpeg/out/mac/ffmpeg", "local/ffmpeg/made-by-ffmpeg_build.txt", "local/ffmpeg-notes/keep",
                    "local/original-oracle/other/keep.txt", "local/hd-font/venv-not/keep"]:
            put(self.wt / rel)
        (self.wt / ".claude").mkdir(exist_ok=True)

    def test_caches_removed_and_unrelated_kept(self):
        self._caches()
        code, _ = tidy.tidy(self.wt, True)
        self.assertEqual(code, 0)
        for rel in ["src/G/.godot", "tools/p/__pycache__", ".pytest_cache", "local/original-oracle/venv", "local/hd-font/venv", "local/ffmpeg"]:
            self.assertFalse((self.wt / rel).exists(), rel)
        for rel in ["src/H/.godot/y", "local/original-oracle/other/keep.txt", "local/hd-font/venv-not/keep", "local/ffmpeg-notes/keep", "src/G/project.godot"]:
            self.assertTrue((self.wt / rel).exists(), rel)

    def test_an_ffmpeg_folder_without_the_builds_file_is_kept(self):
        put(self.wt / "local/ffmpeg/out/mac/ffmpeg")
        tidy.tidy(self.wt, True)
        self.assertTrue((self.wt / "local/ffmpeg/out/mac/ffmpeg").exists())

    def test_dry_run_keeps_caches(self):
        self._caches()
        tidy.tidy(self.wt, False)
        self.assertTrue((self.wt / "src/G/.godot/imported/x").exists())
        self.assertTrue((self.wt / "local/original-oracle/venv/pyvenv.cfg").exists())

    def test_settings_removed_only_when_identical(self):
        put(self.main / ".claude/settings.json", "{}")
        put(self.wt / ".claude/settings.json", "{}")
        tidy.tidy(self.wt, True)
        self.assertFalse((self.wt / ".claude/settings.json").exists())
        self.assertTrue((self.main / ".claude/settings.json").exists())
        put(self.wt / ".claude/settings.json", '{"a": 1}')
        _, lines = tidy.tidy(self.wt, True)
        self.assertTrue((self.wt / ".claude/settings.json").exists())
        self.assertIn("differs", "\n".join(lines))

    def test_leftovers_reported_and_strict_fails(self):
        put(self.wt / "scratch/big.bin", "x" * 2000)
        put(self.wt / "src/G/project.godot")
        put(self.wt / "src/G/.godot/z")
        code, lines = tidy.tidy(self.wt, True)
        self.assertEqual(code, 0)
        text = "\n".join(lines)
        self.assertIn("blocks Orca cleanup: scratch/", text)
        self.assertNotIn("blocks Orca cleanup: src/G", text)
        code, _ = tidy.tidy(self.wt, True, strict=True)
        self.assertEqual(code, 1)
        shutil_rm = __import__("shutil").rmtree
        shutil_rm(self.wt / "scratch")
        _, lines = tidy.tidy(self.wt, True, strict=True)
        self.assertNotIn("scratch", "\n".join(lines))
        self.assertIn("blocks Orca cleanup: artifacts/", "\n".join(lines))  # protected folders are reported, not removed

    def test_dry_run_leftovers_exclude_planned(self):
        put(self.wt / "src/G/project.godot")
        put(self.wt / "src/G/.godot/z")
        _, lines = tidy.tidy(self.wt, False, strict=True)
        self.assertNotIn("src/G", "\n".join(l for l in lines if l.startswith("blocks")))

    def test_venv_and_symlinked_cache_untouched(self):
        put(self.wt / ".venv/lib/__pycache__/m.pyc")
        put(self.wt / "node_modules/x/__pycache__/m.pyc")
        outside = Path(self.temp.name) / "outside"
        put(outside / "keep")
        (self.wt / "tools").mkdir(exist_ok=True)
        (self.wt / "tools/__pycache__").symlink_to(outside)
        tidy.tidy(self.wt, True)
        for rel in [".venv/lib/__pycache__/m.pyc", "node_modules/x/__pycache__/m.pyc"]:
            self.assertTrue((self.wt / rel).exists(), rel)
        self.assertTrue((outside / "keep").exists())

    def test_runs_from_subdirectory_and_without_main_settings(self):
        put(self.wt / "src/A/__pycache__/m.pyc")
        put(self.wt / ".claude/settings.json", "{}")
        code, lines = tidy.tidy(self.wt / "src/A", True)
        self.assertEqual(code, 0)
        self.assertFalse((self.wt / "src/A/__pycache__").exists())
        self.assertTrue((self.wt / ".claude/settings.json").exists())  # main has none


class TaskAndScratchTests(unittest.TestCase):
    """ARC-DEV-5128: synthetic folders in a temporary directory only."""

    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.base = Path(self.temp.name).resolve()
        self.main = self.base / "main"
        self.main.mkdir()
        git(self.main, "init", "-q", "-b", "main")
        put(self.main / ".gitignore", "local/\n")
        put(self.main / "a.txt")
        git(self.main, "add", "-A")
        git(self.main, "commit", "-q", "-m", "init")
        self.ws = self.base / "workspaces" / "main"  # Orca layout <workspaces>/<repo>/<workspace>
        self.ws.mkdir(parents=True)
        self.wt = self.ws / "wt"
        git(self.main, "worktree", "add", "-q", "-b", "task", str(self.wt))
        self.work = self.main / "local/steamwoven-ui/work"
        self.archive = self.main / "local/steamwoven-ui/archive"

    def tearDown(self):
        self.temp.cleanup()

    def task(self, name="ARC-UI-7001", apply=False, strict=False, held=None):
        return self.run_task(name, apply, strict, set() if held is None else held)

    def run_task(self, name, apply, strict, held):
        issues = {number: Issue(False, time.time() - 60, "2026-12-20") for number in (2486, 6651, 7001, 7002, 7003)}
        world = World(issues, {}, (), lambda needles: "", lambda: held)
        code, lines = task_cleanup.tidy_task(self.wt, name, apply, strict, world=world, packs=self.base / "packs", backups=self.base / "pack-backups", rules=Rules((), (), ()))
        return code, [line.strip() for line in lines]

    def test_task_dry_run_then_apply(self):
        put(self.work / "ARC-UI-7001/log.txt", "x" * 1000)
        code, lines = self.task()
        self.assertEqual(code, 0)
        self.assertIn("delete local/steamwoven-ui/work/ARC-UI-7001/", lines[0])
        self.assertTrue((self.work / "ARC-UI-7001").exists())
        code, lines = self.task(apply=True)
        self.assertIn("removed 1 files", lines[-1])
        self.assertFalse((self.work / "ARC-UI-7001").exists())

    def test_task_missing_is_fine(self):
        self.assertEqual((0, True), (self.task("ARC-UI-7002")[0], "nothing to remove" in self.task("ARC-UI-7002")[1][0]))

    def test_task_refuses_backup_folders(self):
        for name in ["backup-x", "Backup", "masters/backup-1"]:
            put(self.work / "ARC-UI-7001" / name / "a.png")
            put(self.shared / "a.png")
            put(self.archive / "ARC-UI-7001/a.png")
            code, lines = self.task(strict=True, apply=True)
            self.assertEqual(code, 1, name)
            self.assertIn(f"holds {name}/ (a backup is never deleted)", "\n".join(lines))
            self.assertTrue((self.work / "ARC-UI-7001" / name / "a.png").exists())
            shutil_rm(self.work / "ARC-UI-7001")

    def test_task_refuses_a_loose_backup_file(self):
        put(self.work / "ARC-UI-7001/backup-kit.zip")
        self.refused("holds backup-kit.zip (a backup is never deleted)")

    def test_task_refuses_protected_data(self):  # ARC-DEV-6941
        put(self.archive / "ARC-UI-7001/a.png")
        for name, said in {"other-service": "holds other-service/", "a/b/Other-Service": "holds a/b/Other-Service/"}.items():
            put(self.work / "ARC-UI-7001" / name / "a.png")
            self.assertEqual((0, True), (self.task()[0], self.task()[1][0].startswith("REFUSED local/steamwoven-ui/work/ARC-UI-7001/")))
            self.refused(said + ", which is protected (")
            shutil_rm(self.work / "ARC-UI-7001")
        holder, whole = "ARC-UI-" + "2486", "ARC-UI-" + "6651"  # a quoted task code in a tracked file would hold local-sweep back from its folders
        put(self.work / holder / "Icons/a.txt")
        put(self.work / whole / "a.txt")
        for task, said in {holder: "holds Icons/, which is protected (", whole: " MB): is protected ("}.items():
            code, lines = self.task(task, apply=True, strict=True)
            self.assertEqual(1, code, lines)
            self.assertIn(said, "\n".join(lines))
            self.assertTrue(any((self.work / task).rglob("a.txt")))

    def test_task_names_protected_data_beside_another_refusal(self):
        put(self.work / "ARC-UI-7001/backup-1/a.txt")
        put(self.work / "ARC-UI-7001/other-service/a.txt")
        self.refused("holds other-service/, which is protected (", "holds backup-1/ (a backup is never deleted)")

    def test_task_looks_for_protected_data_again_before_the_removal(self):
        put(self.work / "ARC-UI-7001/log.txt")
        size_of = tidy.size_of

        def late(path):
            put(self.work / "ARC-UI-7001/other-service/a.txt")
            return size_of(path)
        with mock.patch.object(tidy, "size_of", late):
            self.assertEqual(1, self.task(apply=True, strict=True)[0])
        self.assertTrue((self.work / "ARC-UI-7001/other-service/a.txt").is_file())

    def test_task_refuses_without_the_list(self):
        put(self.work / "ARC-UI-7001/log.txt")
        with mock.patch.object(protected_data, "LIST_PATH", self.base / "none.json"), self.assertRaises(protected_data.ProtectedDataError):
            self.task(apply=True)
        self.assertTrue((self.work / "ARC-UI-7001/log.txt").is_file())

    # candidate sets (ARC-DEV-5388) -----------------------------------------------------------------------------------
    @property
    def shared(self):
        return self.main / "local/steamwoven-ui/masters"

    def candidate(self, masters, folder="masters", baked="baked"):
        """work/ARC-UI-7001 with the candidate masters {name: content} and a baked set of them, and an archived composite."""
        for name, text in masters.items():
            put(self.work / "ARC-UI-7001" / folder / name, text)
        if baked:
            parts = []
            for name, text in masters.items():
                put(self.work / "ARC-UI-7001" / baked / "x1-2" / name, "half " + text)
                parts.append({"id": name[:-4], "master": {"sha256": sha(text)}, "sha256": sha("half " + text)})
            put(self.work / "ARC-UI-7001" / baked / "x1-2/manifest.json", json.dumps({"schema": 1, "parts": parts}))
        put(self.archive / "ARC-UI-7001/composite/look.png", "look")

    def row(self, text, status, file, task="ARC-UI-7001", location="archive", **fields):
        put(self.archive / task / file, text)
        with (self.archive / "registry.jsonl").open("a") as out:
            out.write(json.dumps({"task": task, "file": file, "location": location, "status": status, "sha256": sha(text), **fields}) + "\n")

    def refused(self, *texts):
        code, lines = self.task(apply=True, strict=True)
        self.assertEqual(code, 1)
        for text in texts:
            self.assertIn(text, "\n".join(lines))
        self.assertTrue((self.work / "ARC-UI-7001").exists())
        return lines

    def test_candidate_set_goes_when_shared_holds_every_picture(self):
        self.candidate({"plate.a.png": "A", "plate.b.png": "B"})
        put(self.work / "ARC-UI-7001/masters/steps/x1-3/plate.a.png", "A3")
        put(self.work / "ARC-UI-7001/masters/steps/x1-3/plate.a.json", "{}")
        put(self.shared / "plate.a.png", "A")
        put(self.shared / "renamed.png", "B")  # the content counts, not the name
        put(self.shared / "steps/x1-3/plate.a.png", "A3")
        put(self.shared / "steps/x2-3/plate.a.json", "{}")  # the records of one part are alike in every step
        self.refused("masters/steps/x1-3/plate.a.json, the record")
        put(self.shared / "steps/x1-3/plate.a.json", "{}")
        code, lines = self.task(strict=True)
        self.assertEqual(code, 0, lines)
        self.assertIn("candidate set baked/", "\n".join(lines))
        self.assertIn("candidate set masters/", "\n".join(lines))
        self.assertTrue((self.work / "ARC-UI-7001/masters").exists())
        self.assertEqual(self.task(apply=True, strict=True)[0], 0)
        self.assertFalse((self.work / "ARC-UI-7001").exists())
        self.assertTrue((self.shared / "plate.a.png").exists())

    def test_one_missing_accepted_master_stops_everything(self):
        self.candidate({"plate.a.png": "A", "plate.b.png": "B"})
        put(self.shared / "plate.a.png", "A")
        lines = self.refused("masters/plate.b.png is not in")
        self.assertEqual(sum(line.startswith("REFUSED") for line in lines), 2)  # the picture and the pointer to the playbook; its baked picture does not repeat it
        self.assertTrue((self.work / "ARC-UI-7001/masters/plate.a.png").exists())
        self.assertTrue((self.work / "ARC-UI-7001/baked/x1-2/plate.a.png").exists())

    def test_same_name_with_other_content_stops(self):
        self.candidate({"plate.a.png": "A"})
        put(self.shared / "plate.a.png", "older")
        self.refused("masters/plate.a.png differs from")

    def test_baked_alone_is_judged_by_its_master(self):
        self.candidate({"plate.a.png": "A"})
        shutil_rm(self.work / "ARC-UI-7001/masters")
        self.refused("the master of baked/x1-2/plate.a.png is not in")
        put(self.shared / "plate.a.png", "A")
        self.assertEqual(self.task(apply=True, strict=True)[0], 0)

    def test_baked_step_picture_must_be_shared(self):
        self.candidate({"plate.a.png": "A"})
        put(self.shared / "plate.a.png", "A")
        manifest = self.work / "ARC-UI-7001/baked/x1-2/manifest.json"
        data = json.loads(manifest.read_text())
        data["parts"][0]["step_picture_sha256"] = sha("half A")
        manifest.write_text(json.dumps(data))
        self.refused("the step picture of baked/x1-2/plate.a.png is not in")
        put(self.shared / "steps/x1-2/plate.a.png", "half A")
        self.assertEqual(self.task(strict=True)[0], 0)

    def test_archived_rejected_picture_does_not_stop(self):
        self.candidate({"plate.a.png": "A", "plate.b.png": "B"})
        put(self.shared / "plate.a.png", "A")
        self.row("B", "rejected", "master/plate.b.png")
        code, lines = self.task(strict=True)
        self.assertEqual(code, 0)
        self.assertIn("masters/plate.b.png goes: the task's archive holds it as rejected", lines)
        self.row("B", "final", "final/plate.b.png")  # accepted after all
        self.refused("masters/plate.b.png is accepted (final) in the task's archive and not in the shared")

    def test_accepted_picture_a_later_task_replaced_goes(self):  # ARC-UI-6090
        by = {"task": "ARC-UI-7002", "part": "plate.a"}
        registry = self.archive / "registry.jsonl"
        self.candidate({"plate.a.png": "A"})
        put(self.shared / "plate.a.png", "A2")
        self.row("A", "final", "master/plate.a.png", replaced_by=by)
        self.refused("noted as replaced by ARC-UI-7002, whose archive holds no accepted picture of plate.a")  # an unknown task
        for text, status, file in (("A2", "rejected", "master/plate.a.png"), ("A2", "final", "master/plate.ab.png"), ("A", "final", "final/plate.a.png")):
            before = registry.read_text()
            self.row(text, status, file, task="ARC-UI-7002")  # not accepted, another part, the same picture
            self.refused("whose archive holds no accepted picture of plate.a")
            registry.write_text(before)
        self.row("A2", "final", "final/plate.a-B.png", task="ARC-UI-7002")
        put(self.archive / "ARC-UI-7002/final/plate.a-B.png", "other")  # another hash
        self.refused("whose archive holds no accepted picture of plate.a")
        put(self.archive / "ARC-UI-7002/final/plate.a-B.png", "A2")
        self.assertIn("masters/plate.a.png goes: the task's archive holds it as accepted, and ARC-UI-7002 replaced it", self.task(strict=True)[1])
        (self.archive / "ARC-UI-7001/master/plate.a.png").unlink()
        self.refused("no file of its archive holds it as final")
        put(self.archive / "ARC-UI-7001/master/plate.a.png", "A")
        self.assertEqual(self.task(apply=True, strict=True)[0], 0)
        self.assertTrue((self.archive / "ARC-UI-7001/master/plate.a.png").exists())

    def test_a_comparison_sheet_replaces_nothing(self):
        self.candidate({"plate.a.png": "A"})
        self.row("A", "final", "master/plate.a.png", replaced_by={"task": "ARC-UI-7002", "part": "plate.a"})
        self.row("sheet", "final", "final/plate.a-before-after.png", task="ARC-UI-7002", kind="composite")
        self.refused("holds no accepted picture of plate.a")

    def test_an_accepted_pipeline_row_of_the_task_stops(self):
        self.candidate({"plate.a.png": "A"})
        with (self.archive / "registry.jsonl").open("a") as out:
            out.write(json.dumps({"task": "ARC-UI-7001", "file": "outbox/x.png", "location": "pipeline", "status": "final", "sha256": sha("A")}) + "\n")
        self.row("A", "rejected", "master/old-plate.a.png", task="T3")
        self.refused("is accepted (final) by the task")
        self.row("A", "rejected", "master/plate.a.png")
        self.refused("is accepted (final) by the task")

    def test_a_task_does_not_replace_its_own_accepted_picture(self):
        self.candidate({"plate.a.png": "A"})
        self.row("A", "final", "master/plate.a.png", replaced_by={"task": "ARC-UI-7001", "part": "plate.a"})
        self.row("A2", "final", "master/plate.a-2.png")
        self.refused("noted as replaced by ARC-UI-7001")

    def test_an_accepted_item_master_goes(self):  # ARC-UI-6297: the HD pack takes it from the archive, the shared masters/ never hold it
        self.candidate({"inventory-2701-p1.png": "A"})
        put(self.work / "ARC-UI-7001/masters/metrics.json", "{}")  # the numbers item_batch.py writes beside its masters
        self.refused("masters/inventory-2701-p1.png is not in")
        self.row("A", "intermediate", "master/inventory-2701-p1.png")
        self.refused("masters/inventory-2701-p1.png is not in")
        self.row("A", "final", "final/b-inventory-2701-p1.png", kind="master")
        (self.archive / "ARC-UI-7001/final/b-inventory-2701-p1.png").write_text("B")  # the archive's file changed since
        self.refused("no file of its archive holds it as final")
        (self.archive / "ARC-UI-7001/final/b-inventory-2701-p1.png").write_text("A")
        self.assertEqual(self.task(apply=True, strict=True)[0], 0)
        self.assertTrue((self.archive / "ARC-UI-7001/final/b-inventory-2701-p1.png").exists())

    def test_an_accepted_item_master_with_a_free_name_goes(self):  # ARC-DEV-6644
        names = ("paper-161-bands.png", "inventory-120-dark-ring.png", "codex-paper-142.png")
        for name in names:
            with self.subTest(name):
                registry = self.archive / "registry.jsonl"
                registry.unlink(missing_ok=True)
                self.candidate({"paper-161.png": "A"})
                self.refused("masters/paper-161.png is not in")  # in no archive
                self.row("A", "intermediate", f"master/{name}", kind="master")
                self.refused("masters/paper-161.png is not in")
                self.row("other", "final", f"final/{name}", kind="master")  # the name alone proves nothing
                self.refused("masters/paper-161.png is not in")
                self.row("A", "final", f"final/{name}", kind="master")
                put(self.archive / "ARC-UI-7001/final" / name, "changed")
                self.refused("no file of its archive holds it as final")
                put(self.archive / "ARC-UI-7001/final" / name, "A")
                code, lines = self.task(apply=True, strict=True)
                self.assertEqual(code, 0, lines)
                self.assertIn(f"under the free name {name}", "\n".join(lines))
                self.assertFalse((self.work / "ARC-UI-7001").exists())
                self.assertEqual((self.archive / "ARC-UI-7001/final" / name).read_text(), "A")

    def test_a_kit_part_is_not_taken_for_an_item_picture(self):  # ARC-DEV-6644: its place is the shared masters/
        self.candidate({"plate.a.png": "A"})
        self.row("A", "final", "final/plate.paper-3-a.png", kind="master")
        self.refused("and not in the shared masters/")
        ids = json.loads((Path(tidy.__file__).parents[1] / "steamwoven_ui/kit.json").read_text())["parts"]
        self.assertTrue(ids)
        self.assertEqual([part["id"] for part in ids if tidy.ITEM_FREE_NAME.match(part["id"] + ".png")], [])

    def test_copy_of_another_tasks_picture_goes(self):  # ARC-UI-6090: an old copy of a shared master in the task's sets
        self.candidate({"plate.a.png": "A", "plate.b.png": "B"})
        self.row("A", "final", "final/plate.a.png", task="T3")
        self.row("B", "intermediate", "master/plate.b.png", task="T3")
        lines = self.refused("masters/plate.b.png is not in")
        self.assertNotIn("plate.a.png", "\n".join(lines))
        self.row("B", "rejected", "master/old-plate.b.png", task="T4")
        put(self.archive / "T4/master/old-plate.b.png", "changed")
        self.refused("masters/plate.b.png is not in")
        put(self.archive / "T4/master/old-plate.b.png", "B")
        lines = self.task(strict=True)[1]
        self.assertIn("masters/plate.a.png goes: a copy of a picture of T3, whose archive holds it as final", lines)
        self.assertIn("masters/plate.b.png goes: a copy of a picture of T4, whose archive holds it as rejected", lines)
        self.row("B", "intermediate", "master/plate.b.png")  # archived by this task itself: it may be a forgotten result
        self.refused("masters/plate.b.png is not in")
        self.row("A", "final", "master/plate.a.png")  # the task's own accepted picture is never a mere copy
        self.refused("masters/plate.a.png is accepted (final) in the task's archive")

    def test_playbook_step_with_the_archive_tool(self):
        """The rows image_archive.py really writes: the accepted master placed and registered, the rejected one archived."""
        self.candidate({"plate.a.png": "A", "plate.b.png": "B"})
        self.refused("masters/plate.a.png is not in", "masters/plate.b.png is not in")
        put(self.shared / "plate.a.png", "A")
        task = "ARC-UI-7003"
        (self.work / "ARC-UI-7001").rename(self.work / task)
        mine = self.work / task / "masters"
        with image_archive.writing(self.archive) as registry:
            image_archive.register_pipeline(registry, task, [self.shared / "plate.a.png"], status="final")
            image_archive.add_file(registry, task, mine / "plate.b.png", kind="master", status="rejected")
        code, lines = self.task(task, apply=True, strict=True)
        self.assertEqual(code, 0, lines)
        self.assertFalse((self.work / task).exists())

    def test_old_copy_of_a_replaced_master_needs_an_archive_row(self):
        self.candidate({"plate.c.png": "old"})
        put(self.shared / "plate.c.png", "new")
        put(self.main / "local/steamwoven-ui/backup-pre-ARC-UI-7002/masters/plate.c.png", "old")  # shared once; it may be accepted again
        self.refused("masters/plate.c.png differs from")
        self.row("old", "rejected", "master/plate.c.png")
        self.assertEqual(self.task(apply=True, strict=True)[0], 0)

    def test_archive_rows_that_prove_nothing(self):
        self.candidate({"plate.b.png": "B"})
        self.row("B", "unknown", "master/u.png")
        self.row("B", "rejected", "master/other.png", task="ARC-UI-7002")
        self.row("B", "rejected", "masters/plate.b.png", location="pipeline")
        self.row("B", "intermediate", "master/plate.b.png")  # what the merge step gives a forgotten accepted master too
        self.row("B", "rejected", "master/changed.png")
        put(self.archive / "ARC-UI-7001/master/changed.png", "rewritten")
        self.refused("masters/plate.b.png is not in")

    def test_unrecognised_files_in_a_set_stop(self):
        for rel in ["masters/notes.txt", "masters/plate.a.json", "baked/x1-2/extra.png", "baked/loose.png", "baked/x1-3/manifest.json"]:
            self.candidate({"plate.a.png": "A"})
            put(self.shared / "plate.a.png", "A")
            put(self.work / "ARC-UI-7001" / rel, "A")
            self.refused(f"{rel} is not a picture")
            shutil_rm(self.work / "ARC-UI-7001")

    def test_changed_baked_picture_and_symlinks_stop(self):
        self.candidate({"plate.a.png": "A"})
        put(self.shared / "plate.a.png", "A")
        put(self.work / "ARC-UI-7001/baked/x1-2/plate.a.png", "edited")
        self.refused("baked/x1-2/plate.a.png is not a picture")
        shutil_rm(self.work / "ARC-UI-7001/baked")
        (self.work / "ARC-UI-7001/baked").symlink_to(self.shared)
        (self.work / "ARC-UI-7001/masters/link.png").symlink_to(self.shared / "plate.a.png")
        (self.work / "ARC-UI-7001/masters/dir").symlink_to(self.shared)
        self.refused("baked is a symlink", "masters/link.png is not a plain file", "masters/dir is a symlink")

    def test_shared_masters_linked_to_the_candidates_prove_nothing(self):
        self.candidate({"plate.a.png": "A"})
        self.shared.symlink_to(self.work / "ARC-UI-7001/masters")
        self.refused("masters/plate.a.png is not in")
        self.shared.unlink()
        self.shared.mkdir()
        (self.shared / "plate.a.png").symlink_to(self.work / "ARC-UI-7001/masters/plate.a.png")
        self.refused("masters/plate.a.png is not in")

    def test_nested_and_suffixed_sets_are_judged(self):
        self.candidate({"plate.a.png": "A"}, folder="v2/Masters-final", baked="v2/baked-b")
        self.refused("v2/Masters-final/plate.a.png is not in")
        put(self.shared / "plate.a.png", "A")
        self.assertEqual(self.task(apply=True, strict=True)[0], 0)

    def test_many_missing_pictures_are_counted(self):
        self.candidate({f"p{i:02}.png": f"P{i}" for i in range(25)})
        self.assertIn("and 5 more", "\n".join(self.refused()))

    def test_task_refuses_images_without_archive(self):
        put(self.work / "ARC-UI-7001/cap1/a.png")
        code, lines = self.task(strict=True)
        self.assertEqual(code, 1)
        self.assertIn("archive", lines[0])
        self.assertEqual(self.task()[0], 0)  # without --strict only reported
        self.task(apply=True)
        self.assertTrue((self.work / "ARC-UI-7001/cap1/a.png").exists())
        put(self.archive / "ARC-UI-7001/a.png")
        self.assertEqual(self.task(strict=True)[0], 0)
        self.task(apply=True)
        self.assertFalse((self.work / "ARC-UI-7001").exists())

    def test_task_without_images_needs_no_archive(self):
        put(self.work / "ARC-UI-7001/log.txt")
        self.task(apply=True)
        self.assertFalse((self.work / "ARC-UI-7001").exists())

    def test_task_refuses_open_file(self):
        put(self.work / "ARC-UI-7001/log.txt")
        held = {str(self.work / "ARC-UI-7001/log.txt")}
        code, lines = self.task(strict=True, held=held)
        self.assertEqual(code, 1)
        self.assertIn("open", lines[0])
        self.task(apply=True, held=held)
        self.assertTrue((self.work / "ARC-UI-7001").exists())

    def test_task_refuses_when_lsof_unknown(self):
        put(self.work / "ARC-UI-7001/log.txt")
        with self.assertRaisesRegex(tidy.TidyError, "lsof"):
            self.run_task("ARC-UI-7001", True, True, None)
        self.assertTrue((self.work / "ARC-UI-7001").exists())

    def test_task_refuses_bad_name_and_symlink(self):
        self.assertEqual(self.task("../x")[0], 2)
        put(self.base / "elsewhere/f.txt")
        self.work.mkdir(parents=True)
        (self.work / "ARC-UI-7001").symlink_to(self.base / "elsewhere")
        self.task(apply=True)
        self.assertTrue((self.base / "elsewhere/f.txt").exists())

    def test_task_refuses_symlinked_work_parent(self):
        elsewhere = self.base / "elsewhere"
        put(elsewhere / "ARC-UI-7001/f.txt")
        (self.main / "local/steamwoven-ui").mkdir(parents=True)
        (self.main / "local/steamwoven-ui/work").symlink_to(elsewhere)
        code, lines = self.task(apply=True, strict=True)
        self.assertEqual(code, 1)
        self.assertTrue((elsewhere / "ARC-UI-7001/f.txt").exists())

    def test_task_refuses_archive_symlinked_back_to_work(self):
        put(self.work / "ARC-UI-7001/cap/a.png")
        self.archive.mkdir(parents=True)
        (self.archive / "ARC-UI-7001").symlink_to(self.work / "ARC-UI-7001")
        self.assertEqual(self.task(apply=True, strict=True)[0], 1)
        self.assertTrue((self.work / "ARC-UI-7001/cap/a.png").exists())

    def test_task_refuses_archive_without_any_image(self):
        put(self.work / "ARC-UI-7001/cap/a.png")
        put(self.archive / "ARC-UI-7001/notes.txt")
        self.assertEqual(self.task(apply=True, strict=True)[0], 1)
        self.assertTrue((self.work / "ARC-UI-7001/cap/a.png").exists())

    def test_lsof_failure_gives_none(self):
        from unittest import mock
        failed = subprocess.CompletedProcess([], 2, stdout="n/x\n", stderr="")
        with mock.patch("subprocess.run", return_value=failed):
            self.assertIsNone(tidy.open_paths())

    def test_scratch_skips_folder_not_named_after_a_path(self):
        shots = self.make("shots")
        self.scratch(apply=True)
        self.assertTrue(shots.exists())

    # scratch -------------------------------------------------------------------------------------------------------
    def scratch(self, apply=False, held=None, now=None):
        root = self.base / "claude-501"
        return tidy.tidy_scratch(self.wt, apply, root, now, set() if held is None else held)

    def make(self, name, age_hours=48):
        f = self.base / "claude-501" / name / "s/scratchpad/f.txt"
        put(f, "x" * 100)
        import os, time
        stamp = time.time() - age_hours * 3600
        os.utime(f, (stamp, stamp))
        return f.parents[2]

    def test_scratch_name_rule(self):
        self.assertEqual(tidy.scratch_name("/a/b c.d"), "-a-b-c-d")
        self.assertEqual(tidy.scratch_name("/\u0420\u0430"), "-" * 3)
        self.assertEqual(tidy.scratch_name("/\U0001F600"), "-" * 3)

    def test_scratch_removes_orphan_keeps_live_and_session(self):
        orphan = self.make(tidy.scratch_name(str(self.ws / "removed-worktree")))
        live = self.make(tidy.scratch_name(str(self.wt)))
        sub = self.make(tidy.scratch_name(str(self.wt)) + "-tools-local-dev")
        main = self.make(tidy.scratch_name(str(self.main)))
        code, lines = self.scratch()
        self.assertEqual(code, 0)
        self.assertTrue(orphan.exists())
        self.assertIn("would remove 1 folders", lines[-1])
        self.scratch(apply=True)
        self.assertFalse(orphan.exists())
        for kept in (live, sub, main):
            self.assertTrue(kept.exists())

    def test_scratch_non_ascii_workspace_matches(self):
        ws = self.ws / "\u0420\u0430\u0437\u0431\u043e\u0440-\u0431\u0430\u0433"
        ws.mkdir()
        mine = self.make(tidy.scratch_name(str(ws)))
        gone = self.make(tidy.scratch_name(str(self.ws / "\u0423\u0434\u0430\u043b\u0451\u043d")))
        self.scratch(apply=True)
        self.assertTrue(mine.exists())
        self.assertFalse(gone.exists())

    def test_scratch_offers_only_this_repository(self):
        ws, wt = self.ws, self.wt
        mine = self.make(tidy.scratch_name(str(ws / "removed-ws")))
        mine_sub = self.make(tidy.scratch_name(str(ws / "removed-ws" / "tools")))
        other_project = self.make(tidy.scratch_name(str(ws.parent / "BookSplice" / "old-ws")))
        orca_own = self.make(tidy.scratch_name("/Users/x/Library/Application Support/orca/rate-limit-pty-cwd"))
        nested = self.make(tidy.scratch_name("/private/tmp/claude-501/" + str(ws.parent / "BookSplice" / "scratchpad")))
        (ws.parent / "main-lab").mkdir()  # an existing neighbour project: its workspaces are not ours
        lab = self.make(tidy.scratch_name(str(ws.parent / "main-lab" / "ws1")))
        sibling_prefix = self.make(tidy.scratch_name(str(ws)) + "x-other")  # same characters, no dash after the root
        code, lines = tidy.tidy_scratch(wt, True, self.base / "claude-501", None, set())
        self.assertEqual(code, 0)
        self.assertFalse(mine.exists())
        self.assertFalse(mine_sub.exists())
        for kept in (other_project, orca_own, nested, sibling_prefix, lab):
            self.assertTrue(kept.exists(), kept.name)
        text = "\n".join(lines)
        for kept in (other_project, orca_own, nested, sibling_prefix, lab):
            self.assertIn(f"skipped {kept.name} (not a workspace or worktree path of this repository)", text)
        self.assertIn("removed 2 folders", lines[-1])

    def test_scratch_skips_recent_and_open(self):
        recent = self.make(tidy.scratch_name(str(self.ws / "recent-gone")), age_hours=1)
        opened = self.make(tidy.scratch_name(str(self.ws / "open-gone")))
        code, lines = self.scratch(apply=True, held={str(opened / "s/scratchpad/f.txt")})
        self.assertTrue(recent.exists())
        self.assertTrue(opened.exists())
        text = "\n".join(lines)
        self.assertIn("24 hours", text)
        self.assertIn("is open", text)
        self.assertIn("removed 0 folders", lines[-1])

    def test_scratch_refuses_without_lsof_and_bad_root(self):
        orphan = self.make(tidy.scratch_name(str(self.ws / "removed-worktree")))
        code, _ = tidy.tidy_scratch(self.wt, True, self.base / "claude-501", None, None)
        self.assertEqual(code, 1)
        self.assertTrue(orphan.exists())
        self.assertEqual(tidy.tidy_scratch(self.wt, True, self.base / "other", None, set())[0], 2)

    def test_scratch_ignores_loose_files_and_symlinks(self):
        put(self.base / "claude-501/loose.txt")
        target = self.base / "outside"
        put(target / "f.txt")
        (self.base / "claude-501/-link").symlink_to(target)
        self.scratch(apply=True)
        self.assertTrue((target / "f.txt").exists())
        self.assertTrue((self.base / "claude-501/loose.txt").exists())


def sha(text):
    return hashlib.sha256(text.encode()).hexdigest()


def shutil_rm(path):
    import shutil
    shutil.rmtree(path)


if __name__ == "__main__":
    unittest.main()
