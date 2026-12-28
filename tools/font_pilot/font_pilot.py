#!/usr/bin/env python3
"""Pilot of free-licensed fonts for the HD text roles (ARC-UI-4246, issue #4246). Offline; the game is not changed.
The owner chose Alegreya SemiBold; RECOMMENDED keeps what the shown composites recommended.

    font_pilot.py fetch                      # download the candidates of candidates.json into local/font-pilot/fonts (hashes checked)
    font_pilot.py measure                    # defect numbers of the original, the installed HD fonts and every candidate, plus coverage
    font_pilot.py compose --out DIR [--map-capture PNG]   # one composite per role and screen size; DIR must lie under a `local/` folder
    font_pilot.py interface-measure [--art N ...]         # ARC-UI-6519: the eight interface fonts beside their `interface_candidates`
    font_pilot.py interface-compose --out DIR --kit DIR [--art N ...]   # one sheet per font on its real window (interface_roles.py)

Reads the player's installation and the installed HD pack and writes nothing there. The composites hold original and
derived art and the player's own texts: they are local files and never go to git. Dependencies: requirements.lock.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import sys
import urllib.parse
import urllib.request
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
sys.path[:0] = [str(HERE.parent / "hd_font"), str(HERE.parent / "research"), str(HERE)]
import artfont  # noqa: E402
import metrics  # noqa: E402

ALLOWED_LICENSES = ("OFL-1.1", "Apache-2.0", "CC0-1.0")
PACK = Path.home() / "Library/Application Support/Arcanum Steamwoven Game/hd-packs/interface-redraw-4x"
WORK = REPO / "local" / "font-pilot"
SCREENS = {"2560x1440": 2.4, "1920x1080": 1.8}  # device pixels per original pixel (interface-fonts note, kit steps x2/3 and x1/2)
BODY_ART, TITLE_ART, NAME_ART = 229, 27, 371
HD_SCALE = 4
SUPERSAMPLE = 4
MAX_FONT_BYTES = 4 * 1024 * 1024
RECOMMENDED = "cantora"  # the pilot's recommendation, drawn first


class PilotError(RuntimeError):
    pass


# --- candidates --------------------------------------------------------------------------------------------------------

def load_candidates(path: Path = HERE / "candidates.json") -> dict:
    data = json.loads(path.read_text(encoding="utf-8"))
    if not re.fullmatch(r"[0-9a-f]{40}", data["commit"]):
        raise PilotError("candidates.json: the source commit must be a full hash")
    for item in [*data["candidates"], *data.get("interface_candidates", [])]:
        if item["license"] not in ALLOWED_LICENSES:
            raise PilotError(f"{item['id']}: licence {item['license']} is not allowed")
        if not all(re.fullmatch(r"[0-9a-f]{64}", item.get(key, "")) for key in ("sha256", "license_sha256")):
            raise PilotError(f"{item['id']}: sha256 missing")
        if not re.fullmatch(r"(ofl|apache|cc0)/[a-z0-9]+/[A-Za-z0-9_\[\],-]+\.ttf", item["path"]):
            raise PilotError(f"{item['id']}: unexpected path {item['path']}")
        if not re.fullmatch(r"(ofl|apache|cc0)/[a-z0-9]+/(OFL|LICENSE)\.txt", item["license_file"]):
            raise PilotError(f"{item['id']}: unexpected licence file {item['license_file']}")
    return data


def raw_url(data: dict, path: str) -> str:
    return f"https://raw.githubusercontent.com/google/fonts/{data['commit']}/{urllib.parse.quote(path)}"


def font_file(item: dict) -> Path:
    return WORK / "fonts" / item["id"] / Path(item["path"]).name


def fetch() -> None:
    data = load_candidates()
    for item in [*data["candidates"], *data["interface_candidates"]]:
        target = font_file(item)
        target.parent.mkdir(parents=True, exist_ok=True)
        for source, out, digest in ((item["path"], target, item["sha256"]), (item["license_file"], target.parent / Path(item["license_file"]).name, item["license_sha256"])):
            request = urllib.request.Request(raw_url(data, source), headers={"User-Agent": "font-pilot"})
            with urllib.request.urlopen(request, timeout=60) as response:
                body = response.read(MAX_FONT_BYTES + 1)
            if len(body) > MAX_FONT_BYTES:
                raise PilotError(f"{source}: larger than {MAX_FONT_BYTES} bytes")
            if hashlib.sha256(body).hexdigest() != digest:
                raise PilotError(f"{source}: hash differs from candidates.json")
            out.write_bytes(body)
        print(f"fetched {item['name']} {item['version']} ({item['license']}) -> {target.relative_to(REPO)}")


def usable_font(item: dict) -> Path:
    """The downloaded file after its hash check; for faces with old-style default digits, a local copy with the `lnum` digits mapped in
    (the game would switch the OpenType feature on; the copy stays under local/ and is used only to draw the pilot)."""
    source = font_file(item)
    if not source.is_file():
        raise PilotError(f"{source} is missing: run `font_pilot.py fetch`")
    if hashlib.sha256(source.read_bytes()).hexdigest() != item["sha256"]:
        raise PilotError(f"{source}: hash differs from candidates.json")
    if not item["lining_digits"]:
        return source
    from fontTools.ttLib import TTFont
    font = TTFont(source)
    table = font["GSUB"].table
    mapping: dict[str, str] = {}
    for record in table.FeatureList.FeatureRecord:
        if record.FeatureTag != "lnum":
            continue
        for index in record.Feature.LookupListIndex:
            for sub in table.LookupList.Lookup[index].SubTable:
                mapping.update(getattr(getattr(sub, "ExtSubTable", sub), "mapping", {}))
    for cmap in font["cmap"].tables:
        for code in range(ord("0"), ord("9") + 1):
            if code in cmap.cmap and cmap.cmap[code] in mapping:
                cmap.cmap[code] = mapping[cmap.cmap[code]]
    out = source.with_name("lining-" + source.name)
    font.save(out)
    return out


def coverage(item: dict) -> dict:
    from fontTools.ttLib import TTFont
    cmap = set(TTFont(font_file(item)).getBestCmap())
    western = {ord(bytes([b]).decode("cp1252")) for b in range(32, 256) if b != 127 and b not in (0x81, 0x8D, 0x8F, 0x90, 0x9D)}
    cyrillic = set(range(0x410, 0x450)) | {0x401, 0x451}
    return {"cp1252_missing": sorted(western - cmap), "cyrillic_complete": cyrillic <= cmap}


# --- faces -------------------------------------------------------------------------------------------------------------

def levels(cut: int) -> list[int]:
    """The 256 output values of the cover without its haze: nothing up to `cut`, unchanged from three times `cut`, a ramp between."""
    return [round(value * min(1.0, max(0.0, (value - cut) / (2 * cut)))) for value in range(256)]


class BitmapFace:
    """The original frames (`scale` 1) or the HD pack's frames (4x) of one interface font, placed by the original advances."""

    def __init__(self, art: "artfont.FontArt", images: dict[int, Image.Image] | None = None, strength: float | None = None, cut: int = 0) -> None:
        self.art = art
        # `cut` takes off the faint haze around the redraw's letters before any gain (levels)
        self.images = {index: image.point(levels(cut)) for index, image in images.items()} if images is not None and cut else images
        self.strength = strength  # the viewer's area copy of an HD font with its cover multiplied (AreaArtFontFace.Strength, ART 27 and 327)
        x = art.frames[ord("x") - 31]
        rows = np.nonzero(np.frombuffer(x.red, np.uint8).reshape(x.height, x.width).max(axis=1) >= 128)[0]
        self.baseline = int(rows.max()) + 1  # original rows from the line's top

    @staticmethod
    def index(ch: str) -> int:
        """The frame of a character: its cp1252 byte minus 31 (the original draws bytes), -1 when it has none."""
        try:
            return ch.encode("cp1252")[0] - 31
        except UnicodeEncodeError:
            return -1

    def frame(self, ch: str):
        index = self.index(ch)
        return self.art.frames[index] if 0 <= index < len(self.art.frames) else None

    def advance(self, ch: str, following: str = "") -> float:
        frame = self.frame(ch)
        return float(frame.centre_x) if frame else 0.0

    def width(self, text: str) -> float:
        return sum(self.advance(ch) for ch in text)

    def image(self, ch: str) -> tuple[Image.Image, int] | None:
        frame = self.frame(ch)
        if frame is None:
            return None
        if self.images is not None and (found := self.images.get(self.index(ch))) is not None:
            return found, HD_SCALE
        return Image.frombytes("L", (frame.width, frame.height), frame.red), 1

    def glyph(self, ch: str) -> metrics.Glyph | None:
        found = self.image(ch)
        if found is None:
            return None
        image, scale = found
        factor = metrics.SUPER // scale
        resample = Image.NEAREST if scale == 1 else Image.BILINEAR
        big = np.asarray(image.resize((image.width * factor, image.height * factor), resample), dtype=float) / 255
        if self.strength is not None and scale != 1:  # the edges are those of the drawn letter, the gain included
            big = np.minimum(big * self.strength, 1.0)
        return metrics.make_glyph(big, 0, self.baseline * metrics.SUPER)

    def draw(self, layer: Image.Image, text: str, x: float, top: float, k: float) -> None:
        """Coverage of `text` into `layer` (device pixels), glyph by glyph as the viewer draws: the original's frames nearest, the HD
        frames bilinear point samples without mipmaps."""
        pen = x
        for ch in text:
            found = self.image(ch)
            if found is not None:
                image, scale = found
                left, up = pen * k, top * k
                x0, y0 = int(np.floor(left)), int(np.floor(up))
                size = (int(np.ceil(image.width / scale * k)) + 2, int(np.ceil(image.height / scale * k)) + 2)
                step = scale / k
                padded = Image.new("L", (image.width + 2, image.height + 2), 0)
                padded.paste(image, (1, 1))
                if self.strength is None or scale == 1:
                    part = padded.transform(size, Image.AFFINE, (step, 0, (x0 - left) * step + 1, 0, step, (y0 - up) * step + 1),
                                            Image.NEAREST if scale == 1 else Image.BILINEAR)
                else:
                    fine = padded.transform((size[0] * 8, size[1] * 8), Image.AFFINE,
                                            (step / 8, 0, (x0 - left) * step + 1, 0, step / 8, (y0 - up) * step + 1), Image.BILINEAR)
                    part = fine.resize(size, Image.BOX).point([min(255, round(value * self.strength)) for value in range(256)])
                stamp(layer, part, x0, y0)
            pen += self.advance(ch)


