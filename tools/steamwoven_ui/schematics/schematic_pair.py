"""ARC-UI-6347: a refused schematic record beside an accepted peaceful picture of the game in one request, and the way back.

    python3 -B tools/steamwoven_ui/schematics/schematic_pair.py inbox --batch NAME --art ART --context FILE [--local-root DIR]
    python3 -B tools/steamwoven_ui/schematics/schematic_pair.py cut --batch NAME --art ART --out DRAWING.png [--local-root DIR]

`inbox` writes `inbox/<batch>/` for `codex_batch.py run`: an upright picture (3:4) with two fields, the record above on the constructor's own 4:3 canvas, the second picture below,
from `prompts/schematic/pair.json`, `pair.txt` and the parts in `other-service.json`. Nothing is sent. `cut` takes the upper field out of the result as the drawing for
`schematic.py build`; it refuses a result whose two objects are not divided by empty ground. Exit 0 = done, 2 = an input could not be used."""
from __future__ import annotations

import argparse
import json
import os
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.codex import batch_folder, prompt_library  # noqa: E402
from tools.steamwoven_ui.schematics import schematic, schematic_other as other  # noqa: E402

SIZE = (1086, 1448)                      # what the generator returns for 3:4
FIELD = 814                              # the upper field, 1086 x 814: the constructor's 4:3 canvas at 3.62 px a unit, a little more than the master's 3.6
ROOM = (60, 896, 1026, 1398)             # the second picture stays inside this part of the lower field
SEAM = (-40, 82)                         # rows round the lower edge of the upper field, of 1448, in which the empty ground between the objects must lie
SEAM_LEAST = 6                           # rows of empty ground that divide them
SEAM_NOISE = 60                          # RGB distance from the ground that is still ground
DETAIL = "DETAIL = the finished colour pictures of the upper object in the game: what its parts are and what they are made of. Take no place, size, angle or colour from it. {item}\n"


def load(folder: Path = other.FOLDER) -> dict:
    return json.loads((folder / "pair.json").read_text(encoding="utf-8"))


def merged(art: int, pairs: dict, records: dict) -> dict:
    if str(art) not in pairs["records"] or str(art) not in records["records"]:
        raise ValueError(f"art {art} has no entry in pair.json and other-service.json")
    record = {**records["records"][str(art)], **pairs["records"][str(art)]}
    return {**record, "samples": pairs["samples"], "companion": pairs["companions"][record["with"]]}


def compose(record: dict, folder: Path = other.FOLDER) -> str:
    text = (folder / "pair.txt").read_text(encoding="utf-8").format(
        title=record["title"], what=record["what"], detail=DETAIL.format(item=record["item"]) if record.get("attach_item", True) else "", upper=f"{FIELD / SIZE[1]:.2f}",
        parts="\n".join(f"({n}) {part}" for n, part in enumerate(record["parts"], 1)), surface=record["surface"], companion=record["companion"]["text"])
    if not text.isascii():
        raise ValueError("the prompt is not plain ASCII")
    return text


def sepia(picture):
    """A picture of the game in the book's brown ink tones on white."""
    import numpy as np
    from PIL import Image
    rgba = np.asarray(picture.convert("RGBA"), float) / 255
    light = (rgba[..., :3] @ [0.299, 0.587, 0.114]) ** 0.75
    light = 0.08 + 0.84 * light
    light = 1 - rgba[..., 3] * (1 - light)
    return Image.fromarray(np.rint(np.stack([light ** 0.8, light, light ** 1.4], -1) * 255).astype(np.uint8))


