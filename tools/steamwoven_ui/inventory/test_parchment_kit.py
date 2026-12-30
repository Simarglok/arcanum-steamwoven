"""ARC-UI-3205 and ARC-UI-3310: tests of the parchment kit tool (the oval boxes, the page-turn arrows and the bookmark buttons; pack-first) on a synthetic HD pack (no art)."""
from __future__ import annotations

import io
import json
import tempfile
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path

from tools.steamwoven_ui.inventory import parchment_kit as pk
from tools.steamwoven_ui.shared import pngio

UI_TOOLS = Path(__file__).resolve().parents[1]

W, H = pk.MASTER


def colour_of(name: str) -> tuple[int, int, int]:
    return (40 + (sum(map(ord, name)) * 7) % 200, 90, 60 + (len(name) * 13) % 150)


def make_local(root: Path, skip: str | None = None, size: tuple[int, int] = pk.PACK_SIZE) -> Path:
    """A synthetic pack beside a local root: every frame is flat in a colour of its name."""
    local = root / "steamwoven-ui"
    local.mkdir()
    for box in pk.BOXES:
        for ident in pk.part_ids(box):
            name = pk.pack_name(ident)
            if name == skip:
                continue
            folder = root / "hd-packs" / "interface-redraw-4x" / "interface" / "inventory" / ("panels" if name.endswith("_ill") else "buttons")
            folder.mkdir(parents=True, exist_ok=True)
            pngio.write(folder / f"{name}-f000.png", pngio.Image(size[0], size[1], bytearray(bytes((*colour_of(name), 255)) * (size[0] * size[1]))))
    return local


def at(image: pngio.Image, x: int, y: int) -> tuple[int, int, int, int]:
    return tuple(image.data[(y * image.w + x) * 4:(y * image.w + x) * 4 + 4])


