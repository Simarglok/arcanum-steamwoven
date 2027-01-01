"""ARC-DEV-7039: does the Linux package start on a clean system? On GitHub's Linux machine, without original data.

    python3 -B tools/local_dev/linux_start.py

.github/workflows/daily.yml runs it on the archive linux_export.py made. In a container of a clean Ubuntu, with only the libraries of LIBRARIES,
an ordinary user unpacks the archive and starts the game on a virtual display drawn in software: a first start (the launcher's first screen),
then one that finds a game Steam has on another disk by itself, a start with a game folder whose names are in capitals, and the game's own start check with it
(launcher, Play, main menu). An Ubuntu 20.04, which has the C library of the Steam Runtime, opens the launcher too, without a display. artifacts/linux-start keeps the
report, the game's logs and the pictures; anyone can read them, and they show only the project's own screens.
Docs: docs/workflow/packaging.md#the-linux-package-arc-dev-7039.
"""
from __future__ import annotations

import json
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import time
import zlib

ROOT = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(ROOT), str(ROOT / "tools" / "research")]
from tools.local_dev import linux_package, release_check  # noqa: E402
from tools.local_dev.linux_export import ARCHIVE, REPORT as OUT  # noqa: E402
from tools.local_dev.windows_window import game_folder  # noqa: E402

UBUNTU = "ubuntu:24.04@sha256:541f4bc68ba6724c7bbf055e3f8e9fd1be134f690a5521a22e7904249ed82f09"
OLDEST = "ubuntu:20.04@sha256:8feb4d8ca5354def3d8fce243717141ce31e2c428701f6682bd2fafe15388214"  # glibc 2.31, as in the Steam Runtime 3
# What the game needs of a system, as the packages of Ubuntu 24.04 are called: every desktop has them. The display is added for the check.
LIBRARIES = ("libgl1 libglx-mesa0 libgl1-mesa-dri libx11-6 libxcursor1 libxext6 libxi6 libxinerama1 libxrandr2 libxrender1 libxkbcommon0 "
             "libfontconfig1 libstdc++6 libssl3t64").split()
OLDEST_LIBRARIES = "libfontconfig1 libstdc++6 libssl1.1".split()  # without a display
DISPLAY = ["xvfb"]
PLAYER, HOME = "1000:1000", "/home/player"
GAME = f"{HOME}/{linux_package.NAME}"
OTHER_DISK, DATA_HOME = "/media/card", "/media/data"  # each a file system of its own
USER = "Arcanum Steamwoven Game"
SCREEN = (1280, 800)
UPDATE_TEST, UPDATE_SECONDS = "Linux_TheBuiltPackageIsTaken", 300  # builds the test project first
START_SECONDS, INSTALL_SECONDS, SHOW_SECONDS = 60, 180, 3.0
LAUNCHER_OPEN, LAUNCHER_READY = "ARC-UI-014 launcher open reason=", "folder=Ready canPlay=True"
MENU_OPEN, START_CHECK = "ARC-UI-011 main menu open", "ARC-DEV-4710 start check launcher PASS"
SOFTWARE = re.compile(r"^OpenGL API .*llvmpipe", re.MULTILINE)
BROKEN = re.compile(r"Unhandled exception|handle_crash|^\s*at Arcanum\.|DllNotFoundException|cannot open shared object", re.MULTILINE)
# Starts the game, its log written line by line, and ends this one child as a desktop does, when the check makes the stop file or the time is up.
START = ('stdbuf -oL "{program}" {arguments} & child=$!; left={seconds}; while [ ! -e "{stop}" ] && [ "$left" -gt 0 ] && [ -d "/proc/$child" ]; do sleep 1; left=$((left - 1)); done; '
         'kill -TERM "$child" 2>/dev/null; wait "$child"')
PASS = "linux_start: PASS"  # github_tests.py looks for it in the job's log


def picture(data: bytes) -> tuple[int, int, bytes]:
    """The RGB pixels of Xvfb's screen file (X11's window dump: 32 bits a pixel, blue first)."""
    header, _, form, depth, width, height = struct.unpack_from(">6I", data)
    bits, line, colours = struct.unpack_from(">I", data, 44)[0], struct.unpack_from(">I", data, 48)[0], struct.unpack_from(">I", data, 76)[0]
    if (form, depth, bits) != (2, 24, 32):
        raise ValueError(f"not a screen of 24 bits: format {form}, depth {depth}, {bits} bits")
    start = header + 12 * colours
    rows = bytearray()
    for row in range(height):
        pixels = data[start + row * line:start + row * line + width * 4]
        if len(pixels) != width * 4:
            raise ValueError("a cut-off screen file")
        part = bytearray(width * 3)
        part[0::3], part[1::3], part[2::3] = pixels[2::4], pixels[1::4], pixels[0::4]
        rows += part
    return width, height, bytes(rows)


