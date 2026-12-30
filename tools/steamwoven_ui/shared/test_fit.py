"""ARC-DEV-2459: tests of the fit tool on synthetic images (no game file, no original art).

    python3 -B -m unittest tools.steamwoven_ui.shared.test_fit
"""
from __future__ import annotations

import contextlib
import io
import json
import math
import random
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from tools.steamwoven_ui.shared import fit, pngio, tone_check


def solid(w: int, h: int, rgba: tuple[int, int, int, int], alpha_source: bool = True) -> pngio.Image:
    return pngio.Image(w, h, bytearray(bytes(rgba) * (w * h)), alpha_source)


def textured(w: int, h: int, base: tuple[int, int, int], amplitude: int = 12) -> pngio.Image:
    """A grain of fixed pattern around a base colour (opaque)."""
    data = bytearray()
    for y in range(h):
        for x in range(w):
            n = ((x * 7 + y * 13) % 11 - 5) * amplitude // 5
            data += bytes((max(0, min(255, base[0] + n)), max(0, min(255, base[1] + n)), max(0, min(255, base[2] + n)), 255))
    return pngio.Image(w, h, data)


def naive_keyed(image: pngio.Image, background: tuple[int, int, int], low: float = 10, high: float = 60) -> pngio.Image:
    """What a plain key does: alpha from the distance, the colours left as they are (the halo the fit tool must not leave)."""
    out = pngio.Image(image.w, image.h, bytearray(image.data), True)
    for i in range(image.w * image.h):
        o = i * 4
        d = math.dist(out.data[o:o + 3], background)
        out.data[o + 3] = 0 if d <= low else 255 if d >= high else round(255 * (d - low) / (high - low))
    return out


def part_manifest(tmp: Path, parts: list[dict]) -> Path:
    path = tmp / "kit.json"
    path.write_text(json.dumps({"schema": 1, "windows": {}, "parts": parts, "excluded": {}}), encoding="utf-8")
    return path


def make_sheet(local: Path, cutouts: dict[str, tuple[str, pngio.Image]]) -> str:
    """A fake approved sheet under `local`: sheet.png, cutouts and their provenance record; returns the sheet's sha256."""
    folder = local / "material-sheet" / "cutouts"
    folder.mkdir(parents=True, exist_ok=True)
    record = {}
    for cut_id, (material, image) in cutouts.items():
        blob = pngio.encode(image)
        (folder / f"{cut_id}.png").write_bytes(blob)
        record[cut_id] = {"material": material, "sha256": fit.sha256_bytes(blob)}
    (folder / "cutouts.provenance.json").write_text(json.dumps(record), encoding="utf-8")
    sheet = local / "material-sheet" / "sheet.png"
    sheet.write_bytes(pngio.encode(solid(12, 12, (1, 2, 3, 255))))
    return fit.sha256_file(sheet)


def mean_lab(image: pngio.Image) -> tuple[float, float, float]:
    sums, n = [0.0, 0.0, 0.0], 0
    for i in range(image.w * image.h):
        o = i * 4
        if image.data[o + 3] == 255:
            lab = tone_check._pixel_lab(*image.data[o:o + 3])
            for c in range(3):
                sums[c] += lab[c]
            n += 1
    return tuple(s / n for s in sums)  # type: ignore[return-value]


MAGENTA = (255, 0, 255)


def spoked_keyed(size: int = 384, background: tuple[int, int, int] = MAGENTA, blur: int = 2) -> pngio.Image:
    """A thin and textured object on a flat key, with a soft mix wider than the keying's edge zone (as a generator draws it): a toothed ring, 3 px spokes and a hair, no
    art. No pixel of the art itself leans to magenta or green."""
    c = (size - 1) / 2
    cover = []
    for y in range(size):
        for x in range(size):
            r, a = math.hypot(x - c, y - c), math.atan2(y - c, x - c)
            ring = abs(r - size * 0.30) <= 3.5 + 2 * (math.sin(a * 17) > 0)
            spoke = r <= size * 0.30 and min(abs(x - c), abs(y - c)) <= 1.5
            hair = abs(x - y) <= 0 and size * 0.08 <= x <= size * 0.22
            cover.append(1.0 if ring or spoke or hair or r <= size * 0.09 else 0.0)
    for _ in range(blur):
        cover = [sum(cover[yy * size + xx] for yy in range(max(0, y - 1), min(size, y + 2)) for xx in range(max(0, x - 1), min(size, x + 2))) / 9
                 for y in range(size) for x in range(size)]
    art = textured(size, size, (160, 128, 72), 30).data
    data = bytearray()
    for i, a in enumerate(cover):
        data += bytes((*(round(a * art[i * 4 + k] + (1 - a) * background[k]) for k in range(3)), 255))
    return pngio.Image(size, size, data)


def pink_pixels(image: pngio.Image) -> int:
    """The test's own reading of "key-coloured" for magenta, not the tool's: red well over green and blue not far under it, on a pixel that shows (alpha 32 and more)."""
    return sum(1 for r, g, b, a in zip(*(image.data[k::4] for k in range(4))) if a >= 32 and r > g + 15 and b >= g - 10)


class DespillTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.source = spoked_keyed()
        cls.plain, cls.plain_report = fit.fit_image(cls.source, (192, 192), key="border")
        cls.clean, cls.report = fit.fit_image(cls.source, (192, 192), key="border", remove_spill=True)

    def test_no_key_coloured_pixel_stays(self) -> None:
        self.assertGreater(pink_pixels(self.plain), 100)  # the stock fit leaves the key on this shape
        self.assertEqual(pink_pixels(self.clean), 0)
        self.assertEqual(self.report["spill"]["edge_tinted"], 0)
        self.assertGreater(self.report["despill"]["pixels"], 100)

    def test_the_gate_passes_the_cleaned_and_fails_the_uncleaned(self) -> None:
        self.assertEqual(fit.gates(self.report, (192, 192)), [])
        failures = fit.spill_failures(fit.key_spill(self.plain, MAGENTA))
        self.assertTrue(any("edge pixels are key-coloured" in f for f in failures), failures)
        self.assertTrue(any("edge halo" in f for f in fit.gates(self.plain_report, (192, 192))))  # the stock gate refuses the shape either way
        self.assertGreater(self.report["halo"]["p95_de"], fit.HALO_P95_DE)

    def test_only_the_edge_changes_and_a_second_run_changes_nothing(self) -> None:
        after = pngio.Image(192, 192, bytearray(self.plain.data), True)
        report = fit.despill(after, MAGENTA)
        edge = fit.edge_pixels(self.plain)
        for i in range(192 * 192):
            o = i * 4
            if i not in edge:
                self.assertEqual(self.plain.data[o:o + 4], after.data[o:o + 4])
            elif after.data[o + 3]:
                self.assertEqual(self.plain.data[o + 3], after.data[o + 3])
        self.assertEqual(sum(1 for i in range(192 * 192) if self.plain.data[i * 4 + 3] and not after.data[i * 4 + 3]), report["haze_removed"])
        again = pngio.Image(192, 192, bytearray(after.data), True)
        second = fit.despill(again, MAGENTA)
        self.assertEqual((second["pixels"], second["haze_removed"]), (0, 0))
        self.assertEqual(again.data, after.data)

    def test_a_faint_mix_is_spill_beside_clean_art_and_art_beside_its_own_colour(self) -> None:
        def block(left: tuple[int, int, int], right: tuple[int, int, int]) -> pngio.Image:
            image = solid(24, 24, (0, 0, 0, 0))
            for y in range(6, 18):
                for x in range(6, 18):
                    image.data[(y * 24 + x) * 4:(y * 24 + x) * 4 + 4] = bytes((*(left if x < 17 else right), 255))
            return image
        salmon = (190, 105, 108)  # brass with a fifth of magenta: min(R, B) - G is only 3
        mixed = block((160, 128, 72), salmon)
        self.assertEqual(fit.key_spill(mixed, MAGENTA)["edge_tinted"], 12)
        self.assertEqual(fit.despill(mixed, MAGENTA)["pixels"], 12)
        r, g, b = mixed.data[(12 * 24 + 17) * 4:(12 * 24 + 17) * 4 + 3]
        self.assertTrue(r > g > b, (r, g, b))
        red = block(salmon, salmon)
        self.assertEqual((fit.key_spill(red, MAGENTA)["edge_tinted"], fit.despill(red, MAGENTA)["pixels"]), (0, 0))

    def test_art_of_its_own_colour_beside_brass_is_left(self) -> None:
        for other in ((10, 10, 12), (20, 20, 30), (20, 18, 20), (170, 20, 20), (170, 20, 22), (140, 145, 155), (100, 100, 100)):
            image = solid(32, 32, (0, 0, 0, 0))
            for y in range(4, 28):
                for x in range(4, 28):
                    image.data[(y * 32 + x) * 4:(y * 32 + x) * 4 + 4] = bytes((*((160, 128, 72) if x < 16 else other), 255))
            before = bytes(image.data)
            self.assertEqual((fit.despill(image, MAGENTA)["pixels"], bytes(image.data) == before), (0, True), other)
            self.assertEqual(fit.spill_failures(fit.key_spill(image, MAGENTA)), [], other)

    def test_a_fringe_deeper_than_the_despill_fails_the_gate(self) -> None:
        image = solid(120, 120, (0, 0, 0, 0))
        for y in range(10, 110):
            for x in range(10, 110):
                deep = min(x - 10, 109 - x, y - 10, 109 - y)
                image.data[(y * 120 + x) * 4:(y * 120 + x) * 4 + 4] = bytes((200, 20, 200, 255) if deep < fit.EDGE_RADIUS + 1 else (160, 128, 72, 255))
        fit.despill(image, MAGENTA)
        spill = fit.key_spill(image, MAGENTA)
        self.assertEqual((spill["edge_tinted"], spill["interior_share"] < fit.SPILL_INTERIOR_MAX_SHARE * 3), (0, True))
        self.assertTrue(any("just behind the edge" in f for f in fit.spill_failures(spill)))

    def test_noise_of_dark_and_grey_art_passes_the_ring(self) -> None:
        for base in ((30, 28, 30), (90, 88, 90), (40, 40, 40)):
            image = solid(200, 200, (0, 0, 0, 0))
            rng = random.Random(4223)
            for y in range(20, 180):
                for x in range(20, 180):
                    luma = rng.randint(-6, 6)
                    image.data[(y * 200 + x) * 4:(y * 200 + x) * 4 + 4] = bytes((*(max(0, v + luma + rng.randint(-3, 3)) for v in base), 255))
            fit.despill(image, MAGENTA)
            spill = fit.key_spill(image, MAGENTA)
            self.assertEqual(fit.spill_failures(spill), [], (base, spill))

    def test_nearly_opaque_art_is_a_reference_and_an_empty_image_fails(self) -> None:
        image = solid(24, 24, (0, 0, 0, 0))
        for y in range(6, 18):
            for x in range(6, 18):
                image.data[(y * 24 + x) * 4:(y * 24 + x) * 4 + 4] = bytes((160, 128, 72, 253) if x < 17 else (190, 105, 108, 253))
        self.assertEqual(fit.despill(image, MAGENTA)["pixels"], 12)
        self.assertTrue(fit.spill_failures(fit.key_spill(solid(12, 12, (0, 0, 0, 0)), MAGENTA)))

    def test_a_faint_key_haze_away_from_the_art_is_removed(self) -> None:
        image = solid(32, 32, (0, 0, 0, 0))
        for y in range(4, 14):
            for x in range(4, 14):
                image.data[(y * 32 + x) * 4:(y * 32 + x) * 4 + 4] = bytes((160, 128, 72, 255))
        image.data[(25 * 32 + 25) * 4:(25 * 32 + 25) * 4 + 4] = bytes((200, 20, 200, 20))
        image.data[(25 * 32 + 5) * 4:(25 * 32 + 5) * 4 + 4] = bytes((20, 18, 12, 20))  # a faint shadow without the key stays
        self.assertEqual(fit.despill(image, MAGENTA)["haze_removed"], 1)
        self.assertEqual(bytes(image.data[(25 * 32 + 25) * 4:(25 * 32 + 25) * 4 + 4]), bytes(4))
        self.assertEqual(image.data[(25 * 32 + 5) * 4 + 3], 20)

    def test_a_pixel_takes_the_hue_of_the_art_beside_it(self) -> None:
        image = solid(24, 24, (0, 0, 0, 0))
        for y in range(6, 18):
            for x in range(6, 18):
                image.data[(y * 24 + x) * 4:(y * 24 + x) * 4 + 4] = bytes((160, 120, 60, 255) if x < 16 else (200, 40, 190, 255))
        report = fit.despill(image, MAGENTA)
        self.assertEqual((report["pixels"], report["without_clean_art"]), (24, 0))
        r, g, b = image.data[(12 * 24 + 17) * 4:(12 * 24 + 17) * 4 + 3]
        self.assertTrue(r > g > b, (r, g, b))
        self.assertAlmostEqual(g / r, 0.75, delta=0.02)

    def test_a_part_tinted_all_over_loses_the_key_channels(self) -> None:
        image = solid(16, 16, (0, 0, 0, 0))
        for x in range(4, 12):
            image.data[(8 * 16 + x) * 4:(8 * 16 + x) * 4 + 4] = bytes((170, 60, 150, 255))
        report = fit.despill(image, MAGENTA)
        self.assertEqual((report["pixels"], report["without_clean_art"]), (8, 8))
        self.assertEqual(bytes(image.data[(8 * 16 + 6) * 4:(8 * 16 + 6) * 4 + 3]), bytes((60, 60, 60)))
        self.assertEqual(fit.spill_failures(fit.key_spill(image, MAGENTA)), [])

    def test_key_colour_behind_the_edge_fails_the_gate_and_is_left(self) -> None:
        image = solid(48, 48, (0, 0, 0, 0))
        for y in range(4, 44):
            for x in range(4, 44):
                image.data[(y * 48 + x) * 4:(y * 48 + x) * 4 + 4] = bytes((180, 40, 180, 255) if 18 <= x < 30 and 18 <= y < 30 else (160, 120, 60, 255))
        before = bytes(image.data)
        self.assertEqual(fit.despill(image, MAGENTA)["pixels"], 0)
        self.assertEqual(bytes(image.data), before)
        failures = fit.spill_failures(fit.key_spill(image, MAGENTA))
        self.assertEqual(len(failures), 1)
        self.assertIn("behind the edge", failures[0])

    def test_a_green_key(self) -> None:
        green = (0, 255, 0)
        master, report = fit.fit_image(spoked_keyed(background=green), (192, 192), key="#00FF00", remove_spill=True)
        self.assertEqual(report["spill"]["edge_tinted"], 0)
        self.assertEqual(fit.gates(report, (192, 192)), [])
        self.assertEqual(sum(1 for r, g, b, a in zip(*(master.data[k::4] for k in range(4))) if a and g > max(r, b) + fit.KEY_TINT_MAX), 0)

    def test_real_alpha_takes_the_named_colour_and_bad_inputs_are_refused(self) -> None:
        cut = naive_keyed(self.source, MAGENTA)
        _, report = fit.fit_image(cut, (192, 192), key="#FF00FF", remove_spill=True)
        self.assertEqual((report["alpha"], report["spill"]["edge_tinted"]), ("source", 0))
        for source, key in ((cut, "none"), (cut, "border"), (textured(96, 96, (90, 60, 40)), "none"), (spoked_keyed(background=(128, 128, 128)), "border")):
            with self.assertRaises(fit.FitError):
                fit.fit_image(source, (192, 192), key=key, remove_spill=True)

    def test_without_despill_the_report_is_as_before(self) -> None:
        self.assertNotIn("despill", self.plain_report)
        self.assertNotIn("spill", self.plain_report)


