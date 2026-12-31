"""ARC-DEV-3075: unit tests of the part batch builder (synthetic frames in a temporary local root, no game data)."""
from __future__ import annotations

import copy
import json
import tempfile
import unittest
from pathlib import Path

import tools.local_dev  # noqa: F401  ARC-DEV-3829: drops a caller's GIT_DIR before a test makes a repository
from tools.steamwoven_ui.codex import part_batch as pb, prompt_library as lib
from tools.steamwoven_ui.shared import pngio


def frame(path: Path, w: int, h: int, colour: tuple[int, int, int, int]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    img = pngio.Image.blank(w, h, colour)
    img.data[0:4] = bytes((1, 2, 3, 255))  # a marker in the top left pixel
    pngio.write(path, img)


DESC = {"batch": "ARC-UI-7001-t", "after": None, "parts": [
    {"id": "plate-x", "kind": "plate", "note": "a plate", "size": [60, 30],
     "references": [{"slot": "original", "name": "orig", "gap": 2,
                     "cells": [{"file": "frames/a/f0.png", "scale": 3}, {"file": "frames/a/f1.png", "crop": [1, 1, 4, 4], "to": [6, 6]}]},
                    {"slot": "sheet", "name": "sheet", "file": "cut/s.png"}]},
    {"id": "glyph-x", "kind": "glyph", "note": "a glyph", "size": [12, 6], "references": [{"slot": "original", "name": "o", "file": "frames/a/f0.png"}]}]}


class PartBatchTests(unittest.TestCase):
    def setUp(self) -> None:
        self.tmp = tempfile.TemporaryDirectory()
        self.root = Path(self.tmp.name)
        frame(self.root / "frames/a/f0.png", 5, 4, (10, 20, 30, 255))
        frame(self.root / "frames/a/f1.png", 5, 5, (200, 100, 50, 255))
        frame(self.root / "cut/s.png", 3, 3, (9, 9, 9, 255))

    def tearDown(self) -> None:
        self.tmp.cleanup()

    def test_build_writes_inbox_batch_json_and_prompts(self) -> None:
        info = pb.build(DESC, self.root)
        inbox = self.root / "inbox" / "ARC-UI-7001-t"
        self.assertEqual(2, info["items"])
        data = json.loads((inbox / "batch.json").read_text())
        self.assertEqual(["plate-x", "glyph-x"], [i["id"] for i in data["items"]])
        item = data["items"][0]
        self.assertEqual([60, 30], item["size"])
        self.assertEqual("outbox/ARC-UI-7001-t/plate-x.png", item["outbox_file"])
        text = (inbox / item["prompt_file"]).read_text()
        self.assertIn("KIND: PLATE", text)
        self.assertIn("plate-x - a plate", text)
        self.assertIn("60 x 30 px", text)
        self.assertEqual(lib.sha256_text(text), item["prompt_sha256"])
        for ref in item["references"]:
            self.assertEqual(lib.sha256_file(inbox / ref["file"]), ref["sha256"])
        self.assertTrue((inbox / "README.txt").is_file())

    def test_cells_are_cut_scaled_and_laid_side_by_side(self) -> None:
        pb.build(DESC, self.root)
        sheet = pngio.read(self.root / "inbox/ARC-UI-7001-t/refs/plate-x/orig.png")
        self.assertEqual((15 + 2 + 6, 12), (sheet.w, sheet.h))  # 5x4 at 3x = 15x12; 4x4 crop to 6x6; gap 2
        self.assertEqual((1, 2, 3, 255), sheet.pixel(0, 0))  # first cell marker, nearest scaled
        self.assertEqual((0, 0, 0, 0), sheet.pixel(15, 0))  # the gap is transparent
        self.assertEqual((0, 0, 0, 0), sheet.pixel(17, 0))  # the shorter cell is centred vertically (3 rows of ground above)
        self.assertEqual((200, 100, 50, 255), sheet.pixel(17, 3))

    def test_rebuild_is_byte_identical_and_replaces_the_inbox(self) -> None:
        pb.build(DESC, self.root)
        inbox = self.root / "inbox/ARC-UI-7001-t"
        first = {p.name: lib.sha256_file(p) for p in sorted(inbox.rglob("*")) if p.is_file()}
        (inbox / "stale.txt").write_text("x")
        pb.build(DESC, self.root)
        second = {p.name: lib.sha256_file(p) for p in sorted(inbox.rglob("*")) if p.is_file()}
        self.assertEqual(first, second)

    def test_missing_source_fails_and_leaves_the_old_inbox(self) -> None:
        pb.build(DESC, self.root)
        bad = copy.deepcopy(DESC)
        bad["parts"][1]["references"][0]["file"] = "frames/none.png"
        with self.assertRaises(FileNotFoundError):
            pb.build(bad, self.root)
        self.assertTrue((self.root / "inbox/ARC-UI-7001-t/batch.json").is_file())
        self.assertEqual([], [p.name for p in (self.root / "inbox").iterdir() if p.name.startswith(".")])
        self.assertTrue(pb.check(bad, self.root))

    def test_a_new_batch_needs_a_task_and_an_old_one_is_rebuilt(self) -> None:  # ARC-DEV-6951
        old = {**copy.deepcopy(DESC), "batch": "B-OLD"}
        with self.assertRaisesRegex(pb.PartBatchError, "task code"):
            pb.build(old, self.root)
        self.assertFalse((self.root / "inbox/B-OLD").exists())
        (self.root / "inbox/B-OLD").mkdir(parents=True)
        pb.build(old, self.root)
        self.assertTrue((self.root / "inbox/B-OLD/batch.json").is_file())

    def test_check_passes_a_good_description(self) -> None:
        self.assertEqual([], pb.check(DESC, self.root))

    def test_validation_refuses_bad_descriptions(self) -> None:
        library = lib.load()
        def change(fn):
            d = copy.deepcopy(DESC)
            fn(d)
            return pb.validate(d, library)
        self.assertTrue(change(lambda d: d["parts"][0].update(size=[61, 30])))
        self.assertTrue(change(lambda d: d["parts"][0].update(kind="nonsense")))
        self.assertTrue(change(lambda d: d["parts"][1].update(id="plate-x")))
        self.assertTrue(change(lambda d: d["parts"][0].update(note=" ")))
        self.assertTrue(change(lambda d: d["parts"][0]["references"][0].update(slot="plate")))  # the plate prompt lists no such slot
        self.assertTrue(change(lambda d: d["parts"][0]["references"][1].update(name="orig")))
        self.assertTrue(change(lambda d: d.update(batch="../x")))
        self.assertTrue(change(lambda d: d["parts"][0]["references"][0]["cells"][0].update(to=[4, 4])))  # scale and to together
        self.assertTrue(change(lambda d: d["parts"][0]["references"][1].update(cells=[{"file": "a.png"}])))  # file and cells together

    def test_paths_stay_inside_the_local_root(self) -> None:
        for path in ("../x.png", "/etc/hosts"):
            bad = copy.deepcopy(DESC)
            bad["parts"][1]["references"][0]["file"] = path
            self.assertTrue(pb.check(bad, self.root), path)
            with self.assertRaises(pb.PartBatchError):
                pb.build(bad, self.root)

    def test_oversize_cell_is_refused_before_allocation(self) -> None:
        bad = copy.deepcopy(DESC)
        bad["parts"][1]["references"][0] = {"slot": "original", "name": "o", "cells": [{"file": "frames/a/f0.png", "scale": 64}, ]}
        bad["parts"][1]["references"][0]["cells"][0]["scale"] = 64
        self.assertEqual([], pb.check(bad, self.root))  # 5 x 64 is small
        bad["parts"][1]["references"][0]["cells"][0] = {"file": "frames/a/f0.png", "to": [20000, 4]}
        self.assertTrue(pb.check(bad, self.root))

    def test_kind_is_required_even_with_a_prompt_id(self) -> None:
        bad = copy.deepcopy(DESC)
        del bad["parts"][1]["kind"]
        bad["parts"][1]["prompt"] = "kind-glyph"
        self.assertTrue(pb.validate(bad, lib.load()))

    def test_crop_outside_the_frame_is_refused(self) -> None:
        bad = copy.deepcopy(DESC)
        bad["parts"][1]["references"][0] = {"slot": "original", "name": "o", "cells": [{"file": "frames/a/f0.png", "crop": [3, 0, 4, 4]}]}
        self.assertTrue(pb.check(bad, self.root))

    def test_kept_pilot_description_is_valid(self) -> None:
        path = lib.PROMPTS / "batches" / "kit-pilot-round-button.json"
        self.assertEqual([], pb.validate(json.loads(path.read_text()), lib.load()))

    def test_self_test_passes(self) -> None:
        self.assertEqual(0, pb.self_test())


if __name__ == "__main__":
    unittest.main()
