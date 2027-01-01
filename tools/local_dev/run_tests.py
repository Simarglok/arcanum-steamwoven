"""ARC-DEV-2225: run the tooling unit tests, one module per process, a few modules at a time.

The modules are every `tools/local_dev/test_*.py`, every `tools/steamwoven_ui/*/test_*.py`, the audio probe test (ARC-DEV-3388) and the
tests of hd_pack (with res095), hd_font, font_pilot and the hostfxr validator (ARC-DEV-4806).
Those that need numpy, scipy and Pillow run in the private venv of `tools/steamwoven_ui/schematics/schematic.py`, made on first use; hd_font runs
through its own `hd_font.py self-test` (its locked venv) and font_pilot in its own locked venv (the main checkout's `local/font-pilot/venvs/<lock hash>`), each made once.

The root check "all launcher tests" (docs/workflow/toolchain.md#all-launcher-tests-in-one-command-arc-dev-1565-arc-dev-2225): one serial
`unittest discover` took about 250 s, the modules are independent (each builds its own temp folders), so a small pool runs them
side by side (the measured time is on that page). A module that mostly waits runs as several processes (`SPLIT_MODULES`, ARC-DEV-5511). Quiet: a passing module prints one line, a failing one its whole output; exit 0 only when every module passed.

    python3 -B tools/local_dev/run_tests.py [--jobs N] [MODULE ...]    (MODULE: test_run_queue or tools.local_dev.test_run_queue)
    python3 -B tools/local_dev/run_tests.py --on PLACE                 the modules of one place (ARC-DEV-5856, tooling_places.py)
"""
from __future__ import annotations

import argparse
from collections import Counter
from collections.abc import Sequence
from concurrent.futures import ThreadPoolExecutor
import contextlib
import hashlib
from itertools import chain
import os
from pathlib import Path
import re
import resource
import shutil
import signal
import subprocess
import sys
import tempfile
import threading
import time
import unittest
import venv

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_JOBS = 4
sys.path.insert(0, str(ROOT))

import tools.local_dev  # noqa: E402,F401  ARC-DEV-3829: drops a caller's GIT_DIR before the test processes inherit it
from tools.local_dev import own_home, run_queue, temp_folders, tooling_places  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402
from tools.steamwoven_ui.schematics import schematic  # noqa: E402
from tools.steamwoven_ui.shared import venv_guard  # noqa: E402

# The topic folders of the interface tools (docs/ui/steamwoven-tool-folders.md) that hold tests.
UI_TEST_FOLDERS = tuple(sorted({path.parent.relative_to(ROOT).as_posix() for path in (ROOT / "tools/steamwoven_ui").glob("*/test_*.py")}))
TEST_FOLDERS = ("tools/code_questions", "tools/load_scenario", "tools/local_dev", "tools/pad_prototype", *UI_TEST_FOLDERS, "tools/hd_pack", "tools/hd_pack/res095", "tools/hd_font", "tools/font_pilot")
EXTRA_MODULES = ("tools.research.audio_resource_probe_tests",)
# ARC-DEV-4806: the hostfxr validator test lives in a folder that is no package ("terrain-viewer") and imports its script as a top-level module.
HOSTFXR_TEST = "tools.terrain-viewer.Godot.tools.test_hostfxr_validate"
HOSTFXR_DIR = "tools/terrain-viewer/Godot/tools"
# Test files no batched check runs, each with the reason (test_run_tests fails for a tools test file with neither a runner nor a row here).
MANUAL_TESTS: dict[str, str] = {
    "tools/hd_pack/test_world_map_upscale.py": "all its tests need opencv-python-headless, which no locked venv holds (run it by hand in the res094 venv)",
}
# Modules that need the locked numpy/scipy/Pillow venv: every test file that imports one of them, as test_run_tests checks
# (one that skips without them would otherwise pass under the host Python having run nothing).
VENV_MODULES = frozenset(f"tools.steamwoven_ui.{folder}.test_{name}" for folder, names in {
    "books": "cover_foot logbook_backdrop reading_backdrop reading_picture red_cover",
    "checks": "light_check painted_controls pressed_centre symbol_centre tab_fit tab_render_check",
    "controls": "stone_sign",
    "icons": "icon_rim spell_icon_edge",
    "inventory": "count_icons cycle_ring_build family_backdrop follower_plate_build olive_plate pane_faces",
    "items": "item_batch item_census item_core item_edge item_lettering item_twin",
    "maps": "map_backdrop map_buttons map_cover marker_faces",
    "materials": "brass plank rag_paper",
    "menus": "menu_backdrop menu_board_clean menu_plate_edge menu_ring_build menu_socket_build options_backdrop toggle_kit",
    "schematics": "schem_rounds schematic schematic_made schematic_other schematic_pair schematic_tool schematic_surface schematic_touch scroll_arrow_build slot_overlay",
    "sheet": "page_plate page_sockets school_draw sheet_backdrop sheet_sockets sheet_tab_signs",
    "strips": "bar_icons bottom_strip_build clock_fresco column_kit follower_frame hud_ring_build iron_panes lens_ring_build message_frame_build pointer_build slider_end strip_details "
        "strip_panes top_round_build top_strip_build top_strip_parts watch_build weapon_ring",
}.items() for name in names.split()) | frozenset((
    "tools.local_dev.test_ui_tool_folders", "tools.hd_pack.test_small_form", "tools.hd_pack.test_town_render",
    "tools.hd_pack.res095.test_fit_guard", "tools.hd_pack.res095.test_lens_ring"))
