"""./arcanum smoke pr --stages bar --windows ...: what the run asks for, and that it never counts as the bar stage (ARC-DEV-5929)."""
from __future__ import annotations

import argparse
from pathlib import Path
import tempfile
import unittest
from unittest import mock

from tools.local_dev import bar_windows, launch, own_home, run_queue, smoke, smoke_history, smoke_verify, smoke_zones

own_home.use()

CAPTURE = ("--env", "ARC_AREA_BAR_CAPTURE=/x/c")
GIVEN = (("ARC_AREA_BAR_CAPTURE", "/x/c"),)


def parse(*argv: str) -> argparse.Namespace:
    parser = argparse.ArgumentParser(prog="arcanum smoke")
    smoke.configure(parser)
    return parser.parse_args(argv)


class VariablesTests(unittest.TestCase):
    def test_a_request_without_windows_is_left_as_it_is(self) -> None:
        self.assertEqual(bar_windows.variables(None, GIVEN, "cast,bar", True, None), GIVEN)

    def test_the_variables_a_capture_needs_are_added_and_the_given_pack_stays(self) -> None:
        added = dict(bar_windows.variables("inventory, loot,inventory", GIVEN, "bar", False, Path("/hd")))
        self.assertEqual(added, {"ARC_AREA_BAR_CAPTURE": "/x/c", "ARC_AREA_BAR_WINDOWS": "inventory,loot", "ARC_AREA_BAR_STEAMWOVEN": "1", "ARC_HD_PACK": "/hd"})
        own = dict(bar_windows.variables(None, (*GIVEN, ("ARC_AREA_BAR_WINDOWS", "barter"), ("ARC_HD_PACK", "/own")), "bar", False, Path("/hd")))
        self.assertEqual((own["ARC_AREA_BAR_WINDOWS"], own["ARC_HD_PACK"]), ("barter", "/own"))

    def test_an_unknown_window_fails_with_the_known_names(self) -> None:
        for windows in ("inventory,looot", "", ","):
            with self.assertRaisesRegex(ValueError, "unknown window .*known: inventory, loot, barter,"):
                bar_windows.variables(windows, GIVEN, "bar", False, Path("/hd"))

    def test_windows_go_with_the_bar_stage_alone_a_capture_prefix_and_a_pack(self) -> None:
        for stages, zones in ((None, False), ("bar,cast", False), ("cast", False), ("bar", True)):
            with self.assertRaisesRegex(ValueError, "--stages bar"):
                bar_windows.variables("loot", GIVEN, stages, zones, Path("/hd"))
        with self.assertRaisesRegex(ValueError, "ARC_AREA_BAR_CAPTURE"):
            bar_windows.variables("loot", (), "bar", False, Path("/hd"))
        with self.assertRaisesRegex(ValueError, "ARC_HD_PACK"):
            bar_windows.variables("loot", GIVEN, "bar", False, None)

    def test_the_viewer_prints_the_line_and_the_runner_reads_the_same_variable(self) -> None:
        folder = bar_windows.ROOT / "tools/terrain-viewer/Godot"
        self.assertIn(f'GD.Print($"{bar_windows.DONE} ', (folder / "TerrainViewerAreaGameBarSmoke.cs").read_text(encoding="utf-8"))
        self.assertIn(f'"{bar_windows.ENV}"', (bar_windows.ROOT / bar_windows.SOURCE).read_text(encoding="utf-8"))
        self.assertNotIn(smoke.STAGE_PASS["bar"], bar_windows.DONE)