class VectorFace:
    def __init__(self, path: Path, weight: int | None, size: float, baseline: int) -> None:
        self.path, self.weight, self.size, self.baseline = path, weight, size, baseline
        self._fonts: dict[int, ImageFont.FreeTypeFont] = {}

    def font(self, pixels_per_unit: float) -> ImageFont.FreeTypeFont:
        em = max(1, round(self.size * pixels_per_unit))
        if em not in self._fonts:
            font = ImageFont.truetype(str(self.path), em, layout_engine=ImageFont.Layout.BASIC)
            if self.weight is not None:
                font.set_variation_by_axes([self.weight] + [axis["default"] for axis in font.get_variation_axes()[1:]])
            self._fonts[em] = font
        return self._fonts[em]

    def advance(self, ch: str, following: str = "") -> float:
        font = self.font(metrics.SUPER)
        if following:
            return (font.getlength(ch + following) - font.getlength(following)) / metrics.SUPER
        return font.getlength(ch) / metrics.SUPER

    def width(self, text: str) -> float:
        return self.font(metrics.SUPER).getlength(text) / metrics.SUPER

    def glyph(self, ch: str) -> metrics.Glyph:
        font = self.font(metrics.SUPER)
        pad, baseline, side = 4 * metrics.SUPER, 20 * metrics.SUPER, 32 * metrics.SUPER
        image = Image.new("L", (side, side), 0)
        ImageDraw.Draw(image).text((pad, baseline), ch, font=font, fill=255, anchor="ls")
        return metrics.make_glyph(np.asarray(image, dtype=float) / 255, pad, baseline)

    def draw(self, layer: Image.Image, text: str, x: float, top: float, k: float) -> None:
        """Unhinted anti-aliased text: set at SUPERSAMPLE times the device size and box-filtered down (a model of the engine's TTF draw)."""
        big_k = k * SUPERSAMPLE
        margin = 4
        width = int(np.ceil((self.width(text) + 2 * margin) * k))
        height = int(np.ceil((self.baseline + 2 * margin + 6) * k))
        left, up = (x - margin) * k, (top - margin) * k
        x0, y0 = int(np.floor(left)), int(np.floor(up))
        big = Image.new("L", ((width + 1) * SUPERSAMPLE, (height + 1) * SUPERSAMPLE), 0)
        origin = (margin * big_k + (left - x0) * SUPERSAMPLE, (margin + self.baseline) * big_k + (up - y0) * SUPERSAMPLE)
        ImageDraw.Draw(big).text(origin, text, font=self.font(big_k), fill=255, anchor="ls")
        stamp(layer, big.resize((width + 1, height + 1), Image.BOX), x0, y0)


