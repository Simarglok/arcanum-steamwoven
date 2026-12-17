"""ARC-UI-4716: the follower barter's plate and socket ring (`follower_plate.py`), on synthetic pictures only."""
import unittest

from tools.steamwoven_ui import fixtures, follower_plate, ring_kit


class FollowerPlateTests(unittest.TestCase):
    def test_the_self_test_passes(self):
        self.assertEqual(0, follower_plate.self_test())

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


if __name__ == "__main__":
    unittest.main()
