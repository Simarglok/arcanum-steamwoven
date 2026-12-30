"""ARC-UI-5978: tests of red_cover.py on synthetic arrays only (no original art). Needs the private venv of schematic.py."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
import numpy as np  # noqa: E402

from tools.steamwoven_ui.books import red_cover as rc  # noqa: E402

K = 4
UNITS = (355, 561)
SIZE = (UNITS[0] * K, UNITS[1] * K)
LEFT, TOP, RIGHT, BOTTOM = rc.PAGES
RED = np.array([64.0, 31.0, 30.0])


def original() -> np.ndarray:
    """Red cloth, a grey headband at the head and the foot of the spine, an open hole."""
    art = np.dstack([np.full((*UNITS, 3), RED), np.full(UNITS, 255.0)])
    for rows in ((8, 12), (344, 347)):
        art[rows[0]:rows[1], 251:310, :3] = 80
    art[13:343, 14:551, 3] = 0
    return art


def book(shift: float = 0.0) -> np.ndarray:
    """The black book: dark cloth, light pages, bright beads in the headband."""
    out = np.full((*SIZE, 3), 20.0)
    out[round((TOP + shift) * K):round(BOTTOM * K), round(LEFT * K):round(RIGHT * K)] = 180
    beads = (np.arange(SIZE[1]) // (3 * K)) % 2 * 60 + 30.0
    out[round(6.5 * K):round(10.5 * K), 251 * K:310 * K] = beads[251 * K:310 * K, None]
    return out


class RedCoverTests(unittest.TestCase):
    def frame(self) -> np.ndarray:
        cloth = np.dstack([np.full((*SIZE, 3), RED), np.full(SIZE, 255.0)])
        cloth[13 * K:343 * K, 14 * K:551 * K, 3] = 0
        return cloth

    def test_the_cloth_comes_to_the_originals_colour(self):
        gain = rc.cloth_tone(self.frame() * 0.8, original(), K)
        self.assertTrue(np.allclose(gain, 1.25))

    def test_the_page_edge_is_found_where_it_is_drawn(self):
        edges = rc.page_edges(book(0.5), K)
        self.assertAlmostEqual(np.median(edges["top"]), TOP + 0.5, delta=0.01)
        for name, at in (("left", LEFT), ("right", RIGHT), ("foot", BOTTOM)):
            self.assertAlmostEqual(np.median(edges[name]), at, delta=0.5 / K + 0.01)
        cover = rc.pages_cover(edges, SIZE, K)
        self.assertEqual((cover[SIZE[0] // 2, SIZE[1] // 2], cover[0, 0], cover[-1, -1]), (1, 0, 0))

    def test_the_wire_goes_and_the_cloth_away_from_the_hole_stays(self):
        cloth = np.random.default_rng(3).uniform(20, 60, (*SIZE, 3))
        y0, x0, y1, x1 = (round(v * K) for v in (TOP, LEFT, BOTTOM, RIGHT))
        for at in (y0, y1):
            cloth[at - 2:at + 2, x0:x1] = 250
        for at in (x0, x1):
            cloth[y0:y1, at - 2:at + 2] = 250
        out = rc.without_wire(cloth, K)
        self.assertLessEqual(out.max(), 60)
        self.assertTrue((out[:round(9 * K)] == cloth[:round(9 * K)]).all())
        self.assertTrue((out[:, :9 * K] == cloth[:, :9 * K]).all())
        self.assertTrue((out[round(346 * K):] == cloth[round(346 * K):]).all())

    def test_the_weave_runs_on_beside_the_pages_instead_of_being_mirrored(self):
        rows, columns = np.mgrid[0:SIZE[0], 0:SIZE[1]]
        weave = np.repeat((40 + 20 * ((rows + columns) % 6 / 5))[..., None], 3, 2)      # a slanted thread: a mirror would turn its slant round
        cloth = weave.copy()
        line = round(TOP * K)
        cloth[line - 8:line + 2, 60:2000] = 250
        out = rc.without_wire(cloth, K)
        self.assertTrue((out[line - 8:line + 2, 60:2000] == weave[line - 8:line + 2, 60:2000]).all())

    def test_a_smear_gets_the_weave_beside_it(self):
        cloth = np.full((*SIZE, 3), RED)
        top, _, left, right, _ = rc.SMEARS[1]
        cloth[round((top + 1) * K):40, round((left + 1) * K):round((right - 1) * K)] = 200
        self.assertTrue(np.allclose(rc.without_smears(cloth, K), RED))

    def test_the_spine_has_the_originals_light_and_the_books_beads(self):
        cloth = np.full((*SIZE, 3), RED)
        cloth[2 * K:8 * K, 252 * K:258 * K] = 150                                     # the invented rivet
        out = rc.spine(cloth, book(), original(), K)
        self.assertLess(abs(out[2 * K:6 * K, 252 * K:258 * K].mean((0, 1)) - RED).max(), 2)
        beads = out[round(9.5 * K), 256 * K:300 * K]
        self.assertGreater(np.ptp(beads @ rc.LUMA), 30)
        self.assertLess(np.ptp(beads, axis=1).max(), 3)                               # grey, not red
        self.assertLess(abs(beads.mean() - 80), 12)
        self.assertTrue((out[:, :240 * K] == cloth[:, :240 * K]).all() and (out[:, 325 * K:] == cloth[:, 325 * K:]).all())

    def test_the_foot_has_its_own_shaded_headband_and_no_rivet(self):
        art, drawn, frame = original(), book(), self.frame()
        art[344:347, 251:310, :3] = 16
        art[347:, :, :3] = RED / 3
        beads = (np.arange(SIZE[1]) // (3 * K)) % 2 * 60 + 30.0
        drawn[round(344.2 * K):347 * K, 251 * K:310 * K] = beads[251 * K:310 * K, None]
        cloth = np.full((*SIZE, 3), RED / 3)
        cloth[345 * K:352 * K, 252 * K:258 * K] = 150                                 # the invented rivet
        out = rc.compose(frame, cloth, drawn, art, K)[..., :3]
        self.assertLess(abs(out[349 * K:352 * K, 252 * K:258 * K].mean((0, 1)) - RED / 3).max(), 2)
        band = out[round(345.5 * K), 252 * K:300 * K]
        self.assertGreater(np.ptp(band @ rc.LUMA), 6)
        self.assertLess(np.ptp(band, axis=1).max(), 3)
        self.assertLess(abs(band.mean() - 16), 4)

    def test_the_opening_stays_and_its_edge_is_the_books_page(self):
        frame = self.frame()
        out = rc.compose(frame, frame[..., :3], book(), original(), K)
        self.assertTrue((out[..., 3] == frame[..., 3]).all())
        self.assertTrue(np.allclose(out[round(12.5 * K) + 1, 100 * K, :3], 180))
        self.assertTrue(np.allclose(out[200 * K, 13 * K, :3], 180))
        self.assertTrue(np.allclose(out[200 * K, 5 * K, :3], RED))


if __name__ == "__main__":
    unittest.main()
