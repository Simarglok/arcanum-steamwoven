"""ARC-DEV-5899: `./arcanum il-compare` (tools/local_dev/il_compare.py): which commits, what is built, what is said. The comparison has tests of its own."""
from __future__ import annotations

import argparse
from pathlib import Path
import subprocess
import tempfile
import unittest
import xml.etree.ElementTree as ElementTree

from tools.local_dev import il_compare

VERSION = '{"sdk": {"version": "%s"}}'
CLASS = "public partial class Panel : Node\n{\n" + "".join(f"    public int M{n}() => {n};\n" for n in range(20)) + "}\n"


class IlCompareTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.git("init", "-q", "-b", "main")
        self.main = self.commit({"global.json": VERSION % "10.0.405", "src/Arcanum.Godot/Panel.cs": CLASS, "src/Arcanum.World/Rule.cs": CLASS.replace("Panel", "Rule")})
        self.git("update-ref", "refs/remotes/origin/main", self.main)
        self.said: list[str] = []
        self.runs: list[dict] = []

    def git(self, *arguments: str) -> str:
        identity = ("-c", "user.name=test", "-c", "user.email=test@example.invalid")
        return subprocess.run(["git", "-C", str(self.root), *identity, *arguments], check=True, capture_output=True, text=True).stdout.strip()

    def commit(self, files: dict[str, str]) -> str:
        for name, text in files.items():
            (self.root / name).parent.mkdir(parents=True, exist_ok=True)
            (self.root / name).write_text(text)
        self.git("add", "-A")
        self.git("commit", "-q", "-m", "change")
        return self.git("rev-parse", "HEAD")

    def move(self) -> str:
        for folder in ("src/Arcanum.Godot", "src/Arcanum.World"):
            (self.root / folder / "Ui").mkdir()
            name = "Panel.cs" if folder.endswith("Godot") else "Rule.cs"
            self.git("mv", f"{folder}/{name}", f"{folder}/Ui/{name}")
        return self.commit({})

    def compare(self, *arguments: str, code: int = 0, report: str | None = "same A: 1 methods\nil-compare PASS: 1 methods\n") -> int:
        parser = argparse.ArgumentParser()
        il_compare.configure(parser)

        def runner(kind: str, command: list[str], **options) -> int:
            work = Path(command[5])
            self.runs.append({"kind": kind, "command": command, "work": work, "scripts": (work / "scripts.tsv").read_text(), "project": (work / "both.proj").read_text(),
                              "files": {side: sorted(p.relative_to(work / side).as_posix() for p in (work / side).rglob("*.cs")) for side in ("base", "head")}})
            options["log_sink"](Path("/logs/run-1.log"))
            if report is not None:
                (work / "report.txt").write_text(report)
            return code

        return il_compare.compare(parser.parse_args(arguments), self.root, runner, self.said.append)

    def test_a_branch_is_compared_with_its_merge_base_from_git_alone(self) -> None:
        self.git("checkout", "-q", "-b", "task")
        self.move()
        self.git("checkout", "-q", "main")
        self.git("update-ref", "refs/remotes/origin/main", self.commit({"later.txt": "main went on"}))
        self.git("checkout", "-q", "task")
        (self.root / "src/Arcanum.World/Ui/Rule.cs").write_text("an edit without a commit")
        self.assertEqual(0, self.compare())
        run = self.runs[0]
        self.assertEqual("dotnet", run["kind"])
        self.assertEqual(["src/Arcanum.Godot/Panel.cs", "src/Arcanum.World/Rule.cs"], run["files"]["base"])
        self.assertEqual(["src/Arcanum.Godot/Ui/Panel.cs", "src/Arcanum.World/Ui/Rule.cs"], run["files"]["head"])
        self.assertEqual("res://Panel.cs\tres://Ui/Panel.cs\n", run["scripts"], "only Godot scripts have a path in the code")
        self.assertIn(f"il-compare base {self.main[:10]}", "\n".join(self.said))
        self.assertIn("uncommitted changes", self.said[0])
        self.assertFalse(run["work"].exists(), "the work folder is removed")

    def test_both_sides_are_built_alike_with_their_folder_mapped_away(self) -> None:
        self.compare("--base", "HEAD", "--configuration", "ExportRelease")
        project = ElementTree.fromstring(self.runs[0]["project"])
        work = self.runs[0]["work"]
        self.assertEqual([(str(work / side / il_compare.PROJECT), f"PathMap={work / side}=/_/") for side in ("base", "head")],
                         [(side.get("Include"), side.get("AdditionalProperties")) for side in project.iter("Side")])
        self.assertIn("Configuration=ExportRelease;", self.runs[0]["project"])
        command = self.runs[0]["command"]
        self.assertIn("Arcanum.TerrainViewer.Tools", command[command.index("--require") + 1])

    def test_a_branch_without_a_commit_and_two_sdks_are_refused(self) -> None:
        with self.assertRaisesRegex(ValueError, "no commit of its own"):
            self.compare()
        self.commit({"global.json": VERSION % "10.0.500"})
        with self.assertRaisesRegex(ValueError, "different SDKs"):
            self.compare()
        self.assertEqual([], self.runs)

    def test_differences_are_shown_without_the_tolerated_lines(self) -> None:
        many = "".join(f"  changed: M{n}\n" for n in range(il_compare.SHOWN_LINES + 5))
        self.assertEqual(1, self.compare("--base", "HEAD", code=1, report=f"DIFFERENT A: 65\n{many}  tolerated, order: X\nil-compare FAIL: 65 differences\n"))
        self.assertIn("  changed: M0", self.said)
        self.assertIn("... 6 more lines", self.said)
        self.assertNotIn("  tolerated, order: X", self.said)
        self.assertEqual("il-compare FAIL: 65 differences; the whole report: /logs/run-1.log", self.said[-1])

    def test_a_pass_names_what_it_tolerated(self) -> None:
        self.assertEqual(0, self.compare("--base", "HEAD", report="same A: 1\n  pins: 7 steps: equal\n  tolerated, order: X\nil-compare PASS: 1 tolerated\n"))
        self.assertIn("  tolerated, order: X", self.said)
        self.assertIn("  pins: 7 steps: equal", self.said)

    def test_the_order_of_the_client_is_pinned_in_every_run(self) -> None:
        self.compare("--base", "HEAD")
        command = self.runs[0]["command"]
        order, resets = (command[command.index(option) + 1].split(",") for option in ("--order", "--resets"))
        self.assertEqual({"ProcessViewerFrame", "AdvanceWorldGrid", "_Ready", "_ExitTree", "ClearReadyMetrics", "StopAreaTransitions", "ReplaceAreaSession"}, {name.split(".")[-1] for name in order})
        self.assertLess(set(resets), set(order))
        self.assertNotIn("--move-map", command)

    def test_a_move_map_is_handed_on_and_shows_what_moved(self) -> None:
        moves = self.root / "moves.tsv"
        with self.assertRaisesRegex(ValueError, "no move map"):
            self.compare("--base", "HEAD", "--move-map", str(moves))
        self.assertEqual([], self.runs, "nothing is built for a map that is not there")
        moves.write_text("member\tA.Old.F\tA.New.F\n")
        self.assertEqual(1, self.compare("--base", "HEAD", "--move-map", str(moves), code=1, report="DIFFERENT A: 1\n  only in head: A.New._core\n  tolerated, moved from A.Old to A.New: 1 members\nil-compare FAIL: 1\n"))
        self.assertEqual(str(moves.resolve()), self.runs[0]["command"][-1])
        self.assertIn("  only in head: A.New._core", self.said)
        self.assertIn("  tolerated, moved from A.Old to A.New: 1 members", self.said)

    def test_no_verdict_is_never_a_pass(self) -> None:
        for code, report in ((2, None), (1, None), (0, None), (0, "same A: 1\n"), (1, "same A: 1\nil-compare PASS: 1\n"), (0, "il-compare FAIL: 1\n"), (124, "")):
            with self.subTest(code=code, report=report):
                self.assertEqual(code if code > 1 else 2, self.compare("--base", "HEAD", code=code, report=report))
                self.assertIn("NOT COMPARED", self.said[-1])

    def test_a_map_of_your_own_adds_to_the_renames(self) -> None:
        self.move()
        own = self.root / "own.tsv"
        own.write_text("res://Old.cs\tres://New.cs\n")
        self.compare("--script-map", str(own))
        self.assertEqual("res://Old.cs\tres://New.cs\nres://Panel.cs\tres://Ui/Panel.cs\n", self.runs[0]["scripts"])


if __name__ == "__main__":
    unittest.main()
