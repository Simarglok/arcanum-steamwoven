"""ARC-DEV-125 (MIG12 S6): the systems that decide rules over time read the session's frame clocks, never Godot time.

docs/architecture/clocks-frame.md section 3.3: "Nothing in the rules reads Godot time". The viewer's one reader of the host's time for the
world is the clock source in TerrainViewerWorld.cs (the fallback where no frame runs) and the frame stamp TickAreaClock hands to the frame
step. Every other read in the client is presentation, input or a measurement and stands in HOST_READS with its reason.
"""
from __future__ import annotations

from pathlib import Path
import re
import tempfile
import unittest

from tools.local_dev.source_files import source_files

REPO = Path(__file__).resolve().parents[2]
CLIENT = REPO / "src" / "Arcanum.Godot"
GODOT = REPO / "tools" / "terrain-viewer" / "Godot"  # the tool project: the smoke files
PRESS = "a held window button: its repeat (input)"
# Every client file that reads the host's clock: how many times, and what for. None decides a rule of the world. A new reader, one more read in a
# file of the list and an entry whose reads are gone each fail the check: either the code reads the session's frame clocks instead, or its line
# here says why it may not (ARC-DEV-5897).
HOST_READS = {
    "AreaCharacterSheetArtView.cs": (2, PRESS),
    "AreaCharacterSheetPageView.cs": (2, PRESS),
    "AreaCharacterSheetPanel.cs": (2, "the pointer's rest before a hover text"),
    "AreaCharacterSheetSchemesView.cs": (2, PRESS),
    "AreaCharacterSheetSpellsView.cs": (2, PRESS),
    "AreaGameBarPanel.cs": (4, "how long a clicked bar button is drawn down, and the pointer's rest before a button's name"),
    "AreaInventoryGridArea.cs": (5, PRESS + ", and the pointer's rest before an item's tip, counted from its last move or from leaving the window"),
    "AreaQuantityPaneView.cs": (2, PRESS),
    "AreaSaveListArtView.cs": (2, PRESS),
    "AreaSchematicWindowView.cs": (2, PRESS),
    "AreaWorldMapArtView.cs": (5, "the world map's scroll, compass and drag repeat"),
    "TerrainCanvasHd.cs": (1, "the bounded wait of an HD switch, and how long it took"),
    "LauncherKit.cs": (1, "when the launcher was asked for, for the log line of its first picture"),
    "LauncherPanelPad.cs": (2, "the log line with the time of the launcher's first picture"),
    "LauncherStartHold.cs": (2, "how long a start waits for the held key or button that opens the launcher"),
    "StartupCover.cs": (1, "start-up times in the log"),
    "TerrainViewerAreaCombatHud.cs": (1, "the blink of the combat bar's lights"),
    "TerrainViewerAreaEarlyMenu.cs": (6, "start-up times in the log"),
    "TerrainViewerAreaFloaters.cs": (2, "text bubbles and floating lines, which the original times by the real clock"),
    "TerrainViewerAreaLighting.cs": (1, "the one host stamp of a frame, handed to the frame step"),
    "TerrainViewerAreaMenuArt.cs": (2, "load time in the log"),
    "TerrainViewerAreaPremadeBrowserArt.cs": (2, "load time in the log"),
    "TerrainViewerAreaSaveList.cs": (2, "load time in the log"),
    "TerrainViewerAreaSheetArt.cs": (2, "load time in the log"),
    "TerrainViewerEvidence.cs": (1, "stamps of the evidence log"),
    "TerrainViewerGameFolder.cs": (3, "the bound of the wait for the monitor move"),
    "TerrainViewerHeldMouse.cs": (1, "how long the mouse button is held (input)"),
    "TerrainViewerLevelMessages.cs": (1, "how long the message window shows a line"),
    "TerrainViewerOwnerQa.cs": (1, "how often the owner's check list is read again"),
    "TerrainViewerPacing.cs": (1, "frame pacing"),
    "TerrainViewerPerfOverlay.cs": (2, "the performance panel's measurement"),
    "TerrainViewerQuitRequest.cs": (1, "how long the quit key is held"),
    "TerrainViewerSoak.cs": (4, "the soak run's frame times and length, a measurement"),
    "TerrainViewerWorld.cs": (1, "the world clock's fallback where no frame runs"),
    "ViewerAudioBackend.cs": (2, "how long a voice has played and faded"),
    "ViewerCursor.cs": (1, "the cursor's animation"),
    "ViewerCursorItem.cs": (2, "how long a notice stays in the status line"),
    "ViewerHoverRing.cs": (1, "the hover ring's animation"),
    "ViewerMousePresses.cs": (2, "the stamp of a logged mouse press"),
    "ViewerPad.cs": (1, "controller input: holds and repeats"),
    "ViewerSoundMenuMusic.cs": (1, "the menu music's scheduler"),
    "ViewerSoundAreaMusic.cs": (1, "the music's scheduler, which follows playing sound"),
}
HOST_CALL = re.compile(r"\bGetTicks(?:Msec|Usec)\b")
CODE_LINE = re.compile(r"^\s*(?!//)")


