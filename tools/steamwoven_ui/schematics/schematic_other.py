"""ARC-UI-6178: the ready folder of the schematic record pictures that Codex moderation refused, for another image service, and the way back.

    python3 -B tools/steamwoven_ui/schematics/schematic_other.py pack [--arts ART,ART] [--new-prompts] [--out DIR] [--local-root DIR]
    python3 -B tools/steamwoven_ui/schematics/schematic_other.py return [--arts ART,ART] [--results DIR] [--out DIR] [--local-root DIR]
    python3 -B tools/steamwoven_ui/schematics/schematic_other.py sheets --run DIR [--arts ART,ART] [--close ART=X,Y,W,H] [--beside ART,ART] --out DIR [--local-root DIR]

`pack` makes `<local root>/other-service/` from the raw folders of `schematic.py refused`, `prompts/schematic/other-service.json` and `other-service.txt`: per record
`attach/` (the pictures to send, numbered as the prompt names them), `prompt.txt`, `more/` (every other source picture) and `refused/` (the refused prompt and the answers),
and `list.tsv`. It sends nothing, deletes nothing and never touches `results/`; a `prompt.txt` that was changed by hand stays unless `--new-prompts` is given. The service is chosen and started by the owner.
`return` takes `results/<ART>.png` (or .jpg, .jpeg, .webp), keys each off its green ground, does the local repairs of `prompts/schematic/other-service-touch.json` (schematic_touch.py) and
gives them to `schematic.py build`: cut, fit, ink, checks and review sheets into a new folder `checked/<number>/`, so no earlier result can be taken for the present one. It prints how well
each contour lies on the original's.
`sheets` makes the owner's acceptance sheets of such a folder: three records in a column, each the original and the new picture on the kit's own page (schematic_page.py), `--close` adds a
close-up of a part (units of the 295 x 225 picture) below its record, `--beside` puts one accepted drawing of the kit below each sheet's records, in the order given.
Exit codes as there: 0 = every record passes, 1 = one failed a check, 2 = an input could not be used. It installs nothing into the kit.
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402
from tools.steamwoven_ui.schematics import schematic  # noqa: E402

FOLDER = prompt_library.PROMPTS / "schematic"
RAW = Path("work") / "ARC-UI-2486" / "other-service"
PACK = "other-service"
SUFFIXES = (".png", ".jpg", ".jpeg", ".webp")
SHEET = (1200, 900)
SAMPLE = (720, 549)                      # one accepted drawing on the style sheet, whole above and a piece at its own size below
ASPECT_STRETCH = 0.04                    # services round 4:3 to their own sizes (1184 x 864 is 2.8 % off); more than this is another format
GROUND_NOISE = 14                        # RGB distance from the ground's colour that is still ground: the noise a JPEG or WebP leaves in it
LAYOUT_HAZE = 0.035                      # ink this weak is the soft haze round the object in the original
LAYOUT_CONTRAST = 1.3                    # exponent of the cleaned picture's tone: pale lines stay visible
ROLES = {
    "LAYOUT": "the old picture, enlarged, with its paper and grid lines taken away. It is the truth for place, size, angle, outline and for light and dark. Its white is empty background.",
    "ORIGINAL": "the same old picture as the game shows it, on ruled paper. Use it only to check LAYOUT. The paper and the grid lines are not part of the object: do not draw them.",
    "ITEM": "the game's own small colour pictures of the item: what the parts are and what they are made of. Take no place, size, angle or colour from it. {item}",
    "STYLE": "three finished drawings of other items from the same book, each whole above and as an enlarged piece below. Copy only their hand: how soft wash and fine lines model metal, wood and glass. Take no object from them, and not their white background.",
}


def load(folder: Path = FOLDER) -> dict:
    return json.loads((folder / "other-service.json").read_text(encoding="utf-8"))


def load_touch(folder: Path = FOLDER) -> dict:
    """Art number (text) -> where its picture comes from and its repairs."""
    return json.loads((folder / "other-service-touch.json").read_text(encoding="utf-8"))["records"]


def roles(record: dict) -> list[str]:
    return [name for name in ROLES if name != "ITEM" or record.get("attach_item", True)]


def compose(data: dict, art: int, folder: Path = FOLDER) -> str:
    """The prompt of one record; its images are numbered in the order of the files in `attach/`."""
    record = data["records"][str(art)]
    images = "\n".join(f"Image {n}, {name}: {ROLES[name].format(item=record['item'])}" for n, name in enumerate(roles(record), 1))
    parts = "\n".join(f"({n}) {text}" for n, text in enumerate(record["parts"], 1))
    text = (folder / "other-service.txt").read_text(encoding="utf-8").format(
        title=record["title"], what=record["what"], images=images, parts=parts, surface=record["surface"], style=len(roles(record)))
    if not text.isascii():
        raise ValueError(f"art {art}: the prompt is not plain ASCII")
    return text


def cleaned(picture, template):
    """The record picture on white without its paper and grid, in brown ink tones, on the generator's 4:3 canvas."""
    import numpy as np
    from PIL import Image
    from tools.steamwoven_ui.schematics import schematic_core as core
    ink = np.clip((core.original_ink(picture, template) - LAYOUT_HAZE) / (1 - LAYOUT_HAZE), 0, 1)
    light = (1 - ink) ** LAYOUT_CONTRAST
    tones = Image.fromarray(np.rint(np.stack([light ** 0.8, light, light ** 1.4], -1) * 255).astype(np.uint8))
    out = Image.new("RGB", SHEET, "white")
    out.paste(tones.resize((1180, 900), Image.LANCZOS), (10, 0))        # the padding of `schematic_batch.on_canvas`, but empty: an object that touches the edge ends there
    return out


