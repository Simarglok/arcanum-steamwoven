"""The part of the code structure's rules that needs the diff: structure_check.py, each rule with a planted fault."""
from __future__ import annotations

from contextlib import redirect_stdout
import io
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest import mock

from tools.local_dev import smoke_zones, structure_check


class CommentTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.git("init", "-q")
        self.git("config", "user.email", "t@example.com")
        self.git("config", "user.name", "t")
        self.old = "/// <summary>ARC-UI-7: the old way to say it.</summary>\nclass A { }\n"
        self.write("src/A.cs", self.old)
        self.git("add", ".")
        self.git("commit", "-qm", "one")

    def git(self, *args: str) -> str:
        return subprocess.run(("git", "-C", str(self.root), *args), capture_output=True, text=True, check=True).stdout

    def write(self, name: str, text: str) -> None:
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")
        self.git("add", name)

    def faults(self) -> list[str]:
        return structure_check.faults("HEAD", self.root)

    def test_a_new_comment_that_begins_with_a_code_is_named_with_its_line(self) -> None:
        for bad in ("/// <summary>ARC-UI-8: shows the bar.</summary>", "/// <summary>\n/// ARC-UI-8: shows the bar.\n/// </summary>", "// ARC-UI-8: shows the bar.",
                    "// #4123: shows the bar.", "/// (ARC-UI-8) shows the bar.", 'int a = 1; // ARC-UI-8: the bar', '/// <param name="b">ARC-UI-8: the bar.</param>',
                    "/// <summary>Shows it.</summary>\n// ARC-UI-8: the bar.", "/* ARC-UI-8: shows the bar. */", "int[] a = [1] // ARC-UI-8: the bar",
                    "/// <remarks><para>ARC-UI-8: shows the bar.</para></remarks>", "/// <summary>ARC-UI-7: a second one beside the old.</summary>"):
            with self.subTest(bad):
                self.write("src/A.cs", self.old + bad + "\nclass B { }\n")
                found = self.faults()
                self.assertEqual(len(found), 1, found)
                line = next(i for i, text in enumerate((self.root / "src/A.cs").read_text().split("\n"), 1) if i > 2 and ("ARC-" in text or "#4" in text))
                self.assertTrue(found[0].startswith(f"src/A.cs:{line}: "), found)

    def test_a_comment_that_says_what_the_code_does_passes(self) -> None:
        for good in ("/// <summary>Shows the bar (ARC-UI-8).</summary>", "// Shows the bar as it stood before\n// ARC-UI-8 moved it.", 'var a = "see // ARC-UI-8";', '/// <see cref="A"/> (ARC-UI-8) is its bar.',
                     '/// <summary>Shows the bar of\n/// <see cref="A"/> (ARC-UI-8) and more.</summary>', "#pragma warning disable"):
            with self.subTest(good):
                self.write("src/A.cs", self.old + good + "\nclass B { }\n")
                self.assertEqual(self.faults(), [])

    def test_old_text_is_left_alone_when_it_moves_or_is_edited(self) -> None:
        self.write("src/A.cs", "class C { }\n")
        self.write("src/B.cs", self.old.replace("the old way", "an old way"))
        self.assertEqual(self.faults(), [])


class BaselineTests(unittest.TestCase):
    before = "# head\nlines\tOwner\t100\nlines\tApp\t90\nlong-file\ta.cs\t1\nopen-collection\tA.B\t1\nopen-collection\tA.C\t1\n"

    def raised(self, *changes: tuple[str, str]) -> list[str]:
        now = self.before
        for old, new in changes:
            self.assertIn(old, now)
            now = now.replace(old, new)
        return structure_check.raised(self.before, now)

    def test_a_number_that_falls_a_rename_and_a_first_baseline_pass(self) -> None:
        self.assertEqual(self.raised(), [])
        self.assertEqual(self.raised(("Owner\t100", "Owner\t80"), ("open-collection\tA.C\t1\n", "")), [])
        self.assertEqual(self.raised(("A.C", "A.D")), [])
        self.assertEqual(structure_check.raised("", self.before), [])

    def test_a_raised_number_and_a_new_line_are_named(self) -> None:
        self.assertIn("Owner was 100 and is 101", self.raised(("Owner\t100", "Owner\t101"), ("App\t90", "App\t10"))[0])
        self.assertIn("A.D", self.raised(("A.C\t1\n", "A.C\t1\nopen-collection\tA.D\t1\n"))[0])
        self.assertIn("b.cs was 0", self.raised(("a.cs", "b.cs"))[0])

    def test_a_raised_line_with_a_new_reason_passes_once(self) -> None:
        self.assertEqual(self.raised(("Owner\t100", "Owner\t120\towner 2026-12-30: until #1")), [])
        self.before = self.before.replace("Owner\t100", "Owner\t120\towner 2026-12-30: until #1")
        self.assertEqual(len(self.raised(("Owner\t120", "Owner\t130"))), 1)

    def test_the_real_baseline_can_be_read(self) -> None:
        self.assertGreater(len(structure_check.read((structure_check.smoke_history.ROOT / structure_check.BASELINE).read_text(encoding="utf-8"))), 100)


