"""ARC-DEV-5904: the map of topic folders covers every source file, and move_sources.py moves files and citations, once."""
from __future__ import annotations

from collections import Counter
from pathlib import Path
import re
import subprocess
import tempfile
import unittest

from tools.local_dev import move_sources

ROOT = move_sources.ROOT


class RepositoryTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.rules = move_sources.read_rules((ROOT / move_sources.MAP).read_text(encoding="utf-8"))
        listed = move_sources.git(ROOT, "ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", "src")
        cls.names = {project: sorted({Path(path).name for path in listed.split("\0") if path.startswith(f"src/Arcanum.{project}/")
                                      and path.endswith(".cs") and (ROOT / path).is_file()}) for project in move_sources.PROJECTS}

    def test_every_source_file_has_one_folder_and_every_row_a_file(self):
        problems, used = [], set()
        for project, names in self.names.items():
            self.assertGreater(len(names), 200, project)
            for name in names:
                try:
                    used.add((project, move_sources.rule_of(self.rules, project, name)[0]))
                except move_sources.MoveError as error:
                    problems.append(str(error))
        problems += [f"{move_sources.MAP}: {project},{pattern} matches no file: remove the row" for project, rows in self.rules.items()
                     for pattern, _ in rows if (project, pattern) not in used]
        self.assertEqual([], problems)

    def test_the_folders_keep_their_limits_and_are_explained(self):
        count = Counter((project, move_sources.rule_of(self.rules, project, name)[1]) for project, names in self.names.items() for name in names)
        folders = {folder for _, folder in count}
        self.assertEqual(set(), folders & {"Misc", "Common"})
        for project in move_sources.PROJECTS:
            self.assertLessEqual(count[project, move_sources.AT_ROOT], 5, f"the root of Arcanum.{project}")
        page = (ROOT / "docs/architecture/source-folders.md").read_text(encoding="utf-8")
        self.assertEqual(sorted(folders), sorted(re.findall(r"^\| `([^`]+)` \|", page, re.MULTILINE)))


MAP = "project,files,folder\nWorld,Hub.cs,.\nWorld,Orb*.cs,Magic\nWorld,OrbTrap*.cs,Traps\nSession,Coin*.cs,Items\nGodot,Frame.cs,.\nGodot,Lamp*.cs,Lighting\n"
WORLD, GAME = "src/Arcanum.World", "src/Arcanum.Godot"
PAGE = "notes/page.md"
CITES = f"""[orb](../{WORLD}/Orb.cs), `{WORLD}/OrbTrap.cs:12`, Arcanum.World/OrbCast. {WORLD}/Hub.cs, {WORLD}/Gone.cs
{WORLD}/Orb* {WORLD}/ {WORLD}/Arcanum.World.csproj {GAME}/Lamp.cs.uid tests/Arcanum.World.Tests/Orb.cs
https://host/blob/0123abcd/{WORLD}/Orb.cs `git show 0123abc:{WORLD}/Orb.cs` origin/main:{WORLD}/Orb.cs
"""
MOVED = f"""[orb](../{WORLD}/Magic/Orb.cs), `{WORLD}/Traps/OrbTrap.cs:12`, Arcanum.World/Magic/OrbCast. {WORLD}/Hub.cs, {WORLD}/Gone.cs
{WORLD}/*/Orb* {WORLD}/ {WORLD}/Arcanum.World.csproj {GAME}/Lighting/Lamp.cs.uid tests/Arcanum.World.Tests/Orb.cs
https://host/blob/0123abcd/{WORLD}/Orb.cs `git show 0123abc:{WORLD}/Orb.cs` origin/main:{WORLD}/Magic/Orb.cs
"""


class SyntheticTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.git("init", "-q")
        self.add(move_sources.MAP, MAP)
        for name in ("Hub", "Orb", "OrbCast", "OrbTrap"):
            self.add(f"{WORLD}/{name}.cs", f"class {name};\r\n")
        for name in ("Frame", "Lamp"):
            self.add(f"{GAME}/{name}.cs", f"class {name};\n")
            self.add(f"{GAME}/{name}.cs.uid", f"uid://{name}\n")
        self.add(f"{GAME}/Main.tscn", 'path="res://Frame.cs" path="res://Lamp.cs"\n')
        self.add("tools/zones.py", '_C = "src/Arcanum.Godot/"\nROWS = (_C + "Lamp.cs", _C + "Lamp*", _C + "Frame.cs", _V + "Lamp.cs", client + "Lamp.cs")\n')
        self.add(PAGE, CITES)

    def git(self, *arguments: str) -> str:
        return subprocess.run(("git", "-C", str(self.root), *arguments), capture_output=True, text=True, check=True).stdout

    def add(self, name: str, content: str) -> None:
        (self.root / name).parent.mkdir(parents=True, exist_ok=True)
        (self.root / name).write_bytes(content.encode())
        self.git("add", "-f", "--", name)

    def text(self, name: str) -> str:
        return (self.root / name).read_bytes().decode()

    def tree(self) -> dict[str, str]:
        return {name: self.text(name) for name in self.git("ls-files").split()}

    def run_all(self, **options) -> tuple[int, int]:
        return move_sources.run(self.root, move_sources.PROJECTS, **options)

    def test_files_go_to_their_folders_and_every_citation_follows(self):
        self.assertEqual((4, 3), self.run_all())
        tree = self.tree()
        self.assertEqual({f"{WORLD}/Hub.cs", f"{WORLD}/Magic/Orb.cs", f"{WORLD}/Magic/OrbCast.cs", f"{WORLD}/Traps/OrbTrap.cs", f"{GAME}/Frame.cs",
                          f"{GAME}/Lighting/Lamp.cs"}, {name for name in tree if name.endswith(".cs")})
        self.assertEqual("uid://Lamp\n", tree[f"{GAME}/Lighting/Lamp.cs.uid"])
        self.assertIn(f"{GAME}/Frame.cs.uid", tree)
        self.assertEqual("class Orb;\r\n", tree[f"{WORLD}/Magic/Orb.cs"], "a moved file keeps its bytes")
        self.assertEqual(MOVED, tree[PAGE])
        self.assertEqual('path="res://Frame.cs" path="res://Lighting/Lamp.cs"\n', tree[f"{GAME}/Main.tscn"])
        self.assertIn('(_C + "Lighting/Lamp.cs", _C + "*/Lamp*", _C + "Frame.cs", _V + "Lamp.cs", client + "Lighting/Lamp.cs")', tree["tools/zones.py"])

    def test_the_second_run_changes_nothing(self):
        self.run_all()
        before = self.tree()
        self.assertEqual((0, 0), self.run_all(dry_run=True))
        self.assertEqual((0, 0), self.run_all())
        self.assertEqual(before, self.tree())

    def test_a_later_run_places_a_new_file_and_mends_an_old_citation(self):
        self.run_all()
        self.add(f"{WORLD}/OrbGlow.cs", "class OrbGlow;\n")
        self.add(PAGE, f"{WORLD}/OrbGlow.cs {WORLD}/Orb.cs {WORLD}/Traps/Orb.cs {WORLD}/Traps/OrbTrap.cs\n")
        self.assertEqual((1, 1), self.run_all())
        self.assertEqual(f"{WORLD}/Magic/OrbGlow.cs {WORLD}/Magic/Orb.cs {WORLD}/Magic/Orb.cs {WORLD}/Traps/OrbTrap.cs\n", self.text(PAGE))

    def test_the_sorted_register_stays_sorted(self):
        rows = [f"{WORLD}/Hub.cs,A.B,1\n", f"{WORLD}/OrbCast.cs,C,2\n", f'{WORLD}/OrbCast.cs,"D, E",3\n', f"{WORLD}/OrbTrap.cs,A,4\n", f"{WORLD}/Pit.cs,A,5"]
        self.add(move_sources.SORTED, "file,member,x\n" + "".join(rows))
        self.run_all()
        self.assertEqual(["file,member,x", f"{WORLD}/Hub.cs,A.B,1", f"{WORLD}/Magic/OrbCast.cs,C,2", f'{WORLD}/Magic/OrbCast.cs,"D, E",3',
                          f"{WORLD}/Pit.cs,A,5", f"{WORLD}/Traps/OrbTrap.cs,A,4"], self.text(move_sources.SORTED).splitlines())

    def test_the_list_that_names_files_without_folders_stays(self):
        rows = "long-file\tArcanum.World/Orb.cs\t1\nstate-write\tCoin.A from Arcanum.World/OrbCast.cs\t2\n"
        self.add(move_sources.NAMES_ONLY, rows)
        self.run_all()
        self.assertEqual(rows, self.text(move_sources.NAMES_ONLY))

    def test_a_type_with_a_member_gets_no_folder_and_loses_a_wrong_one(self):
        self.add(PAGE, "Arcanum.World/OrbCast#Run>Go Arcanum.World/Magic/Orb#Run Arcanum.World/Orb.cs#L3 Arcanum.World/Pits/Pit#Run\n")
        self.run_all()
        self.assertEqual("Arcanum.World/OrbCast#Run>Go Arcanum.World/Orb#Run Arcanum.World/Magic/Orb.cs#L3 Arcanum.World/Pits/Pit#Run\n", self.text(PAGE))
        self.assertEqual((0, 0), self.run_all(dry_run=True))

    def test_a_merge_conflict_is_refused_until_it_is_resolved(self):
        identity = ("-c", "user.name=x", "-c", "user.email=x@example.invalid")
        self.git(*identity, "commit", "-qm", "base")
        for branch, row in (("one", "A,1"), ("two", "A,2")):
            self.git("switch", "-qC", branch, "one~1" if branch == "two" else "HEAD")
            self.add(move_sources.SORTED, f"file,member,x\n{WORLD}/Orb.cs,{row}\n")
            self.git(*identity, "commit", "-qm", branch)
        subprocess.run(("git", "-C", str(self.root), *identity, "merge", "-q", "one"), capture_output=True, check=False)
        before = self.text(move_sources.SORTED)
        self.assertIn("<<<<<<<", before)
        with self.assertRaisesRegex(move_sources.MoveError, "is unmerged"):
            self.run_all()
        self.git("add", "--", move_sources.SORTED)
        with self.assertRaisesRegex(move_sources.MoveError, "conflict markers"):
            self.run_all()
        self.assertEqual(before, self.text(move_sources.SORTED))
        self.git("checkout", "-q", "one", "--", move_sources.SORTED)
        self.run_all()
        self.assertEqual(f"file,member,x\n{WORLD}/Magic/Orb.cs,A,1\n", self.text(move_sources.SORTED))

    def test_one_project_leaves_the_others_and_a_dry_run_everything(self):
        before = self.tree()
        self.assertEqual((4, 3), self.run_all(dry_run=True))
        self.assertEqual(before, self.tree())
        move_sources.run(self.root, ["Godot"])
        self.assertIn(f"{WORLD}/Orb.cs", self.tree())
        self.assertIn(f"{GAME}/Lighting/Lamp.cs", self.tree())
        self.assertIn(f"(../{WORLD}/Orb.cs)", self.text(PAGE))

    def test_an_error_leaves_the_tree_as_it_was(self):
        for name, content, message in (
                (f"{WORLD}/Stray.cs", "", "names no folder for Stray.cs"),
                (f"{WORLD}/Magic/Hub.cs", "", "two files of Arcanum.World are named Hub.cs"),
                (move_sources.MAP, MAP + "World,Orb?.cs,Items\nWorld,*Orb.cs,Items\n", "Orb.cs of Arcanum.World fits"),
                (move_sources.MAP, MAP + "World,Deep.cs,Magic/Orbs\n", "bad row"),
                (move_sources.MAP, MAP + "World,OrbCast.cs,.\n", "means files of the root and of folders")):
            with self.subTest(message):
                kept = self.text(name) if (self.root / name).exists() else None
                self.add(name, content)
                before = self.tree()
                with self.assertRaisesRegex(move_sources.MoveError, re.escape(message)):
                    self.run_all()
                self.assertEqual(before, self.tree())
                self.git("rm", "-qf", "--", name)
                if kept is not None:
                    self.add(name, kept)


if __name__ == "__main__":
    unittest.main()