def stamp(layer: Image.Image, part: Image.Image, x: int, y: int) -> None:
    """Adds coverage into the layer (the maximum, so overlapping glyph rectangles do not erase each other)."""
    box = (max(x, 0), max(y, 0), min(x + part.width, layer.width), min(y + part.height, layer.height))
    if box[0] >= box[2] or box[1] >= box[3]:
        return
    piece = part.crop((box[0] - x, box[1] - y, box[2] - x, box[3] - y))
    layer.paste(Image.fromarray(np.maximum(np.asarray(layer.crop(box)), np.asarray(piece))), box)


# --- the player's data -------------------------------------------------------------------------------------------------

class Data:
    def __init__(self, game_dir: Path, pack: Path) -> None:
        self.content = artfont.Content(artfont.discover_sources(game_dir))
        self.pack = pack
        manifest = pack / "manifest.json"
        if not manifest.is_file():
            raise PilotError(f"no HD pack manifest at {manifest}")
        self.entries: dict[str, list[dict]] = {}
        for entry in json.loads(manifest.read_text(encoding="utf-8"))["entries"]:
            if "art" in entry:
                self.entries.setdefault(entry["art"].get("sha256", ""), []).append(entry)

    def file(self, name: str) -> bytes:
        found = self.content.find(name)
        if found is None:
            raise PilotError(f"{name} not found in the installation")
        return found[0]

    def messages(self, name: str) -> dict[int, str]:
        pattern = re.compile(r"\{(\d+)\}\s*\{([^}]*)\}")
        return {int(number): text for number, text in pattern.findall(self.file(name).decode("cp1252", "replace"))}

    def hd_frames(self, art_number: int) -> dict[int, Image.Image]:
        """frame -> the pack's RGBA picture of an interface ART (read only, hash checked)."""
        name = artfont.interface_art_name(self.content, art_number)[0]
        digest = hashlib.sha256(self.file(artfont.INTERFACE_FOLDER + name)).hexdigest()
        found: dict[int, Image.Image] = {}
        for entry in self.entries.get(digest, []):
            path = (self.pack / entry["file"]).resolve()
            if not path.is_relative_to(self.pack.resolve()):
                raise PilotError(f"pack entry leaves the pack: {entry['file']}")
            body = path.read_bytes()
            if hashlib.sha256(body).hexdigest() != entry["sha256"]:
                raise PilotError(f"pack file differs from its manifest: {entry['file']}")
            import io
            found[entry["frame"]] = Image.open(io.BytesIO(body)).convert("RGBA")
        return found

    def faces(self, art_number: int) -> tuple[BitmapFace, BitmapFace]:
        art = artfont.load_font(self.content, art_number)
        hd = {frame: image.getchannel("R") for frame, image in self.hd_frames(art_number).items()}
        if not hd:
            raise PilotError(f"the HD pack holds no frames of art {art_number}")
        return BitmapFace(art), BitmapFace(art, hd)