# Modules that run in their own locked venv (not the schematic one): hd_font through its own self-test command, font_pilot in `font_pilot_venv`.
HD_FONT_MODULE = "tools.hd_font.test_hd_font"
FONT_PILOT_MODULE = "tools.font_pilot.test_font_pilot"
OWN_VENV_MODULES = frozenset((HD_FONT_MODULE, FONT_PILOT_MODULE))
# The slowest modules start first, so none of them is left to run alone at the end.
SLOW_FIRST = ("tools.steamwoven_ui.checks.test_idle_centre", "tools.steamwoven_ui.sheet.test_sheet_parts", "tools.local_dev.test_run_queue", "tools.steamwoven_ui.shared.test_tone_check",
              "tools.steamwoven_ui.controls.test_ring_button_kit")

# ARC-DEV-5511: modules that mostly wait run as several processes at once inside ONE job, so their waiting overlaps: the number of parts.
# test_run_queue uses about a third of a core per part, so its parts together load the Mac about as one or two image modules do. Every test of such a module must build
# all it uses (its queue folder, its processes) itself, in setUp and not per class or module. Any other module runs whole.
SPLIT_MODULES = {"tools.local_dev.test_run_queue": 6}
# The seconds of the slowest tests of the split modules, only to deal the parts evenly (a test that is not named here joins by itself).
SLOW_TESTS: dict[str, float] = {
    "test_a_command_that_dies_by_a_signal_leaves_nothing_of_its_group_running": 12.0,
    "test_a_gate_runner_killed_with_sigkill_leaves_its_group_to_its_runs_wrapper": 12.0,
    "test_a_dotnet_wrapper_killed_during_its_stop_leaves_a_command_that_ignores_sigterm_to_a_waiter": 12.0,
    "test_a_stopped_run_gives_up_its_place_only_when_its_whole_group_has_ended": 12.0,
    "test_a_wrapper_killed_during_its_stop_leaves_the_stop_to_the_next_waiter": 12.0,
    "test_an_orphan_out_of_time_keeps_its_place_until_its_whole_group_has_ended": 12.0,
    "test_a_solo_run_waits_for_running_godot_and_dotnet_runs_and_nothing_runs_beside_it": 8.0,
    "test_a_running_game_holds_window_runs_by_itself_and_releases_them_when_it_quits": 6.0,
    "test_godot_runs_start_one_at_a_time_in_arrival_order": 5.5,
    "test_playing_holds_window_runs_while_headless_quick_and_dotnet_runs_go_on": 5.5,
}
DEFAULT_TEST_SECONDS = 1.0


def test_ids(name: str) -> list[str]:
    """Every test of a module, as unittest finds them; empty when the module does not load (it then runs whole and shows its error)."""
    loader = unittest.TestLoader()

    def flat(suite: unittest.TestSuite) -> list[str]:
        return [found for item in suite for found in (flat(item) if isinstance(item, unittest.TestSuite) else [item.id()])]
    try:
        found = flat(loader.loadTestsFromName(name))
    except Exception:  # noqa: BLE001  the loader keeps an ImportError only; a syntax or name error in the module comes out here
        return []
    return [] if loader.errors else found


def split(tests: list[str], parts: int) -> list[list[str]]:
    """The tests in at most `parts` groups of about equal length, the longest group first; each test in exactly one."""
    weight = lambda test: SLOW_TESTS.get(test.rsplit(".", 1)[1], DEFAULT_TEST_SECONDS)  # noqa: E731
    groups: list[list[str]] = [[] for _ in range(max(1, parts))]
    for test in sorted(tests, key=lambda test: -weight(test)):  # stable: equal tests keep their order
        min(groups, key=lambda group: sum(map(weight, group))).append(test)
    return sorted((group for group in groups if group), key=lambda group: -sum(map(weight, group)))


