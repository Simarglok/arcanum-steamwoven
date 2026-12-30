"""ARC-UI-5942: the kit pictures that recipes of accepted parts take their brass, dome or tone from, pinned by SHA-256 to copies kept in the image archive.

A recipe that read such a picture from `masters/` changed its own accepted parts without a word as soon as another task replaced the picture there. It names the picture here instead (`SOURCES`) and reads it with `path`:
a missing file or another content is refused, so a new brass is a decision (a new entry, a new look for the owner), never a side effect. Only names and hashes are here; the pictures stay in the ignored
`local/steamwoven-ui/archive/ARC-UI-5942/master/` and `archive/ARC-UI-6101/master/`, folders of their own: a `final/` copy moves to `superseded/` when its picture is replaced (TRD SWI-PRV-6), so it is no place to pin.

    python3 -B tools/steamwoven_ui/shared/pinned_source.py [--local-root DIR]      every pinned picture is there and is the one the recipes were accepted with
"""
from __future__ import annotations

import argparse
from dataclasses import dataclass
import hashlib
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))


@dataclass(frozen=True)
class Source:
    part: str         # the kit part the picture was the master of
    file: str         # under the kit's local root
    sha256: str
    what: str


class PinnedError(Exception):
    pass


SOURCES: dict[str, Source] = {
    "hud_ring_2481": Source("hardware.hud_ring", "archive/ARC-UI-5942/master/hardware.hud_ring-before-4226.png", "9a20939f3ca51667ca1d2dbecdb18a35d16a32e3df9fa729fcbb3512128b7092",
                            "the bottom strip's ring of #2481 and #3259, before ARC-UI-4226 recentred it"),
    "hud_ring_4226": Source("hardware.hud_ring", "archive/ARC-UI-5942/master/hardware.hud_ring-before-5881.png", "cc7241b99b3f101a5fca6b3f104d717285f38c7cf35f138aeaaf089e9e319d58",
                            "the bottom strip's ring of ARC-UI-4226, before ARC-UI-5881 made it anew"),
    "hud_top_clock_2481": Source("hardware.hud_top_clock", "archive/ARC-UI-5942/master/hardware.hud_top_clock-before-5835.png", "aa4e1428123253444392ec86cf4b9339ef398ceff4f7491c2189804fb712c34e",
                                 "the clock's frame of #2481 and #3259, before ARC-UI-5835"),
    "menu_window_3260": Source("hardware.menu_window", "archive/ARC-UI-5942/master/hardware.menu_window-before-6003.png", "b36f48393480a9706d82704f2669b42dae2ef5268c92f162572d4359637228f9",
                               "the menu message window's frame of #3260, before ARC-UI-6003"),
    "menu_ring_3260": Source("hardware.menu_ring", "archive/ARC-UI-5942/master/hardware.menu_ring-before-5992.png", "0beb5e9886963cdf9a0bec6233bbf181b70635e1232b1e84bae2cfb585c424f0",
                             "the menu sockets' ring of #3260, before ARC-UI-5992"),
    "schem_page_3474": Source("fixture.schem_page", "archive/ARC-UI-6101/master/fixture.schem_page-3474.png", "ba63e8e0a54f3c86c4b0a0fea802bd17b9249bc8643479f81b72e9f218a3e91c",
                              "the schematic window's page of #3474, which the discipline tabs and the ruling-free sheet were made with (ARC-UI-6101)"),
    "combat_button_3202": Source("plate.combat_button", "archive/ARC-UI-5942/master/plate.combat_button-before-5889.png", "3d9db5f57b5d41d4d61b76e11402da19b8b394747ca9fa559303d84e1d5f623d",
                                 "the olive round face of #3202 with its glossy arc, before ARC-UI-5889"),
}


def path(local_root: Path, key: str, error: type[Exception] = PinnedError) -> Path:
    """The pinned picture `key`, checked; `error` (the calling tool's own) when it is missing or another picture stands there."""
    source = SOURCES[key]
    file = local_root / source.file
    if not file.is_file():
        raise error(f"{file} is missing: {source.what}, a pinned source of accepted parts (pinned_source.py, {key}); masters/{source.part}.png is another picture by now and does not stand in for it")
    found = hashlib.sha256(file.read_bytes()).hexdigest()
    if found != source.sha256:
        raise error(f"{file} is not the pinned source {key} (sha256 {found[:12]}, expected {source.sha256[:12]}): {source.what}; the accepted parts cannot be rebuilt from another picture")
    return file


def main(argv: list[str] | None = None) -> int:
    from tools.steamwoven_ui.codex import prompt_library
    parser = argparse.ArgumentParser(description=__doc__.split("\n", 1)[0])
    parser.add_argument("--local-root", type=Path, default=None)
    args = parser.parse_args(argv)
    root = args.local_root or prompt_library.default_local_root()
    bad = 0
    for key, source in SOURCES.items():
        try:
            path(root, key)
            print(f"{key:20} {source.part:24} {source.sha256[:12]}  {source.file}")
        except PinnedError as problem:
            bad += 1
            print(problem)
    print(f"PINNED SOURCES {'FAIL' if bad else 'PASS'} ({len(SOURCES)} pictures, {bad} problem(s))")
    return 1 if bad else 0


if __name__ == "__main__":
    raise SystemExit(main())
