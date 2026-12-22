"""ARC-DEV-3076: gap_census matches by the pack's content key (synthetic arts, no game data)."""
from __future__ import annotations

import struct
import unittest

from tools.hd_pack import gap_census as gc


def art(frames: int) -> bytes:
    return struct.pack("<8i", *([0] * 8))[:32] + struct.pack("<i", frames) + bytes(gc.HEADER_BYTES - 36)


def entry(path: str, digest: str, frame: int) -> dict:
    return {"kind": "sprite", "frame": frame, "art": {"sha256": digest, "nameSha256": gc.name_sha256(path)}}


class GapCensusTests(unittest.TestCase):
    def test_frames_of(self):
        self.assertEqual(3, gc.frames_of(art(3)))
        with self.assertRaises(ValueError):
            gc.frames_of(art(0))
        with self.assertRaises(ValueError):
            gc.frames_of(b"short")

    def test_duplicate_content_is_not_a_gap(self):
        arts = {"art/interface/a.art": ("h1", 2), "art/interface/b.art": ("h1", 2), "art/interface/c.art": ("h2", 1)}
        manifest = {"entries": [entry("art/interface/a.art", "h1", 0), entry("art/interface/a.art", "h1", 1)]}
        r = gc.census(arts, manifest)
        self.assertEqual(["b.art"], r["false_gaps"])
        self.assertEqual(2, r["false_gap_frames"])
        self.assertEqual([("c.art", 1, 1)], r["missing"])
        self.assertEqual(2, r["other_missing_files_by_name"])
        self.assertEqual(1, r["other_missing_files"])
        self.assertEqual(2, r["other_complete"])

    def test_partial_frames_and_fonts(self):
        arts = {"art/interface/f.art": ("hf", 225), "art/interface/v.art": ("hv", 3)}
        manifest = {"entries": [entry("art/interface/f.art", "hf", i) for i in range(223)] + [entry("art/interface/v.art", "hv", 0), {"kind": "portrait", "frame": 0, "art": {"sha256": "hv", "nameSha256": "x"}}]}
        r = gc.census(arts, manifest)
        self.assertEqual((1, 1), (r["fonts"], r["other"]))
        self.assertEqual(2, r["other_missing_frames"])
        self.assertEqual(223, r["font_covered"])
        self.assertEqual([("v.art", 2, 3)], r["missing"])


if __name__ == "__main__":
    unittest.main()
