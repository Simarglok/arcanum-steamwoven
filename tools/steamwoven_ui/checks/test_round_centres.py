import contextlib
import io
import json
import tempfile
import unittest
from pathlib import Path

from tools.steamwoven_ui.checks import round_centres


def row(art=340, offset=(0.0, 0.0), shadow=(0.0, 0.0), proof=(0.0, 0.0), **more):
    return {"art": art, "index": 0, "view": "V", "ground": "plate", "unit": 2.4, "offset": list(offset), "shadow": list(shadow), "proof": list(proof), "window": "inventory", "size": "2560x1440", **more}


class RoundCentresTest(unittest.TestCase):
    def test_table_arts_are_read_from_the_source(self):
        arts = round_centres.table_arts(round_centres.TABLE.read_text(encoding="utf-8"))
        self.assertTrue({6, 11, 340, 357, 563, 624, 667, 668, 813} <= arts)

    def test_an_unknown_name_in_the_table_is_refused(self):
        with self.assertRaises(round_centres.InputError):
            round_centres.table_arts("Dictionary<int, Part> Parts = new()\n{\n        [Some.NewArt] = new(1),\n    };")

    def test_a_part_in_its_socket_passes(self):
        self.assertEqual([], round_centres.faults([row(offset=(0.05, -0.05))], {340}, ("2560x1440",)))

    def test_a_part_a_shadow_and_a_bad_proof_fail(self):
        for bad in (row(offset=(0.0, 0.08)), row(shadow=(-0.07, 0.0)), row(proof=(0.0, 0.03))):
            self.assertEqual(1, len(round_centres.faults([bad], {340}, ("2560x1440",))), bad)

    def test_a_named_cause_has_its_own_limit(self):
        take_all = dict(art=808, size="1024x768")
        self.assertEqual([], round_centres.faults([row(offset=(-0.24, 0.0), **take_all)], set(), ()))
        self.assertEqual(1, len(round_centres.faults([row(offset=(-0.3, 0.0), **take_all)], set(), ())))

    def test_a_part_that_was_not_read_fails(self):
        found = round_centres.faults([row()], {340, 813}, ("2560x1440", "1920x1080"))
        self.assertEqual(3, len(found))

    def test_exit_codes(self):
        with tempfile.TemporaryDirectory() as name, contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()):
            folder = Path(name)
            self.assertEqual(2, round_centres.main([name]))
            part = {key: value for key, value in row().items() if key not in ("window", "size")}
            parts = [dict(part, art=art) for art in round_centres.table_arts(round_centres.TABLE.read_text(encoding="utf-8"))]
            data = {"schema": 1, "window": "inventory", "size": [2560, 1440], "parts": parts}
            (folder / "a.json").write_text(json.dumps(data), encoding="utf-8")
            self.assertEqual(0, round_centres.main([name, "--sizes", "2560x1440", "--out", str(folder / "t.md")]))
            self.assertIn("| 340 |", (folder / "t.md").read_text(encoding="utf-8"))
            parts[0]["offset"] = [0.1, 0.0]
            (folder / "a.json").write_text(json.dumps(data), encoding="utf-8")
            self.assertEqual(1, round_centres.main([name, "--sizes", "2560x1440"]))


if __name__ == "__main__":
    unittest.main()
