"""ARC-DEV-5861: which Markdown files a test reads."""
from __future__ import annotations

from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

from tools.local_dev import markdown_reads, merge_turn


class MarkdownReadsTests(unittest.TestCase):
    def test_the_pages_the_root_tests_read_are_found_in_their_source(self) -> None:
        pages = {"docs/world/rule-modes.md": "FunctionRegistryTests.cs", "docs/research/ledger/scripts.md": "ScriptCallSiteCensusTests.cs",
                 "docs/research/ledger/census-triage-gi.md": "FunctionRegistryGroupsGiTests.cs",
                 "docs/ui/console-interface/launcher.md": "LauncherInventoryTests.cs"}
        found = markdown_reads.readers([*pages, "docs/project/status.md"])
        self.assertEqual({page: Path(source).name for page, source in found.items()}, pages)

    def test_no_root_test_hides_the_page_it_reads(self) -> None:
        self.assertEqual(markdown_reads.unnamed(), [])

    def test_a_literal_is_found_whole_joined_or_with_its_folder_elsewhere(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "tests/A.Tests/obj").mkdir(parents=True)
            (root / "tests/A.Tests/A.cs").write_text('Path.Combine(Root(), "notes", "a",\n    "joined.md"); X("notes/whole.md"); Path.Combine(docs, "end.md");\n'
                                                     '// "notes/comment.md"\nAssert.Fail("update notes/said.md"); Y("*.md"); Z($"{name}.md"); W(name + ".md");\n')
            (root / "tests/A.Tests/obj/B.cs").write_text('X("notes/built.md");')
            files = [f"notes/{name}.md" for name in ("a/joined", "whole", "b/end", "comment", "said", "built", "c/joined-not", "frontend")]
            self.assertEqual(sorted(markdown_reads.readers(files, root)), ["notes/a/joined.md", "notes/b/end.md", "notes/whole.md"])
            self.assertEqual(len(markdown_reads.unnamed(root)), 3)

    def test_a_quote_inside_a_string_or_a_character_hides_no_page(self) -> None:
        lines = ('Read("say \\"hi", "notes/a.md");', """Split('"'); Read("notes/a.md");""", """Split('\\''); Split('"'); Read("notes/a.md");""",
                 'Read(@"C:\\", "notes/a.md");', 'Read(@"a ""b""", "notes/a.md");', 'Read("""say "hi" """, "notes/a.md");', 'Read($"{a["k"]}", "notes/a.md");')
        for line in lines:
            with self.subTest(line=line):
                self.assertIn("notes/a.md", list(markdown_reads._names(line)))
                self.assertIn(["*.md"], [run[-1:] for run in markdown_reads._literals(line.replace("notes/a.md", "*.md"))])

    def test_a_module_without_a_test_fails(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            (Path(folder) / "holds_no_test.py").write_text("import unittest\n")
            run = subprocess.run([sys.executable, "-B", "-c", f"import sys; sys.path.insert(0, {folder!r})\n"
                                  "from tools.local_dev import markdown_reads as m; raise SystemExit(m.main(['holds_no_test']))"],
                                 cwd=markdown_reads.ROOT, capture_output=True, text=True, check=False)
            self.assertNotEqual(run.returncode, 0, run.stderr)

    def test_the_list_names_files_and_modules_that_exist(self) -> None:
        for path, module in markdown_reads.TOOLING.items():
            self.assertTrue((markdown_reads.ROOT / path).exists(), path)
            self.assertTrue((markdown_reads.ROOT / f"{module.replace('.', '/')}.py").is_file(), module)
        for module, page in markdown_reads.EXEMPT:
            self.assertTrue((markdown_reads.ROOT / f"{module.replace('.', '/')}.py").is_file(), module)

    def test_a_diff_is_docs_only_when_no_test_reads_it(self) -> None:
        self.assertTrue(merge_turn.docs_only(["docs/project/status.md", "notes/x.md", "AGENTS.md"]))
        for page in ("docs/world/rule-modes.md", "docs/research/dat-evidence.md", "assets/fonts/yrsa/README.md"):
            self.assertFalse(merge_turn.docs_only(["docs/project/status.md", page]), page)
        self.assertFalse(merge_turn.docs_only(["docs/project/status.md", "x.py"]))

    def test_an_exemption_holds_for_its_own_module_only(self) -> None:
        daily, gates = "tools.local_dev.test_daily", "tools.local_dev.test_gamepad_export_gates"
        self.assertEqual(markdown_reads.unlisted(["AGENTS.md", "notes/x.md"], [f"{daily}.C.test_a"]), ["notes/x.md"])
        self.assertEqual(markdown_reads.unlisted(["AGENTS.md", "notes/x.md"], [gates]), [])
        self.assertEqual(markdown_reads.unlisted(["AGENTS.md"], [daily, "tools.local_dev.test_x"]), ["AGENTS.md"])
        self.assertEqual(markdown_reads.unlisted(["docs/workflow/toolchain.md", "assets/fonts/yrsa/README.md"], ["m"]), [])

    def test_a_test_that_reads_an_unlisted_page_fails_and_the_page_is_named(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            for page, code in (("docs/README.md", 1), ("docs/workflow/toolchain.md", 0)):
                (Path(folder) / "reads_a_page.py").write_text(
                    f"import unittest\nclass T(unittest.TestCase):\n    def test_a(self): open({str(markdown_reads.ROOT / page)!r}).close()\n")
                run = subprocess.run([sys.executable, "-B", "-c", f"import sys; sys.path.insert(0, {folder!r})\n"
                                      "from tools.local_dev import markdown_reads as m; raise SystemExit(m.main(['reads_a_page']))"],
                                     cwd=markdown_reads.ROOT, capture_output=True, text=True, check=False)
                self.assertEqual(run.returncode, code, run.stderr)
                self.assertEqual(f"{page} is read by this test" in run.stderr, code == 1, run.stderr)


if __name__ == "__main__":
    unittest.main()
