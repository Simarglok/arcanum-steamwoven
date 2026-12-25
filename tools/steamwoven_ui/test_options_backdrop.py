"""Tests of options_backdrop.py (ARC-UI-2935) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import contextlib
import hashlib
import io
import json
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_kit  # noqa: E402
import options_backdrop as ob  # noqa: E402
import plank  # noqa: E402
from test_plank import wood  # noqa: E402


def scene() -> tuple[np.ndarray, np.ndarray]:
    """A plank and an art of it: two brass frames round dark wood, the eight sunk fields, dark strips above and below."""
    bare = wood()
    art = np.full((600, 800, 3), (40.0, 28.0, 18.0))
    art[ob.TOP:ob.BOTTOM] = bare * 0.9 + 6
    for x, y in ob.FIELDS:
        width, height = ob.FIELD
        art[y:y + height, x:x + width] = np.maximum(art[y:y + height, x:x + width] - (30, 26, 22), 0)
        art[y + height - 1, x:x + width] = art[y:y + height, x + width - 1] = (130, 105, 80)
    for x0, y0, x1, y1 in ((360, 58, 626, 106), (40, 200, 224, 400)):
        art[y0:y1, x0:x1] = (140, 100, 45)
        art[y0 + 4:y1 - 4, x0 + 4:x1 - 4] = (40, 28, 18)
    return bare, art


class OptionsTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.bare, cls.art = scene()
        cls.hidden = ob.fittings(cls.art)
        cls.plane = plank.resized(cls.bare, plank.ZONE)
        cls.small, cls.large = ob.light_plank(cls.art, cls.bare, cls.plane, cls.hidden)

    def test_a_frame_hides_the_plank_with_what_it_encloses(self):
        self.assertTrue(self.hidden[80, 500] and self.hidden[300, 130] and self.hidden[110, 128])
        self.assertFalse(self.hidden[150, 300] or self.hidden[420, 400] or self.hidden[20, 400])

    def test_the_plank_comes_to_the_arts_tone_at_its_place(self):
        np.testing.assert_allclose(self.small[410:440, 650:790], self.art[410:440, 650:790], atol=0.5)
        back = ob.sized(self.large, ob.UNITS, ob.Image.BOX)
        self.assertLess(np.abs(back - self.small)[60:430].mean(), 2.0)

    def test_a_sunk_field_loses_what_the_original_takes(self):
        taken, below, right = ob.field_shade(self.art, self.small)
        self.assertEqual(taken.shape, (ob.FIELD[1] - 1, ob.FIELD[0] - 1, 3))
        np.testing.assert_allclose(taken[10:40, 20:190].mean((0, 1)), (30, 26, 22), atol=1.5)
        np.testing.assert_allclose((below[3].mean(0), right[3][:-8].mean(0)), ((130, 105, 80),) * 2, atol=1)
        plane = self.large.copy()
        ob.lay_fields(plane, self.large, taken, below, right)
        x, y = ob.FIELDS[0]
        lit = plane[round((y + ob.FIELD[1]) * ob.K) - 2, round((x + 100) * ob.K)]
        np.testing.assert_allclose(lit, (130, 105, 80), atol=2)
        beside = np.s_[round(130 * ob.K):round(170 * ob.K), round(485 * ob.K):round(520 * ob.K)]
        np.testing.assert_array_equal(plane[beside], self.large[beside])

    def test_no_shade_where_the_art_has_none(self):
        shade = ob.shade_of(self.art, self.small, self.hidden)
        self.assertGreater(shade[415:438, 300:780].min(), 0.93)
        self.assertLessEqual(shade.max(), 1.0)

    def test_the_picture_comes_to_the_arts_tone(self):
        out = ob.toned(np.full((2160, 2880, 3), 60.0), self.art)
        np.testing.assert_allclose(ob.sized(out, ob.UNITS, ob.Image.BOX)[500:590, 100:700], self.art[500:590, 100:700], atol=0.5)

    def test_the_rivets_are_round_domes_of_the_arts_colour(self):
        art = np.full((600, 800, 3), (45.0, 45.0, 50.0))
        picture = ob.sized(art, ob.SIZE)
        yy, xx = np.mgrid[0:600, 0:800] + 0.5
        for x, y, radius in ob.RIVETS:
            art[np.hypot(xx - x, yy - y) < radius] = (150, 110, 60)
        ob.rivets(picture, art)
        for x, y, radius in ob.RIVETS:
            self.assertGreater(picture[round(y * ob.K), round(x * ob.K), 0], 120)
            np.testing.assert_allclose(picture[round((y + 5) * ob.K), round(x * ob.K)], (45, 45, 50), atol=1)

    def test_brass_takes_the_common_surface_and_wood_does_not(self):
        image = np.full((2160, 2880, 3), (54.0, 37.0, 23.0))
        x0, y0, x1, y1 = (round(v * ob.K) for v in (380, 60, 600, 66))
        image[y0:y1, x0:x1] = (140, 100, 45)
        sample = 60 + ndi.gaussian_filter(np.random.default_rng(1).standard_normal((68, 180)), 1.5)[..., None] * 20 * np.ones(3)
        out = ob.brassed(image, sample)
        middle = out[y0 + 6:y1 - 6, x0 + 6:x1 - 6]
        self.assertGreater(middle[..., 0].std(), 2)
        np.testing.assert_allclose(middle.mean((0, 1)), (140, 100, 45), rtol=0.03)
        self.assertGreater(out[y0:y0 + 2, x0 + 9:x1 - 9].mean(), out[y1 - 2:y1, x0 + 9:x1 - 9].mean() * 1.2)
        np.testing.assert_allclose(out[y1 + 6:y1 + 30, x0:x1], image[y1 + 6:y1 + 30, x0:x1], atol=1e-6)

    def test_the_surface_does_not_repeat(self):
        sample = 60 + ndi.gaussian_filter(np.random.default_rng(1).standard_normal((68, 180)), 1.5)[..., None] * 20 * np.ones(3)
        row = ob.brass_surface(sample)[700:716] - 1
        for shift in (36, 68, 180, 360, 720):
            self.assertLess(abs(np.corrcoef(row[:, :-shift].ravel(), row[:, shift:].ravel())[0, 1]), 0.1)

    def test_a_mend_carries_the_run_beside_it(self):
        picture = np.zeros((2160, 2880, 3)) + (np.arange(2160) % 7)[:, None, None]
        whole = picture.copy()
        for x0, y0, x1, y1, *_ in ob.MENDS:
            picture[round(y0 * ob.K):round(y1 * ob.K), round(x0 * ob.K):round(x1 * ob.K)] = 200
        ob.mend(picture)
        np.testing.assert_allclose(picture, whole)

    def test_a_bars_wave_goes(self):
        x0, y0, x1, y1 = (round(v * ob.K) for v in ob.STRAIGHTS[0])
        picture = np.zeros((2160, 2880, 3))
        for row in range(2160):
            picture[row, x0 + 8 + round(1.5 * np.sin(row / 6)):x1 - 8] = 120
        ob.straighten(picture)
        self.assertLess(np.ptp(picture[y0 + 60:y1 - 60, x0 + 8, 0]), 12)

    def test_crisp_edges_have_no_halo(self):
        image = np.full((60, 80, 3), 40.0)
        image[:, 40:] = 120
        image = ob.soft(image, 1.5)
        out = ob.crisped(image)
        self.assertGreater(np.abs(np.diff(out[30, :, 0])).max(), 1.3 * np.abs(np.diff(image[30, :, 0])).max())
        self.assertTrue(out.min() >= 40 * 0.93 and out.max() <= 120 * 1.06)

    def test_only_plain_iron_takes_the_wear(self):
        iron = np.full((140, 2880, 3), 50.0) + (np.arange(2880) // 2 % 2)[None, :, None] * 12
        picture = np.full((2160, 2880, 3), 46.0)
        ob.worn(picture, iron)
        self.assertGreater(picture[40:100, 100:600].std(), 2)
        x, y, _ = ob.RIVETS[1]
        for place in (np.s_[20:120, 960:1900], np.s_[round(y * ob.K) - 6:round(y * ob.K) + 6, round(x * ob.K) - 6:round(x * ob.K) + 6], np.s_[140:]):
            np.testing.assert_allclose(picture[place], 46)

    def test_the_ring_is_round(self):
        far = ob.distance(*ob.RING[:2])
        picture = np.repeat((np.exp(-((far - ob.RING[2]) ** 2)) * 200)[..., None], 3, 2)
        rolled = ob.turned_ring(picture)[..., 0]
        band = np.abs(far - ob.RING[2]) < 0.15
        self.assertLess(np.ptp(rolled[band]), 8)

    def test_places_lie_in_the_plate_and_the_kit_row_is_this_part(self):
        for x, y in ob.FIELDS:
            self.assertTrue(ob.TOP < y and y + ob.FIELD[1] < ob.BOTTOM and x + ob.FIELD[0] < 800)
        self.assertEqual(ob.PART, build_kit.OPTIONS_PLATE)
        kit = json.loads((Path(ob.__file__).parent / "kit.json").read_text())
        rows = {part["id"]: part for part in kit["parts"]}
        self.assertEqual((rows[ob.PART]["status"], tuple(rows[ob.PART]["size"])), ("master", ob.SIZE))
        for name in build_kit.UNDRAWN_PLATES:
            self.assertEqual((rows[name]["status"], rows[name]["note"]), ("planned", build_kit.UNDRAWN_PLATES[name]))

    def test_missing_and_changed_inputs_and_an_open_output_are_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            with self.assertRaises(ob.OptionsError):
                ob.inputs(root)
            for name in (f"census/frames/{ob.ART}/f0.png", ob.ENLARGED[0], ob.BRASS[0], ob.IRON_PICTURE[0]):
                (root / name).parent.mkdir(parents=True, exist_ok=True)
                ob.Image.new("RGB", (8, 6)).save(root / name)
            with self.assertRaisesRegex(ob.OptionsError, "not the picture"):
                ob.inputs(root)
            sha = hashlib.sha256((root / ob.ENLARGED[0]).read_bytes()).hexdigest()
            with mock.patch.multiple(ob, ENLARGED=(ob.ENLARGED[0], sha), BRASS=(ob.BRASS[0], sha), IRON_PICTURE=(ob.IRON_PICTURE[0], sha)), self.assertRaisesRegex(ob.OptionsError, "8 x 6"):
                ob.inputs(root)
            with contextlib.redirect_stderr(io.StringIO()):
                self.assertEqual(ob.main(["build", "--local-root", str(root / "a"), "--out", str(root / "b")]), 2)


if __name__ == "__main__":
    unittest.main()