def dialog_lines(data: Data) -> tuple[str, list[str]]:
    """One NPC line and three replies of the companion's first meeting (the .dlg fields: text, female text, intelligence, ...)."""
    names = sorted(name for source in data.content.sources if source.kind == "dat"
                   for name in data.content._index(source) if re.fullmatch(r"dlg/\d+virgil\.dlg", name))
    if not names:
        names = sorted(name for source in data.content.sources if source.kind == "dat"
                       for name in data.content._index(source) if name.startswith("dlg/") and "virgil" in name)
    rows = re.findall(r"\{(\d+)\}\{([^}]*)\}\{([^}]*)\}\{([^}]*)\}", data.file(names[0]).decode("cp1252", "replace"))
    plain = [(text, intelligence) for _, text, _, intelligence in rows if text and not re.match(r"[A-Z]:", text) and "[" not in text]
    npc = next(text for text, intelligence in plain if not intelligence.strip() and 110 <= len(text) <= 170)
    replies = list(dict.fromkeys(text for text, intelligence in plain if intelligence.strip() and 25 <= len(text) <= 66))[:3]
    return npc, replies


def logbook_entries(data: Data) -> list[str]:
    quests = data.messages("mes/gamequestlog.mes")
    return [quests[number] for number in sorted(quests) if number >= 1000 and 40 <= len(quests[number]) <= 110][:5]


def schematic_text(data: Data) -> tuple[str, str]:
    """Name and description of the schematic with the longest description of at most 260 characters."""
    rules = data.messages("rules/schematic.mes")
    texts = data.messages("mes/schematic_text.mes")
    best = ("", "")
    for number, value in rules.items():
        if number % 10 != 1 or not value.strip().isdigit():
            continue
        description = texts.get(int(value), "")
        name = texts.get(int(rules.get(number - 1, "-1").strip() or -1) if rules.get(number - 1, "").strip().isdigit() else -1, "")
        if name and len(best[1]) < len(description) <= 260:
            best = (name, description)
    if not best[1]:
        raise PilotError("no schematic description found")
    return best