def client_file(name: str) -> Path:
    """The client's file of this name, in its topic folder."""
    [path] = source_files(CLIENT, name)
    return path


def microsecond_readers(*folders: Path) -> set[str]:
    """The names of the files that read Godot's microsecond clock."""
    return {path.name for folder in folders for path in source_files(folder)
            if any(re.search(r"\bGetTicksUsec\b", line) for _, line in code_lines(path))}


def host_reads(folder: Path) -> dict[str, int]:
    """How many times each file under `folder` reads the host's clock; the files that do not are left out."""
    reads = {path.name: sum(len(HOST_CALL.findall(line)) for _, line in code_lines(path)) for path in source_files(folder)}
    return {name: count for name, count in reads.items() if count}


def code_lines(path: Path):
    for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
        if CODE_LINE.match(line) and not line.lstrip().startswith(("///", "//")):
            yield number, line


class WorldClockSyncTests(unittest.TestCase):
    maxDiff = None

    def test_every_read_of_the_host_clock_in_the_client_has_its_reason(self):
        self.assertEqual({name: count for name, (count, _) in HOST_READS.items()}, host_reads(CLIENT),
                         "a rule reads the session's frame clocks (WorldMilliseconds), not Godot time; any other read has its line in HOST_READS")

    def test_the_tools_read_the_microsecond_clock_only_to_measure(self):
        # The relight smokes and the strip glow's measure frame times; TerrainViewerWorldSmokeParts.cs gives the world time back after a smoke's own.
        allowed = {"TerrainViewerStripGlowSmoke.cs", "TerrainViewerRelightSmoke.cs", "TerrainViewerRelightCitySmoke.cs", "TerrainViewerRelightCycleSmoke.cs", "TerrainViewerWorldSmokeParts.cs"}
        self.assertEqual(set(), microsecond_readers(GODOT) - allowed, "the microsecond host clock is the world clock's fallback only")

    def test_a_planted_read_of_either_clock_is_counted(self):
        with tempfile.TemporaryDirectory() as folder:
            deep = Path(folder, "Combat")
            deep.mkdir()
            (deep / "Planted.cs").write_text("// Time.GetTicksMsec()\nvar now = Time.GetTicksMsec();\nvar fine = Godot.Time.GetTicksUsec() + GetTicksUsec();\n")
            (deep / "Clean.cs").write_text("var now = WorldMilliseconds();\n")
            self.assertEqual({"Planted.cs": 3}, host_reads(Path(folder)))

    def test_a_reader_of_the_host_clock_is_found_in_a_subfolder(self):
        with tempfile.TemporaryDirectory() as folder:
            deep = Path(folder, "Rendering", "Light")
            deep.mkdir(parents=True)
            (deep / "Planted.cs").write_text("var now = Time.GetTicksUsec();\n")
            self.assertEqual({"Planted.cs"}, microsecond_readers(Path(folder)))

    def test_the_frame_participant_is_registered_where_a_driver_is_bound(self):
        lighting = client_file("TerrainViewerAreaLighting.cs").read_text(encoding="utf-8")
        self.assertEqual(2, lighting.count("BindFrameParticipants(_areaAmbient);"), "every driver the viewer builds registers the frame tap")
        self.assertIn("frame.Register(_frameTap);", lighting)
        # ARC-DEV-124 (S5): the AI host is the other participant, registered with the tap, and a map drawn unlit binds its own frame driver the same way.
        self.assertIn("frame.Register(AiFrameParticipant);", lighting)
        self.assertIn("BindFrameParticipants(driver.Frame);", lighting)
        self.assertEqual(1, lighting.count("frame.RealSteps = RealStepHost;"), "both kinds of driver get the real-time step host through the one binding")
        self.assertEqual(0, lighting.count("Frame.RealSteps = RealStepHost;"))
        self.assertEqual(3, lighting.count("PingNpcChangeOfPlace)"), "every frame step opens with the NPCs' change-of-place ping")

    def test_the_ai_host_runs_on_the_frame_clocks(self):
        # ARC-DEV-124 (S5): the host steps in the frame step on the frame's world milliseconds and the viewer draws its movers on the host's clock.
        text = client_file("TerrainViewerAi.cs").read_text(encoding="utf-8")
        self.assertNotIn("host.Pump(", text, "the frame step pumps the host (AreaAiFrameParticipant), not the viewer")
        self.assertNotIn("AiWorldMilliseconds", text)
        self.assertIn("host.NowMs", text)
        for path in source_files(GODOT):
            self.assertNotIn("AiWorldMilliseconds", path.read_text(encoding="utf-8"), path.name)
        # What an AI notice starts in a consumer (the missile and its eye candy) runs on the world clock, never the AI host's stamp.
        self.assertIn("LaunchNpcSpellMissile(notice, WorldMilliseconds())", text)
        self.assertNotRegex(text, r"LaunchNpcSpellMissile\(notice, now\)")


if __name__ == "__main__":
    unittest.main()
