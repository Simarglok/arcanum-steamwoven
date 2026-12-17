"""ARC-DEV-2225: run the tooling unit tests, one module per process, a few modules at a time.

The modules are every `tools/local_dev/test_*.py`, every `tools/steamwoven_ui/test_*.py` and the audio probe test (ARC-DEV-3388).
Those that need numpy, scipy and Pillow run in the private venv of `tools/steamwoven_ui/schematic.py`, made on first use.

The root check "all launcher tests" (docs/workflow/toolchain.md#all-launcher-tests-in-one-command-arc-dev-1565-arc-dev-2225): one serial
`unittest discover` took about 250 s, the modules are independent (each builds its own temp folders), so a small pool runs them in
about a third of that. Quiet: a passing module prints one line, a failing one its whole output; exit 0 only when every module passed.

    python3 -B tools/local_dev/run_tests.py [--jobs N] [MODULE ...]    (MODULE: test_run_queue or tools.local_dev.test_run_queue)
"""
from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor
import os
from pathlib import Path
import subprocess
import sys
import time

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_JOBS = 4
sys.path.insert(0, str(ROOT))

import tools.local_dev  # noqa: E402,F401  ARC-DEV-3829: drops a caller's GIT_DIR before the test processes inherit it
from tools.steamwoven_ui import schematic  # noqa: E402

TEST_FOLDERS = ("tools/local_dev", "tools/steamwoven_ui")
EXTRA_MODULES = ("tools.research.audio_resource_probe_tests",)
# Modules that need the locked numpy/scipy/Pillow venv: every test file that imports one of them, as test_run_tests checks
# (one that skips without them would otherwise pass under the host Python having run nothing).
VENV_MODULES = frozenset(f"tools.steamwoven_ui.test_{name}" for name in (
    "family_backdrop", "schematic", "schematic_surface", "sheet_backdrop", "tab_fit", "tab_render_check"))
# The slowest modules start first, so none of them is left to run alone at the end.
SLOW_FIRST = ("tools.local_dev.test_run_queue", "tools.steamwoven_ui.test_sheet_parts", "tools.steamwoven_ui.test_tone_check",
              "tools.steamwoven_ui.test_ring_button_kit")


def modules() -> list[str]:
    found = [f"{folder.replace('/', '.')}.{path.stem}" for folder in TEST_FOLDERS for path in (ROOT / folder).glob("test_*.py")]
    return sorted([*found, *EXTRA_MODULES])


def resolve(name: str) -> str:
    """A full module name from what the caller typed: a stem, a file path or the name itself."""
    name = Path(name).stem if name.endswith(".py") else name
    if name.startswith("tools."):
        return name
    return next((full for full in modules() if full.rsplit(".", 1)[1] == name), f"tools.local_dev.{name}")


def run_module(name: str, python: str) -> tuple[str, int, float, str]:
    started = time.monotonic()
    done = subprocess.run([python, "-B", "-m", "unittest", name], cwd=ROOT, capture_output=True, text=True,
                          env={**os.environ, "PYTHONDONTWRITEBYTECODE": "1"})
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
    names.sort(key=lambda n: SLOW_FIRST.index(n) if n in SLOW_FIRST else len(SLOW_FIRST))
    with ThreadPoolExecutor(max_workers=max(1, args.jobs)) as pool:
        for name, code, seconds, output in pool.map(lambda n: run_module(n, venv_python if n in VENV_MODULES else sys.executable), names):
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