# --- roles -------------------------------------------------------------------------------------------------------------

# A line to draw: (text, x, y of the line's top, colour, struck through, drop shadow) in the window's original pixels.
Line = tuple[str, float, float, tuple[int, int, int], bool, bool]
LINE_HEIGHT = 15
BLACK, BLUE, GREEN, WHITE, YELLOW, SHADOW = (0, 0, 0), (0, 0, 150), (0, 120, 0), (255, 255, 255), (255, 255, 0), (10, 10, 10)


def dialog_role(data: Data, original: BitmapFace, map_capture: Path | None) -> dict:
    npc, replies = dialog_lines(data)
    box = (0, 0, 470, 112)
    lines: list[Line] = []
    y = 8.0
    for text in metrics.wrap(npc, 440, original.advance):
        lines.append((text, 12, y, WHITE, False, True))
        y += LINE_HEIGHT
    y += 8
    for index, reply in enumerate(replies):
        lines.append((f"{index + 1}. {reply}", 6, y, YELLOW if index == 1 else WHITE, False, True))
        y += 19

    def background(k: float) -> Image.Image:
        size = (round(box[2] * k), round(box[3] * k))
        if map_capture is None:
            base = Image.new("RGB", size, (62, 54, 44))
        else:
            capture = Image.open(map_capture).convert("RGB")
            left, top = round(capture.width * 0.28), round(capture.height * 0.42)
            side = (min(capture.width - left, size[0]), min(capture.height - top, size[1]))
            base = capture.crop((left, top, left + side[0], top + side[1])).resize(size, Image.BILINEAR)
        return Image.fromarray(np.clip(np.asarray(base, dtype=int) - 18, 0, 255).astype(np.uint8))

    note = "map crop is a stand-in" if map_capture else "flat stand-in background"
    return {"id": "dialog", "title": f"Dialog: companion's line and replies (white, hovered yellow; {note})", "box": box,
            "columns": 2, "lines": lines, "background": background, "fixed": [], "limit": 440,
            "scope": "The background is a stand-in, the same in every panel."}


def pack_picture(data: Data, art: int) -> Image.Image:
    frames = data.hd_frames(art)
    if 0 not in frames:
        raise PilotError(f"the HD pack holds no picture of art {art}")
    return frames[0]


def window_background(data: Data, layers: list[tuple[int, int, int]], box: tuple[int, int, int, int]):
    canvas = Image.new("RGBA", (800 * HD_SCALE, 600 * HD_SCALE), (0, 0, 0, 255))
    for art, x, y in layers:
        picture = pack_picture(data, art)
        canvas.alpha_composite(picture, (x * HD_SCALE, y * HD_SCALE))
    crop = canvas.crop(tuple(value * HD_SCALE for value in (box[0], box[1], box[0] + box[2], box[1] + box[3]))).convert("RGB")
    return lambda k: crop.resize((round(box[2] * k), round(box[3] * k)), Image.BILINEAR)


def logbook_role(data: Data, original: BitmapFace) -> dict:
    box = (212, 36, 236, 306)
    lines: list[Line] = []
    y = 72.0
    styles = [(BLUE, False), (GREEN, True), (BLACK, False), (BLUE, False), (BLACK, False)]
    for text, (colour, struck) in zip(logbook_entries(data), styles):
        wrapped = metrics.wrap(text, 215, original.advance)
        if y + LINE_HEIGHT * len(wrapped) > 342:
            break
        for part in wrapped:
            lines.append((part, 222, y, colour, struck, False))
            y += LINE_HEIGHT
        y += LINE_HEIGHT
    title = data.faces(TITLE_ART)[1]
    fixed = [(title, "-Quests-", 236 + (187 - title.width("-Quests-")) / 2, 43.0, BLACK)]
    return {"id": "logbook", "title": "Logbook page: quest entries (title keeps its current HD font)", "box": box, "columns": 4, "lines": lines,
            "background": window_background(data, [(260, 165, 0), (261, 172, 23)], box), "fixed": fixed, "limit": 215,
            "scope": "Background and title come from the HD pack."}


