"""ARC-DEV-7069: the small form of the HD on synthetic pictures, with the real cwebp. Needs numpy and Pillow: tools/local_dev/run_tests.py runs it in the locked venv."""
from __future__ import annotations

import hashlib
import io
import json
import os
from pathlib import Path
from unittest import mock
import unittest
import zipfile

import numpy as np
from PIL import Image

from tools.hd_pack import hd_archive as ha, hd_pack as hp, small_encode, small_form
from tools.hd_pack import test_hd_archive as archive_tests  # the module, so its own tests do not run here again
from tools.hd_pack.test_hd_pack import tree


def png(pixels: np.ndarray) -> bytes:
    out = io.BytesIO()
    Image.fromarray(pixels, "RGBA").save(out, "PNG")
    return out.getvalue()


def noise(width: int, height: int, seed: int, spread: int = 256) -> np.ndarray:
    """Random pixels, every alpha and colours under clear ones too; a small `spread` is an opaque grain that a lossy picture keeps well."""
    values = np.random.default_rng(seed).integers(0, spread, (height, width, 4), np.uint8)
    if spread < 256:
        values[..., :3] += 100
        values[..., 3] = np.linspace(0, 255, width, dtype=np.uint8)
    return values


def pixels(data: bytes) -> np.ndarray:
    with Image.open(io.BytesIO(data)) as image:
        return np.asarray(image.convert("RGBA"))


