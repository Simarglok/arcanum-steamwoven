"""ARC-UI-6650: measures the exported Windows game's window from outside, on GitHub's Windows machine."""
from __future__ import annotations

import argparse
import ctypes
import json
import os
import subprocess
import sys
import time
from ctypes import wintypes
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "research"))
import dat_probe  # noqa: E402

u = ctypes.WinDLL("user32", use_last_error=True)
u.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))
u.GetWindowLongPtrW.restype = ctypes.c_ssize_t
u.WindowFromPoint.argtypes = [wintypes.POINT]
u.WindowFromPoint.restype = wintypes.HWND
u.GetForegroundWindow.restype = wintypes.HWND
u.FindWindowW.restype = wintypes.HWND
u.GetAncestor.restype = wintypes.HWND
PROC = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)


class DEVMODE(ctypes.Structure):
    _fields_ = [("name", wintypes.WCHAR * 32), ("spec", wintypes.WORD), ("ver", wintypes.WORD), ("size", wintypes.WORD), ("extra", wintypes.WORD),
                ("fields", wintypes.DWORD), ("x", wintypes.LONG), ("y", wintypes.LONG), ("orient", wintypes.DWORD), ("fixed", wintypes.DWORD),
                ("color", wintypes.SHORT), ("duplex", wintypes.SHORT), ("yres", wintypes.SHORT), ("tt", wintypes.SHORT), ("collate", wintypes.SHORT),
                ("form", wintypes.WCHAR * 32), ("logpix", wintypes.WORD), ("bpp", wintypes.DWORD), ("w", wintypes.DWORD), ("h", wintypes.DWORD),
                ("flags", wintypes.DWORD), ("freq", wintypes.DWORD), ("rest", wintypes.DWORD * 8)]


def screen_size():
    return u.GetSystemMetrics(0), u.GetSystemMetrics(1)


def set_screen(w, h):
    mode = DEVMODE(); mode.size = ctypes.sizeof(DEVMODE); mode.fields = 0x80000 | 0x100000; mode.w, mode.h = w, h
    print("set screen", w, h, "->", u.ChangeDisplaySettingsW(ctypes.byref(mode), 0), "now", screen_size(), flush=True)


def rect(call, hwnd):
    r = wintypes.RECT(); call(hwnd, ctypes.byref(r)); return r.left, r.top, r.right, r.bottom


def cls(hwnd):
    b = ctypes.create_unicode_buffer(128); u.GetClassNameW(hwnd, b, 128); return b.value


def windows():
    out = []

    def each(hwnd, _):
        if u.IsWindowVisible(hwnd) and cls(hwnd) == "Engine":
            pid = wintypes.DWORD(); u.GetWindowThreadProcessId(hwnd, ctypes.byref(pid)); out.append((hwnd, pid.value))
        return True
    u.EnumWindows(PROC(each), 0)
    return out


def shot(folder, name):
    path = Path(folder) / f"{name}.png"
    w, h = screen_size()
    script = ("Add-Type -AssemblyName System.Drawing; $b=New-Object Drawing.Bitmap(%d,%d); $g=[Drawing.Graphics]::FromImage($b);"
              "$g.CopyFromScreen(0,0,0,0,$b.Size); $b.Save('%s')" % (w, h, path))
    subprocess.run(["powershell", "-NoProfile", "-Command", script], check=False, timeout=60)


def state(label, folder):
    w, h = screen_size()
    print(f"== {label}: screen {w}x{h} dpi={u.GetDpiForSystem()} taskbar={rect(u.GetWindowRect, u.FindWindowW('Shell_TrayWnd', None))}")
    for hwnd, pid in windows():
        style = u.GetWindowLongPtrW(hwnd, -16) & 0xFFFFFFFF; ex = u.GetWindowLongPtrW(hwnd, -20) & 0xFFFFFFFF
        tops = [cls(u.GetAncestor(u.WindowFromPoint(wintypes.POINT(x, y)), 2)) for x, y in ((w // 2, 5), (5, h - 5), (w // 2, h - 5), (w - 5, h - 5))]
        print(f"   pid={pid} rect={rect(u.GetWindowRect, hwnd)} client={rect(u.GetClientRect, hwnd)} style={style:#x} ex={ex:#x} caption={bool(style & 0xC00000 == 0xC00000)} "
              f"foreground={cls(u.GetForegroundWindow())} mine={u.GetForegroundWindow() == hwnd} onTop(top,left,mid,right bottom)={tops}", flush=True)
    shot(folder, label.replace(" ", "-"))


def key(code):
    u.keybd_event(code, 0, 0, 0); time.sleep(.1); u.keybd_event(code, 0, 2, 0); time.sleep(1.5)


def game_folder(root):
    root.mkdir(parents=True); (root / "modules").mkdir(); (root / "data" / "proto").mkdir(parents=True)
    empty = dat_probe.make_archive([(b"readme.txt", 1, 0, b"synthetic")])
    for name in ("tig.dat", "arcanum1.dat", "arcanum2.dat", "modules/Arcanum.dat"):
        (root / name).write_bytes(empty)
    for number in range(1, 1500):
        (root / "data" / "proto" / f"{number:06d} - synthetic.pro").write_bytes(b"synthetic")


def main():
    p = argparse.ArgumentParser(); p.add_argument("game", type=Path); p.add_argument("out", type=Path); a = p.parse_args()
    a.out.mkdir(parents=True, exist_ok=True)
    user = a.out.resolve().parent / "settings"; user.mkdir(exist_ok=True)
    os.environ["LAUNCHER_SETTINGS_TEST_PATH"] = str(user / "arcanum.cfg")
    set_screen(1920, 1080)
    runs = 0

    def start(*args):
        nonlocal runs
        runs += 1
        return subprocess.Popen([str(a.game.resolve()), *args], stdout=(a.out / f"run{runs}.log").open("wb"), stderr=subprocess.STDOUT)

    def wait(seconds=60):
        end = time.time() + seconds
        while time.time() < end and not windows():
            time.sleep(.2)

    game = start(); wait(); print("window after start:", windows(), flush=True)
    for i in range(3):
        time.sleep(1.5 if i else .3); state(f"first {i}", a.out)
    time.sleep(6); state("first settled", a.out)
    key(0x1B); state("after escape", a.out)
    key(0x7A); state("after f11", a.out)
    game.kill(); game.wait()
    for f in user.rglob("*"):
        if f.is_file() and f.suffix == ".cfg": print(f.name, f.read_text(errors="replace")[:600])
    folder = a.out.resolve().parent / "synthetic-game"
    game_folder(folder)
    for thread in (False, True):
        settings = {"schema": 1, "gameRoot": str(folder), "gameSource": "other", "display": {"window": "fullscreen", "monitor": -1}, "separateRenderThread": thread}
        (user / "arcanum.cfg").write_text("launcher=" + json.dumps(settings) + "\n")
        game = start(); wait(); time.sleep(4); state(f"play launcher thread {thread}", a.out)
        key(0x0D); time.sleep(12); state(f"play started thread {thread}", a.out)
        for _, pid in windows(): subprocess.run(["taskkill", "/F", "/PID", str(pid)], check=False)
        time.sleep(1)
    for log in sorted(a.out.glob("*.log")):
        print("----", log.name)
        for line in log.read_text(errors="replace").splitlines():
            if any(k in line for k in ("ARC-UI-2771", "ARC-UI-5789", "ARC-UI-014", "ARC-DEV-046", "ARC-DEV-069", "ARC-RENDER-3420", "OpenGL", "ERROR", "FAILED", "Diagnostic")): print("  ", line[:400])


if __name__ == "__main__":
    main()
