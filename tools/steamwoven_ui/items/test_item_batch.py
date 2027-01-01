"""ARC-UI-6177: the item batch tool with a made-up game: list, prompts, inbox, masters, variants, sheet and refusals. No game data, no Codex."""
from __future__ import annotations

import contextlib
import io
import json
import sys
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
import numpy as np  # noqa: E402
from PIL import Image  # noqa: E402

from tools.steamwoven_ui.codex import batch_folder, codex_batch  # noqa: E402
from tools.steamwoven_ui.items import item_batch, item_core as core, item_sheet, item_source, item_study as study  # noqa: E402

HEAD = "number\tset\tfile\tkind\tgroup\tmake\tmaster\tpalettes_used\titems\n"
LIST = HEAD + "\n".join([
    "1\tinventory\ti_flask.art\tpotion\tg\tdraw\t-\t0,2\t1 Red Potion; 2 Other", "2\tinventory\ti_ring.art\tring\tg\tdraw\t-\t0\t3 Ring",
    "3\tinventory\ti_blade.art\tdagger\tg\tdraw\t-\t0\t4 Dagger", "3\tpaper\tp_blade.art\tdagger\tg\tdraw\t-\t0\t4 Dagger",
    "4\tinventory\ti_flask_s.art\tpotion\tg\tsize\tinventory:1\t0\t5 Small Potion", "5\tinventory\ti_none.art\tring\tother\tnone\t-\t-\t-"]) + "\n"


class FakeGame:
    """`schematic_items.Game` with synthetic pictures; palette 2 swaps red and blue."""

    def __init__(self):
        big = study.truth("flask", (28, 28))
        small = np.asarray(core.image(big).resize((24 * study.FINE,) * 2, Image.BOX), float)
        self.drawn = {"i_flask.art": big, "i_ring.art": study.truth("ring", (26, 26)), "i_blade.art": study.truth("blade", (14, 28)), "p_blade.art": study.truth("blade", (20, 40)),
                      "g_any.art": study.truth("gear", (40, 40)), "i_flask_s.art": small}
        self.small = {name: study.original(picture) for name, picture in self.drawn.items()}
        self.tables = {"inventory": {1: "i_flask.art", 2: "i_ring.art", 3: "i_blade.art", 4: "i_flask_s.art"}, "paper": {2: "i_ring.art", 3: "p_blade.art"},
                       "ground": {1: "g_any.art", 2: "g_any.art"}, "schematic": {}}
        self.records, self._files = {}, {}

    def picture(self, name, palette):
        a = self.small[name]
        return core.image(a[..., [2, 1, 0, 3]] if palette == 2 else a)