class RunTests(unittest.TestCase):
    def setUp(self) -> None:
        patched = mock.patch.object(run_queue, "playing_state", return_value=None)
        patched.start()
        self.addCleanup(patched.stop)
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        inputs = {"sourceId": "public-fixture"}
        for role, (_, size, _) in launch.GAME_ROLES.items():
            path = self.root / "roles" / role
            (path if size is None else path.parent).mkdir(parents=True, exist_ok=True)
            if size is not None:
                path.write_bytes(b"public fixture")
            inputs[role] = str(path)
        self.conf = {"inputs": inputs}
        home = self.root / "home"
        pack = Path(home, *smoke.HD_PACK)
        pack.mkdir(parents=True)
        (pack / "manifest.json").write_text("{}", encoding="utf-8")
        self.environ = {"HOME": str(home), "PATH": "/usr/bin", "DOTNET_ROOT": "/sdk"}

    def step(self, *argv: str) -> smoke.Step:
        steps = smoke.plan(parse("pr", "--no-build", "--stages", "bar", *argv), self.conf, self.root / "prefs", self.environ, True, say=lambda line: None)
        self.assertEqual(len(steps), 1)
        return steps[0]

    def journal(self, step: smoke.Step, line: str) -> tuple[int, dict]:
        """The run's exit and its journal entry when the viewer ended well and printed `line`."""
        log = self.root / "run-000000000042-window.log"
        log.write_text(line + "\n", encoding="utf-8")
        recorded: list[dict] = []
        with mock.patch.object(smoke_history, "append", recorded.append), mock.patch.object(smoke_history, "work_tree", return_value="T1"), \
                mock.patch.object(smoke_history, "queue_line", return_value={"cwd": "/w/mine"}):
            code = smoke.execute([step], lambda *a, log_sink, **k: (log_sink(log), 0)[1], lambda line: None, [])
        self.assertEqual(len(recorded), 1)
        return code, recorded[0]

    def bar_is_proven(self, entry: dict) -> bool:
        need = smoke_verify.Need(smoke_verify.STAGE, "bar", "the change touches the bar")
        return smoke_verify.ran(need, entry)

    def test_the_run_ends_with_its_own_line_and_never_counts_as_the_bar_stage(self) -> None:  # AC2
        step = self.step("--windows", "inventory", *CAPTURE)
        self.assertEqual((step.requires, step.proofs, step.custom), ((), (bar_windows.DONE,), True))
        code, entry = self.journal(step, bar_windows.DONE + " inventory (not the bar stage)")
        self.assertEqual((code, entry["exit"], entry["asked"]), (0, 0, []))
        self.assertFalse(self.bar_is_proven(entry))
        # Neither guard leans on the other: the entry names no stage even if it were not marked as a pinned run.
        self.assertFalse(self.bar_is_proven(dict(entry, custom=False)))
        # The whole stage, for comparison, is the proof.
        whole = self.step()
        code, entry = self.journal(whole, smoke.STAGE_PASS["bar"])
        self.assertEqual(code, 0)
        self.assertTrue(self.bar_is_proven(entry))

    def test_the_variable_by_hand_is_the_same_run(self) -> None:
        step = self.step(*CAPTURE, "--env", "ARC_AREA_BAR_WINDOWS=loot")
        self.assertEqual((step.requires, step.proofs, step.custom), ((), (bar_windows.DONE,), True))

    def test_the_walk_over_every_window_goes_alone(self) -> None:  # ARC-UI-6762
        walk = (("ARC_STEAMWOVEN_VARIANTS", "sources"),)
        self.assertEqual(bar_windows.variables(None, walk, "bar", False, None), walk)
        for stages, zones in (("bar,cast", False), ("bar", True), (None, False)):
            with self.assertRaises(ValueError):
                bar_windows.variables(None, walk, stages, zones, None)

    def test_the_walk_over_every_window_ends_the_same_way(self) -> None:  # ARC-UI-6762
        step = self.step(*CAPTURE, "--env", "ARC_STEAMWOVEN_VARIANTS=sources")
        self.assertEqual((step.requires, step.proofs, step.custom), ((), (bar_windows.DONE,), True))
        self.assertIn(f'GD.Print("{bar_windows.DONE} sources ', (bar_windows.ROOT / "tools/terrain-viewer/Godot/TerrainViewerAreaGameBarSmoke.cs").read_text(encoding="utf-8"))

    def test_a_run_that_did_not_reach_its_end_fails(self) -> None:
        code, entry = self.journal(self.step("--windows", "loot", *CAPTURE), "nothing captured")
        self.assertEqual((code, entry["exit"]), (1, smoke.STAGE_NOT_RUN))


if __name__ == "__main__":
    unittest.main()
