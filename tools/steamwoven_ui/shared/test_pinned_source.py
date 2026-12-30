"""ARC-UI-5942: recipes of accepted parts take their brass and their dome from pinned pictures, never from today's masters. Synthetic pictures only."""
from __future__ import annotations

import contextlib
import dataclasses
import hashlib
import io
from pathlib import Path
import tempfile
import unittest
from unittest import mock

from tools.steamwoven_ui.controls import disc_kit, popup_kit, ring_button_kit, small_kit
from tools.steamwoven_ui.shared import pinned_source, pngio
from tools.steamwoven_ui.schematics import tab_kit


def plant(local: Path, pictures: dict[str, pngio.Image]) -> dict[str, pinned_source.Source]:
    """The pictures written where `SOURCES` names them; returns the entries with their hashes (for `mock.patch.dict(pinned_source.SOURCES, ...)`)."""
    entries = {}
    for key, image in pictures.items():
        source = pinned_source.SOURCES[key]
        file = local / source.file
        file.parent.mkdir(parents=True, exist_ok=True)
        pngio.write(file, image)
        entries[key] = dataclasses.replace(source, sha256=hashlib.sha256(file.read_bytes()).hexdigest())
    return entries


def brass(tone: tuple[int, int, int], w: int = 198, h: int = 192) -> pngio.Image:
    return pngio.Image.blank(w, h, (*tone, 255))


READERS = {   # every recipe that takes its look from a pinned picture: the keys it reads, how it reads them, its own error
    "small_kit": ((small_kit.DOME_PLATE, small_kit.DOME_RING), lambda local: bytes(small_kit.dome_plate(local, (102, 108)).data), small_kit.SmallError),
    "ring_button_kit": (ring_button_kit.BRASS_REFS, ring_button_kit.reference_brass, ring_button_kit.RingError),
    "tab_kit": ((tab_kit.PAGE_SOURCE,), lambda local: bytes(tab_kit.page_picture(local).data), tab_kit.KitError),
    "popup_kit": (popup_kit.BRASS_SOURCES, popup_kit.brass_material, popup_kit.KitError),
}


class PinnedSourceTests(unittest.TestCase):
    def setUp(self) -> None:
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.local = Path(folder.name)

    def planted(self, keys: tuple[str, ...]) -> None:
        patch = mock.patch.dict(pinned_source.SOURCES, plant(self.local, {key: brass((180, 140, 60), 138 if "combat" in key else 198, 138 if "combat" in key else 192) for key in keys}))
        patch.start()
        self.addCleanup(patch.stop)

    def test_every_source_is_an_archive_file_with_a_whole_hash(self) -> None:
        for key, source in pinned_source.SOURCES.items():
            self.assertRegex(source.file, r"^archive/ARC-UI-(5942|6101)/master/[\w.-]+\.png$", key)
            self.assertRegex(source.sha256, r"^[0-9a-f]{64}$", key)
        used = {key for keys, _, _ in READERS.values() for key in keys} | {ring_button_kit.OLIVE_PLATE, disc_kit.RING_MASTER, tab_kit.PAGE_SOURCE}
        self.assertEqual(used, set(pinned_source.SOURCES))

    def test_a_missing_source_is_refused_though_a_master_stands_there(self) -> None:
        for name, (keys, read, error) in READERS.items():
            (self.local / "masters").mkdir(exist_ok=True)
            for key in keys:
                pngio.write(self.local / "masters" / f"{pinned_source.SOURCES[key].part}.png", brass((180, 140, 60)))
            with self.subTest(name), self.assertRaisesRegex(error, "is missing"):
                read(self.local)

    def test_another_picture_in_the_place_of_any_source_is_refused(self) -> None:
        for name, (keys, read, error) in READERS.items():
            self.planted(keys)
            read(self.local)
            for key in keys:
                file = self.local / pinned_source.SOURCES[key].file
                kept = file.read_bytes()
                pngio.write(file, brass((179, 140, 60)))
                with self.subTest(f"{name} {key}"), self.assertRaisesRegex(error, f"not the pinned source {key}"):
                    read(self.local)
                file.write_bytes(kept)

    def test_a_new_master_changes_nothing(self) -> None:
        (self.local / "masters").mkdir()
        for name, (keys, read, _) in READERS.items():
            self.planted(keys)
            before = read(self.local)
            for key in keys:
                pngio.write(self.local / "masters" / f"{pinned_source.SOURCES[key].part}.png", brass((90, 90, 160)))
            with self.subTest(name):
                self.assertEqual(read(self.local), before)

    def test_the_command_names_every_problem(self) -> None:
        self.planted(tuple(pinned_source.SOURCES))
        for code, spoil in ((0, False), (1, True)):
            if spoil:
                (self.local / pinned_source.SOURCES["hud_ring_4226"].file).unlink()
            text = io.StringIO()
            with contextlib.redirect_stdout(text):
                self.assertEqual(pinned_source.main(["--local-root", str(self.local)]), code)
        self.assertIn("1 problem(s)", text.getvalue())


if __name__ == "__main__":
    unittest.main()
