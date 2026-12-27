"""ARC-DEV-403: the smoke windows stay out of the owner's way.

A viewer smoke opens a real Godot window, and Godot makes itself the foreground application when it starts, which took the
keyboard focus from whatever the owner was doing (and with several smoke lanes running at once, again and again). The
rule is docs/workflow/toolchain.md#smoke-windows-and-focus-arc-dev-403. On macOS `./arcanum smoke` builds one small native
library from `focus_guard_native/arcanum_nofocus.m` (clang, a second) into its settings folder and loads it into the Godot
process of each window smoke through DYLD_INSERT_LIBRARIES (the Godot app's entitlements allow it); the process then
becomes a background-only application that is never active and shows no window, while the window keeps drawing, so the
viewer's own frame readbacks still work. Only smoke runs load it. Anything that cannot build it (another system, no clang,
a compile error) runs as before and says so; `--take-focus` asks for the old behaviour (to watch a smoke run).
"""
from __future__ import annotations

import json
import os
import re
from pathlib import Path
import shutil
import subprocess
import sys
from typing import Callable, Mapping, Sequence

try:
    from . import temp_folders
except ImportError:  # package.py runs as a script and imports this file beside it
    import temp_folders  # type: ignore[no-redef]

SOURCE = Path(__file__).resolve().with_name("focus_guard_native") / "arcanum_nofocus.m"
LIBRARY = "arcanum_nofocus.dylib"
INSERT = "DYLD_INSERT_LIBRARIES"
CARRIER = "ARCANUM_SMOKE_FOCUS_GUARD"  # the planned smoke environment's key for the library path (dropped from the child)
BUILD_SECONDS = 120.0
FRAMEWORKS = ("AppKit", "ApplicationServices")


def supported(platform: str = sys.platform) -> bool:
    """The guard is macOS only: Godot's activation calls it turns off are AppKit's."""
    return platform == "darwin"


def compile_command(clang: str, target: Path, source: Path = SOURCE) -> tuple[str, ...]:
    """The clang call: a universal library (Godot's app is one), ARC, the AppKit frameworks, warnings are errors."""
    return (clang, "-dynamiclib", "-fobjc-arc", "-O1", "-Wall", "-Werror", "-Wno-deprecated-declarations",
            "-arch", "arm64", "-arch", "x86_64", "-mmacosx-version-min=11.0",
            *(part for name in FRAMEWORKS for part in ("-framework", name)),
            "-install_name", f"@rpath/{LIBRARY}", "-o", str(target), str(source))


def build(target: Path, *, run: Callable[..., subprocess.CompletedProcess] = subprocess.run,
          which: Callable[[str], str | None] = shutil.which, platform: str = sys.platform,
          source: Path = SOURCE) -> tuple[Path | None, str]:
    """Build the library at `target` (its folder is made): (the path, "") or (None, why it was not built). Never raises:
    a smoke without the guard is still a smoke."""
    if not supported(platform):
        return None, f"the focus guard is macOS only (this is {platform})"
    if not source.is_file():
        return None, f"no guard source at {source}"
    clang = which("clang")
    if clang is None:
        return None, "no clang (install the Xcode command line tools)"
    try:
        target.parent.mkdir(parents=True, exist_ok=True)
        with temp_folders.folder(temp_folders.CLANG) as scratch:  # ARC-DEV-6400: a universal build leaves four empty folders in $TMPDIR
            done = run(compile_command(clang, target, source), capture_output=True, text=True, timeout=BUILD_SECONDS,
                       env={**os.environ, "TMPDIR": str(scratch)})
        if done.returncode == 0:
            signed = run((which("codesign") or "codesign", "-s", "-", "-f", str(target)), capture_output=True, text=True,
                         timeout=BUILD_SECONDS)
            if signed.returncode == 0:
                return target, ""
            done = signed
    except (OSError, subprocess.SubprocessError) as error:
        return None, f"the focus guard build failed: {error}"
    detail = (done.stderr or done.stdout or "").strip().splitlines()
    return None, "the focus guard build failed: " + (detail[0] if detail else f"exit {done.returncode}")


def insert_arguments(library: str | None) -> tuple[str, ...]:
    """The `env` argument that loads the library into the Godot process (nothing when there is none)."""
    return (f"{INSERT}={library}",) if library else ()


