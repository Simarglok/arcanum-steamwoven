"""ARC-DEV-2225: run the tooling unit tests, one module per process, a few modules at a time.

The modules are every `tools/local_dev/test_*.py`, every `tools/steamwoven_ui/test_*.py`, the audio probe test (ARC-DEV-3388) and the
tests of hd_pack (with res095), hd_font, font_pilot and the hostfxr validator (ARC-DEV-4806).
Those that need numpy, scipy and Pillow run in the private venv of `tools/steamwoven_ui/schematic.py`, made on first use; hd_font runs
through its own `hd_font.py self-test` (its locked venv) and font_pilot in its own locked venv (`local/font-pilot/runner-venv`), each made once.

The root check "all launcher tests" (docs/workflow/toolchain.md#all-launcher-tests-in-one-command-arc-dev-1565-arc-dev-2225): one serial
`unittest discover` took about 250 s, the modules are independent (each builds its own temp folders), so a small pool runs them in
about a third of that. Quiet: a passing module prints one line, a failing one its whole output; exit 0 only when every module passed.

    python3 -B tools/local_dev/run_tests.py [--jobs N] [MODULE ...]    (MODULE: test_run_queue or tools.local_dev.test_run_queue)
"""
from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor
import contextlib
import fcntl
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys
import time
import venv

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_JOBS = 4
sys.path.insert(0, str(ROOT))

import tools.local_dev  # noqa: E402,F401  ARC-DEV-3829: drops a caller's GIT_DIR before the test processes inherit it
from tools.steamwoven_ui import schematic  # noqa: E402

TEST_FOLDERS = ("tools/local_dev", "tools/steamwoven_ui", "tools/hd_pack", "tools/hd_pack/res095", "tools/hd_font", "tools/font_pilot")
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
VENV_MODULES = frozenset(f"tools.steamwoven_ui.test_{name}" for name in (
    "family_backdrop", "schematic", "schematic_surface", "sheet_backdrop", "tab_fit", "tab_render_check")) | frozenset((
    "tools.hd_pack.test_town_render",
    "tools.hd_pack.res095.test_fit_guard", "tools.hd_pack.res095.test_lens_ring"))
# Modules that run in their own locked venv (not the schematic one): hd_font through its own self-test command, font_pilot in `font_pilot_venv`.
HD_FONT_MODULE = "tools.hd_font.test_hd_font"
FONT_PILOT_MODULE = "tools.font_pilot.test_font_pilot"
OWN_VENV_MODULES = frozenset((HD_FONT_MODULE, FONT_PILOT_MODULE))
# The slowest modules start first, so none of them is left to run alone at the end.
SLOW_FIRST = ("tools.local_dev.test_run_queue", "tools.steamwoven_ui.test_sheet_parts", "tools.steamwoven_ui.test_tone_check",
              "tools.steamwoven_ui.test_ring_button_kit")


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
    """The interpreter of font_pilot's private venv (numpy, Pillow, fontTools from requirements.lock), made once per lock (the caller holds `venv_lock`)."""
    lock_file = ROOT / "tools" / "font_pilot" / "requirements.lock"
    environment = venv_path(FONT_PILOT_MODULE)
    python = environment / "bin" / "python3"
    stamp = environment / "lock.sha256"
    lock_sha = hashlib.sha256(lock_file.read_bytes()).hexdigest()
    environment.parent.mkdir(parents=True, exist_ok=True)
    if not python.exists() or not stamp.exists() or stamp.read_text().strip() != lock_sha:
        marker = environment / ".font-pilot-venv"
        if environment.exists() and not marker.is_file():
            raise SystemExit(f"run_tests: {environment} exists and was not made by this runner (no {marker.name}); refusing to replace it")
        print(f"run_tests: installing font_pilot's locked dependencies into {environment}", flush=True)
        if environment.exists():
            shutil.rmtree(environment)
        environment.mkdir(parents=True)
        marker.write_text("made by tools/local_dev/run_tests.py\n")
        venv.EnvBuilder(clear=False, with_pip=True).create(environment)
        install = [str(python), "-m", "pip", "install", "--quiet", "--disable-pip-version-check", "--no-input",
                   "--require-hashes", "--only-binary=:all:", "--no-deps", "-r", str(lock_file)]
        if subprocess.call(install) != 0:
            raise SystemExit("run_tests: installing font_pilot's locked dependencies failed (network or an unsupported platform)")
        stamp.write_text(lock_sha + "\n")
    return str(python)