class SizeTests(unittest.TestCase):
    """The sizes the baseline limits, in a small checkout: the owner has 5 lines in 2 files, the app 3 in 1."""
    limits = "# head\nlines\tGameSessionOwner\t5\nlines\tTerrainViewerApp\t4\nfiles\tGameSessionOwner\t2\nfiles\tTerrainViewerApp\t1\nlong-file\tArcanum.Session/Old.cs\t1\n"
    owner = "namespace Arcanum.Session;\npublic sealed partial class GameSessionOwner { }\n"

    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.write(structure_check.BASELINE, self.limits)
        for project in ("Arcanum.Session", "Arcanum.Godot"):
            self.write(f"src/{project}/{project}.csproj", "<Project />")
        self.write("src/Arcanum.Session/Owner.cs", self.owner + "\n")
        self.write("src/Arcanum.Session/Combat/OwnerHits.cs", "\ufeff" + self.owner + "// no line feed at the end")
        self.write("src/Arcanum.Godot/App.cs", "namespace Arcanum.TerrainViewer;\n\npublic partial class TerrainViewerApp { }\n")
        self.write("src/Arcanum.Session/Old.cs", "//\n" * 1001)
        self.write("src/Arcanum.Session/obj/Made.cs", self.owner + "//\n" * 2000)
        self.write("src/Arcanum.Session/Uses.cs", "namespace Arcanum.Session;\n// class GameSessionOwner\nclass Other { GameSessionOwner a; }\nclass GameSessionOwnerParts { }\n")

    def write(self, name: str, text: str) -> None:
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")

    def test_sizes_at_their_limits_pass_and_the_lines_left_are_said(self) -> None:
        self.assertEqual(structure_check.over(self.root), [])
        self.assertEqual(structure_check.left(self.root), "GameSessionOwner 0, TerrainViewerApp 1")

    def test_a_line_over_the_limit_is_named_with_both_numbers(self) -> None:
        self.write("src/Arcanum.Session/Owner.cs", self.owner + "\n// one more\n")
        found = structure_check.over(self.root)
        self.assertEqual(len(found), 1, found)
        self.assertIn("GameSessionOwner has 6 lines, allowed 5", found[0])

    def test_a_file_more_and_a_long_file_are_named(self) -> None:
        self.write("src/Arcanum.Godot/More.cs", "namespace Arcanum.TerrainViewer;\npublic partial class TerrainViewerApp { }")
        self.write("src/Arcanum.Godot/New.cs", "//\n" * 1001)
        self.write("src/Arcanum.Godot/Full.cs", "//\n" * 1000)
        found = "\n".join(structure_check.over(self.root))
        self.assertIn("TerrainViewerApp has 2 files, allowed 1", found)
        self.assertIn("Arcanum.Godot/New.cs has 1001 lines, allowed 1000", found)
        self.assertEqual(found.count("\n"), 1, found)

    def test_a_line_kept_twice_is_named_the_lower_counts_and_a_lost_class_is_a_fault(self) -> None:
        self.write(structure_check.BASELINE, self.limits + "lines\tGameSessionOwner\t4\nlines\tTerrainViewerApp\t9\n")
        found = "\n".join(structure_check.over(self.root))
        self.assertIn("lines GameSessionOwner stands there twice", found)
        self.assertIn("5 lines, allowed 4", found)
        self.assertEqual(structure_check.left(self.root), "GameSessionOwner -1, TerrainViewerApp 1")
        (self.root / "src/Arcanum.Godot/App.cs").unlink()
        self.assertIn("TerrainViewerApp is not in the source", "\n".join(structure_check.over(self.root)))

    def test_the_command_fails_on_a_fault_and_says_the_lines_left_without_one(self) -> None:
        for faults, code, last in (([], 0, "STRUCTURE ok, lines left: GameSessionOwner 0, TerrainViewerApp 1"), (["Owner has 6 lines"], 1, "STRUCTURE FAIL: 1 fault(s)")):
            output = io.StringIO()
            with mock.patch.object(structure_check, "faults", return_value=faults), mock.patch.object(structure_check.smoke_history, "ROOT", self.root), \
                    mock.patch.object(smoke_zones, "changed_files", return_value=("abc", ())), redirect_stdout(output):
                self.assertEqual(structure_check.main([]), code)
            self.assertIn(last, output.getvalue().splitlines()[-1])

    def test_the_real_source_has_every_size_the_baseline_names(self) -> None:
        root = structure_check.smoke_history.ROOT
        found, _ = structure_check.sizes(root)
        rows = {key for key in structure_check.read((root / structure_check.BASELINE).read_text(encoding="utf-8")) if key[0] in structure_check.NEVER_EXCHANGED}
        self.assertEqual({key for key, count in found.items() if count}, rows)


if __name__ == "__main__":
    unittest.main()
