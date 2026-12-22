#!/usr/bin/env python3
"""ARC-DEV-3076: the HD pack gap census matched by the pack's own key.

A pack sprite entry is found by the content hash of the ART file (`art.sha256`), the frame and the Legacy RGBA, not by the file name
(`HdInterfaceKey`; the name hash only flags a changed art). Several ART files can hold the same bytes (for example `Schematics_Button`
and `Char_Tech_Skills`): they share one pack entry, so a census that joins by file name reports a false gap for each of them.
This tool counts a frame as covered when the pack holds an entry with the file's content hash and that frame number, and prints
the by-name count beside it so the false gaps show. It reads the installation and the manifest only, writes nothing, and prints
file names and counts only (no hash, no pixel of the game). A frame count is the ART header's frames per group (interface art has one group).
"""
from __future__ import annotations

import argparse
import hashlib
import json
import struct
import sys
from pathlib import Path

FONT_FRAMES = 225
FOLDER = "art/interface/"
ART_ARCHIVES = ("tig.dat", "arcanum1.dat", "arcanum2.dat", "arcanum3.dat", "arcanum4.dat", "modules/Arcanum.dat")
FRAMES_PER_GROUP_OFFSET = 32
HEADER_BYTES = 132
MAX_ENTRY_BYTES = 64 * 1024 * 1024


def frames_of(art: bytes) -> int:
    if len(art) < HEADER_BYTES:
        raise ValueError("ART header is truncated")
    frames = struct.unpack_from("<i", art, FRAMES_PER_GROUP_OFFSET)[0]
    if frames <= 0:
        raise ValueError("ART frames per group must be positive")
    return frames


def pack_index(manifest: dict) -> tuple[dict[str, set[int]], dict[str, set[int]]]:
    """(content hash -> frames, name hash -> frames) of the manifest's sprite entries."""
    by_content: dict[str, set[int]] = {}
    by_name: dict[str, set[int]] = {}
    for entry in manifest.get("entries", []):
        if entry.get("kind") != "sprite":
            continue
        art = entry["art"]
        by_content.setdefault(art["sha256"], set()).add(entry["frame"])
        by_name.setdefault(art["nameSha256"], set()).add(entry["frame"])
    return by_content, by_name


def name_sha256(path: str) -> str:
    return hashlib.sha256(path.encode("ascii")).hexdigest()


def census(arts: dict[str, tuple[str, int]], manifest: dict) -> dict:
    """arts: lowercase path (art/interface/x.art) -> (content sha256, frames). Returns the counts and the lists."""
    by_content, by_name = pack_index(manifest)
    rows = []
    for path, (digest, frames) in sorted(arts.items()):
        have_c = by_content.get(digest, set())
        have_n = by_name.get(name_sha256(path), set())
        rows.append({
            "file": path[len(FOLDER):],
            "frames": frames,
            "font": frames == FONT_FRAMES,
            "missing": [i for i in range(frames) if i not in have_c],
            "missing_by_name": [i for i in range(frames) if i not in have_n],
        })
    other = [r for r in rows if not r["font"]]
    return {
        "files": len(rows), "fonts": len(rows) - len(other), "other": len(other),
        "frames": sum(r["frames"] for r in rows),
        "font_frames": sum(r["frames"] for r in rows if r["font"]),
        "other_frames": sum(r["frames"] for r in other),
        "covered": sum(r["frames"] - len(r["missing"]) for r in rows),
        "font_covered": sum(r["frames"] - len(r["missing"]) for r in rows if r["font"]),
        "other_covered": sum(r["frames"] - len(r["missing"]) for r in other),
        "other_complete": sum(1 for r in other if not r["missing"]),
        "other_missing_files": sum(1 for r in other if r["missing"]),
        "other_missing_frames": sum(len(r["missing"]) for r in other),
        "other_missing_files_by_name": sum(1 for r in other if r["missing_by_name"]),
        "other_missing_frames_by_name": sum(len(r["missing_by_name"]) for r in other),
        "false_gaps": [r["file"] for r in rows if r["missing_by_name"] and not r["missing"]],
        "false_gap_frames": sum(len(r["missing_by_name"]) - len(r["missing"]) for r in rows),
        "missing": [(r["file"], len(r["missing"]), r["frames"]) for r in other if r["missing"]],
    }


def read_installation(root: Path) -> dict[str, tuple[str, int]]:
    """The interface ART files of the content stack (later archives win), as path -> (content sha256, frames)."""
    sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "research"))
    import dat_probe as dp  # noqa: E402
    dp.HARD_OUTPUT_CAP = dp.HARD_STORED_INPUT_CAP = MAX_ENTRY_BYTES
    arts: dict[str, tuple[str, int]] = {}
    seen: set[str] = set()
    for rel in ART_ARCHIVES:
        path = root / rel
        if not path.is_file() or str(path.resolve()).lower() in seen:
            continue
        seen.add(str(path.resolve()).lower())
        archive = dp.parse_archive(path)
        for entry in archive.entries:
            name = entry.raw_name[:-1].decode("latin1").replace("\\", "/").lower()
            if entry.is_directory or not name.startswith(FOLDER) or not name.endswith(".art"):
                continue
            payload = dp.read_bounded_entry(archive, entry)
            arts[name] = (hashlib.sha256(payload).hexdigest(), frames_of(payload))
    return arts


def render(result: dict) -> str:
    r = result
    lines = [
        f"interface ART files {r['files']} ({r['fonts']} fonts, {r['other']} other); frames {r['frames']} ({r['font_frames']} font, {r['other_frames']} other)",
        f"frames the pack holds (by content): {r['covered']} ({r['font_covered']} font, {r['other_covered']} other)",
        f"non-font files complete {r['other_complete']} of {r['other']}; with a missing frame {r['other_missing_files']} ({r['other_missing_frames']} frames)",
        f"by file name the same count would be {r['other_missing_files_by_name']} files ({r['other_missing_frames_by_name']} frames): "
        f"{len(r['false_gaps'])} false gaps ({r['false_gap_frames']} frames) share another file's pack entry",
        "false gaps: " + ", ".join(r["false_gaps"]),
        "missing (file, frames missing/total): " + ", ".join(f"{f} {m}/{t}" for f, m, t in r["missing"]),
    ]
    return "\n".join(lines)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--dat-root", type=Path, required=True, help="the original installation (holds tig.dat, arcanum1-4.dat, modules/)")
    parser.add_argument("--pack", type=Path, required=True, help="the pack folder (holds manifest.json); read only")
    args = parser.parse_args(argv)
    manifest = json.loads((args.pack / "manifest.json").read_text(encoding="utf-8"))
    print(render(census(read_installation(args.dat_root), manifest)))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