def schematic_role(data: Data, original: BitmapFace) -> dict:
    name, description = schematic_text(data)
    box = (212, 22, 482, 102)
    lines: list[Line] = [(text, 219, 71 + LINE_HEIGHT * index, BLACK, False, False)
                         for index, text in enumerate(metrics.wrap(description, 466, original.advance)[:5])]
    fixed = [(data.faces(NAME_ART)[1], name, 261.0, 30.0, BLACK)]
    return {"id": "schematic", "title": "Schematic description (name keeps its current HD font)", "box": box, "columns": 2, "lines": lines,
            "background": window_background(data, [(365, 0, 0)], box), "fixed": fixed, "limit": 466,
            "scope": "Background and name come from the HD pack."}


SPECIMEN = ("ABCDEFGHIJKLM NOPQRSTUVWXYZ", "abcdefghijklm nopqrstuvwxyz minimum handglove",
            "0123456789   1,204 gold   +15%  (24/30)  11.05.1885", "\"Virgil's\" ?! ; : - \u2014 \u2026 \u2019 \u00e9 \u00ef")


def specimen_role() -> dict:
    box = (0, 0, 470, 4 * 17 + 10)
    lines: list[Line] = [(text, 8, 6 + 17 * index, WHITE, False, False) for index, text in enumerate(SPECIMEN)]
    return {"id": "specimen", "title": "Specimen: capitals, small letters, digits, punctuation; below each, 'minimum handglove' enlarged 3x",
            "box": box, "columns": 2, "lines": lines, "background": lambda k: Image.new("RGB", (round(box[2] * k), round(box[3] * k)), (30, 24, 18)),
            "fixed": [], "limit": 462, "zoom": "minimum handglove",
            "scope": "Flat background, no titles."}


def zoomed(face, k: float, text: str) -> Image.Image:
    """The device pixels of a short word, enlarged 3x nearest, so single screen pixels are visible."""
    image = Image.new("RGB", (round(110 * k), round(19 * k)), (30, 24, 18))
    layer = Image.new("L", image.size, 0)
    face.draw(layer, text, 3, 2, k)
    ink(image, layer, WHITE)
    return image.resize((image.width * 3, image.height * 3), Image.NEAREST)


# --- composites --------------------------------------------------------------------------------------------------------

def ink(image: Image.Image, layer: Image.Image, colour: tuple[int, int, int]) -> None:
    image.paste(Image.new("RGB", image.size, colour), (0, 0), layer)