def png(width: int, height: int, pixels: bytes) -> bytes:
    def part(kind: bytes, body: bytes) -> bytes:
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))
    rows = b"".join(b"\0" + pixels[row * width * 3:(row + 1) * width * 3] for row in range(height))
    return b"\x89PNG\r\n\x1a\n" + part(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)) + part(b"IDAT", zlib.compress(rows)) + part(b"IEND", b"")


def drawn(pixels: bytes) -> bool:
    """Something is on the screen: many colours, not one empty window."""
    return len({pixels[at:at + 3] for at in range(0, len(pixels) - 2, 3 * 37)}) >= 32


def missing_libraries(listing: str) -> list[str]:
    """The libraries `ldd` did not find, without the one .NET does not need; the listing names each file on a line of its own first."""
    found, file = [], ""
    for line in listing.splitlines():
        if line.startswith("FILE "):
            file = line[5:].rsplit("/", 1)[-1]
        elif "not found" in line:
            name = line.split()[0]
            if name not in linux_package.OPTIONAL.get(file, ()):
                found.append(f"{file} needs {name}")
    return found


class Box:
    """A container with a clean system, which this check started and removes."""

    def __init__(self, image: str, shared: Path) -> None:
        self.id = docker("run", "--detach", "--volume", f"{shared}:/shared", "--volume", f"{ARCHIVE.parent}:/download:ro", "--tmpfs", f"{OTHER_DISK}:mode=1777",
                         "--tmpfs", f"{DATA_HOME}:mode=1777", image, "sleep", "1800", seconds=INSTALL_SECONDS).strip()

    def root(self, *command: str, seconds: float = 60) -> str:
        return docker("exec", self.id, *command, seconds=seconds)

    def player(self, script: str, **variables: str) -> list[str]:
        """The command that runs the shell script as the ordinary user in the home folder."""
        names = {"HOME": HOME, "DISPLAY": ":99", "LANG": "C.UTF-8", **variables}
        return ["docker", "exec", "--user", PLAYER, "--workdir", HOME, *(part for name, value in names.items() for part in ("--env", f"{name}={value}")), self.id, "sh", "-c", script]

    def install(self, packages: list[str]) -> None:
        line = f"apt-get update -q && apt-get install -q -y --no-install-recommends {' '.join(packages)}"
        for left in (2, 1, 0):  # a mirror may hang: cut off and tried again
            try:
                self.root("timeout", "-k", "5", str(INSTALL_SECONDS), "env", "DEBIAN_FRONTEND=noninteractive", "sh", "-c", line, seconds=INSTALL_SECONDS + 20)
                break
            except CheckError:
                if not left:
                    raise
        self.root("install", "-d", "-o", "1000", "-g", "1000", HOME)

    def unpack(self) -> None:
        run(self.player(f'tar -xzf "/download/{ARCHIVE.name}"'), 120)

    def remove(self) -> None:
        subprocess.run(["docker", "rm", "--force", self.id], capture_output=True, check=False, timeout=60)


class CheckError(Exception):
    pass


def run(command: list[str], seconds: float) -> str:
    try:
        done = subprocess.run(command, capture_output=True, text=True, errors="replace", timeout=seconds, check=False)
    except (OSError, subprocess.TimeoutExpired) as error:
        raise CheckError(f"{' '.join(command[:3])} did not end: {type(error).__name__}") from error
    if done.returncode != 0:
        raise CheckError(f"{' '.join(command[:3])} failed with {done.returncode}: {(done.stderr or done.stdout).strip()[-600:]}")
    return done.stdout


def docker(*arguments: str, seconds: float) -> str:
    return run(["docker", *arguments], seconds)