class AlphaTests(unittest.TestCase):
    def test_the_alpha_is_the_ring_united_with_the_corner_triangles(self) -> None:
        self.assertEqual(pk.coverage(5, 5), 1.0)                       # a corner lamp, a unit and a half in
        self.assertEqual(pk.coverage(W - 6, H - 6), 1.0)
        self.assertEqual(pk.coverage(W // 2, H // 2), 1.0)             # inside the ring
        self.assertEqual(pk.coverage(W // 2, 1), 1.0)                  # the ring reaches the middle of the top ...
        self.assertEqual(pk.coverage(W // 2, H - 2), 1.0)              # ... and of the bottom
        self.assertEqual(pk.coverage(W - 1, H // 2), 0.0)              # beside the ring at the middle of a side: old wood, clear
        self.assertEqual(pk.coverage(0, H // 2), 0.0)

    def test_the_outermost_unit_of_the_frame_is_clear(self) -> None:
        """ARC-UI-5368: opaque, it drew a dark rectangle around the oval; the ring alone may reach into it."""
        def in_ring(x: int, y: int) -> bool:
            return ((x + 0.5 - pk.RING_CENTRE[0]) / (pk.RING[0] + 1)) ** 2 + ((y + 0.5 - pk.RING_CENTRE[1]) / (pk.RING[1] + 1)) ** 2 <= 1.0
        rim = [(x, y) for y in range(H) for x in range(W) if (x < 3 or y < 3 or x >= W - 3 or y >= H - 3) and not in_ring(x, y)]
        self.assertGreater(len(rim), 1000)
        self.assertEqual({pk.coverage(x, y) for x, y in rim}, {0.0})
        for x, y in ((5, 5), (W - 6, 5), (5, H - 6), (W - 6, H - 6)):  # and the four lamps inside it stay
            self.assertEqual(pk.coverage(x, y), 1.0)

    def test_between_the_ring_and_a_corner_there_is_old_wood_that_is_clear(self) -> None:
        gaps = [(x, y) for y in range(H) for x in range(W) if pk.coverage(x, y) == 0.0]
        self.assertGreater(len(gaps), 200)
        for x, y in gaps:                                              # a clear pixel is clear of both: outside the ring, inside the corner ellipse
            px, py = x + 0.5 - pk.CENTRE[0], y + 0.5 - pk.CENTRE[1]
            self.assertGreater(((x + 0.5 - pk.RING_CENTRE[0]) / pk.RING[0]) ** 2 + ((y + 0.5 - pk.RING_CENTRE[1]) / pk.RING[1]) ** 2, 0.97)
            x0, y0, x1, y1 = (v * pk.MASTER[i % 2] / pk.UNITS[i % 2] for i, v in enumerate(pk.LAMP_BOX))
            if x0 + 1 <= x < x1 - 1 and y0 + 1 <= y < y1 - 1:           # ... or in the frame's outermost unit
                self.assertLess((px / pk.CORNER[0]) ** 2 + (py / pk.CORNER[1]) ** 2, 1.03)

    def test_the_edges_are_anti_aliased_and_the_plane_has_one_value_per_pixel(self) -> None:
        plane = pk.alpha_plane()
        self.assertEqual(len(plane), W * H)
        partial = [v for v in plane if 0.0 < v < 1.0]
        self.assertGreater(len(partial), 100)                          # an analytic curve, not a stair
        self.assertLess(len(partial), W * H // 8)

    def test_the_four_corners_are_alike(self) -> None:
        self.assertGreater(sum(1 for y in range(H // 2) for x in range(W // 2) if pk.coverage(x, y) == 0.0), 0)
        left = sum(pk.coverage(x, y) for y in range(H) for x in range(20))
        right = sum(pk.coverage(W - 1 - x, y) for y in range(H) for x in range(20))
        self.assertAlmostEqual(left, right, delta=left * 0.15)         # the ring is a pixel and a half off the middle: nearly the same


class RingPlaceTests(unittest.TestCase):
    """ARC-UI-5368: the ring band of a pack frame moves onto the original's ellipse, the middle and the lamps stay."""

    def test_a_ring_drawn_where_the_pack_has_it_lands_on_the_originals_ellipse(self) -> None:
        ux, uy = W / pk.UNITS[0], H / pk.UNITS[1]

        def radius(x: int, y: int, at: tuple[float, float, float, float]) -> float:
            return (((x + 0.5) / ux - at[0]) / at[2]) ** 2 + (((y + 0.5) / uy - at[1]) / at[3]) ** 2
        for name in ("use_box_off", "gamble_box_ill"):
            here = pk.PACK_RING_AT[name]
            frame = pngio.Image(W, H, bytearray(b"".join(bytes((200, 160, 60, 255)) if 0.94 <= radius(x, y, here) <= 1.06 else bytes((40, 30, 20, 255)) for y in range(H) for x in range(W))))
            moved = pk.ring_to_place(frame, name)
            wrong = [(x, y) for y in range(3, H - 3) for x in range(W) for r in [radius(x, y, pk.RING_AT)]
                     if (0.96 <= r <= 1.04 and at(moved, x, y)[0] < 120) or ((r < 0.91 or r > 1.09) and at(moved, x, y)[0] > 120)]
            self.assertEqual(wrong, [], name)

    def test_the_middle_and_the_lamps_do_not_move(self) -> None:
        frame = pngio.Image(W, H, bytearray(b"".join(bytes((x % 256, y, (x * y) % 256, 255)) for y in range(H) for x in range(W))))
        moved = pk.ring_to_place(frame, "use_box_off")
        for x, y in ((W // 2, H // 2), (W // 2 - 60, H // 2 + 30), (5, 5), (W - 6, 5), (5, H - 6), (W - 6, H - 6)):
            self.assertEqual(at(moved, x, y), at(frame, x, y))

    def test_every_frame_has_its_measured_ring(self) -> None:
        self.assertEqual(sorted(pk.PACK_RING_AT), sorted(pk.pack_name(i) for i in pk.all_part_ids()))


class BuildTests(unittest.TestCase):
    def test_every_part_is_its_pack_frame_with_the_analytic_alpha(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            parts = pk.build_parts(make_local(Path(tmp)))
            self.assertEqual(sorted(parts), sorted(pk.all_part_ids()))
            for ident, image in parts.items():
                self.assertEqual((image.w, image.h), pk.MASTER, ident)
                r, g, b, a = at(image, W // 2, H // 2)
                self.assertEqual(a, 255, ident)
                for got, want in zip((r, g, b), colour_of(pk.pack_name(ident))):
                    self.assertAlmostEqual(got, want, delta=2, msg=ident)   # the frame's colour (a flat frame stays flat through the resampling)
                self.assertEqual(at(image, 5, 5)[3], 255, ident)
                self.assertEqual(at(image, 0, 0), (0, 0, 0, 0), ident)            # the outermost unit: clear too
                self.assertEqual(at(image, W - 1, H // 2), (0, 0, 0, 0), ident)   # old wood: clear, stored as 0 0 0 0

    def test_only_builds_one_box(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            self.assertEqual(sorted(pk.build_parts(make_local(Path(tmp)), {"use_box_off"})), ["plate.use_box_off", "state.use_box_ill", "state.use_box_on"])

    def test_a_missing_pack_frame_or_one_of_the_wrong_size_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            with self.assertRaises(pk.ParchmentError) as caught:
                pk.build_parts(make_local(Path(tmp), skip="use_box_ill"))
            self.assertIn("use_box_ill", str(caught.exception))
        with tempfile.TemporaryDirectory() as tmp:
            with self.assertRaises(pk.ParchmentError):
                pk.build_parts(make_local(Path(tmp), size=(100, 50)))

    def test_main_build_writes_parts_and_records_and_dry_run_writes_nothing(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            local, out = make_local(root), root / "out"
            with redirect_stdout(io.StringIO()):
                self.assertEqual(pk.main(["build", "--local-root", str(local), "--out", str(out), "--dry-run"]), 0)
                self.assertFalse(out.exists())
                self.assertEqual(pk.main(["build", "--local-root", str(local), "--out", str(out)]), 0)
            self.assertEqual(len(list(out.glob("*.png"))), 9)
            record = json.loads((out / "records" / "state.drop_on.json").read_text(encoding="utf-8"))
            self.assertEqual(record["rule"], "parchment_kit")
            self.assertEqual(record["method"], "pack-first")
            self.assertEqual(record["image_sha256"], pk.sha256_file(out / "state.drop_on.png"))
            (source, digest), = record["sources"].items()
            self.assertTrue(source.endswith("drop_on-f000.png"))
            self.assertEqual(digest, pk.sha256_file(root / source))

    def test_an_unknown_box_or_a_missing_pack_exits_two(self) -> None:
        with tempfile.TemporaryDirectory() as tmp, redirect_stderr(io.StringIO()):
            root = Path(tmp)
            local = make_local(root)
            self.assertEqual(pk.main(["build", "--local-root", str(local), "--only", "nobox", "--dry-run"]), 2)
            self.assertEqual(pk.main(["build", "--local-root", str(root / "nowhere" / "steamwoven-ui"), "--dry-run"]), 2)

    def test_self_test(self) -> None:
        with redirect_stdout(io.StringIO()):
            self.assertEqual(pk.self_test(), 0)


class ManifestTests(unittest.TestCase):
    def test_the_manifest_lists_the_nine_parts_as_pack_first_masters_and_no_glyph(self) -> None:
        kit = json.loads((UI_TOOLS / "kit.json").read_text(encoding="utf-8"))
        rows = {p["id"]: p for p in kit["parts"]}
        for ident in pk.all_part_ids():
            self.assertEqual(rows[ident]["status"], "master", ident)
            self.assertEqual(rows[ident]["provenance"], f"rule:parchment_kit:{ident}")
            self.assertEqual(rows[ident]["size"], list(pk.MASTER))
        for box in pk.BOXES:
            self.assertNotIn(f"glyph.{box.name}", rows)               # the symbol is in the pack frame

    def test_the_inventory_surface_lays_the_two_ovals_and_has_no_interim_plate(self) -> None:
        spec = json.loads((UI_TOOLS / "zone_specs" / "ctx-inventory.json").read_text(encoding="utf-8"))
        self.assertNotIn("plate_boxes", spec)
        self.assertEqual([(p["id"], p["x"], p["y"]) for p in spec["kit_parts"]], [("plate.use_box_off", 2530, 1191), ("plate.drop_off", 2530, 1385)])
        for p in spec["kit_parts"]:
            self.assertEqual(p["file"], f"{p['id']}.png")


def over(top: pngio.Image, base: pngio.Image, ground: tuple[int, int, int]) -> list[tuple[int, int, int]]:
    """`top` over `base` over an opaque ground, source-over in straight alpha (what the runtime does with a state overlay)."""
    out = []
    for i in range(0, len(base.data), 4):
        rgb = list(ground)
        for layer in (base, top):
            a = layer.data[i + 3] / 255.0
            rgb = [layer.data[i + c] * a + rgb[c] * (1 - a) for c in range(3)]
        out.append(tuple(rgb))
    return out


def make_pages_local(root: Path, holes: bool = False, translucent: bool = False) -> Path:
    """A synthetic pack with the logbook's six buttons, three frames each, and its index. The arrows are flat patches, the bookmark frames a dark disc in a ring of one colour (the same in every state), a symbol dot that differs per state, clear corners."""
    local = root / "steamwoven-ui"
    local.mkdir()
    pack = root / "hd-packs" / "interface-redraw-4x"
    rows = []
    for b in pk.PAGE_BUTTONS:
        arrow = b.kind != "round"
        w, h = (72, 88) if arrow else (92, 92)
        folder = pack / "interface" / "logbook" / ("panels" if arrow else "buttons")
        folder.mkdir(parents=True, exist_ok=True)
        for frame in range(3):
            img = pngio.Image.blank(w, h)
            for y in range(h):
                for x in range(w):
                    d = pk.math_hypot((x + 0.5) / 4 - 11.55, (y + 0.5) / 4 - 11.55)
                    if arrow:
                        rgb, a = (140 + frame * 4, 130, 110), 254 if translucent and x == 3 and y == 3 else 255
                        if b.kind == "ink" and 32 <= x < 44 and 20 <= y < 70:
                            rgb = (40 + frame * 20, 30, 20)   # the symbol: one stroke, the paper around it
                    elif d > 11.6:
                        rgb, a = (0, 0, 0), 0
                    elif d > 10.2:
                        rgb, a = (110, 80, 30), 255
                    else:
                        rgb, a = (20 + frame * 9, 20, 10 + b.art % 7), 0 if holes and x == 46 and y == 46 else 255
                    img.data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes((*rgb, a))
            path = folder / f"{b.name}-f{frame:03d}.png"
            pngio.write(path, img)
            rows.append("\t".join(["logbook", folder.name, b.name, str(frame), str(path.relative_to(pack)), "0", "0", str(w), str(h), "interface", "", "unreviewed", pk.sha256_file(path)[:12]]))
    (pack / "index.tsv").write_text("screen\tkind\tart\tframe\tpath\tlegacy_w\tlegacy_h\thd_w\thd_h\tslice\talpha\treview\tsha12\n" + "\n".join(rows) + "\n", encoding="utf-8")
    return local


class PageButtonTests(unittest.TestCase):
    def build(self, root: Path, **kw) -> tuple[Path, Path]:
        local, out = make_pages_local(root, **kw), root / "out"
        with redirect_stdout(io.StringIO()):
            self.assertEqual(pk.main(["pages", "--local-root", str(local), "--out", str(out), "--dry-run"]), 0)
            self.assertFalse(out.exists())
            self.assertEqual(pk.main(["pages", "--local-root", str(local), "--out", str(out)]), 0)
        return local, out

    def test_the_part_table_is_six_buttons_of_four_parts(self) -> None:
        self.assertEqual([b.art for b in pk.PAGE_BUTTONS], [272, 273, 495, 496, 751, 752])
        self.assertEqual(len(pk.all_page_part_ids()), 24)
        self.assertEqual([i for i in pk.page_part_ids(pk.PAGE_BUTTONS[0])], ["plate.pageturn_l", "glyph.pageturn_l", "plate.pageturn_l_hover", "plate.pageturn_l_pressed"])

    def test_the_build_writes_the_parts_at_the_master_sizes_with_records(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            local, out = self.build(root)
            self.assertEqual(len(list(out.glob("*.png"))), 24)
            for b in pk.PAGE_BUTTONS:
                for ident in pk.page_part_ids(b):
                    image = pngio.read(out / f"{ident}.png")
                    self.assertEqual((image.w, image.h), b.master, ident)
                    record = json.loads((out / "records" / f"{ident}.json").read_text(encoding="utf-8"))
                    self.assertEqual((record["rule"], record["method"]), ("parchment_kit", "pack-first"))
                    self.assertEqual(record["image_sha256"], pk.sha256_file(out / f"{ident}.png"))
                    if ident.startswith("glyph."):
                        self.assertTrue(record["empty"] and not record["sources"])
                        self.assertFalse(any(image.data[3::4]))
                    else:
                        (source, entry), = record["sources"].items()
                        state = pk.page_frame_state(ident)
                        self.assertTrue(source.endswith(f"{b.name}-f{pk.PAGE_STATE_FRAMES[state]:03d}"), source)
                        self.assertEqual(entry["sha256"], pk.sha256_file(root / "hd-packs" / "interface-redraw-4x" / "interface" / "logbook" / ("buttons" if b.kind == "round" else "panels") / f"{b.name}-f{pk.PAGE_STATE_FRAMES[state]:03d}.png"))

    def test_the_arrows_are_opaque_patches_and_the_bookmarks_round(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            _, out = self.build(Path(tmp))
            arrow = pngio.read(out / "plate.pageturn_r.png")
            self.assertTrue(all(a == 255 for a in arrow.data[3::4]))
            disc = pngio.read(out / "plate.bookmarkbutt.png")
            self.assertEqual(at(disc, 0, 0)[3], 0)                                  # the corner is clear
            self.assertEqual(at(disc, 42, 42)[3], 255)
            self.assertEqual(at(disc, 42, 1)[3] > 0 and at(disc, 1, 1)[3] == 0, True)
            covered = sum(disc.data[3::4]) / 255 / (disc.w * disc.h)
            self.assertAlmostEqual(covered, 3.14159 * 11.8 ** 2 / 529 - 0.03, delta=0.03)   # the cut circle of the art, in the 23 x 23 frame

    def test_the_reading_arrows_keep_the_ink_and_lose_the_paper(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            _, out = self.build(Path(tmp))
            for suffix, red in (("", 40), ("_pressed", 60), ("_hover", 80)):
                part = pngio.read(out / f"plate.wrtnbooklarro{suffix}.png")
                for x, y in ((0, 0), (65, 77), (10, 40), (55, 40)):
                    self.assertEqual(at(part, x, y)[3], 0, (suffix, x, y))     # the paper is clear
                inside = at(part, 35, 40)                                      # the stroke of the 72 x 88 frame, at the master size
                self.assertEqual(inside[3], 255, suffix)
                self.assertLessEqual(abs(inside[0] - red), 3, suffix)

    def test_a_reading_arrow_frame_without_ink_is_refused(self) -> None:
        with self.assertRaises(pk.ParchmentError):
            pk.cut_ink(pngio.Image(8, 8, bytearray((140, 130, 110, 255) * 64)))

    def test_the_states_are_the_packs_frames_idle_0_pressed_1_hover_2(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            _, out = self.build(Path(tmp))
            idle, pressed, hover = (pngio.read(out / f"plate.bookmarkbutt{s}.png") for s in ("", "_pressed", "_hover"))
            self.assertEqual(at(idle, 42, 42)[:3], (20, 20, 10 + 751 % 7))
            self.assertEqual(at(pressed, 42, 42)[:3], (29, 20, 10 + 751 % 7))
            self.assertEqual(at(hover, 42, 42)[:3], (38, 20, 10 + 751 % 7))

    def test_a_state_layer_over_its_base_is_the_state_frame(self) -> None:
        """The layer-over-base round trip (SWI-KIT-5, AC2 of #3310): the hover or pressed part laid over the idle part and a ground gives what the state part alone gives over that ground (exactly, for an opaque patch and for a round part: the state overlay leaves the base's anti-aliased edge alone, `edge_of_base`)."""
        with tempfile.TemporaryDirectory() as tmp:
            local, out = self.build(Path(tmp))
            ground = (70, 60, 50)
            for b in (b for b in pk.PAGE_BUTTONS if b.kind != "ink"):   # an ink face is drawn alone, never over the idle face
                idle = pngio.read(out / f"plate.{b.name}.png")
                for suffix in ("_hover", "_pressed"):
                    state = pngio.read(out / f"plate.{b.name}{suffix}.png")
                    frame = pngio.read(pk.page_frame(local, b, pk.page_frame_state(suffix))[0])   # the state's own frame, cut the way the idle face is
                    whole = state if b.kind == "arrow" else pk.school_kit.round_part(pk.school_kit.filled(frame, pk.bookmark_circle()), pk.bookmark_circle(), b.master)
                    both, alone = over(state, idle, ground), over(whole, pngio.Image.blank(state.w, state.h), ground)
                    worst = max(abs(x - y) for p, q in zip(both, alone) for x, y in zip(p, q))
                    self.assertLessEqual(worst, 1.0e-6, f"{b.name}{suffix}")

    def test_calm_paper_takes_the_grain_off_the_paper_and_leaves_the_ink(self) -> None:
        import random
        rng = random.Random(7)
        w, h = 40, 30
        frame = pngio.Image.blank(w, h)
        for y in range(h):
            for x in range(w):
                v = 140 + rng.randint(-9, 9)
                if x == 20 and 5 <= y < 25:
                    v = 40                                              # a one-pixel ink line
                frame.data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes((v, v - 6, v - 20, 255))

        def rms(img: pngio.Image) -> float:
            vals = [img.data[(y * w + x) * 4] for y in range(8, 22) for x in range(2, 16)]
            mean = sum(vals) / len(vals)
            return (sum((v - mean) ** 2 for v in vals) / len(vals)) ** 0.5
        calm = pk.calm_paper(frame)
        self.assertLess(rms(calm), 0.45 * rms(frame))
        self.assertEqual(at(calm, 20, 15), at(frame, 20, 15))           # the ink line is untouched
        self.assertTrue(all(calm.data[i] == 255 for i in range(3, len(calm.data), 4)))

    def test_the_glyph_is_an_empty_layer_so_the_face_is_the_plate(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            _, out = self.build(Path(tmp))
            plate, glyph = pngio.read(out / "plate.pageturn_l.png"), pngio.read(out / "glyph.pageturn_l.png")
            self.assertEqual(over(glyph, plate, (0, 0, 0)), over(pngio.Image.blank(plate.w, plate.h), plate, (0, 0, 0)))

    def test_a_hole_in_a_ring_or_a_translucent_patch_or_a_missing_frame_exits_two(self) -> None:
        for kw in ({"holes": True}, {"translucent": True}):
            with tempfile.TemporaryDirectory() as tmp, redirect_stderr(io.StringIO()), redirect_stdout(io.StringIO()):
                local = make_pages_local(Path(tmp), **kw)
                self.assertEqual(pk.main(["pages", "--local-root", str(local), "--dry-run"]), 2, kw)
        with tempfile.TemporaryDirectory() as tmp, redirect_stderr(io.StringIO()), redirect_stdout(io.StringIO()):
            root = Path(tmp)
            local = make_pages_local(root)
            self.assertEqual(pk.main(["pages", "--local-root", str(local), "--only", "nobutton", "--dry-run"]), 2)
            (root / "hd-packs" / "interface-redraw-4x" / "index.tsv").write_text("screen\tkind\n", encoding="utf-8")
            self.assertEqual(pk.main(["pages", "--local-root", str(local), "--dry-run"]), 2)

    def test_the_manifest_rows_of_the_six_buttons(self) -> None:
        rows = {p["id"]: p for p in json.loads((UI_TOOLS / "kit.json").read_text(encoding="utf-8"))["parts"]}
        for b in pk.PAGE_BUTTONS:
            for ident in pk.page_part_ids(b):
                self.assertEqual((rows[ident]["status"], rows[ident]["provenance"]), ("master", f"rule:parchment_kit:{ident}"), ident)
            self.assertEqual(rows[f"plate.{b.name}"]["size"], list(b.master))
            self.assertEqual(rows[f"glyph.{b.name}"]["size_basis"], "open")


if __name__ == "__main__":
    unittest.main()
