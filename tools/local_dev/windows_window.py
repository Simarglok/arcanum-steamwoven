"""ARC-DEV-6656: does the exported Windows game's window cover the screen? Seen from outside, on GitHub's Windows machine, without original data.

    python3 -B tools/local_dev/windows_window.py [-- ARGUMENT...]    (the arguments go to the game's start as they are)

.github/workflows/daily.yml runs it on what windows_export.py exported. The moments checked: a first start (no settings file), the
way back from a window with F11, Play after Escape made it a window, and the return from another program. At each the window must have
no title bar, reach every edge of the screen and lie above the taskbar. The folder artifacts/windows-window keeps the report (report.txt, with the game's exit codes) and the game's logs, with
every path taken out, because anyone can read an artifact of a public repository.
"""
from __future__ import annotations

from collections.abc import Callable, Iterable
import ctypes
from dataclasses import dataclass
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(ROOT), str(ROOT / "tools" / "research")]
import dat_probe  # noqa: E402
from tools.local_dev.windows_export import GAME  # noqa: E402

OUT = ROOT / "artifacts" / "windows-window"
SCREEN = (1920, 1080)
WAIT_SECONDS, HOLD_SECONDS = 45.0, 2.0  # how long a state may take to come, and how long it must then last
WINDOW_CLASS = "Engine"  # Godot's
CAPTION = 0xC00000  # WS_CAPTION
MENU_OPEN = "ARC-UI-011 main menu open"  # the game's log line that says Play has led into the game
REFUSED = "separate rendering thread not applied"  # its log line with a graphics driver that crashes with it
PASS = "windows_window: PASS"  # github_tests.py looks for it in the job's log
ESCAPE, F11, ENTER, ALT, TAB, NEXT_PAGE, PAGE_BEFORE = 0x1B, 0x7A, 0x0D, 0x12, 0x09, ord("E"), ord("Q")  # the last two: the launcher's own
Rect = tuple[int, int, int, int]
# A space or a bracket belongs to the path when a further folder follows it (`Program Files (x86)\\x`); rather too much is taken out than too little.
UNKNOWN_PATH = re.compile(r"""(?:\b[A-Za-z]:[\\/]|\\\\[\w.?-]+\\)(?:[^\s"'<>|\])]|[ \])](?=[^"'<>|:=\r\n]*[\\/]))*""")


@dataclass(frozen=True)
class Seen:
    """What the system says about the game's window. `above`: the window class met at the middle of the top edge and along the bottom edge."""
    screen: tuple[int, int]
    rect: Rect | None = None  # left, top, right, bottom; None: the game has no visible window
    style: int = 0
    foreground: str = ""
    above: tuple[str, ...] = ()

    @property
    def caption(self) -> bool:
        return self.style & CAPTION == CAPTION


def faults(seen: Seen) -> list[str]:
    """Why the window does not cover the screen; empty when it does. One larger than the screen covers it: Godot's window without borders is two pixels higher."""
    if seen.rect is None:
        return ["the game has no window"]
    left, top, right, bottom = seen.rect
    found = ["it has a title bar"] if seen.caption else []
    if left > 0 or top > 0 or right < seen.screen[0] or bottom < seen.screen[1]:
        found.append("it does not reach every edge of the screen")
    if over := sorted({name for name in seen.above if name != WINDOW_CLASS}):
        found.append(f"above it at the screen's edge: {', '.join(over)}")
    if seen.foreground != WINDOW_CLASS:
        found.append(f"in front is {seen.foreground or 'nothing'}, not the game")
    return found


def without_paths(text: str, known: Iterable[tuple[str, str]] = ()) -> str:
    """The text with the known folders by a name and every other full path as <path>."""
    for folder, name in sorted(known, key=lambda one: -len(one[0])):
        if folder:
            text = re.sub(re.escape(folder).replace(r"\\", "/").replace("/", r"[\\/]+"), lambda _: name, text, flags=re.IGNORECASE)
    return UNKNOWN_PATH.sub("<path>", text)


def wait(good: Callable[[], bool], seconds: float = WAIT_SECONDS) -> bool:
    end = time.monotonic() + seconds
    while not good():
        if time.monotonic() > end:
            return False
        time.sleep(0.2)
    return True