class Check:
    def __init__(self, work: Path) -> None:
        self.work, self.lines, self.failed = work, [], False
        self.shared = work / "shared"
        self.shared.mkdir()
        self.shared.chmod(0o777)

    def say(self, line: str) -> None:
        self.lines.append(line)
        print(line, flush=True)

    def expect(self, good: bool, what: str) -> None:
        self.failed |= not good
        self.say(f"{'ok  ' if good else 'FAIL'} {what}")

    def start(self, box: Box, name: str, wanted: str, arguments: str = "", shot: bool = True, ends: bool = False, **variables: str) -> str:
        """Starts the game until its log says `wanted`, photographs the screen, and has it ended; gives the log."""
        log = self.work / f"{name}.log"
        script = START.format(program=f"{GAME}/{linux_package.EXECUTABLE}", arguments=arguments, stop=f"/shared/stop-{name}", seconds=START_SECONDS + 15)
        with log.open("wb") as output:
            process = subprocess.Popen(box.player(script, **variables), stdout=output, stderr=subprocess.STDOUT)
            end = time.monotonic() + START_SECONDS
            while (missing := wanted not in log.read_text(encoding="utf-8", errors="replace")) and process.poll() is None and time.monotonic() < end:
                time.sleep(0.5)
            if shot and not missing:
                time.sleep(SHOW_SECONDS)
                width, height, pixels = picture((self.shared / "Xvfb_screen0").read_bytes())
                (OUT / f"{name}.png").write_bytes(png(width, height, pixels))
                self.expect((width, height) == SCREEN and drawn(pixels), f"{name}: the screen shows a picture ({name}.png)")
            if not ends:
                self.expect(process.poll() is None, f"{name}: the game goes on running")
            (self.shared / f"stop-{name}").touch()
            code = process.wait(START_SECONDS + 30)
        text = log.read_text(encoding="utf-8", errors="replace")
        self.expect(wanted in text, f"{name}: the log says {wanted!r}")
        self.expect(not BROKEN.search(text), f"{name}: no crash and no missing library in the log (exit code {code})")
        if shot:
            self.expect(SOFTWARE.search(text) is not None, f"{name}: drawn with OpenGL in software")
        return text

    def files(self, box: Box, folder: str) -> list[str]:
        return sorted(run(box.player(f'cd "{folder}" 2>/dev/null && find . -type f -printf "%m %s %P\\n" || true'), 60).splitlines())

    def ubuntu(self, box: Box) -> None:
        box.install([*LIBRARIES, *DISPLAY])
        box.unpack()
        before = self.files(box, GAME)
        self.expect(any(line.startswith("755 ") and line.endswith(linux_package.EXECUTABLE) for line in before)
                    and sum(line.startswith("755 ") and line.endswith(("ffmpeg/ffmpeg", "ffmpeg/ffprobe")) for line in before) == 2, "the unpacked programs are executable")
        listing = run(box.player(f"""find "{GAME}" -type f \\( -perm -100 -o -name '*.so' \\) | while read -r file; do echo "FILE $file"; ldd "$file" 2>&1 || true; done"""), 60)  # a file without libraries ends ldd with 1, and the loop with it when the disk names it last
        (OUT / "libraries.txt").write_text(listing, encoding="utf-8")
        lost = missing_libraries(listing)
        self.expect(not lost and "FILE " in listing, f"every library of every native file is there {lost or ''}".rstrip())
        for program in ("ffmpeg", "ffprobe"):
            self.expect("Lesser General Public" in run(box.player(f'"{GAME}/ffmpeg/{program}" -L'), 30), f"{program} starts")
        docker("exec", "--detach", box.id, "Xvfb", ":99", "-screen", "0", f"{SCREEN[0]}x{SCREEN[1]}x24", "-fbdir", "/shared", "-nolisten", "tcp", seconds=30)
        end = time.monotonic() + 20
        while not (self.shared / "Xvfb_screen0").is_file() and time.monotonic() < end:
            time.sleep(0.2)
        box.root("chmod", "a+r", "/shared/Xvfb_screen0")

        self.start(box, "first-start", LAUNCHER_OPEN)
        home = self.files(box, HOME)
        own = [line.split(" ", 2)[2] for line in home if not line.split(" ", 2)[2].startswith(f"{linux_package.NAME}/")]
        self.expect(any(name.startswith(f".local/share/{USER}/logs/") for name in own) and not any(USER in name or "rcanum" in name for name in own if not name.startswith(f".local/share/{USER}/")),
                    f"the game writes its own files only into ~/.local/share/{USER}")

        # Another file system for the game's files, in capitals, and a third one for the player's.
        source = self.shared / "synthetic"
        game_folder(source)
        for path in sorted(source.rglob("*"), key=lambda one: -len(one.parts)):
            path.rename(path.with_name(path.name.upper()))
        # A memory card with a library of Steam, known only from Steam's own list; the home folder of the first start is used, which stored no folder.
        steam, library = f"{HOME}/.local/share/Steam", f"{OTHER_DISK}/SteamLibrary"
        (self.shared / "libraryfolders.vdf").write_text('"libraryfolders"\n{\n' + "".join(f'\t"{number}"\n\t{{\n\t\t"path"\t\t"{path}"\n\t}}\n' for number, path in enumerate((steam, library))) + "}\n", encoding="utf-8")
        run(box.player(f'mkdir -p "{steam}/steamapps" "{library}/steamapps/common" "{HOME}/.steam" && cp /shared/libraryfolders.vdf "{steam}/steamapps/" && ln -s "{steam}" "{HOME}/.steam/steam" '
                       f'&& cp -r /shared/synthetic "{library}/steamapps/common/Arcanum"'), 60)
        text = self.start(box, "steam-library", LAUNCHER_OPEN)
        self.expect(LAUNCHER_READY in text and text.count("ARC-DEV-046 game folder candidate") == 1, "the launcher finds Steam's copy on a memory card by itself, once")
        settings = {"schema": 1, "gameRoot": f"{OTHER_DISK}/ARCANUM", "gameSource": "other", "showAtStart": True}
        (self.shared / "arcanum.cfg").write_text("launcher=" + json.dumps(settings) + "\n", encoding="utf-8")
        run(box.player(f'cp -r /shared/synthetic "{OTHER_DISK}/ARCANUM" && mkdir -p "{DATA_HOME}/{USER}" && cp /shared/arcanum.cfg "{DATA_HOME}/{USER}/"'), 60)
        others = self.files(box, f"{OTHER_DISK}/ARCANUM")
        text = self.start(box, "launcher", LAUNCHER_OPEN, XDG_DATA_HOME=DATA_HOME)
        self.expect(LAUNCHER_READY in text, "the launcher takes a game folder in capitals on another disk")
        # Its later parts need the texts and the map of the original, so the game ends it as failed behind the menu.
        check = self.start(box, "start-check", MENU_OPEN, "-- --native-smoke", shot=False, ends=True, LAUNCHER_SETTINGS_TEST_PATH=f"{DATA_HOME}/{USER}/arcanum.cfg", XDG_DATA_HOME=DATA_HOME)
        self.expect(START_CHECK in check, "the start check's launcher part passed: the folder was found and Play started the game")
        self.expect("user=" + DATA_HOME in check, "the user folder follows XDG_DATA_HOME")
        self.expect(self.files(box, f"{OTHER_DISK}/ARCANUM") == others, "the game folder is only read")
        self.expect(self.files(box, GAME) == before, "nothing is written beside the program")

    def oldest(self, box: Box) -> None:
        box.install(OLDEST_LIBRARIES)
        box.unpack()
        self.start(box, "c-library-2.31", LAUNCHER_OPEN, "--headless", shot=False)

    def content(self) -> None:
        """What is inside the archive, as for a package that is published."""
        folder = self.work / "unpacked"
        run(["tar", "-xzf", str(ARCHIVE), "-C", str(folder.parent), "--one-top-level=unpacked"], 120)
        product = folder / linux_package.NAME
        commit = re.search(r"^commit ([0-9a-f]{40})$", (product / "BUILD.txt").read_text(encoding="utf-8"), re.MULTILINE)
        found = release_check.check_product(product, "linux", commit[1] if commit else "", release_check.Identity.of_this_machine(ROOT))
        self.expect(not found and commit is not None and [path.name for path in folder.iterdir()] == [linux_package.NAME], f"only the known files are in the archive {found or ''}".rstrip())
        self.say(linux_package.check_native(product))
        answer = subprocess.run(["dotnet", "test", "tests/Arcanum.Session.Tests", "--nologo", "--logger", "console;verbosity=normal", "--filter", f"FullyQualifiedName~{UPDATE_TEST}"],
                                cwd=ROOT, env={**os.environ, "ARC_LINUX_PACKAGE": str(ARCHIVE)}, capture_output=True, text=True, errors="replace", timeout=UPDATE_SECONDS, check=False)
        (OUT / "update.txt").write_text(answer.stdout + answer.stderr, encoding="utf-8")
        # A test that skips itself ends well too, so its own line is asked for.
        self.expect(answer.returncode == 0 and f"Passed {UPDATE_TEST}" in answer.stdout, "the launcher's update takes the package (update.txt)")
        shutil.copyfile(product / "BUILD.txt", OUT / "BUILD.txt")


def main() -> int:
    if sys.platform != "linux" or not ARCHIVE.is_file():
        print("linux_start: FAIL it needs GitHub's Linux machine and the archive linux_export.py makes", file=sys.stderr)
        return 2
    OUT.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="linux-start-", ignore_cleanup_errors=True) as folder:
        check = Check(Path(folder))
        boxes: list[Box] = []
        try:
            check.content()
            for image, part in ((UBUNTU, check.ubuntu), (OLDEST, check.oldest)):
                check.say(f"in {image}")
                boxes.append(Box(image, check.shared))
                part(boxes[-1])
        except Exception as error:  # noqa: BLE001  the report must be kept, and a check that broke has not passed
            check.expect(False, f"the check broke: {error!r}")
        finally:
            for box in boxes:
                box.remove()
            (OUT / "report.txt").write_text("\n".join(check.lines) + "\n", encoding="utf-8")
            for log in check.work.glob("*.log"):
                shutil.copyfile(log, OUT / log.name)
    print("linux_start: FAIL" if check.failed else PASS)
    return int(check.failed)


if __name__ == "__main__":
    raise SystemExit(main())
