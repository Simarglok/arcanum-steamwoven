"""The part of the code structure's rules that needs the diff: structure_check.py, each rule with a planted fault."""
from __future__ import annotations

from pathlib import Path
import subprocess
import tempfile
import unittest

from tools.local_dev import structure_check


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

    def test_a_long_file_keeps_its_line_when_it_moves_and_a_new_one_is_named(self) -> None:
        long = "".join(f"// line {i}\n" for i in range(1200))
        self.write("src/P/Long.cs", long)
        self.write(structure_check.BASELINE, "long-file\tP/Long.cs\t1\n")
        self.git("commit", "-qm", "two")
        (self.root / "src/P/Topic").mkdir()
        self.git("mv", "src/P/Long.cs", "src/P/Topic/Long.cs")
        self.write(structure_check.BASELINE, "long-file\tP/Topic/Long.cs\t1\n")
        self.assertEqual(self.faults(), [])
        self.write("src/P/Other.cs", long.replace("line", "row"))
        self.write(structure_check.BASELINE, "long-file\tP/Topic/Long.cs\t1\nlong-file\tP/Other.cs\t1\n")
        self.assertEqual([f"{structure_check.BASELINE}: long-file P/Other.cs was 0 and is 1: the baseline only falls"], self.faults())
        self.git("mv", "src/P/Topic/Long.cs", "src/P/Long.cs")  # the long file stays where it was, and its line goes to a copy
        self.write("src/P/Copy.cs", long)
        self.write(structure_check.BASELINE, "long-file\tP/Copy.cs\t1\n")
        self.assertIn("P/Copy.cs was 0", self.faults()[0])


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


if __name__ == "__main__":
    unittest.main()
