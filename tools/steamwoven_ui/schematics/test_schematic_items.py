"""ARC-UI-6299: the one corrected name of the game's item tables."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.schematics import schematic_items as items  # noqa: E402

LISTED, REAL = "i_elixir_of_hypnotic_suggestion.ART", "i_elixr_of_hypnotic_suggestion.ART"


class Corrected(unittest.TestCase):
    def names(self, *held: str) -> dict:
        files = {name.lower() for name in held}
        return items.corrected({4064: LISTED, 4065: "i_elixir_of_health.art"}, lambda file: file.lower() in files)

    def test_the_real_file_stands_for_the_misspelled_name_only(self):
        self.assertEqual(self.names(REAL, "i_elixr_of_health.art"), {4064: REAL, 4065: "i_elixir_of_health.art"})

    def test_a_source_with_the_listed_name_wins(self):
        self.assertEqual(self.names(REAL, LISTED)[4064], LISTED)

    def test_nothing_is_changed_when_neither_file_exists(self):
        self.assertEqual(self.names()[4064], LISTED)


if __name__ == "__main__":
    unittest.main()