def parts_of(name: str) -> list[tuple[str, list[str]]]:
    """The processes of one module: (label, tests); no tests: the whole module."""
    groups = split(test_ids(name), SPLIT_MODULES[name]) if name in SPLIT_MODULES else []
    return [(f"{name}[{index}/{len(groups)}]", group) for index, group in enumerate(groups, 1)] or [(name, [])]


def modules() -> list[str]:
    found = [f"{folder.replace('/', '.')}.{path.stem}" for folder in TEST_FOLDERS for path in (ROOT / folder).glob("test_*.py")]
    manual = {path[:-3].replace("/", ".") for path in MANUAL_TESTS}
    return sorted(name for name in [*found, *EXTRA_MODULES, HOSTFXR_TEST] if name not in manual)


def resolve(name: str) -> str:
    """A full module name from what the caller typed: a stem, a file path or the name itself."""
    name = Path(name).stem if name.endswith(".py") else name
    if name.startswith("tools."):
        return name
    return next((full for full in modules() if full.rsplit(".", 1)[1] == name), f"tools.local_dev.{name}")


def font_pilot_venv() -> str:
    """The interpreter of font_pilot's private venv (numpy, Pillow, fontTools from requirements.lock), made once per lock hash, atomically."""
    data = (ROOT / "tools" / "font_pilot" / "requirements.lock").read_bytes()
    return str(venv_guard.ensure_venv(venv_path(FONT_PILOT_MODULE, data), data, "run_tests", override=bool(os.environ.get("ARCANUM_FONT_PILOT_VENV"))))


def venv_path(name: str, data: bytes | None = None) -> Path:
    """Where an own-venv module's venv lives: the same override variables as the tools themselves (a relative one anchored to the repository),
    else the main checkout's `local/`, one folder per lock hash, so no worktree keeps a venv of its own (ARC-DEV-4808)."""
    if name == HD_FONT_MODULE:
        variable, folder, lock = "ARCANUM_HD_FONT_VENV", "hd-font/venvs", ROOT / "tools" / "hd_font" / "requirements.lock"
    else:
        variable, folder, lock = "ARCANUM_FONT_PILOT_VENV", "font-pilot/venvs", ROOT / "tools" / "font_pilot" / "requirements.lock"
    data = lock.read_bytes() if data is None else data
    if os.environ.get(variable):
        return ROOT / os.environ[variable]
    return venv_guard.hashed_venv(prompt_library.main_checkout(ROOT) / "local" / folder, data)


def command_for(name: str, python: str, tests: Sequence[str] = ()) -> tuple[list[str], Path]:
    """The command and working folder of one module, or of the named tests of it."""
    if name == HD_FONT_MODULE:
        return [sys.executable, "-B", "tools/hd_font/hd_font.py", "self-test"], ROOT  # makes and enters its own locked venv
    if name == HOSTFXR_TEST:
        return [python, "-B", "-m", "unittest", "test_hostfxr_validate"], ROOT / HOSTFXR_DIR
    return [python, "-B", "-m", "tools.local_dev.markdown_reads", *(tests or [name])], ROOT  # unittest, and the Markdown files it opens


STOP_GRACE_SECONDS = 5.0


class Running:
    """The test processes of the pool, so that a stop ends them and their homes go (ARC-DEV-6400)."""

    def __init__(self) -> None:
        self.lock, self.children, self.stopped = threading.RLock(), set[subprocess.Popen[str]](), False  # the signal handler may hold it already

    def run(self, command: list[str], cwd: Path, environment: dict[str, str]) -> tuple[int, str]:
        with self.lock:
            if self.stopped:
                return 128 + signal.SIGTERM, "stopped before it started"
            child = subprocess.Popen(command, cwd=cwd, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, env=environment, start_new_session=True)
            self.children.add(child)
        try:
            out, err = child.communicate()
            return child.returncode, out + err
        finally:
            with self.lock:
                self.children.discard(child)

    def stop(self, _number: int) -> None:
        with self.lock:
            self.stopped = True
            groups = [child.pid for child in self.children if child.returncode is None]
        self.signal(groups, signal.SIGTERM)
        kill = threading.Timer(STOP_GRACE_SECONDS, self.signal, (groups, signal.SIGKILL))  # what a test process started holds its pipes and may not listen
        kill.daemon = True
        kill.start()

    @staticmethod
    def signal(groups: list[int], number: int) -> None:
        for group in groups:
            run_queue._signal_started_group(group, number)