def venv_path(name: str) -> Path:
    """Where an own-venv module's venv lives (the same override variables as the tools themselves)."""
    variable, default = (("ARCANUM_HD_FONT_VENV", "local/hd-font/venv") if name == HD_FONT_MODULE
                         else ("ARCANUM_FONT_PILOT_VENV", "local/font-pilot/runner-venv"))
    return ROOT / (os.environ.get(variable) or default)  # a relative override is anchored to the repository, not to the caller's folder


@contextlib.contextmanager
def venv_lock(environment: Path):
    """One process at a time makes and uses a venv: a lock file `<venv>.lock` beside it (outside the folder a tool may replace, keyed by the
    resolved path, so two worktrees sharing one override path share the lock), appended to never truncated, held through the tests."""
    guard_path = environment.resolve().with_name(environment.resolve().name + ".lock")
    guard_path.parent.mkdir(parents=True, exist_ok=True)
    with open(guard_path, "a") as guard:
        fcntl.flock(guard, fcntl.LOCK_EX)
        yield


def command_for(name: str, python: str) -> tuple[list[str], Path]:
    """The command and working folder of one module."""
    if name == HD_FONT_MODULE:
        return [sys.executable, "-B", "tools/hd_font/hd_font.py", "self-test"], ROOT  # makes and enters its own locked venv
    if name == HOSTFXR_TEST:
        return [python, "-B", "-m", "unittest", "test_hostfxr_validate"], ROOT / HOSTFXR_DIR
    return [python, "-B", "-m", "unittest", name], ROOT


def run_module(name: str, python: str) -> tuple[str, int, float, str]:
    started = time.monotonic()
    with venv_lock(venv_path(name)) if name in OWN_VENV_MODULES else contextlib.nullcontext():
        if name == FONT_PILOT_MODULE:
            python = font_pilot_venv()
        command, cwd = command_for(name, python)
        extra = {"ARCANUM_HD_FONT_VENV": str(venv_path(name))} if name == HD_FONT_MODULE else {}  # the child gets the same absolute path
        done = subprocess.run(command, cwd=cwd, capture_output=True, text=True, env={**os.environ, "PYTHONDONTWRITEBYTECODE": "1", **extra})
    return name, done.returncode, time.monotonic() - started, done.stdout + done.stderr


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--jobs", type=int, default=min(DEFAULT_JOBS, os.cpu_count() or 1))
    parser.add_argument("names", nargs="*", help="test modules (default: all of them)")
    args = parser.parse_args(argv)
    names = [resolve(n) for n in args.names] or modules()
    started = time.monotonic()
    failed: list[str] = []
    venv_python = str(schematic.venv_python()) if VENV_MODULES.intersection(names) else ""  # once, before the pool
    python_of = lambda n: venv_python if n in VENV_MODULES else sys.executable  # noqa: E731
    names.sort(key=lambda n: SLOW_FIRST.index(n) if n in SLOW_FIRST else len(SLOW_FIRST))
    with ThreadPoolExecutor(max_workers=max(1, args.jobs)) as pool:
        for name, code, seconds, output in pool.map(lambda n: run_module(n, python_of(n)), names):
            tail = output.strip().splitlines()[-1] if output.strip() else ""
            print(f"{'ok  ' if code == 0 else 'FAIL'} {name} {seconds:.1f}s {tail if code == 0 else ''}".rstrip(), flush=True)
            if code != 0:
                failed.append(name)
                print(output, flush=True)
    total = time.monotonic() - started
    print(f"LOCAL_DEV TESTS {'FAIL' if failed else 'PASS'}: {len(names) - len(failed)}/{len(names)} modules in {total:.0f}s"
          + (f"; failed: {', '.join(failed)}" if failed else ""))
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