class ResampleTest(unittest.TestCase):
    def test_taps_sum_to_one(self) -> None:
        for src, dst in ((100, 36), (36, 100), (60, 60), (7, 60), (60, 7)):
            for kind in ("auto", "linear"):
                idx, wts = fit.axis_taps(src, dst, 5, kind)
                for o in range(dst):
                    self.assertAlmostEqual(sum(w[o] for w in wts), 1.0, places=6, msg=f"{src}->{dst} {kind} {o}")
                    for k in idx:
                        self.assertTrue(5 <= k[o] < 5 + src)

    def test_constant_stays_constant_and_size_is_exact(self) -> None:
        for src, dst in (((48, 36), (120, 90)), ((300, 225), (60, 48)), ((50, 50), (50, 50))):
            out = fit.resample_image(solid(*src, (90, 120, 150, 255)), (0, 0, *src), *dst)
            self.assertEqual((out.w, out.h), dst)
            for x, y in ((0, 0), (dst[0] - 1, dst[1] - 1), (dst[0] // 2, dst[1] // 2)):
                self.assertEqual(out.pixel(x, y), (90, 120, 150, 255))

    def test_identity_copy(self) -> None:
        image = textured(24, 18, (100, 80, 60))
        self.assertEqual(bytes(fit.resample_image(image, (0, 0, 24, 18), 24, 18).data), bytes(image.data))

    def test_crop_takes_only_the_rectangle(self) -> None:
        image = solid(40, 40, (200, 0, 0, 255))
        for y in range(10, 30):
            for x in range(10, 30):
                image.data[(y * 40 + x) * 4:(y * 40 + x) * 4 + 4] = bytes((0, 0, 200, 255))
        out = fit.resample_image(image, (10, 10, 20, 20), 12, 12)
        self.assertEqual(out.pixel(0, 0), (0, 0, 200, 255))
        self.assertEqual(out.pixel(11, 11), (0, 0, 200, 255))

    def test_transparent_colour_does_not_bleed(self) -> None:
        image = solid(20, 20, (0, 255, 0, 0))  # transparent green
        for y in range(20):
            for x in range(10):
                image.data[(y * 20 + x) * 4:(y * 20 + x) * 4 + 4] = bytes((200, 50, 50, 255))
        out = fit.resample_image(image, (0, 0, 20, 20), 60, 60)
        for y in range(60):
            for x in range(60):
                p = out.pixel(x, y)
                if p[3] > 0:
                    self.assertGreater(p[0], 180, f"green bled into {x},{y}: {p}")


class AlphaTest(unittest.TestCase):
    def test_keyed_disc_has_no_halo_and_naive_key_has(self) -> None:
        magenta = (255, 0, 255)
        source = fit.synthetic_disc(96, magenta)
        naive = naive_keyed(source, magenta)
        self.assertGreater(fit.edge_halo(naive)["mean_de"], fit.HALO_MEAN_DE * 3)
        master, report = fit.fit_image(source, (180, 180), key="border")
        self.assertEqual(fit.gates(report, (180, 180)), [])
        self.assertLessEqual(report["halo"]["mean_de"], fit.HALO_MEAN_DE)
        self.assertGreater(report["halo"]["measured"], 50)
        self.assertEqual(master.pixel(0, 0), (0, 0, 0, 0))  # background: fully transparent, stored as 0 0 0 0
        self.assertEqual(master.pixel(90, 90)[3], 255)

    def test_explicit_key_colour(self) -> None:
        source = fit.synthetic_disc(96, (0, 255, 0))
        master, report = fit.fit_image(source, (96, 96), key="#00FF00")
        self.assertEqual(report["alpha"], "key")
        self.assertEqual(fit.gates(report, (96, 96)), [])
        self.assertEqual(master.pixel(2, 2)[3], 0)

    def test_contaminated_alpha_edge_is_cleaned(self) -> None:
        """A source with real alpha whose edge pixels carry the colour of the matte they were composited on."""
        source = fit.synthetic_disc(96, None)
        for i in range(96 * 96):
            o = i * 4
            a = source.data[o + 3]
            if 0 < a < 255:
                share = a / 255
                for c, matte in enumerate((255, 0, 255)):
                    source.data[o + c] = round(source.data[o + c] * share + matte * (1 - share))
        self.assertGreater(fit.edge_halo(source)["mean_de"], 10)
        master, report = fit.fit_image(source, (192, 192))
        self.assertEqual(report["alpha"], "source")
        self.assertEqual(fit.gates(report, (192, 192)), [])
        self.assertGreater(report["master_decontaminated"] + report["source_decontaminated"], 0)

    def test_the_halo_gate_is_not_a_tautology(self) -> None:
        """Without the decontamination a contaminated source fails the gate on what the pipeline made (not on the safety net's own result)."""
        source = fit.synthetic_disc(96, None)
        for i in range(96 * 96):
            o = i * 4
            if 0 < source.data[o + 3] < 255:
                source.data[o:o + 3] = bytes((255, 0, 255))
        with mock.patch.object(fit, "decontaminate", return_value=0):
            _, report = fit.fit_image(source, (96, 96))
        self.assertTrue(any("edge halo" in f for f in fit.gates(report, (96, 96))), report["halo"])
        _, clean = fit.fit_image(source, (96, 96))
        self.assertEqual(fit.gates(clean, (96, 96)), [])

    def test_a_bevelled_rim_is_not_a_matte_halo(self) -> None:
        """ARC-DEV-3073: a dark or light rim shading of a keyed part fails the undirected gate (raw numbers) but is no halo; a naive key's matte pull still is one."""
        magenta = (255, 0, 255)

        def bevelled(light: bool) -> pngio.Image:
            size, centre, radius = 384, 191.5, 384 * 0.36
            image = pngio.Image(size, size, bytearray(size * size * 4), source_alpha=False)
            for y in range(size):
                for x in range(size):
                    d = math.hypot(x - centre, y - centre)
                    cover = max(0.0, min(1.0, radius + 0.5 - d))
                    t = max(0.0, min(1.0, (d - (radius - size * 0.06)) / (size * 0.06)))
                    base = (170, 135, 80)
                    fg = tuple(v * (1 - t) + 235 * t for v in base) if light else tuple(v * (1 - t + t * 0.2) for v in base)
                    image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((*(round(cover * f + (1 - cover) * b) for f, b in zip(fg, magenta)), 255))
            return image

        for light in (False, True):
            _, report = fit.fit_image(bevelled(light), (96, 96), key="border")
            halo = report["halo"]
            self.assertGreater(halo["raw_mean_de"], fit.HALO_MEAN_DE, halo)  # what the undirected gate saw
            self.assertEqual(fit.gates(report, (96, 96)), [], halo)
            self.assertGreater(halo["rim_pixels"], 50)
        source = fit.synthetic_disc(96, magenta)
        naive = naive_keyed(source, magenta)
        pulled = fit.edge_halo(naive, matte=magenta)
        self.assertGreater(pulled["mean_de"], fit.HALO_MEAN_DE * 3)  # the matte pull is counted whole
        self.assertEqual(pulled["rim_pixels"], 0)

    def test_a_grey_fringe_off_the_key_is_gated_but_a_bevel_is_not(self) -> None:
        """ARC-DEV-5158: a 1-2 px dark grey fringe is not toward the key, yet it lies on no shade or tint ramp of the interior colour: the halo gate refuses it."""
        magenta = (255, 0, 255)

        def disc(fringe_px: float) -> pngio.Image:
            size, centre, radius = 384, 191.5, 384 * 0.36
            image = pngio.Image(size, size, bytearray(size * size * 4), source_alpha=False)
            for y in range(size):
                for x in range(size):
                    d = math.hypot(x - centre, y - centre)
                    cover = max(0.0, min(1.0, radius + 0.5 - d))
                    fg = (90, 90, 90) if d > radius - fringe_px * 4 else (170, 135, 80)
                    image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((*(round(cover * f + (1 - cover) * b) for f, b in zip(fg, magenta)), 255))
            return image

        for fringe in (1.0, 2.0):  # px of the 96 px master
            _, report = fit.fit_image(disc(fringe), (96, 96), key="border")
            self.assertTrue(any("edge halo" in f for f in fit.gates(report, (96, 96))), (fringe, report["halo"]))
        _, clean = fit.fit_image(disc(0.0), (96, 96), key="border")
        self.assertEqual(fit.gates(clean, (96, 96)), [], clean["halo"])

    def test_a_halo_override_raises_the_gate_on_the_pipeline_edge_only(self) -> None:
        """ARC-UI-2483: `halo_limits` raises the halo limits on what the pipeline made; the other gates are untouched."""
        source = fit.synthetic_disc(96, None)
        for i in range(96 * 96):
            o = i * 4
            if 0 < source.data[o + 3] < 255:
                source.data[o:o + 3] = bytes((255, 0, 255))
        with mock.patch.object(fit, "decontaminate", return_value=0):
            _, report = fit.fit_image(source, (96, 96))
        self.assertTrue(fit.gates(report, (96, 96)))
        self.assertTrue(any("edge halo" in f for f in fit.gates(report, (96, 96), (1.0, 2.0))))
        self.assertEqual(fit.gates(report, (96, 96), (1000.0, 1000.0)), [])
        self.assertTrue(any("master size" in f for f in fit.gates(report, (90, 90), (1000.0, 1000.0))))
        report["opaque_share"] = 0.0
        self.assertTrue(any("empty" in f for f in fit.gates(report, (96, 96), (1000.0, 1000.0))))

    def test_a_halo_override_is_finite_and_capped(self) -> None:
        import argparse
        import tempfile
        from pathlib import Path
        with tempfile.TemporaryDirectory() as t:
            src = Path(t) / "disc.png"
            pngio.write(src, fit.synthetic_disc(120, None))
            base = dict(part="plate.char_tech_skills", batch=None, prompt=None, source=str(src), provenance=None, no_provenance=True, size=None, crop=None, key="none", material=None,
                        lock_strength=1.0, force_lock=False, min_speck=fit.MIN_SPECK, soft_shadow=False, date=None, local_root=t, masters=str(Path(t) / "m"), replace=True, dry_run=True, manifest=None)
            for bad in ("1e9,1e9", "nan,5", "0,5", "5", "21,45", "20,46"):
                with self.assertRaises(fit.FitError, msg=bad):
                    fit.run_fit(argparse.Namespace(**base, halo_limits=bad))
            report = fit.run_fit(argparse.Namespace(**base, halo_limits="20,45"))
            self.assertEqual(report["gates"], "PASS")

    def test_explicit_key_needs_a_border_of_that_colour(self) -> None:
        full = textured(60, 60, (100, 80, 60))  # fills the frame: nothing of it is background
        with self.assertRaises(fit.FitError):
            fit.fit_image(full, (60, 60), key="#00FF00")

    def test_empty_masters_fail_the_gates(self) -> None:
        _, report = fit.fit_image(solid(60, 60, (0, 0, 0, 0)), (60, 60))
        self.assertTrue(any("empty" in f for f in fit.gates(report, (60, 60))))
        _, flat = fit.fit_image(solid(60, 60, (255, 0, 255, 255), False), (60, 60), key="border")
        self.assertTrue(any("empty" in f for f in fit.gates(flat, (60, 60))))

    def test_orphans_are_gated(self) -> None:
        source = solid(60, 60, (0, 0, 0, 0))  # a faint glow: no opaque pixel anywhere
        for y in range(20, 40):
            for x in range(20, 40):
                source.data[(y * 60 + x) * 4:(y * 60 + x) * 4 + 4] = bytes((200, 150, 60, 120))
        _, report = fit.fit_image(source, (60, 60))
        self.assertTrue(any("no opaque pixel" in f for f in fit.gates(report, (60, 60))))

    def test_soft_shadow_is_not_an_orphan_nor_a_halo(self) -> None:
        source = solid(60, 60, (0, 0, 0, 0))   # an opaque bar with a wide soft shadow beside it (an end cap)
        for y in range(10, 50):
            for x in range(40, 60):
                source.data[(y * 60 + x) * 4:(y * 60 + x) * 4 + 4] = bytes((180, 140, 60, 255))
            for x in range(0, 40):
                source.data[(y * 60 + x) * 4:(y * 60 + x) * 4 + 4] = bytes((10, 7, 5, round(140 * x / 40)))
        _, plain = fit.fit_image(source, (60, 60))
        self.assertTrue(any("no opaque pixel" in f for f in fit.gates(plain, (60, 60))))
        _, soft = fit.fit_image(source, (60, 60), soft_shadow=True)
        self.assertEqual(fit.gates(soft, (60, 60)), [])
        self.assertGreater(soft["halo"]["shadow_pixels"], 0)
        self.assertEqual(soft["halo"]["orphans"], 0)

    def test_soft_shadow_keeps_its_own_colour(self) -> None:
        source = solid(60, 60, (0, 0, 0, 0))
        for y in range(10, 50):
            for x in range(40, 60):
                source.data[(y * 60 + x) * 4:(y * 60 + x) * 4 + 4] = bytes((180, 140, 60, 255))
            for x in range(0, 40):
                source.data[(y * 60 + x) * 4:(y * 60 + x) * 4 + 4] = bytes((10, 7, 5, round(140 * x / 40)))
        master, _ = fit.fit_image(source, (60, 60), soft_shadow=True)
        r, g, b, a = master.pixel(38, 30)   # the darkest shadow column, next to the art
        self.assertEqual((r, g, b), (10, 7, 5))
        self.assertGreater(a, 100)

    def test_opaque_source_stays_opaque(self) -> None:
        master, report = fit.fit_image(textured(60, 45, (100, 80, 60)), (120, 90))
        self.assertEqual(report["alpha"], "opaque")
        self.assertEqual(set(master.data[3::4]), {255})
        self.assertEqual(report["halo"]["band_pixels"], 0)

    def test_border_must_be_flat(self) -> None:
        noisy = textured(64, 64, (128, 128, 128), amplitude=400)
        with self.assertRaises(fit.FitError):
            fit.fit_image(noisy, (60, 60), key="border")

    def test_bad_key_text(self) -> None:
        with self.assertRaises(fit.FitError):
            fit.fit_image(solid(12, 12, (1, 2, 3, 255), False), (12, 12), key="magenta")

    def test_crush_and_specks(self) -> None:
        image = solid(40, 40, (0, 0, 0, 0))
        for y in range(10, 30):
            for x in range(10, 30):
                image.data[(y * 40 + x) * 4:(y * 40 + x) * 4 + 4] = bytes((120, 90, 50, 255))
        image.data[3 + 4 * (2 * 40 + 2)] = 2     # alpha 2 -> 0
        image.data[3 + 4 * (12 * 40 + 12)] = 253  # alpha 253 -> 255
        for x in (3, 4, 5):                       # a 3 px speck, clear of the body
            image.data[(35 * 40 + x) * 4:(35 * 40 + x) * 4 + 4] = bytes((120, 90, 50, 255))
        self.assertEqual(fit.crush_alpha(image), 2)
        self.assertEqual(image.data[3 + 4 * (2 * 40 + 2)], 0)
        self.assertEqual(image.data[3 + 4 * (12 * 40 + 12)], 255)
        self.assertEqual(fit.remove_specks(image, 24), 3)
        self.assertEqual(image.pixel(4, 35), (0, 0, 0, 0))
        self.assertEqual(image.pixel(20, 20), (120, 90, 50, 255))  # the body stays

    def test_speck_joined_to_the_body_by_a_corner_only_is_a_separate_group(self) -> None:
        image = solid(20, 20, (0, 0, 0, 0))
        for y in range(5, 15):
            for x in range(5, 15):
                image.data[(y * 20 + x) * 4:(y * 20 + x) * 4 + 4] = bytes((1, 2, 3, 255))
        image.data[(4 * 20 + 4) * 4 + 3] = 255  # touches the body at a corner (8-connected, not 4-connected)
        self.assertEqual(fit.remove_specks(image, 24), 1)


class LockTest(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.local = Path(self._tmp.name) / "local"
        self.wood = textured(40, 40, (95, 62, 40))
        self.brass = textured(40, 40, (150, 120, 50))
        sheet_hash = make_sheet(self.local, {"wood-a": ("wood", self.wood), "brass-a": ("brass", self.brass), "bronze-a": ("bronze", textured(40, 40, (146, 116, 66)))})
        old = fit.APPROVED_SHEET_SHA256
        fit.APPROVED_SHEET_SHA256 = sheet_hash
        self.addCleanup(setattr, fit, "APPROVED_SHEET_SHA256", old)

    def test_reference_means(self) -> None:
        ref = fit.sheet_reference(self.local, ["wood"])
        want = mean_lab(self.wood)
        for got, expected in zip(ref["materials"]["wood"]["lab"], want):
            self.assertAlmostEqual(got, expected, delta=1.5)
        self.assertEqual(ref["materials"]["wood"]["cutouts"], ["wood-a"])

    def test_lock_moves_the_mean_and_keeps_the_texture(self) -> None:
        source = textured(120, 90, (112, 74, 50), amplitude=14)  # a little too light and too orange
        ref = fit.sheet_reference(self.local, ["wood"])
        master, report = fit.fit_image(source, (120, 90), reference=ref)
        self.assertEqual(fit.gates(report, (120, 90)), [])
        shift = report["lock"]["materials"][0]["shift_de"]
        self.assertGreater(shift, 3)
        for got, want in zip(mean_lab(master), ref["materials"]["wood"]["lab"]):
            self.assertAlmostEqual(got, want, delta=1.0)
        for key in ("l", "a", "b", "total"):  # SWI-VER-3: the high-frequency energy within 10 %
            self.assertLess(abs(report["hf"]["ratio"][key] - 1), 0.10, key)
        self.assertTrue(report["hf"]["within_tolerance"])

    def test_two_materials_follow_their_regions(self) -> None:
        w, h = 160, 80
        source = pngio.Image(w, h, bytearray(w * h * 4))
        for y in range(h):
            for x in range(w):
                base = (108, 72, 48) if x < w // 2 else (160, 128, 56)
                n = ((x * 7 + y * 13) % 11 - 5) * 2
                source.data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes((base[0] + n, base[1] + n, base[2] + n, 255))
        ref = fit.sheet_reference(self.local, ["wood", "brass"])
        master, report = fit.fit_image(source, (w, h), reference=ref)
        self.assertEqual({m["material"] for m in report["lock"]["materials"]}, {"wood", "brass"})
        left, right = master.crop(0, 0, 60, h), master.crop(100, 0, 60, h)
        for part, material in ((left, "wood"), (right, "brass")):
            for got, want in zip(mean_lab(part), ref["materials"][material]["lab"]):
                self.assertAlmostEqual(got, want, delta=2.5)

    def test_reach_leaves_a_dome_of_its_own_colour_alone(self) -> None:
        w = h = 120
        source = pngio.Image(w, h, bytearray(w * h * 4))
        for y in range(h):
            for x in range(w):
                dome = math.hypot(x - 60, y - 60) < 30
                base = (92, 100, 40) if dome else (150, 112, 56)  # olive dome in a brass-ish rim
                n = ((x * 7 + y * 13) % 11 - 5) * 3
                source.data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes((base[0] + n, base[1] + n, base[2] + n, 255))
        ref = fit.sheet_reference(self.local, ["brass"])
        dome_before = mean_lab(source.crop(50, 50, 20, 20))
        _, plain = fit.fit_image(source, (w, h), reference=ref, force_lock=True)
        master, kept = fit.fit_image(source, (w, h), reference=ref, lock_reach=14.0)
        self.assertEqual(plain["lock"]["free_blocks"], 0)
        self.assertGreater(kept["lock"]["free_blocks"], 0)
        for got, want in zip(mean_lab(master.crop(50, 50, 20, 20)), dome_before):
            self.assertAlmostEqual(got, want, delta=1.0)  # the dome keeps its colour
        for got, want in zip(mean_lab(master.crop(0, 0, 12, 12)), ref["materials"]["brass"]["lab"]):
            self.assertAlmostEqual(got, want, delta=3.0)  # the rim is locked
        self.assertTrue(kept["hf"]["within_tolerance"])
        self.assertEqual(fit.gates(kept, (w, h)), [])

    def test_reach_must_be_positive_and_finite(self) -> None:
        ref = fit.sheet_reference(self.local, ["wood"])
        for bad in (0.0, -1.0, float("nan")):
            with self.assertRaises(fit.FitError):
                fit.fit_image(textured(30, 30, (112, 74, 50)), (30, 30), reference=ref, lock_reach=bad)

    def test_reach_refuses_a_part_that_is_mostly_unlocked(self) -> None:
        ref = fit.sheet_reference(self.local, ["wood"])
        with self.assertRaises(fit.FitError) as caught:
            fit.fit_image(textured(60, 60, (30, 90, 200)), (60, 60), reference=ref, lock_reach=20.0)
        self.assertIn("off-tone", str(caught.exception))

    def test_lock_on_a_cutout_with_edges_keeps_the_halo_gate(self) -> None:
        source = fit.synthetic_disc(96, None)
        ref = fit.sheet_reference(self.local, ["bronze"])
        _, report = fit.fit_image(source, (96, 96), reference=ref)
        self.assertEqual(fit.gates(report, (96, 96)), [])

    def test_off_tone_generation_is_refused(self) -> None:
        source = textured(60, 60, (30, 90, 200))  # blue for a wood part
        ref = fit.sheet_reference(self.local, ["wood"])
        with self.assertRaises(fit.FitError) as caught:
            fit.fit_image(source, (60, 60), reference=ref)
        self.assertIn("off-tone", str(caught.exception))
        master, _ = fit.fit_image(source, (60, 60), reference=ref, force_lock=True)  # forced
        self.assertEqual((master.w, master.h), (60, 60))

    def test_unknown_material_and_wrong_sheet(self) -> None:
        with self.assertRaises(fit.FitError):
            fit.sheet_reference(self.local, ["glass"])
        fit.APPROVED_SHEET_SHA256 = "0" * 64
        with self.assertRaises(fit.FitError):
            fit.sheet_reference(self.local, ["wood"])

    def test_changed_cutout_is_refused(self) -> None:
        (self.local / "material-sheet" / "cutouts" / "wood-a.png").write_bytes(pngio.encode(solid(8, 8, (1, 1, 1, 255))))
        with self.assertRaises(fit.FitError):
            fit.sheet_reference(self.local, ["wood"])

    def test_strength_is_bounded(self) -> None:
        ref = fit.sheet_reference(self.local, ["wood"])
        for bad in (-0.1, 1.5, 3.0):
            with self.assertRaises(fit.FitError):
                fit.fit_image(textured(30, 30, (112, 74, 50)), (30, 30), reference=ref, strength=bad)

    def test_strength_scales_the_shift(self) -> None:
        source = textured(60, 60, (112, 74, 50))
        ref = fit.sheet_reference(self.local, ["wood"])
        _, full = fit.fit_image(source, (60, 60), reference=ref)
        _, half = fit.fit_image(source, (60, 60), reference=ref, strength=0.5)
        self.assertAlmostEqual(half["lock"]["materials"][0]["shift_de"] * 2, full["lock"]["materials"][0]["shift_de"], delta=0.1)

    def test_hf_check_flags_a_changed_texture(self) -> None:
        before = fit.hf_energy(textured(80, 80, (100, 80, 60), amplitude=20))
        flat = fit.hf_energy(textured(80, 80, (100, 80, 60), amplitude=4))
        self.assertFalse(fit.hf_check(before, flat)["within_tolerance"])
        self.assertTrue(fit.hf_check(before, before)["within_tolerance"])


class SizeTest(unittest.TestCase):
    def test_master_size_rules(self) -> None:
        self.assertEqual(fit.master_size({"id": "p", "size": [60, 42]}, None), (60, 42))
        with self.assertRaises(fit.FitError):
            fit.master_size({"id": "p", "size": [60, 42]}, (66, 42))
        with self.assertRaises(fit.FitError):
            fit.master_size({"id": "p", "size": None}, None)
        self.assertEqual(fit.master_size({"id": "p", "size": None}, (120, 60)), (120, 60))
        with self.assertRaises(fit.FitError):
            fit.master_size({"id": "p", "size": None}, (100, 60))  # not on the 6 px grid

    def test_aspect_and_crop(self) -> None:
        with self.assertRaises(fit.FitError):
            fit.source_rect(100, 100, (120, 60), None)
        self.assertEqual(fit.source_rect(1000, 500, (120, 60), None), (0, 0, 1000, 500))
        self.assertEqual(fit.source_rect(1004, 500, (120, 60), None), (0, 0, 1004, 500))  # within 1 %
        self.assertEqual(fit.source_rect(100, 100, (120, 60), (0, 20, 100, 50)), (0, 20, 100, 50))
        with self.assertRaises(fit.FitError):
            fit.source_rect(100, 100, (120, 60), (50, 50, 80, 40))  # outside the source
        with self.assertRaises(fit.FitError):
            fit.source_rect(100, 100, (60, 60), (0, 0, 60, 10))  # a crop of the wrong aspect would be stretched 6 times

    def test_crop_pipeline_gives_the_exact_size(self) -> None:
        source = textured(100, 100, (100, 80, 60))
        master, report = fit.fit_image(source, (120, 60), crop=(0, 25, 100, 50))
        self.assertEqual((master.w, master.h), (120, 60))
        self.assertEqual(report["crop"], [0, 25, 100, 50])

    def test_each_scale_gives_the_exact_size(self) -> None:
        for src, want in (((90, 54), (30, 18)), ((30, 18), (150, 90)), ((60, 60), (60, 60)), ((100, 40), (30, 12))):
            master, report = fit.fit_image(fit.synthetic_disc(src[0], (255, 0, 255)) if src[0] == src[1] else textured(*src, (100, 80, 60)), want)
            self.assertEqual((master.w, master.h), want)
            self.assertEqual(report["size"], list(want))


class CliTest(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        self.local = self.root / "local"
        self.manifest = part_manifest(self.root, [
            {"id": "plate.round", "kind": "plate", "size": [180, 180]},
            {"id": "plate.open", "kind": "plate", "size": None},
        ])
        self.source = self.root / "disc.png"
        self.source.write_bytes(pngio.encode(fit.synthetic_disc(96, (255, 0, 255))))
        self.record = self.root / "disc.json"
        self.record.write_text(json.dumps({"image_sha256": fit.sha256_file(self.source), "prompt_id": "kind-plate", "prompt_sha256": "p" * 64,
                                           "references": [{"file": "refs/a.png", "sha256": "r" * 64}], "generator": "test generator", "generator_version": "1",
                                           "date": "2026-11-20", "run_by": "owner"}), encoding="utf-8")

    def run_cli(self, *args: str) -> tuple[int, str, str]:
        out, err = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            code = fit.main(["fit", *args, "--manifest", str(self.manifest), "--local-root", str(self.local), "--date", "2026-11-20"])
        return code, out.getvalue(), err.getvalue()

    def test_dry_run_writes_nothing(self) -> None:
        code, out, _ = self.run_cli("plate.round", "--source", str(self.source), "--provenance", str(self.record), "--key", "border", "--dry-run")
        self.assertEqual(code, 0, out)
        self.assertIn("DRY-RUN", out)
        self.assertIn("PASS", out)
        self.assertFalse((self.local / "masters").exists())
        self.assertFalse((self.local / "provenance").exists())

    def test_fit_writes_the_master_and_the_provenance(self) -> None:
        code, out, err = self.run_cli("plate.round", "--source", str(self.source), "--provenance", str(self.record), "--key", "border")
        self.assertEqual(code, 0, err)
        master = pngio.read(self.local / "masters" / "plate.round.png")
        self.assertEqual((master.w, master.h), (180, 180))
        record = json.loads((self.local / "provenance" / "fit" / "plate.round.json").read_text())
        self.assertEqual(record["record"], "fit:plate.round")
        self.assertEqual(record["generator"]["generator"], "test generator")
        self.assertEqual(record["generator"]["prompt_id"], "kind-plate")
        self.assertEqual(record["master"]["sha256"], fit.sha256_file(self.local / "masters" / "plate.round.png"))
        self.assertEqual(record["source"]["sha256"], fit.sha256_file(self.source))
        self.assertEqual(record["source"]["size"], [96, 96])
        self.assertEqual(record["source"]["alpha"], "key")
        self.assertEqual(record["tool_version"], fit.TOOL_VERSION)
        self.assertLessEqual(record["halo"]["mean_de"], fit.HALO_MEAN_DE)

    def test_despill_is_reported_recorded_and_excludes_halo_limits(self) -> None:
        args = ("plate.round", "--source", str(self.source), "--provenance", str(self.record), "--key", "border", "--despill")
        code, out, err = self.run_cli(*args)
        self.assertEqual(code, 0, err)
        self.assertIn("despill #FF00FF", out)
        record = json.loads((self.local / "provenance" / "fit" / "plate.round.json").read_text())
        self.assertEqual((record["despill"]["colour"], record["spill"]["edge_tinted"]), ([255, 0, 255], 0))
        code, _, err = self.run_cli(*args, "--halo-limits", "8,20", "--replace")
        self.assertEqual(code, 2)
        self.assertIn("--despill", err)

    def test_second_run_gives_the_same_bytes_and_needs_replace(self) -> None:
        args = ("plate.round", "--source", str(self.source), "--provenance", str(self.record), "--key", "border")
        self.assertEqual(self.run_cli(*args)[0], 0)
        first = (self.local / "masters" / "plate.round.png").read_bytes()
        code, _, err = self.run_cli(*args)
        self.assertEqual(code, 2)
        self.assertIn("--replace", err)
        self.assertEqual(self.run_cli(*args, "--replace")[0], 0)
        self.assertEqual((self.local / "masters" / "plate.round.png").read_bytes(), first)

    def test_the_master_is_a_valid_kit_master(self) -> None:
        self.assertEqual(self.run_cli("plate.round", "--source", str(self.source), "--provenance", str(self.record), "--key", "border")[0], 0)
        master = pngio.read(self.local / "masters" / "plate.round.png")
        self.assertEqual(master.w % 6 + master.h % 6, 0)  # SWI-KIT-2
        blob = (self.local / "masters" / "plate.round.png").read_bytes()
        self.assertEqual(blob[25], 6)  # colour type RGBA

    def test_batch_finds_the_runner_record_or_the_hand_made_one(self) -> None:
        """ARC-DEV-3072: `--batch B --prompt ID` reads outbox/B/ID.provenance.json (codex_batch) or provenance/B/ID.json (prompt_library.py provenance)."""
        outbox = self.local / "outbox" / "b1"
        outbox.mkdir(parents=True)
        (outbox / "p1.png").write_bytes(self.source.read_bytes())
        args = ("plate.round", "--batch", "b1", "--prompt", "p1", "--key", "border", "--dry-run")
        code, _, err = self.run_cli(*args)
        self.assertEqual(code, 2)
        self.assertIn("provenance/b1/p1.json", err.replace("\\", "/"))
        hand = self.local / "provenance" / "b1"
        hand.mkdir(parents=True)
        (hand / "p1.json").write_text(self.record.read_text(), encoding="utf-8")
        self.assertEqual(self.run_cli(*args)[0], 0)
        (hand / "p1.json").unlink()
        (outbox / "p1.provenance.json").write_text(self.record.read_text(), encoding="utf-8")
        code, _, err = self.run_cli(*args)
        self.assertEqual(code, 0, err)
        (outbox / "p1.provenance.json").write_text(json.dumps({"image_sha256": "0" * 64}), encoding="utf-8")
        code, _, err = self.run_cli(*args)
        self.assertEqual(code, 2)
        self.assertIn("hash mismatch", err)

    def test_provenance_is_required_and_checked(self) -> None:
        code, _, err = self.run_cli("plate.round", "--source", str(self.source), "--key", "border")
        self.assertEqual(code, 2)
        self.assertIn("provenance", err)
        self.record.write_text(json.dumps({"image_sha256": "0" * 64}), encoding="utf-8")
        code, _, err = self.run_cli("plate.round", "--source", str(self.source), "--provenance", str(self.record), "--key", "border")
        self.assertEqual(code, 2)
        self.assertIn("hash mismatch", err)
        code, _, err = self.run_cli("plate.round", "--source", str(self.source), "--no-provenance", "--key", "border")
        self.assertEqual(code, 0, err)

    def test_dry_run_sees_an_existing_master_and_writes_no_temp_files(self) -> None:
        args = ("plate.round", "--source", str(self.source), "--provenance", str(self.record), "--key", "border")
        self.assertEqual(self.run_cli(*args)[0], 0)
        self.assertEqual(self.run_cli(*args, "--dry-run")[0], 2)  # the real run would refuse too
        self.assertEqual(self.run_cli(*args, "--dry-run", "--replace")[0], 0)
        self.assertEqual([p.name for p in self.local.rglob("*.tmp")], [])
        self.assertEqual(self.run_cli("plate.round", *args[1:], "--crop", "1,2,a,4")[0], 2)  # bad crop text: exit 2, no traceback

    def test_thin_feature_keying_does_not_depend_on_raster_order(self) -> None:
        image = pngio.Image(8, 8, bytearray(bytes((0, 255, 0, 255)) * 64), False)
        for y in range(3, 6):
            for x in range(3, 6):
                image.data[(y * 8 + x) * 4:(y * 8 + x) * 4 + 4] = bytes((200, 40, 40, 255))
        flipped = pngio.Image(8, 8, bytearray(), False)
        flipped.data = bytearray(b"".join(bytes(image.data[(y * 8 + x) * 4:(y * 8 + x) * 4 + 4]) for y in range(7, -1, -1) for x in range(7, -1, -1)))
        for img in (image, flipped):
            fit.key_background(img, (0, 255, 0), 0.0)
        self.assertEqual(bytes(image.data[3::4]), bytes(flipped.data[3::4])[::-1])

    def test_lock_strength_is_checked_without_a_material_too(self) -> None:
        code, _, err = self.run_cli("plate.round", "--source", str(self.source), "--provenance", str(self.record), "--key", "border", "--lock-strength", "5")
        self.assertEqual(code, 2)
        self.assertIn("lock-strength", err)

    def test_real_alpha_source_records_no_key(self) -> None:
        alpha_source = self.root / "alpha.png"
        alpha_source.write_bytes(pngio.encode(fit.synthetic_disc(96, None)))
        self.assertEqual(self.run_cli("plate.round", "--source", str(alpha_source), "--no-provenance", "--key", "border")[0], 0)
        record = json.loads((self.local / "provenance" / "fit" / "plate.round.json").read_text())
        self.assertEqual(record["source"]["alpha"], "source")
        self.assertEqual(record["source"]["key"], "none")

    def test_open_size_unknown_part_and_bad_id(self) -> None:
        base = ("--source", str(self.source), "--provenance", str(self.record), "--key", "border")
        self.assertEqual(self.run_cli("plate.open", *base)[0], 2)
        code, out, err = self.run_cli("plate.open", *base, "--size", "120x120")
        self.assertEqual(code, 0, err)
        self.assertTrue((self.local / "masters" / "plate.open.png").is_file())
        self.assertEqual(self.run_cli("plate.nope", *base)[0], 2)
        self.assertEqual(self.run_cli("../escape", *base)[0], 2)

    def test_gate_failure_writes_nothing(self) -> None:
        old = fit.HALO_MEAN_DE, fit.HALO_P95_DE
        self.addCleanup(lambda: (setattr(fit, "HALO_MEAN_DE", old[0]), setattr(fit, "HALO_P95_DE", old[1])))
        fit.HALO_MEAN_DE, fit.HALO_P95_DE = -1.0, -1.0
        code, out, err = self.run_cli("plate.round", "--source", str(self.source), "--provenance", str(self.record), "--key", "border")
        self.assertEqual(code, 1)
        self.assertIn("GATE FAILED", err)
        self.assertFalse((self.local / "masters").exists())

    def test_outbox_form(self) -> None:
        outbox = self.local / "outbox" / "b1"
        outbox.mkdir(parents=True)
        (outbox / "kit-plate.png").write_bytes(self.source.read_bytes())
        prov = self.local / "provenance" / "b1"
        prov.mkdir(parents=True)
        (prov / "kit-plate.json").write_text(self.record.read_text(), encoding="utf-8")
        code, out, err = self.run_cli("plate.round", "--batch", "b1", "--prompt", "kit-plate", "--key", "border")
        self.assertEqual(code, 0, err)
        record = json.loads((self.local / "provenance" / "fit" / "plate.round.json").read_text())
        self.assertEqual(record["source"]["file"], "outbox/b1/kit-plate.png")

    def test_self_test_command(self) -> None:
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            self.assertEqual(fit.main(["self-test"]), 0)
        self.assertIn("PASS", out.getvalue())


class RealManifestTest(unittest.TestCase):
    def test_find_part_in_the_real_manifest(self) -> None:
        part = fit.find_part("material.brass")
        self.assertIsNone(part["size"])
        with self.assertRaises(fit.FitError):
            fit.find_part("no.such.part")


if __name__ == "__main__":
    unittest.main()