RUNNING = Running()


def run_module(name: str, python: str, tests: Sequence[str] = ()) -> tuple[int, float, str]:
    started = time.monotonic()
    # a hashed venv is immutable once made and made under its own lock by ensure_venv, so no lock is held through the tests
    if name == FONT_PILOT_MODULE:
        python = font_pilot_venv()
    command, cwd = command_for(name, python, tests)
    with temp_folders.folder(temp_folders.TEST_HOME) as home:  # ARC-DEV-5658: never the machine's own
        environment = {**own_home.environment(home, os.environ), "PYTHONDONTWRITEBYTECODE": "1", "NO_COLOR": "1"}
        environment.pop("FORCE_COLOR", None)  # skipped() reads the plain last line
        code, output = RUNNING.run(command, cwd, environment)  # hd_font picks its venv from its own lock read and the inherited override
    if tests and code == 0 and not re.search(rf"^Ran {len(tests)} tests? in ", output, re.MULTILINE):
        code, output = 1, f"{output}\nthis part was given {len(tests)} tests and did not run them all"
    return code, time.monotonic() - started, output


def run_job(name: str, python: str) -> list[tuple[str, int, float, str]]:
    """One job of the pool: a module, its parts side by side; (label, exit code, seconds, output) of each."""
    parts = parts_of(name)
    with ThreadPoolExecutor(max_workers=len(parts)) as pool:
        return [(label, *result) for (label, _), result in zip(parts, pool.map(lambda part: run_module(name, python, part[1]), parts))]


def skipped(output: str) -> int:
    """How many tests a process skipped, from unittest's last line."""
    found = re.findall(r"^(?:OK|FAILED) \(.*?skipped=(\d+)", output, re.MULTILINE)
    return int(found[-1]) if found else 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--jobs", type=int, default=min(DEFAULT_JOBS, os.cpu_count() or 1))
    parser.add_argument("names", nargs="*", help="test modules (default: all of them)")
    parser.add_argument("--on", choices=(*tooling_places.PLACES, tooling_places.DAILY_MACOS, tooling_places.ALL), help="the modules of this place, or of all; a skipped test that has no reason there fails")
    args = parser.parse_args(argv)
    if args.on:
        wrong = tooling_places.problems(modules())
        if wrong or args.names:
            parser.error("; ".join(wrong) or "--on takes no module names")
        os.environ.setdefault("TMPDIR", tempfile.gettempdir())  # macOS always sets it, and some tests hand it on
    names = tooling_places.modules(args.on, modules()) if args.on else [resolve(n) for n in args.names] or modules()
    started = time.monotonic()
    failed: list[str] = []
    skips: Counter[str] = Counter()
    venv_python = str(schematic.venv_python()) if VENV_MODULES.intersection(names) else ""  # once, before the pool
    python_of = lambda n: venv_python if n in VENV_MODULES else sys.executable  # noqa: E731
    names.sort(key=lambda n: SLOW_FIRST.index(n) if n in SLOW_FIRST else len(SLOW_FIRST))
    with temp_folders.stoppable(RUNNING.stop), ThreadPoolExecutor(max_workers=max(1, args.jobs)) as pool:
        for label, code, seconds, output in chain.from_iterable(pool.map(lambda n: run_job(n, python_of(n)), names)):
            if args.on:  # ARC-DEV-5856: a test that cannot run in its place must not pass there
                skips[label.split("[")[0]] += skipped(output)
            tail = output.strip().splitlines()[-1] if output.strip() else ""
            print(f"{'ok  ' if code == 0 else 'FAIL'} {label} {seconds:.1f}s {tail if code == 0 else ''}".rstrip(), flush=True)
            if code != 0:
                failed.append(label)
                print(output, flush=True)
    for name, count in sorted(skips.items()):
        allowed = tooling_places.SKIPS.get(name, (0, ""))[0]
        if count > allowed:
            print(f"FAIL {name} skipped {count} tests, {allowed} may (tools/local_dev/tooling_places.py)", flush=True)
            failed.append(name)
    total = time.monotonic() - started
    used = resource.getrusage(resource.RUSAGE_CHILDREN)
    failed_modules = {label.split("[")[0] for label in failed}
    print(f"LOCAL_DEV TESTS {'FAIL' if failed else 'PASS'}: {len(names) - len(failed_modules)}/{len(names)} modules in {total:.0f}s"
          f" (processor {used.ru_utime + used.ru_stime:.0f}s)" + (f"; failed: {', '.join(failed)}" if failed else ""))
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
