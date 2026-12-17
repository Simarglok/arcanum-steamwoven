"""ARC-DEV-3475: the kit install step (bake what is missing, compare with kit.json) on synthetic masters; no game file."""
from __future__ import annotations

import json
from pathlib import Path
import tempfile
import unittest

from tools.steamwoven_ui import bake, fixtures, kit_install, pngio


class KitInstallTests(unittest.TestCase):
    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        root = Path(temporary.name)
        self.masters, self.out, self.kit = root / "masters", root / "baked", root / "kit.json"
        self.masters.mkdir()
        self.parts: list[dict] = []

    def part(self, part_id: str, status: str = "master", master: bool = True, provenance: str | None = "fit:x", seed: int = 36) -> None:
        self.parts.append({"id": part_id, "size": [seed, 24], "size_basis": "units", "status": status, "provenance": provenance})
        if master:
            self.master(part_id, seed)
        self.kit.write_text(json.dumps({"parts": self.parts}))

    def master(self, part_id: str, width: int = 36) -> None:
        (self.masters / f"{part_id}.png").write_bytes(pngio.encode(bake._synthetic_master(width, 24)))

    def install(self, **options) -> tuple[bool, list[str]]:
        return kit_install.install(self.masters, self.out, self.kit, **options)

    def test_a_lost_fixture_master_with_nothing_baked_fails_and_is_named(self) -> None:
        passed, lines = kit_install.install(self.masters, self.out, bake.KIT)  # the real kit.json, no master and no baked set
        self.assertFalse(passed)
        for fixture in fixtures.FIXTURES:
            self.assertTrue(any(line.startswith(f"ERROR {fixture.ident}: no master file and not baked") for line in lines), fixture.ident)

    def test_what_is_missing_is_baked_in_every_step_and_a_second_run_bakes_nothing(self) -> None:
        self.part("plate.a")
        self.part("fixture.b", status="planned", provenance=None)  # a master on disk is accepted whatever its status says
        self.part("plate.later", status="planned", master=False, provenance=None)
        self.part("picture.pack", master=False, provenance="rule:icon_rule:picture.pack")  # HD pack art, not a kit master
        passed, lines = self.install()
        self.assertTrue(passed, lines)
        self.assertIn("2 accepted parts", lines[-1])
        self.assertIn("8 step files baked now", lines[-1])
        for step in bake.STEPS:
            self.assertEqual([p["id"] for p in bake.read_manifest(self.out / step)["parts"]], ["fixture.b", "plate.a"])
        passed, lines = self.install()
        self.assertTrue(passed, lines)
        self.assertIn("0 step files baked now", lines[-1])

    def test_a_new_step_picture_counts_as_not_installed(self) -> None:  # ARC-UI-4405
        self.part("plate.a")
        self.assertTrue(self.install()[0])
        path, record = bake.step_picture_paths(self.masters, "x1-2", "plate.a")
        path.parent.mkdir(parents=True)
        path.write_bytes(pngio.encode(bake._synthetic_master(18, 12)))
        record.write_text(json.dumps({"master_sha256": bake.sha256((self.masters / "plate.a.png").read_bytes())}))
        passed, lines = self.install(dry_run=True)
        self.assertFalse(passed)
        self.assertIn("ERROR plate.a: baked from an older master or bake (x1-2)", lines)
        self.assertTrue(self.install()[0])
        self.assertEqual(pngio.read(self.out / "x1-2" / "plate.a.png").data, bake._synthetic_master(18, 12).data)

    def test_a_new_master_and_a_lost_baked_file_are_baked_again(self) -> None:
        self.part("plate.a")
        self.assertTrue(self.install()[0])
        (self.out / "x1-2" / "plate.a.png").unlink()
        passed, lines = self.install(dry_run=True)
        self.assertFalse(passed)
        self.assertIn("ERROR plate.a: the baked file is missing or changed (x1-2)", lines)
        self.assertTrue(self.install()[0])
        image = bake._synthetic_master(36, 24)
        image.data[0] ^= 255
        image.data[3] = 255
        (self.masters / "plate.a.png").write_bytes(pngio.encode(image))
        passed, lines = self.install(dry_run=True)
        self.assertIn("baked from an older master", "\n".join(lines))
        self.assertTrue(self.install()[0])

    def test_an_extra_png_that_is_not_a_kit_part_is_warned_by_name_and_does_not_fail(self) -> None:
        self.part("plate.a")
        (self.masters / "plate.rejected.png").write_bytes(b"not even a png")
        passed, lines = self.install()
        self.assertTrue(passed, lines)
        self.assertIn(f"WARN {self.masters / 'plate.rejected.png'}: not a part of kit.json, not baked", lines)
        self.assertFalse((self.out / "x1" / "plate.rejected.png").exists())

    def test_parts_that_cannot_be_baked_fail_and_are_all_named_in_the_last_line(self) -> None:
        self.part("plate.a")
        self.part("plate.gone", master=False)
        self.part("plate.broken", master=False)
        (self.masters / "plate.broken.png").write_bytes(b"not a png")
        passed, lines = self.install()
        self.assertFalse(passed)
        self.assertEqual(lines[-1], "KIT install FAIL: 2 of 3 accepted parts are missing from the baked sets: plate.broken, plate.gone")
        self.assertIn("ERROR plate.gone: no master file and not baked (x1, x2-3, x1-2, x1-3)", lines)
        self.assertTrue((self.out / "x1" / "plate.a.png").is_file(), "the others are installed")

    def test_a_master_that_went_after_its_bake_is_a_warning(self) -> None:
        self.part("plate.a")
        self.part("plate.b")
        self.assertTrue(self.install()[0])
        (self.masters / "plate.b.png").unlink()
        passed, lines = self.install()
        self.assertTrue(passed, lines)
        self.assertIn("WARN plate.b: its master file is gone, the baked copy stays", lines)

    def test_a_size_kit_json_does_not_allow_fails_even_when_an_older_bake_is_there(self) -> None:
        self.part("plate.a")
        self.assertTrue(self.install()[0])
        self.parts[0]["size"] = [48, 24]
        self.kit.write_text(json.dumps({"parts": self.parts}))
        passed, lines = self.install()
        self.assertFalse(passed)
        self.assertIn("plate.a", lines[-1])

    def test_a_machine_without_a_kit_skips_and_says_so(self) -> None:
        self.part("plate.a", master=False)
        self.masters.rmdir()
        passed, lines = self.install()
        self.assertTrue(passed)
        self.assertTrue(lines[0].startswith("KIT install SKIP"), lines)
        self.assertFalse(self.out.exists())

    def test_the_repositorys_own_kit_names_its_hd_pack_arts_apart(self) -> None:
        parts = json.loads(bake.KIT.read_text(encoding="utf-8"))["parts"]
        accepted = set(kit_install.accepted_parts(parts, {}))
        self.assertIn("board.inttop", accepted)
        self.assertNotIn("picture.scroll_0", accepted)
