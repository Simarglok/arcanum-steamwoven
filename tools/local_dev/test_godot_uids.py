"""ARC-DEV-3837: every tracked C# script of a Godot project has its tracked .cs.uid, so a fresh import leaves the checkout clean.

Godot writes NAME.cs.uid (a random id) beside every script of a project that lacks one. A script merged without it shows up as an
untracked file in every checkout that imports the project, under a different id each time."""
from __future__ import annotations

from pathlib import Path, PurePosixPath
import re
import subprocess
import tempfile
import unittest

import tools.local_dev  # noqa: F401  (ARC-DEV-3829: drops a caller's GIT_DIR and the like)

REPO = Path(__file__).resolve().parents[2]
VIEWER = "tools/terrain-viewer/Godot"
GAME = "src/Arcanum.Godot"
# The lab's own .gitignore drops *.uid: nothing refers to its scripts by id.
IGNORING_PROJECTS = frozenset({"experiments/gamepad-lab"})
SIDECAR = re.compile(rb"uid://[a-z0-9]+\n")
# ARC-DEV-4805: the viewer smokes import only the tool project (tools/terrain-viewer/Godot), never the game client's, so a new script of
# either project gets its uid from an import of that project through the queue (the canonical Godot start of docs/workflow/toolchain.md).
GODOT = "/Applications/Godot_mono.app/Contents/MacOS/Godot"


def import_command(project: str) -> str:
    return ("./arcanum run --kind quick -- env __GODOT_SHELL_ENV_SET=1 DOTNET_ROOT=$(python3 -B tools/local_dev/sdk.py) "
            f"PATH=$(python3 -B tools/local_dev/sdk.py):/usr/bin:/bin:/usr/sbin:/sbin {GODOT} --headless --path {project} --import")


def how(project: str) -> str:
    return f"import the project ({import_command(project)}), then git add the file by name"


def tracked(root: Path) -> list[str]:
    output = subprocess.run(("git", "-C", str(root), "ls-files", "-z"), capture_output=True, check=True).stdout
    return [name.decode() for name in output.split(b"\0") if name]


def projects(files: list[str]) -> list[str]:
    return sorted(str(PurePosixPath(name).parent) for name in files if PurePosixPath(name).name == "project.godot")


def uid_problems(root: Path, files: list[str]) -> list[str]:
    known = set(files)
    roots = [folder for folder in projects(files) if folder not in IGNORING_PROJECTS]
    folders = tuple(f"{folder}/" for folder in roots)
    problems: list[str] = []
    owners: dict[bytes, str] = {}
    for name in sorted(files):
        if not name.startswith(folders):
            continue
        project = next(folder for folder in roots if name.startswith(f"{folder}/"))
        if name.endswith(".cs") and f"{name}.uid" not in known:
            problems.append(f"{name}: no tracked {PurePosixPath(name).name}.uid; {how(project)}")
        if not name.endswith(".cs.uid"):
            continue
        if name[:-len(".uid")] not in known:
            problems.append(f"{name}: its script is not tracked; git rm it")
            continue
        content = (root / name).read_bytes()
        if not SIDECAR.fullmatch(content):
            problems.append(f"{name}: not one uid:// line")
        elif content in owners:
            problems.append(f"{name}: same id as {owners[content]}; delete one and {how(project)}")
        else:
            owners[content] = name
    return problems


class RepositoryTests(unittest.TestCase):
    def test_every_tracked_script_of_a_godot_project_has_its_own_tracked_uid(self):
        files = tracked(REPO)
        self.assertIn(VIEWER, projects(files))
        self.assertIn(GAME, projects(files))
        self.assertEqual([], uid_problems(REPO, files))

    def test_the_skipped_projects_still_ignore_uid_files(self):
        for folder in sorted(IGNORING_PROJECTS):
            self.assertIn("*.uid", (REPO / folder / ".gitignore").read_text().splitlines(), folder)


class SyntheticTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.git("init", "-q")
        self.add(f"{VIEWER}/project.godot", "")

    def git(self, *arguments: str) -> None:
        subprocess.run(("git", "-C", str(self.root), *arguments), capture_output=True, check=True)

    def add(self, name: str, content: str, *, stage: bool = True) -> None:
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(content)
        if stage:
            self.git("add", "-f", "--", name)

    def problems(self) -> list[str]:
        return uid_problems(self.root, tracked(self.root))

    def test_a_script_with_its_tracked_uid_passes(self):
        self.add(f"{VIEWER}/View.cs", "")
        self.add(f"{VIEWER}/View.cs.uid", "uid://abc1\n")
        self.add("src/Plain.cs", "")
        self.assertEqual([], self.problems())

    def test_a_tracked_script_without_a_tracked_uid_fails_even_when_the_file_exists(self):
        self.add(f"{VIEWER}/Sub/View.cs", "")
        self.add(f"{VIEWER}/Sub/View.cs.uid", "uid://abc1\n", stage=False)
        [problem] = self.problems()
        self.assertTrue(problem.startswith(f"{VIEWER}/Sub/View.cs: no tracked View.cs.uid"), problem)

    def test_the_advised_step_imports_the_projects_own_folder_through_the_queue(self):
        self.add(f"{GAME}/project.godot", "")
        self.add(f"{GAME}/New.cs", "")
        self.add(f"{VIEWER}/Old.cs", "")
        [game] = [problem for problem in self.problems() if problem.startswith(GAME)]
        [viewer] = [problem for problem in self.problems() if problem.startswith(VIEWER)]
        self.assertIn(f"--path {GAME} --import", game)
        self.assertNotIn(VIEWER, game)
        self.assertIn(f"--path {VIEWER} --import", viewer)
        self.assertIn("./arcanum run --kind quick -- env __GODOT_SHELL_ENV_SET=1", game)

    def test_a_uid_without_its_script_a_bad_line_and_a_copied_id_fail(self):
        self.add(f"{VIEWER}/Gone.cs.uid", "uid://abc1\n")
        for name, content in (("Bad", "abc\n"), ("One", "uid://abc2\n"), ("Two", "uid://abc2\n")):
            self.add(f"{VIEWER}/{name}.cs", "")
            self.add(f"{VIEWER}/{name}.cs.uid", content)
        self.assertEqual([f"{VIEWER}/Bad.cs.uid", f"{VIEWER}/Gone.cs.uid", f"{VIEWER}/Two.cs.uid"],
                         [problem.split(":", 1)[0] for problem in self.problems()])


if __name__ == "__main__":
    unittest.main()