def carry(environ: dict[str, str], library: Path | None) -> dict[str, str]:
    """The planned environment with the library path under CARRIER, for godot_command to read."""
    values = {key: value for key, value in environ.items() if key != CARRIER}  # an owner's value never counts
    return values if library is None else {**values, CARRIER: str(library)}


def reads(environ: Mapping[str, str]) -> str | None:
    return environ.get(CARRIER) or None


# ARC-DEV-4498: dyld drops DYLD_INSERT_LIBRARIES for a hardened-runtime binary without this entitlement, so the guard is
# silently not loaded. The check reads the binary's entitlements with codesign, cached per path, mtime and size.
ENTITLEMENT = "com.apple.security.cs.allow-dyld-environment-variables"
MACHO_MAGIC = (b"\xcf\xfa\xed\xfe", b"\xce\xfa\xed\xfe", b"\xca\xfe\xba\xbe", b"\xbe\xba\xfe\xca")


def godot_binary(command: "Sequence[str]", environ: Mapping[str, str]) -> str | None:
    """The Godot program a window command starts: a `GODOT=` word, else the first word whose file name starts with
    `godot`, else the environment's GODOT. None when it cannot be told (nothing is then judged)."""
    for word in command:
        if word.startswith("GODOT="):
            return word[len("GODOT="):] or None
    for word in command:
        if "=" not in word.split("/")[0] and Path(word).name.lower().startswith("godot") and Path(word).name != "godot_canonical":
            return word
    return environ.get("GODOT") or None


def _has_entitlement(output: str) -> bool:
    """True when the codesign dump (the `[Key]` listing or the XML plist) holds the key set to true."""
    at = output.find(ENTITLEMENT)
    if at < 0:
        return False
    rest = output[at + len(ENTITLEMENT):]
    ends = [i for i in (rest.find("[Key]"), rest.find("<key>")) if i >= 0]
    segment = rest[:min(ends)] if ends else rest
    return "true" in segment.lower()


def entitlement_state(binary: str, cache: Path | None = None, *, run: Callable[..., subprocess.CompletedProcess] = subprocess.run,
                      which: Callable[[str], str | None] = shutil.which) -> tuple[bool | None, str]:
    """(True | False | None, why): whether `binary` carries the dyld entitlement. None = not a Mach-O program or codesign
    unavailable (not judged). A False answer names the fix. Never raises; cached in the JSON file `cache` by path, mtime, size."""
    path = which(binary) or binary
    try:
        info = Path(path).stat()
        with open(path, "rb") as handle:
            if handle.read(4) not in MACHO_MAGIC:
                return None, f"{path} is not a Mach-O program"
    except OSError:
        return None, f"cannot read {path}"
    key = f"{Path(path).resolve()}|{info.st_mtime_ns}|{info.st_size}"
    table: dict = {}
    if cache is not None:
        try:
            table = json.loads(cache.read_text())
        except (OSError, ValueError):
            table = {}
    if isinstance(table, dict) and isinstance(table.get(key), bool):
        found = table[key]
    else:
        try:
            done = run((which("codesign") or "codesign", "-dv", "--entitlements", "-", path), capture_output=True, text=True, timeout=30)
        except (OSError, subprocess.SubprocessError):
            return None, "codesign is not available"
        if done.returncode != 0 and "not signed" not in (done.stderr or ""):
            return None, f"codesign could not read {path}"
        text = (done.stdout or "") + (done.stderr or "")
        # dyld drops DYLD_* only for a hardened-runtime binary: an unsigned or ad-hoc build without the runtime flag
        # (a local scons build) loads the guard whatever its entitlements
        hardened = done.returncode == 0 and re.search(r"flags=0x[0-9a-f]+\([^)]*\bruntime\b", text) is not None
        found = (not hardened) or _has_entitlement(text)
        if cache is not None:
            try:
                cache.parent.mkdir(parents=True, exist_ok=True)
                private = cache.with_name(f".{os.getpid()}-{cache.name}")
                private.write_text(json.dumps({**(table if isinstance(table, dict) else {}), key: found}))
                os.replace(private, cache)
            except OSError:
                pass
    if found:
        return True, ""
    return False, (f"{path} lacks the {ENTITLEMENT} entitlement, so dyld drops {INSERT} and the guard is not loaded "
                   f"(use the Godot app of /Applications, or re-sign this build with that entitlement)")