def layout(record_picture, companion, turn: float = 0):
    """The sheet of both fields: the cleaned record above, the second picture in the lower field."""
    from PIL import Image, ImageChops
    sheet = Image.new("RGB", SIZE, "white")
    sheet.paste(record_picture.resize((SIZE[0], FIELD), Image.LANCZOS), (0, 0))
    if companion.mode == "RGBA" and companion.getchannel("A").getextrema()[0] < 255:       # an item picture; the drawing of another record is brown ink already
        companion = sepia(companion)
    companion = companion.convert("RGB")
    if turn:
        companion = companion.rotate(turn, Image.BICUBIC, expand=True, fillcolor="white")
    box = ImageChops.difference(companion, Image.new("RGB", companion.size, "white")).convert("L").point(lambda v: 255 * (v > 12)).getbbox()
    if box is None:
        raise ValueError("the second picture is empty")
    companion = companion.crop(box)
    x0, y0, x1, y1 = ROOM
    scale = min((x1 - x0) / companion.width, (y1 - y0) / companion.height)
    companion = companion.resize((round(companion.width * scale), round(companion.height * scale)), Image.LANCZOS)
    sheet.paste(companion, ((x0 + x1 - companion.width) // 2, (y0 + y1 - companion.height) // 2))
    return sheet


def upper_field(picture):
    """The upper field of a result as a 4:3 drawing: divided from the lower object by whole rows of empty ground, whatever of that object stands above the field's edge is taken off."""
    import numpy as np
    from PIL import Image
    if abs(picture.width / picture.height / (SIZE[0] / SIZE[1]) - 1) > 0.01:
        raise ValueError(f"the picture is {picture.width}x{picture.height}, not 3:4")
    pixels = np.asarray(picture.convert("RGB")).copy()
    ground = np.median(np.concatenate([pixels[0], pixels[-1], pixels[:, 0], pixels[:, -1]]), axis=0)
    if not (ground[1] > 150 and max(ground[0], ground[2]) < 120):
        raise ValueError("the border of the picture is not green")
    scale = picture.height / SIZE[1]
    edge = round(picture.width * 3 / 4)
    first, last = (round(edge + s * scale) for s in SEAM)
    empty = (np.linalg.norm(pixels[first:last].astype(float) - ground, axis=-1) <= SEAM_NOISE).all(axis=1)
    runs, start = [], None
    for row, clear in enumerate([*empty, False]):
        if clear and start is None:
            start = row
        elif not clear and start is not None:
            runs.append((row - start, start))
            start = None
    if not runs or max(runs)[0] < SEAM_LEAST:
        raise ValueError("no empty ground between the two objects")
    row = first + max(runs)[1]
    if row > edge:
        raise ValueError(f"the upper object goes {row - edge} px below its field")
    lost = int((~empty[row - first:max(0, edge - first)]).sum())
    if lost:                                            # the lower object reaches into the upper field, or the record's own lowest part lies below the gap
        print(f"{lost} drawn rows below the gap were taken off the upper field: look whether they are the record's own")
    pixels[row:] = np.rint(ground)
    return Image.fromarray(pixels[:edge])


def build_inbox(batch: str, art: int, context: Path, local_root: Path) -> Path:
    from tools.steamwoven_ui.schematics import schematic_batch, schematic_run
    from PIL import Image
    record = merged(art, load(), other.load())
    local = lambda name: schematic_batch.local_file(local_root, name)
    template, _, _ = schematic_run.common_page(local_root, schematic_run.schematic_arts())
    original = other.cleaned(schematic_run.load_rgb(schematic_run.frame_path(local_root, art)), template)
    detail = [local(name) for name in record.get("detail", [])]
    if not detail and record.get("attach_item", True):       # no accepted picture yet: the game's own small ones
        raw = local_root / other.RAW / str(art)
        detail = [p for place in ("inventory", "paper", "schematic") if place not in record.get("skip", []) for p in sorted(raw.glob(f"item-product-*-{place}-1x.png"))]
    names = other.masters()
    pictures = [
        ("LAYOUT", "layout.png", layout(original, Image.open(local(record["companion"]["picture"])), record["companion"].get("turn", 0))),
        *([("DETAIL", "detail.png", other.item_sheet(detail))] if detail else []),
        ("STYLE", "style.png", other.style_sheet([local_root / "masters" / f"{names[s]}.png" for s in record["samples"]])),
        ("CONTEXT", "context.png", Image.open(context).convert("RGB")),
    ]
    text = compose(record)
    return batch_folder.write_batch(local_root, batch, lambda root: [
        batch_folder.write_item(root, batch, f"art-{art}", f"schematic record {art} beside: {record['with']}", text, pictures, SIZE)])


def main(argv: list[str] | None = None) -> int:
    argv = list(sys.argv[1:] if argv is None else argv)
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("inbox", "cut"):
        command = sub.add_parser(name)
        command.add_argument("--batch", required=True)
        command.add_argument("--art", type=int, required=True)
        command.add_argument("--local-root", help="default: the main checkout's local/steamwoven-ui")
        command.add_argument(*(["--context"] if name == "inbox" else ["--out"]), required=True)
    args = parser.parse_args(argv)
    if not os.environ.get(schematic.IN_VENV):       # the locked dependencies, as schematic.py itself
        python = schematic.venv_python()
        os.execve(str(python), [str(python), "-B", str(Path(__file__).resolve()), *argv], dict(os.environ, **{schematic.IN_VENV: "1"}))
    from PIL import Image
    try:
        local_root = Path(args.local_root).expanduser() if args.local_root else prompt_library.default_local_root()
        if args.command == "inbox":
            print(build_inbox(args.batch, args.art, Path(args.context).expanduser(), local_root))
        else:
            batch_folder.check_batch_name(args.batch)
            with Image.open(local_root / "outbox" / args.batch / f"art-{args.art}.png") as picture:
                drawing = upper_field(picture)
            out = schematic.checked_out_dir(Path(args.out).expanduser().parent) / Path(args.out).name
            out.parent.mkdir(parents=True, exist_ok=True)
            drawing.save(out)
            print(out)
        return 0
    except (ValueError, OSError, KeyError, batch_folder.BatchError) as error:
        print(f"schematic pair: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
