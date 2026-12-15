"""ARC-DEV-4597: the correlation report on synthetic lines (no game data)."""
from __future__ import annotations

import contextlib
import io
from pathlib import Path
import tempfile
import unittest

from tools.local_dev import perf_correlate as pc

RES = ("2026-12-13T07:41:03.481Z  -84.186 s log   ARC-DEV-1398 resources t={t}s fps=82.0 texture={tex}MiB video=709.1MiB "
       "buffer=13.7MiB objects=12217 resources=71 nodes=1663 orphans=0 godotStatic=0.0MiB gcLive={live}MiB gcHeap=1344.4MiB "
       "gc={gc} workingSet=3264.9MiB threads=45 openFiles=130 frameMs=7.4/15.3/{max} gcRate=9.17/0.37/0.07/s over=30s")


class ResourceLineTests(unittest.TestCase):
    def test_spike_window_flags_quiet_collections_and_invalid_texture(self) -> None:
        lines = [RES.format(t=100, tex="8796093022208.0", live="700.0", gc="10/5/1", max="20.0"),
                 RES.format(t=130, tex="512.0", live="710.0", gc="40/5/1", max="512.4")]
        windows = [w for w in map(pc.parse_resource_line, lines) if w]
        self.assertEqual(2, len(windows))
        self.assertTrue(windows[0].texture_invalid)
        self.assertFalse(windows[1].texture_invalid)
        report = pc.resources_report(windows, 200)
        self.assertIn("Metal underflow", report[1])
        self.assertIn("SPIKE gcDelta=30/0/0 (no gen1/gen2 in the window)", report[3])
        self.assertIn("1 of 2 windows", report[-1])

    def test_far_apart_windows_give_no_collection_delta(self) -> None:
        lines = [RES.format(t=100, tex="1.0", live="1", gc="10/5/1", max="20"), RES.format(t=900, tex="1.0", live="1", gc="90/9/2", max="600")]
        report = pc.resources_report([w for w in map(pc.parse_resource_line, lines) if w], 200)
        self.assertNotIn("gcDelta", report[2])

    def test_reads_report_folders_once_per_window(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            report = Path(folder) / "2026-12-13_11-42-27"
            report.mkdir()
            line = RES.format(t=130, tex="1.0", live="1", gc="1/1/1", max="5")
            (report / "report.md").write_text(f"| Resources | {line} |\n", encoding="utf-8")
            (report / "log.txt").write_text(line + "\nnoise\n", encoding="utf-8")
            self.assertEqual([130], [w.t for w in pc.resource_windows([Path(folder)])])

    def test_windows_of_two_sessions_with_the_same_t_both_stay_and_are_not_compared(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            first, second = Path(folder) / "a", Path(folder) / "b"
            first.mkdir(); second.mkdir()
            (first / "log.txt").write_text(RES.format(t=100, tex="1.0", live="1", gc="500/50/5", max="20") + "\n", encoding="utf-8")
            (second / "log.txt").write_text(RES.format(t=100, tex="1.0", live="2", gc="10/1/0", max="20") + "\n"
                                            + RES.format(t=130, tex="1.0", live="2", gc="40/1/0", max="600") + "\n", encoding="utf-8")
            windows = pc.resource_windows([Path(folder)])
            self.assertEqual([100, 100, 130], [w.t for w in windows])
            report = pc.resources_report(windows, 200)
            self.assertIn("SPIKE gcDelta=30/0/0", report[-2])

    def test_godot_log_in_a_folder_is_read(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            (Path(folder) / "godot.log").write_text(RES.format(t=70, tex="1.0", live="1", gc="1/1/1", max="5") + "\n", encoding="utf-8")
            self.assertEqual([70], [w.t for w in pc.resource_windows([Path(folder)])])

    def test_broken_line_is_skipped(self) -> None:
        self.assertIsNone(pc.parse_resource_line("ARC-DEV-1398 resources t=abc"))
        self.assertIsNone(pc.parse_resource_line("unrelated"))


CORR = [
    "18:20:00.000 1.0 [sh-idle] PHASE sh-idle",
    "18:20:01.000 2.0 [sh-idle] CHECKPOINT sh-loaded-1 footprint=2000.0 resident=1600.0 gcLive=450.0 video=480.0 objects=10 resources=70 nodes=1500",
    "18:20:24.710 3.0 [sh-idle] SPIKE ms=786.7 proc=773.3 after=12.5 gcPause=56.9 gc=39/13/2 allocKiB=1611267 marks: TickAreaClock=771.5ms/1561MiB",
    "18:20:25.000 3.3 [sh-idle] SPIKE ms=45.0 proc=10.0 after=35.0 gcPause=0.0 gc=0/0/0 allocKiB=1 marks:",
    "18:20:27.719 6.0 [sh-idle] ALLOC-TYPES spikeAt=18:20:24.710 Entry[Arcanum.Data.Area.AreaObjectKey][]=500MiB",
    "18:21:00.000 40.0 [dialogs] PHASE dialogs",
    "18:21:01.000 41.0 [dialogs] GODOT-ERROR type=0 fn=_texture_2d_update at=x.cpp:1617 code=empty",
    "18:21:02.000 42.0 [dialogs] SPIKE ms=300.0 proc=20.0 after=10.0 gcPause=250.0 gc=3/2/1 allocKiB=1 marks:",
    "18:22:00.000 100.0 [end] CHECKPOINT final-menu footprint=2600.0 resident=2300.0 gcLive=690.0 video=100.0 objects=9 resources=72 nodes=1400",
]
GAME = ["ARC-DEV-4597 corr plan utc=18:20:24.600 ms=700.0 allocMiB=1500 id=npc:7 kind=ToTile target=- scripted=True from=1,2 to=3,4 passes=False found=False cells=0",
        # 1.1 s before the spike: counts.
        "ARC-DEV-4597 corr plan utc=18:20:23.600 ms=350.0 allocMiB=700 id=npc:7 kind=ToTile target=- scripted=False from=1,2 to=3,4 passes=True found=False cells=0",
        # After the spike (and 2.5 s before the next one): never counted.
        "ARC-DEV-4597 corr plan utc=18:20:24.900 ms=350.0 allocMiB=700 id=npc:9 kind=ToTile target=- scripted=False from=5,6 to=7,8 passes=False found=False cells=0",
        # Too short to matter.
        "ARC-DEV-4597 corr plan utc=18:20:24.700 ms=20.0 allocMiB=1 id=npc:8 kind=ToTile target=- scripted=False from=1,2 to=3,4 passes=False found=True cells=3"]


class CorrTests(unittest.TestCase):
    def test_phases_spikes_plans_and_checkpoints(self) -> None:
        run = pc.parse_corr(CORR, GAME)
        self.assertEqual(["sh-idle", "dialogs", "end"], [p.name for p in run.phases])
        report = "\n".join(pc.corr_report(run, 200))
        self.assertIn("phase sh-idle: 60s spikes>=200ms=1 median=787 max=787 in-game-update=1 gc-pause-dominated=0", report)
        self.assertIn("phase dialogs: 60s spikes>=200ms=1 median=300 max=300 in-game-update=0 gc-pause-dominated=1 errors=_texture_2d_update:1", report)
        self.assertIn("TickAreaClock=772", report)
        self.assertIn("slow plans before spikes: 2 plans before 1 of 2 spikes:", report)
        self.assertIn("2x id=npc:7 kind=ToTile to=3,4 found=False", report)
        self.assertNotIn("npc:9", report)
        self.assertNotIn("npc:8", report)
        self.assertIn("final-menu: gcLive=690(+240) footprint=2600(+600)", report)
        self.assertIn("AreaObjectKey", report)

    def test_cli_runs_on_files(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            log = Path(folder) / "corr.log"
            log.write_text("\n".join(CORR) + "\n", encoding="utf-8")
            out = io.StringIO()
            with contextlib.redirect_stdout(out):
                self.assertEqual(0, pc.main(["corr", str(log), "--spike-ms", "200"]))
            self.assertIn("phase sh-idle", out.getvalue())


if __name__ == "__main__":
    unittest.main()
