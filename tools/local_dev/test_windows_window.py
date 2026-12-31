"""ARC-DEV-6656: what the check of the exported Windows game's window calls a fault, and what its report keeps."""
from __future__ import annotations

from dataclasses import replace
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest import mock

from tools.local_dev import package, windows_export, windows_window
from tools.local_dev.windows_window import Seen, faults, without_paths

# As GitHub's machine showed the game on 2026-12-29: without borders two pixels higher than the screen, and as a window after a key.
COVERS = Seen((1920, 1080), (0, 0, 1920, 1082), 0x96000000, "Engine", ("Engine",) * 4)
WINDOW = Seen((1920, 1080), (312, 85, 1608, 924), 0x16CF0000, "Engine", ("Progman", "Shell_TrayWnd", "Shell_TrayWnd", "Shell_TrayWnd"))


class FaultTests(unittest.TestCase):
    def test_a_window_over_the_whole_screen_has_no_fault(self) -> None:
        self.assertEqual(faults(COVERS), [])
        self.assertEqual(faults(replace(COVERS, rect=(0, 0, 1920, 1080))), [])

    def test_each_fault_is_found_alone(self) -> None:
        for changed, words in ((replace(COVERS, style=0x16CF0000), "title bar"), (replace(COVERS, rect=(0, 0, 1920, 1032)), "every edge"), (replace(COVERS, rect=(1, 0, 1920, 1080)), "every edge"),
                               (replace(COVERS, above=("Engine", "Engine", "Shell_TrayWnd", "Engine")), "Shell_TrayWnd"), (replace(COVERS, foreground="Notepad"), "Notepad"),
                               (Seen((1920, 1080)), "no window")):
            found = faults(changed)
            self.assertEqual(len(found), 1, found)
            self.assertIn(words, found[0])

    def test_an_ordinary_window_does_not_pass(self) -> None:
        self.assertEqual(len(faults(WINDOW)), 3)


class ReportTests(unittest.TestCase):
    def test_no_full_path_stays(self) -> None:
        known = [(r"D:\a\_temp", "<RUNNER_TEMP>"), (r"D:\a\_temp\work", "<work>"), ("", "<unset>")]
        for text, kept in ((r"path=D:\a\_temp\work\synthetic-game", r"path=<work>\synthetic-game"), ("user=d:/a/_TEMP/x", "user=<RUNNER_TEMP>/x"), (r"'D:\\a\\_temp\\x'", r"'<RUNNER_TEMP>\\x'"),
                           (r"at C:\Users\someone\a.cs:12)", "at <path>)"), (r"\\server\share\x end", "<path> end"), (r"at C:\Program Files (x86)\dotnet\a.dll end", "at <path> end"),
                           (r"(C:\Users\Jane Doe\b) end", "(<path>) end")):
            self.assertEqual(without_paths(text, known), kept)
        for text in ("res://main.tscn https://example.org/x", "mode=Fullscreen position=(0, 0) at: init (servers/audio/audio_server.cpp:258)"):
            self.assertEqual(without_paths(text, known), text)

    def test_the_kept_folder_holds_the_report_and_both_kinds_of_logs_without_paths(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            work, out = Path(folder) / "work", Path(folder) / "out"
            (work / "appdata" / "logs").mkdir(parents=True)
            (work / "play.log").write_text(f"{work}/a C:\\Users\\someone\\b", encoding="utf-8")
            (work / "appdata" / "logs" / "godot.log").write_text("restarted", encoding="utf-8")
            (work / "arcanum.cfg").write_text("settings", encoding="utf-8")
            with mock.patch.object(windows_window, "OUT", out):
                windows_window.keep(work, ["ok   a first start"])
            self.assertEqual({path.name: path.read_text(encoding="utf-8") for path in out.iterdir()},
                             {"report.txt": "ok   a first start\n", "play.log": "<work>/a <path>", "user-godot.log": "restarted"})


class StopTests(unittest.TestCase):
    def test_a_game_that_cannot_be_ended_is_a_fault_and_breaks_nothing(self) -> None:
        process, desktop = mock.Mock(pid=1), mock.Mock()
        process.poll.return_value, process.wait.side_effect, desktop.game.return_value = None, subprocess.TimeoutExpired("game", 30), None
        check = windows_window.Check(desktop, Path("work"), [])
        check.process = process
        with mock.patch("builtins.print"):
            check.stop()
        process.kill.assert_called_once_with()
        self.assertTrue(check.failed)


class ExportTests(unittest.TestCase):
    def test_it_exports_what_the_package_does(self) -> None:
        windows = package.PLATFORMS["win"]
        self.assertEqual((windows_export.PROJECT, windows_export.PRESET, windows_export.GAME.name, windows_export.ICON, windows_export.PROJECT_ICON),
                         (package.PROJECT, windows.preset, windows.executable, package.APP_ICON, package.PROJECT_ICON))

    def test_only_the_templates_of_a_windows_pc_are_unpacked(self) -> None:
        names = ["templates/version.txt", "templates/windows_release_x86_64.exe", "templates/windows_release_x86_64_console.exe", "templates/windows_release_arm64.exe", "templates/macos.zip"]
        self.assertEqual(windows_export.templates_wanted(names), names[:3])

    def test_both_refuse_another_machine(self) -> None:
        with mock.patch("sys.stderr"), mock.patch("sys.platform", "darwin"):
            self.assertEqual((windows_export.main(), windows_window.main([]), windows_window.main(["--x"])), (2, 2, 2))


if __name__ == "__main__":
    unittest.main()