def panel(role: dict, face, k: float) -> Image.Image:
    image = role["background"](k).copy()
    left, top = role["box"][0], role["box"][1]
    for text, x, y, colour, struck, shadow in role["lines"]:
        passes = ([(1, SHADOW)] if shadow else []) + [(0, colour)]
        for offset, tone in passes:
            layer = Image.new("L", image.size, 0)
            face.draw(layer, text, x - left + offset, y - top + offset, k)
            if struck:
                row = round((y - top + LINE_HEIGHT // 2) * k)
                ImageDraw.Draw(layer).rectangle(((x - left) * k, row, (x - left + face.width(text)) * k, row + max(1, round(k)) - 1), fill=255)
            ink(image, layer, tone)
    for fixed_face, text, x, y, colour in role["fixed"]:
        layer = Image.new("L", image.size, 0)
        fixed_face.draw(layer, text, x - left, y - top, k)
        ink(image, layer, colour)
    if "zoom" in role:
        large = zoomed(face, k, role["zoom"])
        both = Image.new("RGB", (max(image.width, large.width), image.height + large.height + 4), (24, 24, 28))
        both.paste(image, (0, 0))
        both.paste(large, (0, image.height + 4))
        return both
    return image


def compose_role(role: dict, variants: list[tuple[str, str, object]], screen: str, table: list[str]) -> Image.Image:
    k = SCREENS[screen]
    label = ImageFont.load_default(18)
    small = ImageFont.load_default(15)
    panels = [(name, note, panel(role, face, k)) for name, note, face in variants]
    cell_w = max(max(p.width for _, _, p in panels), 560) + 20
    cell_h = panels[0][2].height + 56
    columns = role["columns"] if cell_w * role["columns"] <= 2560 else max(1, 2560 // cell_w)
    rows = (len(panels) + columns - 1) // columns
    header = 88
    footer = 24 * (len(table) + 1) + 12
    width = max(cell_w * columns, 1500)
    sheet = Image.new("RGB", (width, header + cell_h * rows + footer), (24, 24, 28))
    draw = ImageDraw.Draw(sheet)
    draw.text((8, 8), f"ARC-UI-4246  {role['title']}  |  screen {screen}, {k} px per original px  |  offline model, not a game capture",
              font=label, fill=(255, 255, 255))
    for row, text in enumerate((
            role["scope"] + " Only the body font changes between panels. Candidates are a model of the draw: the game may differ.",
            "Measured on glyph shapes before screen sampling, scaled to this screen (lower is steadier): feet / x tops = max-min of letter bottoms and small-letter tops;",
            "gap sd = spread of the spacing between h i l m n u; gap vs original = RMS difference of letter spacing from the original's. x-height and width: % of original.")):
        draw.text((8, 34 + 17 * row), text, font=small, fill=(190, 190, 190))
    base = header + cell_h * rows + 6
    for row, text in enumerate(["All candidates: SIL OFL 1.1 (use, bundling and redistribution allowed). The player's data is English (cp1252); no Cyrillic is needed for it.", *table]):
        draw.text((8, base + 24 * row), text, font=small, fill=(220, 220, 220))
    for index, (name, note, picture) in enumerate(panels):
        x, y = (index % columns) * cell_w + 6, header + (index // columns) * cell_h
        draw.text((x, y), name, font=label, fill=(255, 215, 120))
        draw.text((x, y + 24), note.format(k=k), font=small, fill=(200, 200, 200))
        sheet.paste(picture, (x, y + 48))
    return sheet


# --- commands ----------------------------------------------------------------------------------------------------------

def body_corpus(data: Data) -> str:
    npc, replies = dialog_lines(data)
    return " ".join([npc, *replies, *logbook_entries(data), schematic_text(data)[1]])


def vector_faces(data: Data, original: BitmapFace, corpus: str) -> list[tuple[dict, VectorFace]]:
    faces = []
    for item in load_candidates()["candidates"]:
        path = usable_font(item)
        probe = VectorFace(path, item["weight"], 10.0, original.baseline)
        size = metrics.fit_size(original.width(corpus), probe.width(corpus) / 10.0)
        faces.append((item, VectorFace(path, item["weight"], size, original.baseline)))
    return faces


def report(face, letters: str) -> tuple[metrics.Report, dict[str, metrics.Glyph]]:
    glyphs = {ch: found for ch in letters if (found := face.glyph(ch)) is not None}
    return metrics.measure(glyphs, face.advance), glyphs


LETTERS = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"


def results(data: Data) -> tuple[list[dict], list[tuple[str, object]]]:
    original, hd = data.faces(BODY_ART)
    corpus = body_corpus(data)
    base_report, base_glyphs = report(original, LETTERS)
    rows, faces = [], []
    for item, name, face in [(None, "Original", original), (None, "Current HD", hd),
                             *[(item, item["name"], face) for item, face in vector_faces(data, original, corpus)]]:
        found, glyphs = report(face, LETTERS)
        row = {"name": name, **found.__dict__, "x_ratio": found.x_height / base_report.x_height,
               "width_ratio": face.width(corpus) / original.width(corpus),
               "gap_error": metrics.gap_error(glyphs, face.advance, base_glyphs, original.advance, corpus)}
        if item is not None:
            row |= {"id": item["id"], "version": item["version"], "size_units": face.size, **coverage(item)}
        rows.append(row)
        faces.append((name, face))
    return rows, faces


def measure_command(data: Data) -> None:
    rows, _ = results(data)
    print("all values in original pixels (x 2.4 = px at 2560x1440)")
    print(f"{'face':24} {'base rng/sd':>12} {'xtop rng/sd':>12} {'cap rng/sd':>12} {'gap rng/sd':>12} {'x-h':>5} {'width':>6} {'size':>5} {'gap err':>7}")
    for row in rows:
        print(f"{row['name']:24} " + " ".join(f"{row[a]:5.2f}/{row[b]:4.2f}  " for a, b in
              (("baseline_range", "baseline_sd"), ("xtop_range", "xtop_sd"), ("cap_range", "cap_sd"), ("gap_range", "gap_sd")))
              + f"{row['x_ratio']:4.0%} {row['width_ratio']:5.0%} {row.get('size_units', 0):5.1f} {row['gap_error']:7.2f}")
        if "cp1252_missing" in row:
            print(f"{'':24} cp1252 missing: {[hex(c) for c in row['cp1252_missing']] or 'none'}; Russian Cyrillic: {'yes' if row['cyrillic_complete'] else 'no'}")
    for art in (27, 229, 171, 327, 28, 230, 301, 371, 483):
        original, hd = data.faces(art)
        a, base = report(original, LETTERS)
        b, glyphs = report(hd, LETTERS)
        error = metrics.gap_error(glyphs, hd.advance, base, original.advance, body_corpus(data))
        print(f"art {art:3}: baseline range {a.baseline_range:.2f} -> {b.baseline_range:.2f}, x-top range {a.xtop_range:.2f} -> {b.xtop_range:.2f}, "
              f"gap sd {a.gap_sd:.2f} -> {b.gap_sd:.2f}, HD gap error rms {error:.2f}")


def local_out(path: str) -> Path:
    out = Path(path).resolve()
    if not any(folder.name == "local" and (folder.parent / ".git").exists() for folder in (out, *out.parents)):
        raise PilotError("--out must lie under a checkout's ignored `local/` folder: the composites hold game art and texts and stay out of git")
    out.mkdir(parents=True, exist_ok=True)
    return out


def compose_command(data: Data, out: Path, map_capture: Path | None) -> None:
    rows, faces = results(data)
    recommended = RECOMMENDED
    order = [0, 1] + sorted(range(2, len(rows)), key=lambda i: rows[i]["id"] != recommended)
    original = faces[0][1]
    roles = [dialog_role(data, original, map_capture), logbook_role(data, original), schematic_role(data, original), specimen_role()]
    table = []
    for place, index in enumerate(order[2:]):
        row = rows[index]
        item = next(item for item in load_candidates()["candidates"] if item["id"] == row["id"])
        missing = len(row["cp1252_missing"])
        reserved = ", ".join(item["reserved_names"]) or "none"
        table.append(f"{'ABCDE'[place]}. {item['name']}, v{item['version']}: Russian Cyrillic {'yes' if row['cyrillic_complete'] else 'NO'}; "
                     f"cp1252 characters missing: {missing}{' (soft hyphen)' if row['cp1252_missing'] == [0xAD] else ''}; "
                     f"Reserved Font Name: {reserved}")
    for role in roles:
        for screen in SCREENS:
            k = SCREENS[screen]
            variants = []
            for place, index in enumerate(order):
                row, (name, face) = rows[index], faces[index]
                note = (f"jitter: feet {row['baseline_range'] * k:.1f}, x tops {row['xtop_range'] * k:.1f}; gap sd {row['gap_sd'] * k:.2f}, "
                        f"gap vs original {row['gap_error'] * k:.1f}; x-height {row['x_ratio']:.0%}, width {row['width_ratio']:.0%}")
                over = sum(face.width(text) + x - role['lines'][0][1] > role["limit"] + 0.5 for text, x, *_ in role["lines"])
                if "id" in row and over:
                    note += f", {over} line(s) too long"
                if index == 0:
                    name = "Original body font"
                elif index == 1:
                    name = "Current HD body font"
                letter = "" if index < 2 else f"{'ABCDE'[place - 2]}. "
                suffix = "  (recommended)" if row.get("id") == recommended else ""
                variants.append((letter + name + suffix, note, face))
            target = out / f"ARC-UI-4246-{role['id']}-{screen}.png"
            compose_role(role, variants, screen, table).save(target)
            print(target)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("command", choices=("fetch", "measure", "compose", "interface-measure", "interface-compose"))
    parser.add_argument("--game-dir", default=os.environ.get("ARCANUM_GAME_DIR") or "/Applications/Arcanum")
    parser.add_argument("--pack", default=str(PACK), help="installed HD pack (read only)")
    parser.add_argument("--out", help="folder for the composites (compose)")
    parser.add_argument("--art", type=int, action="append", help="only these fonts (interface-measure, interface-compose)")
    parser.add_argument("--kit", help="the baked Steamwoven kit folder with x2-3 and x1-2 (interface-compose, read only)")
    parser.add_argument("--map-capture", help="a viewer screenshot whose lower left corner stands in for the map behind the dialog")
    args = parser.parse_args(argv)
    try:
        if args.command == "fetch":
            fetch()
            return 0
        composing = args.command in ("compose", "interface-compose")
        if composing and not args.out:
            raise PilotError(f"{args.command} needs --out")
        if args.command == "interface-compose" and not args.kit:
            raise PilotError("interface-compose needs --kit")
        out = local_out(args.out) if composing else None
        data = Data(Path(args.game_dir), Path(args.pack))
        if args.command.startswith("interface-"):
            import interface_roles
            interface_roles.run(data, out, Path(args.kit) if args.kit else None, args.art)
        elif args.command == "measure":
            measure_command(data)
        else:
            compose_command(data, out, Path(args.map_capture) if args.map_capture else None)
    except (PilotError, artfont.FontError, OSError) as error:
        print(f"font_pilot: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