class Desktop:
    """The calls of user32.dll the check needs."""

    def __init__(self) -> None:
        from ctypes import wintypes
        self.types, self.user = wintypes, ctypes.WinDLL("user32", use_last_error=True)  # type: ignore[attr-defined]
        user = self.user
        user.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))  # real pixels
        user.GetWindowLongPtrW.argtypes, user.GetWindowLongPtrW.restype = [wintypes.HWND, ctypes.c_int], ctypes.c_ssize_t
        user.WindowFromPoint.argtypes, user.WindowFromPoint.restype = [wintypes.POINT], wintypes.HWND
        user.GetAncestor.argtypes, user.GetAncestor.restype = [wintypes.HWND, wintypes.UINT], wintypes.HWND
        user.GetForegroundWindow.restype = wintypes.HWND
        user.GetClassNameW.argtypes = [wintypes.HWND, wintypes.LPWSTR, ctypes.c_int]
        user.GetWindowRect.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.RECT)]
        user.IsWindowVisible.argtypes = [wintypes.HWND]

    def screen(self) -> tuple[int, int]:
        return self.user.GetSystemMetrics(0), self.user.GetSystemMetrics(1)

    def set_screen(self, width: int, height: int) -> None:
        mode = ctypes.create_string_buffer(220)  # DEVMODEW: dmSize at 68, dmFields at 72, dmPelsWidth and dmPelsHeight at 172 and 176
        for offset, value, size in ((68, 220, 2), (72, 0x80000 | 0x100000, 4), (172, width, 4), (176, height, 4)):
            mode[offset:offset + size] = value.to_bytes(size, "little")
        self.user.ChangeDisplaySettingsW(mode, 0)

    def name(self, window: int | None) -> str:
        text = ctypes.create_unicode_buffer(128)
        self.user.GetClassNameW(window, text, 128)
        return text.value

    def game(self) -> int | None:
        found: list[int] = []

        def each(window: int, _: int) -> bool:
            if self.user.IsWindowVisible(window) and self.name(window) == WINDOW_CLASS:
                found.append(window)
            return True
        self.user.EnumWindows(ctypes.WINFUNCTYPE(self.types.BOOL, self.types.HWND, self.types.LPARAM)(each), 0)  # type: ignore[attr-defined]
        return found[0] if found else None

    def see(self) -> Seen:
        width, height = self.screen()
        window = self.game()
        if window is None:
            return Seen((width, height))
        box = self.types.RECT()
        self.user.GetWindowRect(window, ctypes.byref(box))
        points = ((width // 2, 5), (5, height - 5), (width // 2, height - 5), (width - 5, height - 5))
        above = tuple(self.name(self.user.GetAncestor(self.user.WindowFromPoint(self.types.POINT(x, y)), 2)) for x, y in points)
        return Seen((width, height), (box.left, box.top, box.right, box.bottom), self.user.GetWindowLongPtrW(window, -16) & 0xFFFFFFFF,
                    self.name(self.user.GetForegroundWindow()), above)

    def press(self, *codes: int) -> None:
        for code in codes:
            self.user.keybd_event(code, 0, 0, 0)
            time.sleep(0.1)
        for code in reversed(codes):
            self.user.keybd_event(code, 0, 2, 0)


def game_folder(root: Path) -> None:
    """A folder the launcher takes for the original game: the names it looks for, with nothing of the original in them."""
    (root / "modules").mkdir(parents=True)
    (root / "data" / "proto").mkdir(parents=True)
    empty = dat_probe.make_archive([(b"readme.txt", 1, 0, b"synthetic")])
    for name in ("tig.dat", "arcanum1.dat", "arcanum2.dat", "modules/Arcanum.dat"):
        (root / name).write_bytes(empty)
    for number in range(1, 1500):
        (root / "data" / "proto" / f"{number:06d} - synthetic.pro").write_bytes(b"synthetic")


class Check:
    def __init__(self, desktop: Desktop, work: Path, arguments: list[str]) -> None:
        self.desktop, self.work, self.arguments = desktop, work, arguments
        self.settings = work / "arcanum.cfg"
        self.lines: list[str] = []
        self.failed = False
        self.process: subprocess.Popen[bytes] | None = None
        self.log = work / "none"

    def say(self, line: str) -> None:
        self.lines.append(line)
        print(line, flush=True)

    def fail(self, line: str) -> None:
        self.failed = True
        self.say(f"FAIL {line}")

    def start(self, name: str) -> None:
        self.log = self.work / f"{name}.log"
        with self.log.open("wb") as output:
            self.process = subprocess.Popen([str(GAME), *self.arguments], stdout=output, stderr=subprocess.STDOUT,
                                            env={**os.environ, "LAUNCHER_SETTINGS_TEST_PATH": str(self.settings), "APPDATA": str(self.work / "appdata")})

    def stop(self) -> None:
        if self.process is None:
            return
        code = self.process.poll()
        if code is None:
            self.process.kill()
            try:
                self.say(f"{self.log.stem}: the check ended the game, exit code {self.process.wait(30)}")
            except subprocess.TimeoutExpired:
                self.fail(f"{self.log.stem}: the game could not be ended")
        else:
            self.fail(f"{self.log.stem}: the game ended by itself, exit code {code} ({code & 0xFFFFFFFF:#x})")
        self.process = None
        wait(lambda: self.desktop.game() is None, 10)

    def covers(self, moment: str) -> None:
        """Waits until the window covers the screen, then looks again: a title bar may come back a moment later."""
        wait(lambda: not faults(self.desktop.see()) or self.process is not None and self.process.poll() is not None)
        time.sleep(HOLD_SECONDS)
        seen = self.desktop.see()
        wrong = faults(seen)
        self.say(f"{moment}: {seen}")
        if wrong:
            self.fail(f"{moment}: {'; '.join(wrong)}")
        else:
            self.say(f"ok   {moment}")

    def becomes_a_window(self, name: str, *keys: int) -> None:
        """Without this the way back to the whole screen would show nothing."""
        for key in keys:
            self.desktop.press(key)
            time.sleep(0.5)
        if not wait(lambda: self.desktop.see().caption, 10):
            self.fail(f"{name} did not make it a window")
        time.sleep(HOLD_SECONDS)

    def run(self) -> None:
        self.desktop.set_screen(*SCREEN)
        if not wait(lambda: self.desktop.screen() == SCREEN, 10):
            self.fail(f"the machine's screen is {self.desktop.screen()}, not {SCREEN}")
            return
        self.start("first-start")
        self.covers("a first start")
        self.stop()

        # The separate rendering thread is on and refused with OpenGL: a game that restarted for it would end here by itself (#6655).
        folder = self.work / "synthetic-game"
        game_folder(folder)
        self.settings.write_text("launcher=" + json.dumps({"schema": 1, "gameRoot": str(folder), "gameSource": "other", "showAtStart": True,
                                                          "separateRenderThread": True}) + "\n", encoding="utf-8")
        self.start("play")
        self.covers("the launcher's start")
        self.becomes_a_window("F11", F11)
        self.desktop.press(F11)
        self.covers("F11 back from a window")
        self.becomes_a_window("Escape", ESCAPE, ESCAPE)  # the first goes to Quit, the second leaves fullscreen until Play
        for key in (NEXT_PAGE, PAGE_BEFORE):  # and the focus is on Play again
            self.desktop.press(key)
            time.sleep(0.5)
        self.desktop.press(ENTER)
        if not wait(lambda: MENU_OPEN in self.log.read_text(encoding="utf-8", errors="replace")):
            self.fail("Play did not open the main menu")
        if REFUSED not in self.log.read_text(encoding="utf-8", errors="replace"):
            self.fail("the game did not say that it refuses the separate rendering thread")
        self.covers("Escape and Play")

        other = subprocess.Popen(["notepad"])
        if not wait(lambda: self.desktop.see().foreground not in ("", WINDOW_CLASS), 20):
            self.fail("no other program came to the front, so there is no return from one")
        time.sleep(HOLD_SECONDS)
        self.desktop.press(ALT, TAB)
        self.covers("the return from another program")
        other.kill()
        self.stop()


def keep(work: Path, lines: list[str]) -> None:
    """The report and the game's logs as the artifact holds them."""
    known = [(str(work), "<work>"), (str(GAME.parent), "<game>"), (str(ROOT), "<checkout>"), *((os.environ.get(name, ""), f"<{name}>") for name in ("APPDATA", "LOCALAPPDATA", "USERPROFILE", "RUNNER_TEMP"))]
    OUT.mkdir(parents=True, exist_ok=True)
    (OUT / "report.txt").write_text(without_paths("\n".join(lines) + "\n", known), encoding="utf-8")
    for log in (*work.glob("*.log"), *(work / "appdata").rglob("*.log")):  # the second: what a game that started itself again wrote
        name = log.name if log.parent == work else "user-" + log.name
        (OUT / name).write_text(without_paths(log.read_text(encoding="utf-8", errors="replace"), known), encoding="utf-8")


def main(arguments: list[str]) -> int:
    if arguments and arguments[0] != "--":
        print("usage: windows_window.py [-- ARGUMENT...]", file=sys.stderr)
        return 2
    if sys.platform != "win32" or not GAME.is_file():
        print("windows_window: FAIL it needs Windows and the game windows_export.py exports", file=sys.stderr)
        return 2
    with tempfile.TemporaryDirectory(prefix="windows-window-", ignore_cleanup_errors=True) as folder:
        check = Check(Desktop(), Path(folder).resolve(), arguments[1:])
        check.say(f"the game's arguments: {arguments[1:]}")
        try:
            check.run()
        except Exception as error:  # noqa: BLE001  the report must be kept, and a check that broke has not passed
            check.fail(f"the check broke: {error!r}")
        finally:
            check.stop()
            keep(check.work, check.lines)
    print("windows_window: FAIL" if check.failed else PASS)
    return int(check.failed)


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
