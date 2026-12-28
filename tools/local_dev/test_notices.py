"""ARC-DEV-6525: the check of THIRD-PARTY-NOTICES.md (tools/local_dev/notices.py) on a synthetic tree."""
from __future__ import annotations

from pathlib import Path
import tempfile
import unittest

from tools.local_dev import notices

REST = " a | b | c | d | e | f |\n"
TREE = {
    notices.PAGE: "# N\n\n" + "".join(f"| **{name}** {more} |{REST}" for name, more in (
        ("Face 1.0", "`assets/fonts/face/`"), ("Pack.One 1.2", ""), ("Godot.NET.Sdk 4.7.2", ""), (".NET SDK 10.0.1", ""), ("numpy 2.5.4", ""),
        ("FFmpeg 9.0.3", ""), ("llvm-mingw 2026", ""), ("Rye", "`ofl/rye/`"), ("actions/checkout 7.0.1", ""))),
    "assets/fonts/face/OFL.txt": "text",
    "Directory.Packages.props": '<P><!-- <PackageVersion Include="Old" Version="1" /> --><PackageVersion Include="Pack.One" Version="1.2" /></P>',
    "src/A/A.csproj": '<Project Sdk="Godot.NET.Sdk/4.7.2"><PackageReference Include="Pack.One" /></Project>',
    "src/B/B.csproj": '<Project Sdk="Microsoft.NET.Sdk"></Project>',
    "global.json": '{"sdk": {"version": "10.0.1"}}',
    "tools/x/requirements.lock": "# note==1\nnumpy==2.5.4 \\\n    --hash=sha256:00\n",
    notices.FFMPEG: 'VERSION = "9.0.3"\nCOMPILER_VERSION = "2026"\n',
    notices.ITEM_FONTS: '    "western": ("Rye.ttf", "ofl/rye/", "SIL OFL 1.1", "00"),\n',
    ".github/workflows/t.yml": "      - uses: actions/checkout@3d3c42e # v7.0.1\n",
}


class NoticesTests(unittest.TestCase):
    def problems(self, **changes: str) -> list[str]:
        tree = TREE | changes
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            for name, text in tree.items():
                (root / name).parent.mkdir(parents=True, exist_ok=True)
                (root / name).write_text(text, encoding="utf-8")
            return notices.problems_of([*tree, "deleted/A.csproj"], root)

    def test_a_full_page_passes(self) -> None:
        self.assertEqual([], self.problems())

    def test_a_product_without_a_row_is_named(self) -> None:
        for file, text, named in (
                ("assets/fonts/newface/New.ttf", "", "assets/fonts/newface/"),
                ("assets/fonts/Loose.ttf", "", "assets/fonts/Loose.ttf"),
                ("Directory.Packages.props", '<PackageVersion Include="New.Pack" Version="3" />', "New.Pack 3"),
                ("Directory.Packages.props", '<PackageVersion Include="Pack.One" Version="1.3" />', "Pack.One 1.3"),
                ("src/B/B.csproj", '<PackageReference Version="3" Include="New.Pack" />', "New.Pack 3"),
                ("src/B/B.csproj", '<PackageReference Include="Pack" />', "Pack ("),
                ("src/A/A.csproj", '<Project Sdk="Godot.NET.Sdk/4.8.0">', "Godot.NET.Sdk 4.8.0"),
                ("global.json", '{"sdk": {"version": "10.0.2"}}', ".NET SDK 10.0.2"),
                ("tools/y/other.requirements.lock", "newlib==1.0 \\\n", "newlib 1.0"),
                (notices.FFMPEG, 'VERSION = "9.1"\nCOMPILER_VERSION = "2026"\n', "FFmpeg 9.1"),
                (notices.FFMPEG, 'VERSION = "9.0.3"\nCOMPILER_VERSION = "2027"\n', "llvm-mingw 2027"),
                (notices.ITEM_FONTS, '"ofl/newface/"', "ofl/newface/"),
                (".github/workflows/t.yml", "uses: some/action@abc # v2\n", "some/action 2")):
            with self.subTest(named):
                found = self.problems(**{file: text})
                self.assertEqual(1, len(found), found)
                self.assertIn(named, found[0])
                self.assertIn("has no row", found[0])

    def test_a_row_is_complete(self) -> None:
        page = TREE[notices.PAGE]
        self.assertIn("the row of Short 1 needs", self.problems(**{notices.PAGE: page + "| **Short 1** | a | |\n"})[0])
        restricted = f"| **Free 1** | a | b | c | d | e | **{notices.RESTRICTED}** |\n"
        self.assertIn("names no 'Fallback:'", self.problems(**{notices.PAGE: page + restricted})[0])
        self.assertEqual([], self.problems(**{notices.PAGE: page + restricted.replace("** |\n", "**. Fallback: Face |\n")}))
        self.assertEqual([], self.problems(**{notices.PAGE: page + "\n```text\n| **Example** | a |\n```\n"}))

    def test_a_row_in_an_example_does_not_count(self) -> None:
        page = TREE[notices.PAGE]
        self.assertEqual(len(TREE), len(self.problems(**{notices.PAGE: "# N\n\n```\n" + page + "```\n"})))


if __name__ == "__main__":
    unittest.main()
