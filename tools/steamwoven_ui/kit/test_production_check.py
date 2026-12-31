"""ARC-UI-6869: the production check on synthetic rows, and the real tables."""
from __future__ import annotations

import copy
import unittest

from tools.steamwoven_ui.kit import census, kit_check, production_check as pc


def art(ident: str, batch: str = "B-BUTTONS") -> census.CensusArt:
    return census.CensusArt(ident, f"art{ident}", (10, 10), 1, "plate", batch, (), "drawn")


def part(ident: str, arts: list[str], status: str, batch: str = "B-BUTTONS") -> dict:
    return {"id": ident, "source_arts": arts, "status": status, "batch": batch}


ARTS = [art("1"), art("2"), art("3", "B-ICONS")]
PARTS = [part("plate.a", ["1"], "master"), part("plate.b", ["2"], "planned"), part("picture.c", ["3"], "not-made", "B-ICONS")]
ACCEPTED = {"1": {"art_id": "1", "name": "art1", "batch": "B-BUTTONS", "part": "plate.a", "issues": "#10", "prs": "#11 #12", "archive": "ARC-UI-10/final/"}}
NOT_MADE = {
    "plate.b": {"part": "plate.b", "arts": "2", "batch": "B-BUTTONS", "verdict": "gap", "drawn_from": "HD pack", "issue": "#20", "why": "not drawn yet"},
    "picture.c": {"part": "picture.c", "arts": "3", "batch": "B-ICONS", "verdict": "elsewhere", "drawn_from": "HD pack", "issue": "#21", "why": "decided"}}


class ProductionTests(unittest.TestCase):
    def run_check(self, change=None) -> list[str]:
        parts, accepted, not_made = copy.deepcopy((PARTS, ACCEPTED, NOT_MADE))
        if change:
            change(parts, accepted, not_made)
        return pc.check(ARTS, parts, accepted, not_made)

    def test_complete_tables_pass(self):
        self.assertEqual(self.run_check(), [])

    def test_every_hole_is_named(self):
        for change, words in (
                (lambda p, a, n: a.clear(), "neither an accepted part"),
                (lambda p, a, n: n.pop("plate.b"), "has no verdict"),
                (lambda p, a, n: n.pop("picture.c"), "has no verdict"),
                (lambda p, a, n: n["plate.b"].update(issue=""), "a verdict is one of"),
                (lambda p, a, n: n["plate.b"].update(verdict="later"), "a verdict is one of"),
                (lambda p, a, n: n["plate.b"].update(arts="7"), "arts or batch"),
                (lambda p, a, n: p[1].update(status="not-made"), "is status planned"),
                (lambda p, a, n: p[2].update(status="planned"), "is status not-made"),
                (lambda p, a, n: p[0].update(status="generated"), "listed as accepted"),
                (lambda p, a, n: p[1].update(status="master"), "has a verdict of a part that is not made"),
                (lambda p, a, n: a["1"].update(archive="-"), "needs its issues"),
                (lambda p, a, n: a["1"].update(part="plate.z"), "names plate.z"),
                (lambda p, a, n: a.update({"9": dict(a["1"])}), "no such art"),
                (lambda p, a, n: n.update({"plate.z": dict(n["plate.b"])}), "no such part")):
            with self.subTest(words):
                errors = self.run_check(change)
                self.assertTrue(any(words in line for line in errors), errors)

    def test_the_real_tables(self):
        errors = pc.check(census.load_arts(), kit_check.load_manifest()["parts"], pc.load(pc.ACCEPTED), pc.load(pc.NOT_MADE))
        self.assertEqual(errors, [])


if __name__ == "__main__":
    unittest.main()
