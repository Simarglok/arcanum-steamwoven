"""ARC-DEV-4710: the game project (src/Arcanum.Godot, what the package is exported from) and the tool project
(tools/terrain-viewer/Godot, what every smoke runs) are two Godot projects over one client: their settings must not drift."""
from __future__ import annotations

from pathlib import Path
import re
import unittest

REPO = Path(__file__).resolve().parents[2]
GAME = REPO / "src/Arcanum.Godot/project.godot"
TOOLS = REPO / "tools/terrain-viewer/Godot/project.godot"


def settings(path: Path) -> list[str]:
    """Every line but the assembly name, the one setting that differs."""
    return [line for line in path.read_text(encoding="utf-8").splitlines() if not line.startswith("project/assembly_name=")]


class ViewerProjectsTests(unittest.TestCase):
    def test_the_tool_project_runs_the_client_with_the_games_settings(self):
        self.assertEqual(settings(GAME), settings(TOOLS))

    def test_each_project_folder_holds_its_one_project_file(self):
        for settings_file, name in ((GAME, "Arcanum.TerrainViewer.csproj"), (TOOLS, "Arcanum.TerrainViewer.Tools.csproj")):
            self.assertEqual([name], [path.name for path in settings_file.parent.glob("*.csproj")])

    def test_the_game_project_references_no_tool_code(self):
        project = (GAME.parent / "Arcanum.TerrainViewer.csproj").read_text(encoding="utf-8")
        included = re.findall(r'Include="([^"]+)"', project)
        self.assertTrue(included)
        for tool_only in ("terrain-viewer/Godot", "tests/", "experiments/"):
            self.assertEqual([], [path for path in included if tool_only in path])


if __name__ == "__main__":
    unittest.main()
