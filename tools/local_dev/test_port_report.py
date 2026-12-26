"""ARC-DEV-5900: `./arcanum port-report` (tools/local_dev/port_report.py): what is built and said, and that the tracked list fits the source."""
from __future__ import annotations

import argparse
from pathlib import Path
import subprocess
import tempfile
import unittest

from tools.local_dev import port_report


class PortReportTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        (self.root / "tools/il-compare").mkdir(parents=True)
        (self.root / port_report.PLAN).write_text("shared\tA.Core\n")
        (self.root / "global.json").write_text('{"sdk": {"version": "10.0.405"}}')
        for command in (("init", "-q"), ("add", "-A"), ("-c", "user.name=t", "-c", "user.email=t@example.invalid", "commit", "-q", "-m", "one")):
            subprocess.run(["git", "-C", str(self.root), *command], check=True)
        self.said: list[str] = []
        self.commands: list[list[str]] = []

    def report(self, *arguments: str, code: int = 0, text: str | None = "shared A.Core: 3 open members\n") -> int:
        parser = argparse.ArgumentParser()
        port_report.configure(parser)

        def runner(kind: str, command: list[str], **options) -> int:
            self.assertEqual("dotnet", kind)
            self.commands.append(command)
            work = Path(command[5])
            self.assertTrue((work / "head/global.json").is_file())
            options["log_sink"](Path("/logs/run-1.log"))
            if text is not None:
                (work / "report.txt").write_text(text)
            return code

        return port_report.report(parser.parse_args(arguments), self.root, runner, self.said.append)

    def test_the_tracked_list_is_measured_on_the_commit(self) -> None:
        self.assertEqual(0, self.report("A.Core"))
        self.assertEqual([str(self.root / port_report.PLAN), "A.Core"], self.commands[0][-2:])
        self.assertIn("shared A.Core: 3 open members", self.said)
        self.assertFalse(Path(self.commands[0][5]).exists(), "the work folder is removed")

    def test_a_list_of_your_own(self) -> None:
        own = self.root / "own.tsv"
        with self.assertRaisesRegex(ValueError, "no list"):
            self.report("--plan", str(own))
        own.write_text("shared\tA.Scene\n")
        self.report("--plan", str(own))
        self.assertEqual(str(own), self.commands[0][-1])

    def test_an_unknown_name_is_said_before_anything_is_built(self) -> None:
        with self.assertRaisesRegex(ValueError, "no line for A.Cor; it has A.Core"):
            self.report("A.Cor")
        self.assertEqual([], self.commands)

    def test_nothing_measured_is_never_a_success(self) -> None:
        for code, text in ((2, None), (0, None), (0, ""), (1, "shared A: 1\n")):
            with self.subTest(code=code, text=text):
                self.assertNotEqual(0, self.report(code=code, text=text))
                self.assertIn("NOT MEASURED", self.said[-1])

    def test_every_file_of_the_tracked_list_is_one_file_of_its_class(self) -> None:
        rows = [line.split("\t") for line in (port_report.ROOT / port_report.PLAN).read_text().splitlines() if line and line[0] != "#"]
        self.assertTrue(rows)
        self.assertLessEqual({row[0] for row in rows}, {"core", "view", "slice", "class", "shared"})
        for _, name, owner, limit, files in (row for row in rows if row[0] == "slice"):
            self.assertEqual("10" if name.startswith("session-") else "40", limit, "the limits of epic #5894")
            for file in files.split(" "):
                with self.subTest(slice=name, file=file):
                    found = [path for path in (port_report.ROOT / "src").rglob(file.split(":")[0]) if not {"obj", ".godot"} & set(path.parts)]
                    self.assertEqual(1, len(found))
                    self.assertIn(f"partial class {owner.rsplit('.', 1)[1]}", found[0].read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
