"""ARC-DEV-6941: the list of protected data and the commands that obey it (synthetic folders only; each command's own cases are in its own tests)."""
from __future__ import annotations

import contextlib
import importlib.machinery
import importlib.util
import io
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest import mock

from tools.local_dev import local_sweep, protected_data
from tools.local_dev.protected_data import ProtectedDataError

GOOD = {"comment": "c", "names": [{"name": "keep-me", "why": "a name"}], "paths": [{"path": "ui/work/T1/tools", "why": "a path"}]}


class ProtectedDataTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.local = Path(temp.name).resolve() / "local"
        self.local.mkdir()
        self.list = Path(temp.name) / "list.json"
        self.write(GOOD)

    def write(self, data) -> None:
        self.list.write_text(data if isinstance(data, str) else json.dumps(data))

    def put(self, rel: str) -> Path:
        path = self.local / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text("x")
        return path

    def reasons(self, rel: str) -> list[str]:
        return protected_data.load(self.list).reasons(self.local, rel)

    def test_the_entry_all_below_it_and_every_folder_above_it(self):
        self.put("ui/work/T1/tools/a/b.txt")
        self.put("ui/work/T1/log.txt")
        self.put("ui/work/T1/tools-2/a.txt")
        for rel in ("ui/work/T1/tools", "ui/work/T1/tools/a", "ui/work/T1/tools/a/b.txt", "UI/Work/t1/TOOLS"):
            self.assertEqual(["is protected (a path)"], self.reasons(rel), rel)
        self.assertEqual(["holds tools/, which is protected (a path)"], self.reasons("ui/work/T1"))
        self.assertEqual(["holds work/T1/tools/, which is protected (a path)"], self.reasons("ui"))
        for rel in ("ui/work/T1/log.txt", "ui/work/T1/tools-2", "ui/work/T2", "ui/work/T1/missing"):
            self.assertEqual([], self.reasons(rel), rel)

    def test_a_name_counts_at_any_depth_in_any_case_and_as_a_file_or_link(self):
        self.put("res1/a/b/Keep-Me/x.png")
        self.put("res2/keep-me")
        self.put("res3/keep-me-not/x.png")
        (self.local / "res4").mkdir()
        (self.local / "res4/keep-me").symlink_to(self.local / "res3")
        self.assertEqual(["holds a/b/Keep-Me/, which is protected (a name)"], self.reasons("res1"))
        self.assertEqual(["is protected (a name)"], self.reasons("res1/a/b/Keep-Me/x.png"))
        self.assertIn("holds keep-me", self.reasons("res2")[0])
        self.assertIn("holds keep-me", self.reasons("res4")[0])
        self.assertEqual([], self.reasons("res3"))

    def test_a_folder_that_cannot_be_read_counts_as_protected(self):
        self.put("res1/closed/x.txt")
        (self.local / "res1/closed").chmod(0)
        self.addCleanup((self.local / "res1/closed").chmod, 0o700)
        if os.access(self.local / "res1/closed", os.R_OK):
            self.skipTest("this user reads every folder")
        self.assertIn("cannot be read", self.reasons("res1")[0])
        self.assertIn("cannot be read", self.reasons("res1/closed")[0])

    def test_a_listed_path_that_is_not_there_is_told(self):
        listed = protected_data.load(self.list)
        self.assertIn("names local/ui/work/t1/tools, which is not there", listed.missing(self.local)[0])
        self.put("ui/work/t1/tools/a.txt")
        self.assertEqual([], listed.missing(self.local))

    def test_a_list_that_cannot_be_used_raises(self):
        name, path = GOOD["names"][0], GOOD["paths"][0]
        broken = ["", "{", "[]", "{}", {**GOOD, "names": []}, {**GOOD, "paths": []}, {"comment": "c", "names": [name]}, {**GOOD, "extra": 1},
                  {**GOOD, "names": {"keep-me": "a"}}, {**GOOD, "names": ["keep-me"]}, {**GOOD, "names": [{"name": "keep-me"}]}, {**GOOD, "names": [{"name": "keep-me", "why": " "}]},
                  {**GOOD, "names": [{"name": "a/b", "why": "w"}]}, {**GOOD, "names": [name, {**name, "name": "KEEP-ME"}]}, {**GOOD, "paths": [path, path]},
                  *({**GOOD, "paths": [{"path": value, "why": "w"}]} for value in ("/a", "a/", "a//b", "../a", "a/./b", "local/a", "a/*", "a\\b", "", 1, "LOCAL/a", "~/a", "a /b", "a/ b", "a\u200b/b", "a\nb")),
                  json.dumps(GOOD)[:-1] + ', "names": []}', "[" * 200000]
        for data in broken:
            self.write(data)
            with self.assertRaises(ProtectedDataError, msg=str(data)):
                protected_data.load(self.list)
        self.list.write_bytes(b"\xff\xfe")
        self.assertRaises(ProtectedDataError, protected_data.load, self.list)
        self.list.unlink()
        self.assertRaises(ProtectedDataError, protected_data.load, self.list)

    def test_the_tracked_list_holds_what_the_owner_named(self):
        # Spaces for slashes: a path spelled out in a tracked file would by itself hold local-sweep back from its neighbours.
        named = {"font-pilot restricted", "steamwoven-ui archive ARC-UI-6201 last-try", "steamwoven-ui backup-pre-2026-12-25-old-masters", "steamwoven-ui work ARC-UI-6651",
                 *(f"steamwoven-ui work ARC-UI-2486 {name}" for name in ("other-service", "grok", "refs-extra", "m514", "icons", "tools"))}
        listed = protected_data.load()
        self.assertLessEqual({name.replace(" ", "/").casefold() for name in named}, set(listed.paths))
        self.assertIn("other-service", listed.names)
        self.assertIn("tools/local_dev/protected_data.json", local_sweep.NOT_READERS)

    def test_the_commands_refuse_whole_without_the_list(self):
        script = Path(__file__).resolve().parents[2] / "arcanum"
        loader = importlib.machinery.SourceFileLoader("arcanum_launcher_protected", str(script))
        launcher = importlib.util.module_from_spec(importlib.util.spec_from_loader(loader.name, loader))
        loader.exec_module(launcher)
        never = mock.Mock(side_effect=AssertionError("a command went on without the list"))
        parts = [(launcher.task_cleanup, "tidy_task"), (launcher.tidy, "tidy_scratch"), (launcher.temp_folders, "sweep"), (launcher.kit_copies_tidy, "tidy_kit_copies"), (launcher.trash_cleanup, "tidy_trash"),
                 (launcher.local_sweep, "gather"), (launcher.local_sweep, "sweep")]
        with contextlib.ExitStack() as stack:
            for module, name in parts:
                stack.enter_context(mock.patch.object(module, name, never))
            stack.enter_context(mock.patch.object(protected_data, "LIST_PATH", self.local / "none.json"))
            for command in (["tidy", "--task", "T1", "--scratch", "--temp"], ["tidy", "--kit-copies", "--scratch"], ["tidy", "--trash", "--temp"], ["local-sweep"]):
                for more in ([], ["--apply"]):
                    out = io.StringIO()
                    with contextlib.redirect_stdout(out):
                        arguments = launcher.parser().parse_args(command + more)
                        code = arguments.func(arguments)
                    self.assertEqual(1, code, command)
                    self.assertIn("the list of protected data", out.getvalue())
        never.assert_not_called()


if __name__ == "__main__":
    unittest.main()
