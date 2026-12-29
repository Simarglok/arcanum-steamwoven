"""ARC-UI-6650: measures the exported Windows game's window from outside, on GitHub's Windows machine."""
from __future__ import annotations

import argparse
import ctypes
import json
import os
import struct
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
    if any(k in label for k in ("first start", "launcher", "line Windowed", "play")): shot(folder, label.replace(" ", "-"))


def key(code):
    u.keybd_event(code, 0, 0, 0); time.sleep(.1); u.keybd_event(code, 0, 2, 0); time.sleep(1.5)


def set_scale(percent):
    """The scale of the first monitor, as the Settings app sets it (undocumented device info -3 and -4)."""
    paths, modes = wintypes.UINT(), wintypes.UINT()
    u.GetDisplayConfigBufferSizes(2, ctypes.byref(paths), ctypes.byref(modes))
    path, mode = (ctypes.c_ubyte * (72 * paths.value))(), (ctypes.c_ubyte * (64 * modes.value))()
    found = u.QueryDisplayConfig(2, ctypes.byref(paths), path, ctypes.byref(modes), mode, None)
    source = bytes(path[:12])
    ask = ctypes.create_string_buffer(struct.pack("<iI", -3, 32) + source + bytes(12), 32)
    got = u.DisplayConfigGetDeviceInfo(ask)
    low, now, high = struct.unpack("<iii", ask.raw[20:])
    scales = [100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500]
    give = ctypes.create_string_buffer(struct.pack("<iI", -4, 24) + source + struct.pack("<i", scales.index(percent) + low), 24)
    print(f"set scale {percent}: query={found} get={got} range={low}..{high} was={now} set={u.DisplayConfigSetDeviceInfo(give)}", flush=True)
    time.sleep(3)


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
    config = user / "arcanum.cfg"
    os.environ["LAUNCHER_SETTINGS_TEST_PATH"] = str(config)
    os.environ["APPDATA"] = str(a.out.resolve().parent / "appdata")
    set_screen(1920, 1080)
    runs = 0

    def start(*args):
        nonlocal runs
        runs += 1
        subprocess.Popen([str(a.game.resolve()), *args], stdout=(a.out / f"run{runs}.log").open("wb"), stderr=subprocess.STDOUT)
        end, w = time.time() + 30, screen_size()[0]
        while time.time() < end and not any(rect(u.GetWindowRect, hwnd)[2] >= w for hwnd, _ in windows()):
            time.sleep(.2)
        time.sleep(2)

    def stop():
        for _, pid in windows(): subprocess.run(["taskkill", "/F", "/PID", str(pid)], check=False, capture_output=True)
        time.sleep(1)

    def stored():
        print("   stored:", json.loads(config.read_text().split("=", 1)[1])["display"] if config.exists() else "no file", flush=True)

    folder = a.out.resolve().parent / "synthetic-game"
    game_folder(folder)

    def settings(kind, window="fullscreen", launcher=True):
        display = {"window": window, "monitor": -1} | ({"fullscreenKind": kind} if kind else {})
        config.write_text("launcher=" + json.dumps({"schema": 1, "gameRoot": str(folder), "gameSource": "other", "showAtStart": launcher, "display": display}) + "\n")

    def click(x, y):
        u.SetCursorPos(x, y); time.sleep(.1); u.mouse_event(2, 0, 0, 0, 0); time.sleep(.1); u.mouse_event(4, 0, 0, 0, 0); time.sleep(1.5)

    def away_and_back(label):
        game = windows()[0][0]
        pad = subprocess.Popen(["notepad"]); time.sleep(2); state(f"{label} other program", a.out)
        u.SwitchToThisWindow(game, True); time.sleep(1); state(f"{label} back", a.out)
        u.ShowWindow(game, 6); time.sleep(1); u.ShowWindow(game, 9); u.SetForegroundWindow(game); time.sleep(1.5); state(f"{label} minimised and back", a.out)
        pad.kill()

    start(); state("first start", a.out); stored(); stop()  # no file: the system's own kind
    for kind in ("exclusive", "borderless"):
        settings(kind); start(); state(f"{kind} launcher", a.out)
        away_and_back(kind)
        key(0x1B); key(0x0D); time.sleep(4); state(f"{kind} escape then play", a.out); stored()
        away_and_back(f"{kind} game")
        stop()
        set_scale(150); start(); state(f"{kind} at 150", a.out); stop(); set_scale(100)
    settings(None); start(); state("old file fullscreen", a.out)
    for name, x in (("Fullscreen", 1022), ("Fullscreen (Windowed)", 1223), ("Fullscreen", 1022), ("Windowed", 1424)):
        click(x, 345); state(f"line {name}", a.out); stored()
    key(0x7A); state("f11 after exclusive and windowed", a.out); stored()
    stop()
    settings(None, "windowed"); start_windowed = subprocess.Popen([str(a.game.resolve())]); time.sleep(7); state("old file windowed", a.out); stored(); stop()
    logs = [*sorted(a.out.glob("*.log")), *sorted((a.out.resolve().parent / "appdata").rglob("*.log"))]
    for log in logs:
        print("----", log.name)
        for line in log.read_text(errors="replace").splitlines():
            if any(k in line for k in ("ARC-UI-2771", "ARC-UI-6650", "ARC-UI-5789", "ARC-RENDER-3420", "rash", "FAILED", "Exception")): print("  ", line[:420])


if __name__ == "__main__":
    main()