def item_sheet(paths: list[Path]):
    """The item's pictures on one light grey sheet in reading order: the arrangement that shows the smallest of them largest."""
    from PIL import Image
    pictures = [Image.open(p).convert("RGBA") for p in paths]
    gap, n = 30, len(pictures)
    if not n:
        raise ValueError("no picture of the item in the raw folder")

    def cells(rows: tuple[int, ...]) -> list[tuple[int, int, int, int]]:
        high = (SHEET[1] - gap) // len(rows) - gap
        wide = [(SHEET[0] - gap) // count - gap for count in rows]
        return [(gap + k * (wide[y] + gap), gap + y * (high + gap), wide[y], high) for y, count in enumerate(rows) for k in range(count)]

    sizes = lambda rows: [min(w / p.width, h / p.height) for p, (_, _, w, h) in zip(pictures, cells(rows))]
    rows = max({(n,), (1,) * n, (1, n - 1) if n > 2 else (n,)}, key=lambda r: (min(s * max(p.size) for s, p in zip(sizes(r), pictures)), r))
    out = Image.new("RGB", SHEET, (225, 225, 225))
    for picture, s, (x, y, w, h) in zip(pictures, sizes(rows), cells(rows)):
        big = picture.resize((max(round(picture.width * s), 1), max(round(picture.height * s), 1)), Image.LANCZOS)
        out.paste(big, (x + (w - big.width) // 2, y + (h - big.height) // 2), big)
    return out


def style_sheet(paths: list[Path]):
    """Accepted drawings: whole in the upper row, below each its most drawn piece at the master's own size."""
    import numpy as np
    from PIL import Image
    from scipy import ndimage as ndi
    w, h = SAMPLE
    out = Image.new("RGB", (w * len(paths), 2 * h), "white")
    for n, path in enumerate(paths):
        master = Image.open(path).convert("RGB")
        out.paste(master.resize(SAMPLE, Image.LANCZOS), (n * w, 0))
        grey = np.asarray(master.convert("L"), float)
        busy = ndi.uniform_filter(np.abs(grey - ndi.gaussian_filter(grey, 4)), (h, w), mode="constant")
        y, x = np.unravel_index(busy[h // 2:master.height - h // 2, w // 2:master.width - w // 2].argmax(), (master.height - 2 * (h // 2), master.width - 2 * (w // 2)))
        out.paste(master.crop((x, y, x + w, y + h)), (n * w, h))
    return out


def masters() -> dict[int, str]:
    """Art number -> kit part of every record picture."""
    from tools.steamwoven_ui.schematics import schematic_run
    return {art: f"picture.{name.lower().replace('.', '_')}" for art, name in schematic_run.schematic_arts().items()}


def write_record(data: dict, art: int, local_root: Path, out: Path, template, new_prompts: bool = False) -> Path:
    from PIL import Image
    from tools.steamwoven_ui.schematics import schematic_batch, schematic_run
    record, raw = data["records"][str(art)], local_root / RAW / str(art)
    if not raw.is_dir():
        raise ValueError(f"art {art}: no folder {raw} (schematic.py refused --arts {art})")
    folder = out / f"{art}-{record['slug']}"
    for name in ("attach", "more", "refused"):
        (folder / name).mkdir(parents=True, exist_ok=True)
    frame = schematic_run.frame_path(local_root, art)
    items = [p for place in ("inventory", "paper", "schematic") if place not in record.get("skip", []) for p in sorted(raw.glob(f"item-product-*-{place}-1x.png"))]
    names = masters()
    make = {
        "LAYOUT": lambda: cleaned(schematic_run.load_rgb(frame), template),
        "ORIGINAL": lambda: schematic_batch.on_canvas(Image.open(frame), smooth=True),
        "ITEM": lambda: item_sheet(items),
        "STYLE": lambda: style_sheet([local_root / "masters" / f"{names[s]}.png" for s in record["samples"]]),
    }
    for n, name in enumerate(roles(record), 1):
        make[name]().save(folder / "attach" / f"{n}-{name.lower()}.png")
    prompt, text = folder / "prompt.txt", compose(data, art)
    if not new_prompts and prompt.exists() and prompt.read_text(encoding="utf-8") != text:
        print(f"{art}: {prompt} differs from the library and stays (--new-prompts replaces it)")
    else:
        prompt.write_text(text, encoding="utf-8")
    for source in sorted(raw.glob("*.png")):
        shutil.copyfile(source, folder / "more" / source.name)
    shutil.copyfile(raw / "contents.txt", folder / "more" / "contents.txt")
    for name in ("prompt.txt", "codex-answer.txt"):
        shutil.copyfile(raw / name, folder / "refused" / name)
    return folder


def list_rows(data: dict) -> list[tuple[str, str, str, str]]:
    rows = [(art, r["title"], f"{art}-{r['slug']}", r.get("note", "")) for art, r in data["records"].items() if "done" not in r]
    rows += [(art, data["records"][str(source)]["title"], "", f"the same picture as {source}: takes its result") for art, source in data["same_picture"].items() if "done" not in data["records"][str(source)]]
    return sorted(rows, key=lambda row: int(row[0]))


def pack(arts: set[int], local_root: Path, out: Path, new_prompts: bool = False) -> int:
    from tools.steamwoven_ui.schematics import schematic_run
    data = load()
    known = {int(a) for a in data["records"]}
    if arts - known:
        raise ValueError(f"no description in other-service.json: {sorted(arts - known)}")
    template, _, _ = schematic_run.common_page(local_root, schematic_run.schematic_arts())
    wanted = {int(a) for a, r in data["records"].items() if "done" not in r}        # a record whose picture was accepted meanwhile is packed only when it is named
    for art in sorted(arts or wanted):
        print(f"schematic other: wrote {write_record(data, art, local_root, out, template, new_prompts)}")
    (out / "results").mkdir(exist_ok=True)
    lines = ["\t".join(("art", "item", "folder", "result", "note"))]
    lines += ["\t".join((art, title, folder, f"results/{art}.png" if folder else "", note)) for art, title, folder, note in list_rows(data)]
    (out / "list.tsv").write_text("\n".join(lines) + "\n", encoding="utf-8")
    return 0


def plain_drawing(picture):
    """A service's picture as the constructor takes it: RGB, exactly 4:3, the compression noise of its ground made flat."""
    import numpy as np
    from PIL import Image
    if picture.mode in ("RGBA", "LA", "P"):         # a transparent ground becomes the green one
        rgba = picture.convert("RGBA")
        rgb = Image.new("RGBA", rgba.size, (0, 255, 0, 255))
        rgb.alpha_composite(rgba)
        picture = rgb
    rgb = picture.convert("RGB")
    ratio = rgb.width / rgb.height / (4 / 3)
    if abs(ratio - 1) > ASPECT_STRETCH:
        raise ValueError(f"the picture is {rgb.width}x{rgb.height}, not 4:3: ask the service for 4:3")
    if abs(ratio - 1) > 0.001:
        rgb = rgb.resize((rgb.width, round(rgb.width * 3 / 4)), Image.LANCZOS)
    pixels = np.asarray(rgb).copy()
    ground = np.median(np.concatenate([pixels[0], pixels[-1], pixels[:, 0], pixels[:, -1]]), axis=0)
    red, green, blue = ground
    if not (green > 150 and max(red, blue) < 120):
        raise ValueError(f"the border of the picture ({red:.0f}, {green:.0f}, {blue:.0f}) is not green: the background must be flat #00FF00")
    pixels[np.linalg.norm(pixels.astype(float) - ground, axis=-1) <= GROUND_NOISE] = np.rint(ground)
    return Image.fromarray(pixels)


def match_line(art: str, record: dict) -> str:
    """How well the finished contour lies on the original's, for the log."""
    if "shape" not in record:
        return f"{art}: no numbers, not built"
    shape, fit = record["shape"], record["fit"]
    return (f"{art}: overlap {shape['iou']:.3f}, outline {shape['outline_recall']:.3f}, inner contours {shape['contour_recall']:.3f}, left over {shape['shift'][0]:+.2f} {shape['shift'][1]:+.2f}; "
            f"fitted by scale {fit['sx']:.3f} {fit['sy']:.3f}, shift {fit['tx']:+.2f} {fit['ty']:+.2f} units")


def found_results(results: Path, arts: set[int]) -> dict[int, Path]:
    found: dict[int, Path] = {}
    for path in sorted(results.iterdir()) if results.is_dir() else []:
        if path.suffix.lower() not in SUFFIXES or not path.stem.isdigit() or (arts and int(path.stem) not in arts):
            continue
        if int(path.stem) in found:
            raise ValueError(f"two results of {path.stem}: {found[int(path.stem)].name} and {path.name}")
        found[int(path.stem)] = path
    return found


def new_run(out: Path) -> Path:
    """The next numbered folder below `out`."""
    out.mkdir(parents=True, exist_ok=True)
    folder = out / str(max((int(p.name) for p in out.iterdir() if p.name.isdigit()), default=0) + 1)
    folder.mkdir()
    return folder


def shade_of(local_root: Path, art: int, template):
    """The light (0..1) of the original record's object, NaN on the lines of the page's grid."""
    import numpy as np
    from tools.steamwoven_ui.schematics import schematic_core as core, schematic_run
    picture = schematic_run.load_rgb(schematic_run.frame_path(local_root, art))
    return np.where(core.lines_mask(), np.nan, 1 - core.original_ink(picture, template))


def take_back(arts: set[int], local_root: Path, results: Path, out: Path) -> int:
    from PIL import Image
    from tools.steamwoven_ui.schematics import schematic_run, schematic_touch
    found, touches = found_results(results, arts), load_touch()
    if arts - set(found):
        raise ValueError(f"no result in {results} for {sorted(arts - set(found))}")
    if not found:
        raise ValueError(f"no result NUMBER.png in {results}")
    out = new_run(out)
    drawings, bad = out / "drawings", 0
    drawings.mkdir()
    command = ["build", "--out", str(out), "--local-root", str(local_root)]
    made, template = {}, None
    for art, path in found.items():
        repairs, shade = touches.get(str(art), {}).get("touch", []), None
        try:
            if any(touch["do"] == "engrave" for touch in repairs):
                template = schematic_run.common_page(local_root, schematic_run.schematic_arts())[0] if template is None else template
                shade = shade_of(local_root, art, template)
            with Image.open(path) as picture:
                plain = plain_drawing(picture)
            schematic_touch.drawing(plain, repairs, art, shade).save(drawings / f"{art}.png")
        except (ValueError, OSError) as error:      # the others are still built
            print(f"{art}: NOT USED: {path.name}: {error}")
            bad += 1
            continue
        made[art] = drawings / f"{art}.png"
    for art, source in load()["same_picture"].items():
        if source in made and int(art) not in made:
            made[int(art)] = made[source]
    if not made:
        return 2
    for art, path in sorted(made.items()):
        command += ["--record", f"{art}={path}"]
    code = schematic.main(command)
    metrics = out / "metrics.json"
    if metrics.is_file():
        for art, record in json.loads(metrics.read_text())["records"].items():
            print(f"schematic other: {match_line(art, record)}")
    print(f"schematic other: look at the sheets in {out / 'sheets'}; nothing was installed")
    return max(code, 2 if bad else 0)


def parse_close(text: str) -> tuple[int, tuple[int, ...]]:
    art, _, box = text.partition("=")
    parts = box.split(",")
    if not art.isdigit() or len(parts) != 4 or not all(p.strip().isdigit() for p in parts):
        raise ValueError(f"--close {text!r}: give ART=X,Y,W,H")
    x, y, w, h = (int(p) for p in parts)
    if not (w and h and x + w <= 295 and y + h <= 225):
        raise ValueError(f"--close {text!r}: not inside the 295 x 225 picture")
    return int(art), (x, y, w, h)


def acceptance(run: Path, arts: set[int], close: dict[int, tuple], beside: list[int], local_root: Path, out: Path) -> int:
    import numpy as np
    from PIL import Image
    from tools.steamwoven_ui.schematics import schematic_page, schematic_run
    data, names = load(), schematic_run.schematic_arts()
    built = {int(p.parent.name) for p in run.glob("*/ink.png") if p.parent.name.isdigit()}
    if (arts or built) - built or set(close) - (arts or built) or not built:
        raise ValueError(f"not built in {run}: {sorted((arts | set(close)) - built) or 'nothing is'}")
    paper, grid = (np.asarray(Image.open(local_root / "masters" / f"{part}.png").convert("RGBA")) for part in ("fixture.schem_paper", "grid.schematic"))
    original = lambda art: schematic_run.load_rgb(schematic_run.frame_path(local_root, art))
    records = []
    for art in sorted(arts or built):
        record, twin = data["records"].get(str(data["same_picture"].get(str(art), art))), data["same_picture"].get(str(art))
        label = f"{art} {record['title'] if record and not twin else names[art]}" + (f" (the picture of {twin})" if twin else "")
        ink = np.asarray(Image.open(run / str(art) / "ink.png").convert("RGB"))
        records.append(schematic_page.stack([schematic_page.row(label, original(art), ink, paper, grid, area) for area in ([None, close[art]] if art in close else [None])]))
    accepted = [schematic_page.row(f"TO COMPARE: {art}", original(art), np.asarray(Image.open(local_root / "masters" / f"{masters()[art]}.png").convert("RGB")), paper, grid, None, "ACCEPTED BEFORE")
                for art in beside]
    for path in schematic_page.write(records, accepted, out):
        print(f"schematic other: wrote {path}")
    return 0


def main(argv: list[str] | None = None) -> int:
    argv = list(sys.argv[1:] if argv is None else argv)
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    for name, text in (("pack", "make the folder for the other service"), ("return", "key, repair, cut, fit and check the pictures that came back"), ("sheets", "the owner's acceptance sheets")):
        command = sub.add_parser(name, help=text)
        command.add_argument("--arts", default="", help="ART,ART (default: all)")
        command.add_argument("--out", required=name == "sheets", help="an ignored local folder" if name == "sheets" else f"default: <local root>/{PACK}" + ("/checked" if name == "return" else ""))
        command.add_argument("--local-root", help="default: the main checkout's local/steamwoven-ui")
        if name == "pack":
            command.add_argument("--new-prompts", action="store_true", help="replace a prompt.txt that was changed by hand")
        elif name == "sheets":
            command.add_argument("--run", required=True, help="the numbered folder of a `return`")
            command.add_argument("--close", action="append", default=[], help="ART=X,Y,W,H: a close-up, units of the picture")
            command.add_argument("--beside", default="", help="ART,ART: an accepted drawing of the kit for each sheet, in order")
        else:
            command.add_argument("--results", help=f"default: <local root>/{PACK}/results")
    args = parser.parse_args(argv)
    if not os.environ.get(schematic.IN_VENV):       # the locked dependencies, as schematic.py itself
        python = schematic.venv_python()
        os.execve(str(python), [str(python), "-B", str(Path(__file__).resolve()), *argv], dict(os.environ, **{schematic.IN_VENV: "1"}))
    try:
        local_root = Path(args.local_root).expanduser() if args.local_root else prompt_library.default_local_root()
        arts, home = schematic.parse_arts(args.arts), local_root / PACK
        if args.command == "pack":
            return pack(arts, local_root, schematic.checked_out_dir(Path(args.out) if args.out else home), args.new_prompts)
        if args.command == "sheets":
            return acceptance(Path(args.run).expanduser(), arts, dict(parse_close(c) for c in args.close), [int(a) for a in args.beside.split(",") if a], local_root, schematic.checked_out_dir(Path(args.out)))
        return take_back(arts, local_root, Path(args.results).expanduser() if args.results else home / "results",
                         schematic.checked_out_dir(Path(args.out) if args.out else home / "checked"))
    except (ValueError, OSError, KeyError) as error:
        print(f"schematic other: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
