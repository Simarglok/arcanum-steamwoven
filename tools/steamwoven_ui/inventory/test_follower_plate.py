"""ARC-UI-4716, ARC-UI-5995: the places of the follower barter's plate (`follower_plate.py`)."""
import unittest

from tools.steamwoven_ui.kit import fixtures
from tools.steamwoven_ui.inventory import follower_plate
from tools.steamwoven_ui.controls import ring_kit


class FollowerPlateTests(unittest.TestCase):
    def test_the_sockets_are_the_domes_of_the_cycle_buttons(self):
        # the button's table position (art 825) plus the dome's centre in the button's art
        for (x, y), socket in zip(((155, 55), (253, 55)), follower_plate.SOCKETS):
            dome = ring_kit.ORIGINAL_DOME[757]
            self.assertAlmostEqual(x + dome[0], socket[0], delta=0.005)
            self.assertAlmostEqual(y + dome[1], socket[1], delta=0.005)

    def test_the_plate_is_a_fixture_at_its_box(self):
        x, y, width, height = follower_plate.PLATE_BOX
        fixture = fixtures.BY_ID[follower_plate.PLATE]
        self.assertEqual((width, height), (fixture.width, fixture.height))
        self.assertEqual((fixtures.snap(width), fixtures.snap(height)), fixture.master)

    def test_a_lobe_holds_its_ring_and_lies_in_the_box(self):
        left, top, width, height = follower_plate.PLATE_BOX
        for (x, y), (sx, sy) in zip(follower_plate.LOBES, follower_plate.SOCKETS):
            self.assertLess(((x - sx) ** 2 + (y - sy) ** 2) ** 0.5 + follower_plate.RING_OUT, follower_plate.LOBE_RADIUS - 1.5)
            self.assertGreater(x - follower_plate.LOBE_RADIUS, left)
            self.assertLess(x + follower_plate.LOBE_RADIUS, left + width)


if __name__ == "__main__":
    unittest.main()
