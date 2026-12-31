"""ARC-DEV-6662: installs a package of the runner's Ubuntu in a GitHub job, within minutes or not at all.

    python3 -B tools/local_dev/apt_install.py --package ffmpeg

The runner's first package mirror sometimes gives 20 to 130 KB/s, and one slow download used up the job's 20 minutes. So the download has a
short limit and is tried again from the other mirrors of the runner's own list; apt keeps what it already has. The packages are the signed
ones of the same Ubuntu from every mirror. When no try is in time, or a program of the package is missing afterwards, the exit code is 1:
the tests that need the program would skip themselves, and a job without them must not be green.
docs/workflow/toolchain.md#tests-on-github-arc-dev-5855
"""
from __future__ import annotations

import argparse
from pathlib import Path
import re
import shutil
import subprocess
import sys
import time
from typing import Callable, Sequence

PROGRAMS = {"ffmpeg": ("ffmpeg", "ffprobe"), "imagemagick": ("magick",)}  # package -> the programs the tests look for
MIRRORS = Path("/etc/apt/apt-mirrors.txt")  # the runner image's list, one `URL<tab>priority:N` a line
PRIORITY = re.compile(r"\bpriority:(\d+)")  # apt asks the lowest number first: the mirror of the runner's cloud, Azure or EC2
TRIES = ((60, True), (90, False), (90, True))  # seconds for index and packages together, and whether the runner's first mirror is in the list
UNPACK_SECONDS = 90  # without network; 17 s for FFmpeg and its 80 libraries
Run = Callable[[Sequence[str], float, str | None], int]


def run(command: Sequence[str], seconds: float, text: str | None = None) -> int:
    """As root, ended after its time by `timeout`, which may end a root process; 124 or 137 then."""
    return subprocess.run(["sudo", "timeout", "-k", "5", f"{seconds:.0f}", *command], input=text, text=True, stdout=subprocess.DEVNULL if text else None).returncode


def without_first(mirrors: str) -> str:
    """The list without the mirror apt asks first, whatever its name; unchanged when it is the only one."""
    lines = mirrors.splitlines(True)
    listed = [line for line in lines if line.strip() and not line.startswith("#")]
    if len(listed) < 2:
        return mirrors
    first = min(listed, key=lambda line: int(found[1]) if (found := PRIORITY.search(line)) else sys.maxsize)
    return "".join(line for line in lines if line is not first)


def download(package: str, seconds: float, call: Run, clock: Callable[[], float]) -> bool:
    end = clock() + seconds
    for command in (("apt-get", "update", "-q"), ("apt-get", "install", "-q", "-y", "--no-install-recommends", "--download-only", package)):
        left = end - clock()
        if left < 1 or call(command, left, None) != 0:
            return False
    return True


def install(package: str, call: Run = run, mirrors: Path = MIRRORS, clock: Callable[[], float] = time.monotonic,
            which: Callable[[str], str | None] = shutil.which) -> int:
    listed = mirrors.read_text(encoding="utf-8") if mirrors.is_file() else None
    for number, (seconds, whole) in enumerate(TRIES, 1):
        if listed is not None and number > 1:
            call(("tee", str(mirrors)), 5, listed if whole else without_first(listed))
        start = clock()
        done = download(package, seconds, call, clock)
        print(f"apt_install: {package}, download {number} of {len(TRIES)}: {'done' if done else 'FAILED'} after {clock() - start:.0f} s (limit {seconds} s)", flush=True)
        if done:
            break
    else:
        print(f"apt_install FAIL: {package} could not be downloaded; this says nothing about the commit", flush=True)
        return 1
    if call(("apt-get", "install", "-q", "-y", "--no-install-recommends", "--no-download", package), UNPACK_SECONDS, None) != 0:
        print(f"apt_install FAIL: {package} could not be unpacked", flush=True)
        return 1
    missing = [program for program in PROGRAMS[package] if which(program) is None]
    if missing:
        print(f"apt_install FAIL: {package} is installed without {', '.join(missing)}", flush=True)
        return 1
    print(f"apt_install PASS {package}", flush=True)
    return 0


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--package", required=True, choices=sorted(PROGRAMS))
    sys.exit(install(parser.parse_args().package))