class Case(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        self.list = self.root / "list.tsv"
        self.list.write_text(LIST)
        self.rows = item_source.read_list(self.list)
        self.game = FakeGame()
        self.pictures = item_source.Pictures(self.game, self.root)
        self.said = []

    def inbox(self, name="ARC-UI-7001-a", only=None, **more):
        rows = [r for r in item_source.choose(self.rows, only) if r.make == "draw"]
        return item_batch.build_inbox(name, rows, self.pictures, self.root, say=self.said.append, **more)

    def record(self, batch, sheet, **fields):
        folder = self.root / "outbox" / batch
        folder.mkdir(parents=True, exist_ok=True)
        row = next(i for i in json.loads((self.root / "inbox" / batch / "batch.json").read_text())["items"] if i["id"] == sheet)
        (folder / f"{sheet}.provenance.json").write_text(json.dumps({"batch": batch, "prompt_sha256": row["prompt_sha256"], "date": "2026-12-26", **fields}))


class ListAndWords(Case):
    def test_the_list_is_read_by_column_names(self):
        first, last = self.rows[0], self.rows[-1]
        self.assertEqual((first.ident, first.palettes, first.name, first.make), ("inventory:1", (0, 2), "Red Potion", "draw"))
        self.assertEqual((last.make, last.master, last.name), ("none", "", ""))
        for broken, text in ((LIST.replace("kind", "sort"), "no column kind"), (LIST.replace("\tsize\t", "\tshrink\t"), "make"), (LIST.replace("inventory:1", "-"), "master"),
                             (LIST + LIST.splitlines()[1] + "\n", "twice"), (LIST.replace("5 Small Potion", "5\tSmall"), "cells")):
            self.list.write_text(broken)
            with self.assertRaisesRegex(item_source.SourceError, text):
                item_source.read_list(self.list)
        with self.assertRaises(item_source.SourceError):
            item_source.choose(self.rows, "inventory:99")

    def test_every_kind_has_a_surface_and_the_prompt_is_whole(self):
        data = item_batch.words()
        for kind, entry in data["kinds"].items():
            self.assertIn(entry["surface"], data["surfaces"], kind)
        for kind in ("sword", "dagger", "pistol", "rifle", "explosive", "ammunition", "bow", "trap", "broken"):
            self.assertTrue(data["kinds"][kind].get("alone"), kind)
        with self.assertRaisesRegex(ValueError, "no words"):
            item_batch.kind_words(data, "teapot")
        text = item_batch.compose(data, self.rows[:2], "green", core.GRID_CANVAS, (2, 1), [(2, "ground", "cell2-ground.png")])
        for part in ("CELL 1: Red Potion", "CELL 2: Ring", "For CELL 2: GROUND", "one light from the upper left", "do not draw a black or dark line", "like plastic", "4:3", "#00FF00"):
            self.assertIn(part, text)
        self.assertNotIn("{", text)
        nameless = item_source.Row("inventory", 9, "x.art", "ring")
        with self.assertRaisesRegex(ValueError, "named before it is drawn"):
            item_batch.subject(data, nameless)

    def test_a_workshop_picture_of_another_item_is_no_reference(self):
        row, found = self.rows[2], [("worn", "a"), ("schematic-item", "b"), ("ground", "c")]
        self.assertEqual(item_batch.own_details({}, row, found), found)
        self.assertEqual(item_batch.own_details({"workshop_pictures_of_other_items": [row.number]}, row, found), [found[0], found[2]])

    def test_the_painter_leaves_the_place_of_writing_empty(self):
        data = item_batch.words()
        Row = lambda file: SimpleNamespace(set="inventory", file=file)  # noqa: E731
        wine, plain = Row("i_bottle_of_wine.ART"), Row("no_such_item.ART")
        self.assertEqual(item_batch.text_rule(data, [plain]), data["no_text"])
        self.assertEqual(item_batch.text_rule(data, [wine]), data["blank"])
        self.assertEqual(item_batch.text_rule(data, [plain, wine]), f"CELL 1: {data['no_text']}\nCELL 2: {data['blank']}")

    def test_mail_is_named_item_by_item_and_gets_its_sample(self):
        data = item_batch.words()
        row = lambda number, kind: item_source.Row("inventory", number, "x.art", kind, name="Thing")
        mail, net, gloves = row(2060, "armour-chain"), row(2065, "armour-chain"), row(2504, "gloves")
        self.assertEqual([item_batch.is_mail(data, r) for r in (mail, net, gloves)], [True, False, True])
        text = lambda r, roles=(): item_batch.compose(data, [r], "green", core.GRID_CANVAS, (1, 1), list(roles))
        self.assertIn("closed iron rings", text(gloves))
        self.assertNotIn("closed iron rings", text(net))
        self.assertIn("(file rings.png)", text(mail, [(1, "rings", "rings.png")]))
        sample = np.asarray(item_batch.ring_sample(128))
        self.assertEqual(sample.shape, (128, 128, 3))
        self.assertGreater(sample.std(), 30)

    def test_the_pilot_list_is_complete(self):
        data = item_batch.words()
        rows = item_source.read_list(item_batch.PROMPTS / "pilot.tsv")
        known = {row.ident for row in rows}
        for row in rows:
            item_batch.kind_words(data, row.kind)
            if row.make == "draw":
                self.assertTrue(item_batch.item_words(data, row).get("details"), row.ident)
            else:
                self.assertIn(row.master, known)


class Batch(Case):
    """AC1."""

    def test_the_inbox_is_one_the_runner_takes_and_holds(self):
        made = self.inbox(hold="the owner has not said go")
        _, items = codex_batch.load_batch(self.root, "ARC-UI-7001-a")
        self.assertEqual([i.id for i in items], ["inventory-3", "paper-3", "sheet-inventory-1-x2"])
        for item in items:
            text, references = codex_batch.item_inputs(made, item)
            self.assertEqual(references[0].name, "original.png")
            self.assertEqual(list(codex_batch.png_size(references[0])), item.size)
        self.assertEqual(sorted(p.name for p in (made / "refs/inventory-3").iterdir()), ["original.png", "soft.png", "worn.png"])
        self.assertEqual(sorted(p.name for p in (made / "refs/sheet-inventory-1-x2").iterdir()), ["original.png", "soft.png"])      # the ground picture serves two items
        with self.assertRaisesRegex(codex_batch.BatchError, "on hold"):
            codex_batch.run_batch(self.root, "ARC-UI-7001-a", codex="no-such-program", out=self.said.append)
        self.said.clear()
        codex_batch.run_batch(self.root, "ARC-UI-7001-a", codex="no-such-program", dry_run=True, out=self.said.append)
        self.assertTrue(any("ON HOLD" in line for line in self.said))
        self.assertFalse((self.root / "outbox").exists() or (self.root / "codex-work").exists())
        with self.assertRaises(batch_folder.BatchError):
            self.inbox()

    def test_an_accepted_view_is_the_first_reference_of_the_other(self):
        masters = self.root / "accepted"
        masters.mkdir()
        Image.new("RGBA", (112, 224), (9, 9, 9, 255)).save(masters / "inventory-3.png")
        made = self.inbox(only="paper:3", accepted=masters)
        rows = json.loads((made / "batch.json").read_text())["items"][0]["references"]
        self.assertEqual([r["slot"] for r in rows], ["ORIGINAL", "SOFT", "ACCEPTED", "INVENTORY"])
        self.assertIn("ACCEPTED =", (made / "prompts/paper-3.txt").read_text())

    def test_a_workshop_drawing_is_a_reference_unless_it_shows_another_item(self):
        self.game.records = {700: {"product_ids": [50]}}
        frame = self.root / "census/frames/700-thing"
        frame.mkdir(parents=True)
        Image.new("RGB", (295, 225), (200, 180, 140)).save(frame / "f0.png")
        for others, roles in ((frozenset(), ["record", "worn"]), (frozenset({700}), ["worn"])):
            pictures = item_source.Pictures(self.game, self.root, others, {3: [50]})
            self.assertEqual([role for role, _ in pictures.details(self.rows[2])], roles)


class Results(Case):
    """AC2 to AC5 from the outbox to the sheet."""

    def test_the_pictures_go_into_the_folder_of_the_task(self):  # ARC-DEV-6951
        self.assertEqual(item_batch.build_folder(self.root, "ARC-UI-7001-a"), self.root / "work/ARC-UI-7001/item-pictures/ARC-UI-7001-a")
        old = self.root / "work/item-pictures/ARC-UI-7001-a"
        old.mkdir(parents=True)
        self.assertEqual(item_batch.build_folder(self.root, "ARC-UI-7001-a"), old)

    def results(self, batch):
        out = self.root / "outbox" / batch
        out.mkdir(parents=True, exist_ok=True)
        for sheet in json.loads((self.root / "inbox" / batch / "layout.json").read_text())["sheets"]:
            drawings = [self.game.drawn[p["file"]] for p in sheet["pictures"]]
            study.generated(drawings, sheet["pictures"], tuple(sheet["canvas"]), sheet["key"], shift=0.03).save(out / f"{sheet['id']}.png")

    def test_the_original_is_drawn_by_the_nearest_pixel_and_the_master_linear(self):
        steps = np.zeros((4, 4, 4), np.float32)
        steps[..., 3] = 255
        steps[:, 2:, :3] = 200
        self.assertEqual(len(np.unique(np.asarray(item_sheet.drawn(steps, 1, 2.4))[..., 0])), 2)
        self.assertGreater(len(np.unique(np.asarray(item_sheet.drawn(steps, 2, 3.0))[..., 0])), 2)

    def test_from_the_outbox_to_the_owner_sheet(self):
        self.inbox(only="inventory:1,inventory:2")
        self.results("ARC-UI-7001-a")
        out = self.root / "masters"
        self.assertEqual(item_batch.build("ARC-UI-7001-a", self.root, out, say=self.said.append), 0, self.said)
        self.assertEqual(item_batch.make_variants(self.rows, item_source.choose(self.rows, "inventory:1,inventory:4"), self.pictures, out, say=self.said.append), 0, self.said)
        self.assertEqual(sorted(p.stem for p in out.glob("*.png")), ["inventory-1", "inventory-1-p2", "inventory-2", "inventory-4"])
        metrics = json.loads((out / "metrics.json").read_text())
        self.assertEqual({k: v["made"] for k, v in metrics.items()}, {"inventory-1": "drawn", "inventory-1-p2": "palette of inventory-1", "inventory-2": "drawn", "inventory-4": "size of inventory-1"})
        self.assertEqual(codex_batch.png_size(out / "inventory-4.png"), (24 * core.K, 24 * core.K))
        for name in ("inventory-1", "inventory-4"):
            metrics[name]["failures"] = ["a remark"] if name == "inventory-4" else []
        (out / "metrics.json").write_text(json.dumps(metrics))
        sheet = self.root / "sheet.png"
        item_batch.owner_sheet(item_batch.with_palettes(self.rows, "inventory:1,inventory:1:2,inventory:4"), self.pictures, out, self.root, sheet, "DECIDE: test")
        with Image.open(sheet) as picture:
            self.assertGreater(picture.height, 2 * 32 * core.K)
            red = lambda image: int((np.abs(np.asarray(image, int) - item_sheet.BAD).max(-1) < 8).sum())
            self.assertGreater(red(picture), 30)
        metrics["inventory-4"]["failures"] = []
        (out / "metrics.json").write_text(json.dumps(metrics))
        item_batch.owner_sheet(item_batch.with_palettes(self.rows, "inventory:4"), self.pictures, out, self.root, sheet, "DECIDE: test")
        with Image.open(sheet) as picture:
            self.assertEqual(red(picture), 0)
        for wrong in ("inventory:1:3", "inventory:1:x", "inventory"):
            with self.assertRaises(ValueError):
                item_batch.with_palettes(self.rows, wrong)
        with self.assertRaisesRegex(ValueError, "no .*inventory-3.png"):
            item_batch.owner_sheet(item_batch.with_palettes(self.rows, "inventory:3"), self.pictures, out, self.root, sheet, "DECIDE: test")

    def test_a_missing_result_and_a_missing_master_are_failures(self):
        self.inbox(only="inventory:3")
        self.assertEqual(item_batch.build("ARC-UI-7001-a", self.root, self.root / "m", say=self.said.append), 1)
        self.assertIn("no result", self.said[-1])
        self.assertEqual(item_batch.make_variants(self.rows, [self.rows[4]], self.pictures, self.root / "m", say=self.said.append), 1)

    def test_what_is_made_from_a_failed_master_fails(self):
        self.inbox(only="inventory:1")
        self.results("ARC-UI-7001-a")
        out = self.root / "m"
        self.assertEqual(item_batch.build("ARC-UI-7001-a", self.root, out, say=self.said.append), 0)
        numbers = item_batch.read_metrics(out)
        numbers["inventory-1"]["failures"] = ["smooth"]
        item_batch.write_metrics(out, numbers)
        self.assertEqual(item_batch.make_variants(self.rows, [self.rows[0], self.rows[4]], self.pictures, out, say=self.said.append), 2)
        for name in ("inventory-1-p2", "inventory-4"):
            self.assertEqual(item_batch.read_metrics(out)[name]["failures"], ["its master inventory-1: smooth"])

    def test_a_result_that_cannot_be_cut_marks_the_older_master(self):
        self.inbox(only="inventory:1")
        self.results("ARC-UI-7001-a")
        out, result = self.root / "m", self.root / "outbox/ARC-UI-7001-a/inventory-1.png"
        self.assertEqual(item_batch.build("ARC-UI-7001-a", self.root, out, say=self.said.append), 0)
        with Image.open(result) as picture:
            blank = Image.new("RGB", picture.size, (0, 255, 0))
        blank.save(result)
        self.assertEqual(item_batch.build("ARC-UI-7001-a", self.root, out, say=self.said.append), 1)
        self.assertIn("not cut", item_batch.read_metrics(out)["inventory-1"]["failures"][0])

    def test_a_master_made_by_a_rule_comes_before_what_is_made_from_it(self):
        self.game.small["i_blue.art"] = self.game.small["i_flask.art"][..., [2, 1, 0, 3]]
        rows = [item_source.Row("inventory", 4, "i_flask_s.art", "potion", make="size", master="inventory:6"), item_source.Row("inventory", 6, "i_blue.art", "potion", make="recolour", master="inventory:1"),
                item_source.Row("inventory", 1, "i_flask.art", "potion"), item_source.Row("paper", 1, "i_flask.art", "potion", make="same", master="inventory:1")]
        self.inbox(only="inventory:1")
        self.results("ARC-UI-7001-a")
        out = self.root / "m"
        item_batch.build("ARC-UI-7001-a", self.root, out, say=self.said.append)
        self.said.clear()
        item_batch.make_variants(rows, rows, self.pictures, out, say=self.said.append)
        self.assertEqual([line.split()[0] for line in self.said], ["inventory-6", "inventory-4", "item"])
        self.assertTrue((out / "inventory-4.png").is_file())
        self.assertIn("1 rows are the same picture", self.said[-1])

    def test_a_refusal_is_set_aside_at_once_picture_by_picture(self):
        self.inbox()
        batch, sheet = "ARC-UI-7001-a", "sheet-inventory-1-x2"
        self.record(batch, sheet, outcome="refused", refusal_text="blocked by our content policy")
        self.record(batch, "inventory-3", outcome="failed", detail="exit code 1")
        item_batch.build(batch, self.root, self.root / "m", sheet, say=self.said.append)
        self.assertIn("no second attempt", self.said[-1])
        self.assertEqual(item_batch.set_aside(batch, self.root, say=self.said.append), 0)
        aside = self.root / item_batch.ASIDE
        self.assertEqual(sorted(p.name for p in aside.iterdir()), ["inventory-1", "inventory-2", "list.tsv"])
        self.assertEqual(sorted(p.name for p in (aside / "inventory-1").iterdir()), ["codex-answer.txt", "contents.txt", "original-1x.png", "prompt.txt", "refs"])
        with (aside / "list.tsv").open("a") as notes:
            notes.write("a note\nsee\tone\nsee\ttwo\n")
        text = (aside / "list.tsv").read_text().replace("content policy", "content policy\ttried elsewhere", 1)
        (aside / "list.tsv").write_text(text)
        item_batch.set_aside(batch, self.root, sheet, say=self.said.append)
        lines = (aside / "list.tsv").read_text().splitlines()
        self.assertEqual([line.split("\t")[0] for line in lines], ["picture", "inventory-1", "inventory-2", "a note", "see", "see"])
        self.assertIn("tried elsewhere", lines[1])
        with self.assertRaisesRegex(ValueError, "no moderation refusal"):
            item_batch.set_aside(batch, self.root, "inventory-3")


class Command(unittest.TestCase):
    def test_parts(self):
        self.assertEqual(item_batch.part_of("2/3"), (1, 3))
        for text in ("0/3", "4/3", "1"):
            with self.assertRaises(ValueError):
                item_batch.part_of(text)

    def test_the_command_line(self):
        parse = item_batch.parser().parse_args
        self.assertEqual(parse(["sheet", "--list", "a", "--masters", "m", "--only", "inventory:1", "--out", "o"]).command, "sheet")
        with self.assertRaises(SystemExit), contextlib.redirect_stderr(io.StringIO()):
            parse(["build"])


if __name__ == "__main__":
    unittest.main()