class SmallFormTests(unittest.TestCase):
    targets, run_it, publish = archive_tests.HdArchiveTests.targets, archive_tests.HdArchiveTests.run_it, archive_tests.HdArchiveTests.publish

    def setUp(self):
        archive_tests.HdArchiveTests.setUp(self)
        calm, wild, tile, button = noise(800, 600, 1, 12), noise(800, 600, 2), noise(800, 600, 3, 12), noise(40, 24, 4)
        self.pictures = {"interface/loot/panels/calm.png": calm, "interface/loot/panels/wild.png": wild, "interface/town-map/maps/big-tile.png": tile,
                         "interface/loot/buttons/one.png": button, "interface/loot/buttons/two.png": button, "interface/loot/buttons/wide.png": button,
                         "interface/items/panel/big.png": calm}
        entries = []
        for path in self.pack.glob("interface/*.png"):
            path.unlink()
        for file, values in self.pictures.items():
            data = png(values)
            (self.pack / file).parent.mkdir(parents=True, exist_ok=True)
            (self.pack / file).write_bytes(data)
            wide = file.endswith("wide.png")
            entries.append({"kind": hp.TOWN_KIND if "town" in file else "sprite", "file": file, "sha256": hashlib.sha256(data).hexdigest(), "bytes": len(data), "slice": "interface",
                            "art": {"sha256": hashlib.sha256(file.encode()).hexdigest(), "view": 1, "nameSha256": "0" * 64}, "townmap": {"path": file}, "group": 0, "frame": 0, "palette": 0,
                            "legacy": {"width": values.shape[1] // (2 if wide else 4), "height": values.shape[0] // 4, "rgbaSha256": "0" * 64}})
        manifest = json.loads((self.pack / "manifest.json").read_text())
        (self.pack / "manifest.json").write_text(json.dumps({**manifest, "entries": entries}))
        (self.pack / "main-menu-16x9.png").write_bytes(png(calm))
        (self.pack / "layout-map.tsv").write_text("")
        for step in ha.STEPS:
            data = png(noise(700, 700, 5, 12))
            (self.kit / step / "plate.one.png").write_bytes(data)
            (self.kit / step / "strips/two.png").write_bytes(png(button))
            rows = [{"id": "plate.one", "sha256": hashlib.sha256(data).hexdigest(), "bytes": len(data), "size": [700, 700]},
                    {"id": "strips/two", "sha256": hashlib.sha256(png(button)).hexdigest(), "bytes": 1, "size": [40, 24]}]
            (self.kit / step / "manifest.json").write_text(json.dumps({"schema": 1, "parts": rows}))
        self.start = {**tree(self.pack), **tree(self.kit)}
        self.store = self.settings.parent / "small"

    def small(self, name="small.zip"):
        code, said = self.run_it("--out", self.tmp / name, "--form", "small")
        self.assertEqual(code, 0, said)
        with zipfile.ZipFile(self.tmp / name) as archive:
            return {entry: archive.read(entry) for entry in archive.namelist()}, said

    def test_the_form_has_the_pixels_of_the_sources(self):
        held, said = self.small()
        root = f"hd-packs/{hp.PACK_ID}/"
        manifest = json.loads(held[root + "manifest.json"])
        self.assertEqual((json.loads(held[ha.HEAD])["schema"], ha.read_head(self.tmp / "small.zip")["schema"], manifest["schema"]), (2, 2, 2))
        self.assertEqual({**tree(self.pack), **tree(self.kit)}, self.start, "pack and kit are only read")
        for source, entry in zip(self.pictures, manifest["entries"], strict=True):
            data = held[root + entry["file"]]
            self.assertEqual((hashlib.sha256(data).hexdigest(), len(data)), (entry["sha256"], entry["bytes"]))
            want, got = self.pictures[source], pixels(data)
            if source.endswith("calm.png"):
                self.assertEqual(data[12:16], b"VP8X", "the calm backdrop is lossy, with its alpha")
                self.assertTrue(np.array_equal(got[..., 3], want[..., 3]) and not np.array_equal(got, want))
            else:
                self.assertTrue(np.array_equal(got, want), source)  # the colour under clear pixels too
        self.assertEqual(pixels(held[root + "main-menu-16x9.webp"]).shape, (600, 800, 4))
        self.assertFalse([name for name in held if name.endswith((".png", "INDEX.md", ".tsv"))])
        files = [entry["file"] for entry in manifest["entries"]]
        self.assertEqual(files[4], files[3], "equal pictures of one size share a file")
        self.assertNotEqual(files[5], files[3], "the game takes no shared file for two sizes")
        for step in ha.STEPS:
            kit = json.loads(held[f"steamwoven-ui/baked/{step}/manifest.json"])
            self.assertEqual((kit["schema"], {part["format"] for part in kit["parts"]}), (2, {"webp"}))
            for part in kit["parts"]:
                data = held[f"steamwoven-ui/baked/{step}/{part['id']}.webp"]
                self.assertEqual((hashlib.sha256(data).hexdigest(), data[12:16]), (part["sha256"], b"VP8L"))
                self.assertTrue(np.array_equal(pixels(data), pixels((self.kit / step / f"{part['id']}.png").read_bytes())))
        report = json.loads((self.store / "build.json").read_text())
        self.assertEqual(sorted(Path(row["file"]).name for row in report["lossy"]), ["calm.png", "main-menu-16x9.png"])
        self.assertEqual([Path(row["file"]).name for row in report["keptLossless"]], ["wild.png"], "over the limit")
        self.assertGreater(report["keptLossless"][0]["error"], small_form.LIMIT)
        self.assertEqual((report["shared"], report["settings"]["lossy"]), (1, small_form.LOSSY))
        self.assertIn("1 pictures share a file", said)

    def test_only_what_is_new_or_damaged_is_encoded_again(self):
        first, _ = self.small()
        second, said = self.small("again.zip")
        self.assertIn(" 0 encoded, 0 old ones removed", said)
        self.assertEqual({name: data for name, data in first.items() if name != ha.HEAD}, {name: data for name, data in second.items() if name != ha.HEAD})
        self.assertEqual(second[ha.HEAD][60:], first[ha.HEAD][60:])
        stored = sorted(self.store.glob("pictures/??/*.webp"))
        stored[0].write_bytes(b"damaged")
        stored[1].unlink()
        third, said = self.small("third.zip")
        self.assertEqual(third[ha.LIST], first[ha.LIST], said)
        (self.kit / "x1" / "plate.one.png").write_bytes(data := png(noise(64, 64, 9)))
        manifest = json.loads((self.kit / "x1" / "manifest.json").read_text())
        manifest["parts"][0].update(sha256=hashlib.sha256(data).hexdigest(), bytes=len(data), size=[64, 64])
        (self.kit / "x1" / "manifest.json").write_text(json.dumps(manifest))
        self.assertIn(" 1 encoded, 0 old ones removed", self.small("fourth.zip")[1], "the other three sets still use the old plate")
        with mock.patch.object(small_form, "LIMIT", 4.0):
            said = self.small("fifth.zip")[1]
        self.assertIn(" 3 encoded", said, "another limit judges only the large pictures again")

    def test_a_build_that_breaks_off_goes_on(self):
        real, seen = small_form.Encoder.run, []

        def broken(encoder, jobs, out):
            for number, row in enumerate(real(encoder, jobs, out)):
                if number == 3:
                    raise small_form.PackError("stopped")
                yield row
        with mock.patch.object(small_form.Encoder, "run", broken):
            code, said = self.run_it("--out", self.tmp / "x.zip", "--form", "small")
        self.assertEqual((code, (self.tmp / "x.zip").exists()), (1, False), said)
        with mock.patch.object(small_form.Encoder, "run", lambda encoder, jobs, out: seen.append(len(jobs)) or real(encoder, jobs, out)):
            total = int(self.run_it("--build")[1].split(" of ")[1].split()[0])
        self.assertEqual(seen, [total - 3])

    def test_a_source_that_is_not_the_named_file_ends_the_build(self):
        path = self.pack / "interface/loot/panels/wild.png"
        path.write_bytes(path.read_bytes()[:-1] + b"x")
        code, said = self.run_it("--build")
        self.assertEqual(code, 1)
        self.assertIn("wild.png: not the file its manifest names", said)
        self.assertNotIn(str(self.tmp), said)

    def test_a_store_that_cannot_be_written_is_named_without_its_path(self):
        (self.store / "pictures").mkdir(parents=True)
        os.chmod(self.store / "pictures", 0o500)
        self.addCleanup(os.chmod, self.store / "pictures", 0o700)
        code, said = self.run_it("--build")
        self.assertEqual(code, 1)
        self.assertIn("Permission denied", said)
        self.assertNotIn(str(self.tmp), said)

    def test_no_cwebp_is_said_plainly(self):
        with mock.patch.object(small_form.shutil, "which", return_value=None):
            for command in (("--build",), ("--publish", "--form", "small")):
                code, said = self.run_it(*command)
                self.assertEqual(code, 1)
                self.assertIn("cwebp is not installed, and the small form is made with it: brew install webp", said)
            self.assertEqual(self.publish()[0], 0, "the PNG files need none")

    def test_publish_and_status_know_the_form(self):
        self.assertEqual(self.publish()[0], 0)
        self.assertEqual(ha.read_head(self.one / ha.FILE_NAME)["schema"], 1, "nobody chose the small form")
        settings = json.loads(self.settings.read_text())
        self.settings.write_text(json.dumps({**settings, "form": "small"}))
        said = self.run_it("--status")[1]
        self.assertEqual(said.count("the installed HD, but as the form png, run --publish"), 2, said)
        said = self.publish("--dry-run")[1]
        self.assertEqual((said.count("would replace"), self.store.exists()), (2, False), said)
        code, said = self.publish()
        self.assertEqual((code, ha.read_head(self.one / ha.FILE_NAME)["schema"], said.count("beside the archive")), (0, 2, 2), said)
        said = self.run_it("--status")[1]
        self.assertEqual((said.count("the installed HD, upload"), said.count("fits it")), (2, 2), said)
        self.assertEqual(self.publish()[1].count("is the installed HD"), 2)
        os.utime(self.pack / "INDEX.md", (1, 1))
        self.assertEqual(self.run_it("--status")[1].count("the installed HD, upload"), 2, "another time, the same content")
        self.assertEqual(self.publish()[1].count("holds the same files"), 2)
        with mock.patch.object(small_form, "MIN_AREA", 10 ** 9):
            self.assertEqual(self.publish("--dry-run")[1].count("would replace"), 2, "another choice of the lossy pictures is another form")
        (self.store / "pictures.json").unlink()
        (self.settings.parent / "state.json").unlink()
        self.assertEqual(self.run_it("--status")[1].count("not known whether it is the installed HD (the small form of the installed HD is not built here)"), 2)
        self.assertEqual(self.run_it("--status", "--form", "png")[1].count("not known whether"), 2, "the archive there is the small one")
        self.settings.write_text(json.dumps({**settings, "form": "tiny"}))
        self.assertIn("names the form 'tiny'", self.publish()[1])

    def test_the_worst_block_is_found_wherever_it_lies(self):
        source = np.full((80, 120, 4), 200, np.uint8)
        source[..., 3] = 255
        other = source.copy()
        other[71:79, 109:117, :3] -= 40  # 8 x 8, on no grid
        self.assertAlmostEqual(small_encode.worst_block(source, other, 1.0), 40.0, 3)
        self.assertAlmostEqual(small_encode.worst_block(source, other, 0.5), 10.0, 3)
        source[..., 3] = other[..., 3] = 51
        self.assertAlmostEqual(small_encode.worst_block(source, other, 1.0), 8.0, 3, "a faint picture shows less of it")
        self.assertEqual(small_encode.worst_block(source[:3, :5], other[:3, :5], 0.6), 0.0)



if __name__ == "__main__":
    unittest.main()
