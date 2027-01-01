"""Puts the screens of the launcher together from the parts of the kit, at the places the launcher of today gives them.

    python launcher.py compose LAYOUT.json THEME PARTS OUT.png [--picture] [--sample PICTURE]
    python launcher.py measure PARTS LAYOUT.json...
    python launcher.py states PARTS OUT.png
    python launcher.py read DUMP.json LAYOUT.json

A layout (launcher/*.json) says what stands where, in units of a screen 1080 high: rows, texts, the panel, the prompts. It names no part and no
colour. "read" makes one from a dump of the launcher's own controls, which a local change of its self-test wrote; nothing of that is in the
repository. Places, sizes and words are those of the launcher; only the height a text needs is counted anew, because the font is another.
"""
import argparse
import json
import math
import multiprocessing
import pathlib
import re

import numpy as np
from PIL import Image, ImageDraw

import compose
from compose import HERE, KIT, Canvas, Kit, read_style, rgb
from measure import luminance, ratio

PITCH = 1.36
# The height of a row before its text asks for more, and the room above and below the text (LauncherRow).
LOW = {"line": 76, "play": 120, "choice": 72, "step": 60, "answer": 88, "tab": 64, "leave": 56}
INKS = {"f2f2f2ff": "text", "111111ff": "focus", "c4c4c4ff": "dim"}
SAMPLES = ("LauncherFontSample", "LauncherStripSample")


# ---- From the controls of the launcher to a layout -------------------------------------------------------------------------------

def read(dump):
    width, height, text = dump["width"], dump["height"], dump["text"]
    scale = min(width / 1728, height / 1080)
    layout = {"size": [width, height], "text": text, "elements": [], "prompts": [], "box": None}
    elements, rows, signs, part, shade = layout["elements"], {}, {}, None, None

    def units(box):
        return [round(side / scale, 1) for side in box]

    for row in dump["rows"]:
        name, kind, box = row["name"], row["type"], row["box"]
        if name in ("View", "Question") and kind in ("LauncherView", "LauncherQuestionBox"):
            part = name
            if name == "Question":
                shade = layout["box"] = {"elements": [], "shade": None}
                elements, rows = shade["elements"], {}
            continue
        if name == "Leave":
            part = "View"
        if part is None:
            continue
        if box[:2] == [0, 0] and kind not in ("ColorRect", "CenterContainer"):
            part = None  # the windows of the system's own dialogs begin here
            continue
        if min(box[2:]) <= 0 and kind != "Label":
            continue
        clip = units(row["clip"]) if row.get("clip") else None
        column = None if clip is None else "list" if clip[0] < width / scale / 3 else "details"
        if kind == "ColorRect" and part == "Question" and shade["shade"] is None:
            shade["shade"] = units(box)
        elif kind == "ScrollContainer":
            layout["clip " + ("list" if units(box)[0] < width / scale / 3 else "details")] = units(box)
        elif kind == "VScrollBar":
            elements.append({"kind": "scroll", "box": units(box), "part": [row["value"] / row["max"], row["page"] / row["max"]], "of": column})
        elif kind == "PanelContainer" and name == "DetailsPanel" or kind == "PanelContainer" and part == "Question":
            elements.append({"kind": "panel", "box": units(box)})
        elif kind == "LauncherRow":
            rows[name] = {"kind": row["kind"].lower(), "box": units(box), "of": column, "texts": []}
            rows[name].update({key: True for key in ("marked", "off", "focus", "problem") if row[key]})
            elements.append(rows[name])
        elif name == "Dot" and row["in"] in rows:
            rows[row["in"]]["mark"] = units(box)
        elif kind in SAMPLES:
            elements.append({"kind": "sample", "box": units(box)})
        elif kind == "ProgressBar":
            elements.append({"kind": "progress", "box": units(box), "of": column, "part": row["value"]})
        elif kind == "ColorRect" and column == "details":
            elements.append({"kind": "rule", "box": units(box), "of": column})
        elif kind == "PanelContainer":
            signs["last"] = units(box)
        elif name == "Prompts":
            part = "Prompts"
        elif kind == "Label" and row["text"].strip():
            label = {"text": row["text"], "box": units(box), "size": row["size"] / scale, "ink": INKS.get(row["ink"], "off" if row["ink"].startswith(("8", "9", "a")) else "red"), "align": row["align"].lower()}
            label.update({key: True for key in ("heavy", "wrap") if row[key]})
            if row["valign"] == "Top":
                label["top"] = True
            if name in ("Name", "Value", "After") and row.get("in") in rows:
                rows[row["in"]]["texts"].append(label | {"is": name.lower()})
            elif part == "Prompts":
                if row["heavy"]:
                    if not layout["prompts"] or layout["prompts"][-1]["text"]:
                        layout["prompts"].append({"signs": [], "text": ""})
                    layout["prompts"][-1]["signs"].append(row["text"])
                else:
                    layout["prompts"][-1]["text"] = row["text"]
            elif name.startswith("Stage"):
                elements.append({"kind": "stage", "box": signs["last"], "texts": [label], **({"marked": True} if row["heavy"] else {})})
            elif name.startswith("@") and row["heavy"]:
                elements.append({"kind": "side", "box": signs["last"], "text": row["text"]})
            else:
                elements.append({"kind": "text", "of": column, "is": {"BuildInfo": "build", "Title": "title"}.get(name, name.lower()), **label})
        if name == "Leave" and part == "Prompts":
            part = "View"
    shown = {sign for prompt in layout["prompts"] for sign in prompt["signs"]}
    layout["elements"] = [e for e in layout["elements"] if e["kind"] != "side" or e["text"] in shown]
    return layout


def told(layout):
    """The layout as text, one element to a line."""
    def line(value):
        return json.dumps(value, ensure_ascii=False)

    def many(rows, by):
        return "[" + ",".join("\n" + by + line(row) for row in rows) + "]"

    parts = [f' "{key}": ' + (many(value, "  ") if key in ("elements", "prompts") else
             '{"shade": ' + line(value["shade"]) + ', "elements": ' + many(value["elements"], "  ") + "}" if key == "box" and value else line(value)) for key, value in layout.items()]
    return "{\n" + ",\n".join(parts) + "\n}\n"


# ---- Drawing ---------------------------------------------------------------------------------------------------------------------

class Launcher(Canvas):
    def __init__(self, size, parts, style, theme):
        super().__init__(size, parts, style, theme)
        self.folder, self.scale, self.x0, self.y0 = parts, min(size[0] / 1728, size[1] / 1080), 0, 0
        self.kits = {1: Kit(parts, theme["name"], self.scale)}
        self.kit, self.found, self.lettering = self.kits[1], [], None
        self.width, self.height = size[0] / self.scale, size[1] / self.scale

    def larger(self, factor, draw):
        """Draws parts that grow with the text: everything of them, their ends too, by this factor."""
        factor = round(factor, 4)
        kept = self.kit, self.scale
        if factor not in self.kits:
            self.kits[factor] = Kit(self.folder, self.theme["name"], self.scale * factor)
        (self.kit, self.scale) = (self.kits[factor], self.scale * factor)
        try:
            draw(lambda box: tuple(side / factor for side in box))
        finally:
            self.kit, self.scale = kept

    # Letters are set at four times the size and brought down, so they stand at parts of a pixel as the engine sets them; set at the size
    # itself their gaps are rounded and words run together.
    def measure(self, text, size, heavy):
        return self.face(4 * self.pixels(size), heavy).getlength(text, features=["lnum"]) / 4 / self.scale

    def pixels(self, size):
        return max(1, math.ceil(size * self.scale / compose.LETTERS - .01))

    def text(self, text, x, y, size, heavy, ink):
        pixels = self.pixels(size)
        font, left = self.face(4 * pixels, heavy), x * self.scale
        base = round(y * self.scale + compose.TALL * pixels)
        across, down = math.floor(left) - 4, base - 2 * pixels
        wide = math.ceil(font.getlength(text, features=["lnum"]) / 4) + 12
        mask = Image.new("L", (4 * wide, 12 * pixels))
        ImageDraw.Draw(mask).text((4 * (left - across), 8 * pixels), text, font=font, fill=255, anchor="ls", features=["lnum"])
        mask = mask.resize((wide, 3 * pixels), Image.Resampling.LANCZOS)
        halo = self.theme.get("cut")
        if halo and self.cutting and ink == self.ink("focus"):
            light = Image.new("RGBA", mask.size, rgb(halo) + (0,))
            light.putalpha(mask.point(lambda a: a * 120 // 255))
            self.paste(light, (across, down + max(1, round(self.scale))))
        letters = Image.new("RGBA", mask.size, ink + (0,))
        letters.putalpha(mask)
        self.paste(letters, (across, down))

    def ink_of(self, name):
        return rgb(self.theme["colours"].get("#ffa59c", "#ffa59c")) if name == "red" else self.ink(name)

    def wrapped(self, label, width):
        """The lines of a text. A path may be parted behind its strokes, where the launcher puts a mark for it."""
        text, heavy = label["text"].replace("⁠", ""), label.get("heavy", False)
        if not label.get("wrap"):
            return [text.replace("​", "")]
        lines = []
        for paragraph in text.split("\n"):
            line = ""
            for piece in re.findall(r"[^ ​]+[ ​]*|[ ​]+", paragraph):
                # A word longer than its whole place is parted where the place ends, as the launcher does it.
                while len(piece) > 1 and self.measure(piece.strip(" ​"), label["size"], heavy) > width:
                    fits = next(n for n in range(len(piece) - 1, 0, -1) if n == 1 or self.measure(piece[:n], label["size"], heavy) <= width)
                    if line.strip():
                        lines.append(line.rstrip())
                        line = ""
                    lines.append(piece[:fits])
                    piece = piece[fits:]
                longer = line + piece.replace("​", "")
                if line.strip() and self.measure(longer.rstrip(), label["size"], heavy) > width:
                    lines.append(line.rstrip())
                    longer = piece.replace("​", "")
                line = longer
            lines.append(line.rstrip())
        return lines

    def say(self, label, box, lines=None, ink=None, clip=None, asked=None):
        """A text in its box, and what it is laid on, measured before it is drawn."""
        size, heavy = label["size"], label.get("heavy", False)
        lines = lines or self.wrapped(label, box[2] + .5)
        ink = ink or label["ink"]
        x, y, w, h = box
        pitch = size * PITCH
        if label.get("capitals"):
            # The letters on a sign: the middle of a capital in the middle of the sign.
            pixels = self.pixels(size)
            high = -self.face(4 * pixels, heavy).getbbox("H", anchor="ls")[1] / 4
            at = (round((y + h / 2) * self.scale + high / 2) - compose.TALL * pixels) / self.scale
        else:
            at = y + (pitch - size) / 2 if label.get("top") else y + h / 2 - ((len(lines) - 1) * pitch + size) / 2
        self.cutting = ink == "focus"
        before, name = self.image, label.get("name", ink)
        if clip:
            self.image = before.copy()
        for line in lines:
            wide = self.measure(line, size, heavy)
            start = x + {"left": 0, "center": (w - wide) / 2, "right": w - wide}[label["align"]]
            under = self.on((start, at, wide, size))
            if line.strip() and not (clip and (at < clip[1] or at + size > clip[1] + clip[3])):
                ground = np.asarray(before.crop(under))
                contrast = np.percentile(ratio(luminance(self.ink_of(ink)), luminance(ground)), 1)
                self.found.append({"text": line, "is": name, "size": size * self.scale, "units": size, "contrast": float(contrast), "asked": asked or (3 if ink in ("off", "focus.off") else 4.5),
                                   "over": wide - w, "box": under})
            self.text(line, start, at, size, heavy, self.ink_of(ink))
            at += pitch
        self.keep(before, clip)

    def keep(self, before, clip):
        """Only what lies in the box of a list stays."""
        if clip:
            drawn, self.image = self.image, before
            box = self.on(clip)
            self.image.paste(drawn.crop(box), box[:2])

    def needed(self, element):
        """How high a row or a text is with its own font."""
        if element["kind"] == "text":
            return len(self.wrapped(element, element["box"][2] + .5)) * element["size"] * PITCH
        most = 0
        right = next((t for t in element["texts"] if t["is"] == "value" and not t.get("wrap")), None)
        for label in element["texts"]:
            if label["is"] == "name" and right:
                edge = right["box"][0] + right["box"][2] - self.measure(right["text"], right["size"], right.get("heavy", False)) - 14
                label["box"][2] = max(label["box"][2], round(edge - label["box"][0], 1))
            most = max(most, len(self.wrapped(label, label["box"][2] + .5)) * label["size"] * PITCH)
        return max(LOW[element["kind"]], most + (8 if element["kind"] == "leave" else 20))

    def settle(self, elements):
        """Lays each column anew: a text that needs fewer lines than today gives its room to what stands below."""
        for element in elements:
            for label in element.get("texts", []):
                if element.get("focus"):
                    label["heavy"] = True  # the second sign of the focus beside the frame
        for column in ("list", "details"):
            stack = [e for e in elements if e.get("of") == column and e["kind"] != "scroll"]
            shift, groups = 0, {}
            for element in stack:
                groups.setdefault(round(element["box"][1]), []).append(element)
            for top in sorted(groups):
                group = groups[top]
                had = max(e["box"][3] for e in group)
                high = max(e["box"][3] if e["kind"] in ("rule", "progress") else self.needed(e) for e in group)
                for e in group:
                    for box in [e["box"]] + [t["box"] for t in e.get("texts", [])] + ([e["mark"]] if "mark" in e else []):
                        box[1] += shift
                    grown = high - e["box"][3]
                    for t in e.get("texts", []):
                        t["box"][3] += grown
                    if "mark" in e:
                        e["mark"][1] += grown / 2
                    e["box"][3] = high
                shift += high - had

    def row(self, element, clip):
        kind, (x, y, w, h) = element["kind"], element["box"]
        focus, off, marked = (element.get(key, False) for key in ("focus", "off", "marked"))
        before = self.image
        if clip:
            self.image = before.copy()
        if kind in ("line", "answer"):
            over_picture = element.get("free")
            state = ".focus.grey" if focus and off else ".focus" if focus else ".marked" if marked and not off else ".grey" if off else ""
            self.dress("row" + (".free" if over_picture and state in ("", ".grey") else "") + state, element["box"])
        elif kind == "tab":
            if focus:
                self.dress("row.focus", element["box"])
            elif marked:
                self.dress("tab.marked", element["box"])
        elif kind == "step":
            if marked:
                self.dress("step.marked", element["box"])
        else:
            state = ".focus.grey" if focus and off else ".focus" if focus else ".grey" if off else ""
            self.dress(kind + state, element["box"]) or self.dress(kind, element["box"])
        if element.get("hover"):
            self.dress(("row.free" if element.get("free") else kind) + ".hover", element["box"]) or self.dress("hover", element["box"])
        if "mark" in element:
            self.dress("mark.on" if marked else "mark", element["mark"])
        self.keep(before, clip)
        for label in element["texts"]:
            ink = label["ink"]
            if focus:
                ink = "focus.off" if off else "focus"
            elif ink == "off" or off:
                ink = "off"
            elif kind == "play":
                ink = "title"
            elif marked and kind in ("tab", "choice", "step") and label["is"] == "name":
                ink = "marked"
            self.say({**label, "name": kind + " " + label["is"]}, label["box"], ink=ink, clip=clip)

    def progress(self, element):
        """Ten lamps in their holder, as the way to the next level in the game; without a known end three of them wander."""
        x, y, w, h = element["box"]
        factor = h / 24

        def draw(to):
            left, top, wide, high = to((x, y, w, h))
            self.dress("strip", (left, top, wide, high))
            room = (wide - 2 * 16.5 - 9 * 2) / 10
            for at in range(10):
                box = (left + 16.5 + at * (room + 2), top + 6, room, 12)
                self.dress("strip.lamp.off", box)
                part = min(1, max(0, element["part"] * 10 - at)) if element["part"] is not None else float(at in element["lit"])
                if part > 0:
                    self.partly("strip.lamp", box, part)
        self.larger(factor, draw)

    def name(self, element, elements):
        """The own lettering at the right of the pages; it gives way when the pages need the room."""
        size = self.kit.rows["title"]["size"]
        x, y, w, h = element["box"]
        taken = max(e["box"][0] + e["box"][2] for e in elements if e["kind"] in ("tab", "side"))
        room = x + w - taken - 36
        factor = min(1, room / size[0])
        self.larger(factor, lambda to: self.dress("title", to((x + w - size[0] * factor, y + (h - size[1] * factor) / 2, size[0] * factor, size[1] * factor))))
        self.lettering = factor

    def prompt_row(self, layout):
        """The prompts from the right edge; pill, sign and letter grow with the text."""
        text, edge = layout["text"], next(e for e in layout["elements"] if e["kind"] == "text" and e["is"] == "build")["box"]
        strip = (edge[1], edge[3])
        size, factor, left = 26 * text, min(1.08 * text, (strip[1] - 8) / 48), self.width - edge[0]
        middle = strip[0] + strip[1] / 2
        for prompt in reversed(layout["prompts"]):
            wide = [(self.sign_width(sign)) * factor for sign in prompt["signs"]]
            word = self.measure(prompt["text"], size, False)
            full = 4 * factor + sum(wide) + 4 * factor * (len(wide) - 1) + 9 * factor + word + 18 * factor
            left -= full
            self.larger(factor, lambda to: self.dress("prompt", to((left, middle - 24 * factor, full, 48 * factor))))
            x = left + 4 * factor
            for sign, room in zip(prompt["signs"], wide):
                self.button(sign, x, middle, room, factor)
                x += room + 4 * factor
            self.say({"text": prompt["text"], "size": size, "align": "left", "ink": "text", "name": "prompt"}, (x + 5 * factor, middle - 24 * factor, word, 48 * factor))
            left -= 12 * factor
        return left

    def button(self, sign, x, middle, room, factor):
        box = (x, middle - 20 * factor, room, 40 * factor)
        self.larger(factor, lambda to: self.dress("sign", to(box)))
        # The middle of the disc as it lies on the pixels: the part is 48 high and reaches 3 over its place.
        top = round(box[1] * self.scale) - round(3 * self.scale * factor)
        box = (x, (top + round(48 * self.scale * factor) / 2) / self.scale - 20 * factor, room, 40 * factor)
        self.say({"text": sign, "size": 22 * factor, "heavy": True, "align": "center", "ink": "sign", "capitals": True, "name": "sign of a button"}, box)

    def draw(self, layout, picture=False, sample=None):
        for group in [layout["elements"]] + ([layout["box"]["elements"]] if layout["box"] else []):
            self.settle(group)
        self.image.paste(Image.new("RGB", self.size))
        for part in self.look("page"):
            self.part(part, None, pixels=(0, 0) + self.size)
        elements = layout["elements"]
        build = next(e for e in elements if e["kind"] == "text" and e["is"] == "build")
        if picture:
            # It reaches from the edge of the window to the frame of the details, whatever the shape of the window.
            size = self.kit.rows["picture"]["size"]
            factor = (next(e for e in elements if e["kind"] == "panel")["box"][0] + 1) / size[0]
            self.larger(factor, lambda to: self.dress("picture", to((0, build["box"][1] + 1 - size[1] * factor, size[0] * factor, size[1] * factor))))
            for e in elements:
                if e.get("of") == "list" and e["kind"] == "line":
                    e["free"] = True
        self.group(layout, elements, sample)
        left = self.prompt_row(layout) if layout["prompts"] else None
        label = {**build, "name": "build", "size": build["size"]}
        room = (left or build["box"][0] + build["box"][2]) - build["box"][0] - 16
        self.say(label, (build["box"][0], build["box"][1], room, build["box"][3]))
        if layout["box"]:
            shade = self.on(layout["box"]["shade"])
            self.image.alpha_composite(Image.new("RGBA", (shade[2] - shade[0], shade[3] - shade[1]), (0, 0, 0, 186)), shade[:2])
            found, self.found = self.found, []
            self.group(layout, layout["box"]["elements"], None)
            self.found += found
        return self.image.convert("RGB")

    def group(self, layout, elements, sample):
        clips = {column: layout.get("clip " + column) for column in ("list", "details")}
        order = {"panel": 0, "rule": 1}
        tabs = [e for e in elements if e["kind"] == "tab"]
        for one, other in zip(tabs, tabs[1:]):
            if not any(e.get("marked") or e.get("focus") for e in (one, other)):
                x = (one["box"][0] + one["box"][2] + other["box"][0]) / 2
                self.dress("divider", (x - 4.5, one["box"][1] + 12, 9, one["box"][3] - 24))
        for element in sorted(elements, key=lambda e: (order.get(e["kind"], 2), e.get("focus", False))):
            kind, box = element["kind"], element["box"]
            clip = clips.get(element.get("of")) if element.get("of") else None
            if kind == "panel":
                self.dress("panel" if elements is layout["elements"] else "question box", box)
            elif kind == "rule":
                self.dress("rule", (box[0], box[1] - 2, box[2], 6))
            elif kind == "scroll":
                self.dress("scroll", box)
                at, long = element["part"]
                self.dress("scroll.thumb", (box[0], box[1] + at * box[3], box[2], long * box[3]))
            elif kind == "progress":
                self.progress(element)
            elif kind == "sample":
                x, y, w, h = box
                if sample:
                    left, top, right, bottom = self.on((x, y, w, h))
                    self.image.paste(Image.open(sample).convert("RGB").resize((right - left, bottom - top)), (left, top))
                self.dress("sample", (x - 2, y - 2, w + 4, h + 4))
            elif kind == "stage":
                self.dress("stage" + (".marked" if element.get("marked") else ""), box)
                for label in element["texts"]:
                    self.say({**label, "name": "stage"}, label["box"], ink="marked" if element.get("marked") and label["ink"] == "text" else label["ink"])
            elif kind == "side":
                factor = box[3] / 40
                wide = self.sign_width(element["text"]) * factor * .96
                self.button(element["text"], box[0] + (box[2] - wide) / 2, box[1] + box[3] / 2, wide, factor * .96)
            elif kind == "text":
                if element["is"] == "build":
                    continue
                if element["is"] == "title" and element["text"] == "Arcanum Steamwoven":
                    self.name(element, elements)
                    continue
                title = {"heading": "title", "detailstitle": "title", "question": "title", "title": "heading"}.get(element["is"])
                self.say({**element, "name": element["is"]}, box, ink=title or element["ink"], clip=clip)
            else:
                self.row(element, clip)


def launcher_style():
    """The style of the kit with that of the launcher, which joins it when the launcher is drawn with the kit."""
    style, own = read_style(KIT / "style"), json.loads((HERE / "launcher-style.json").read_text())
    twice = set(own["parts"]) & set(style["parts"])
    if twice:
        raise ValueError(f"launcher-style.json names {sorted(twice)} again")
    return {**style, "parts": {**style["parts"], **own["parts"]}, "layers": style["layers"] | set(own["layers"])}


def put(file, theme, parts, picture=False, sample=None):
    layout = json.loads(pathlib.Path(file).read_text())
    colours = json.loads((KIT / "themes" / theme / "theme.json").read_text())
    canvas = Launcher(tuple(layout["size"]), parts, launcher_style(), colours)
    return canvas, canvas.draw(layout, picture, sample), layout


# ---- The numbers of rules.md -----------------------------------------------------------------------------------------------------

FIRST = ("ready", "play", "new-build", "first-run")


def one_measured(job):
    """The texts and targets of one layout in one theme, with the picture or without."""
    file, parts, theme, picture = job
    canvas, _, layout = put(file, theme, parts, picture)
    found = [{**one, "key": theme + (" picture" if picture else ""), "file": pathlib.Path(file).stem, "scale": layout["text"], "high": layout["size"][1]} for one in canvas.found]
    rows = [e for e in layout["elements"] + (layout["box"]["elements"] if layout["box"] else []) if e["kind"] in LOW and e["kind"] != "step"]
    return found, [(e["kind"], min(e["box"][2:])) for e in rows], (layout["text"], layout["size"][1], canvas.lettering)


def measured(parts, files):
    """Every text of every layout in both themes: the contrast 99 of 100 pixels under it reach, its height and whether it fits; the targets; the size of the name."""
    jobs = [(file, parts, theme, picture) for file in files for theme in ("wood", "glass") for picture in (False, True) if not picture or pathlib.Path(file).name.startswith(FIRST)]
    with multiprocessing.Pool(6) as pool:
        done = pool.map(one_measured, jobs, chunksize=2)
    texts = [one for found, _, _ in done for one in found]
    wrong = 0
    for one in texts:
        for what, bad in (("contrast", one["contrast"] < one["asked"]), ("size", one["units"] < 22 or one["size"] < 9), ("cut", one["over"] > 1)):
            if bad:
                wrong += 1
                print("LOW", what, one["file"], one["key"], one["is"], repr(one["text"][:40]), f"{one['contrast']:.2f}, {one['units']:.1f} units, {one['size']:.1f} px, over {one['over']:.1f}")
    return texts, [row for _, rows, _ in done for row in rows], [name for _, _, name in done if name[2]], wrong


def table(texts, targets, names):
    columns = [(theme, text) for theme in ("wood", "wood picture", "glass", "glass picture") for text in (1, 1.25, 1.5)]
    print("| Text | Asked | " + " | ".join(f"{theme} {round(text * 100)}" for theme, text in columns) + " |\n| --- |" + " ---: |" * (1 + len(columns)))
    for name, asked in sorted({(one["is"], one["asked"]) for one in texts}):
        row = [[one["contrast"] for one in texts if (one["is"], one["asked"], one["key"], one["scale"]) == (name, asked, *column)] for column in columns]
        print(f"| {name} | {asked} | " + " | ".join(f"{min(values):.1f}" if values else "" for values in row) + " |")
    for high, scale in sorted({(one["high"], one["scale"]) for one in texts}):
        smallest = min((one for one in texts if (one["high"], one["scale"]) == (high, scale)), key=lambda one: one["size"])
        print(f"smallest text at a height of {high}, text {round(scale * 100)} %: {smallest['size']:.1f} px, {smallest['units']:.1f} units ({smallest['is']})")
    print("smallest side of a target, units:", {kind: round(min(side for k, side in targets if k == kind), 1) for kind in sorted({k for k, _ in targets})})
    print("size of the name:", {f"{high}, {round(text * 100)} %": round(min(f for t, h, f in names if (t, h) == (text, high)), 2) for text, high, _ in sorted(names)})


# ---- All states on one sheet -----------------------------------------------------------------------------------------------------

def states(parts):
    """Every kind of row in every state, both themes side by side."""
    style, sheets = launcher_style(), []
    for theme in ("wood", "glass"):
        colours = json.loads((KIT / "themes" / theme / "theme.json").read_text())
        canvas = Launcher((1920, 1080), parts, style, colours)
        canvas.part("page", None, pixels=(0, 0, 1920, 1080))
        canvas.dress("panel", (980, 120, 900, 760))

        def label(text, box, size=30, ink="text", align="left", **more):
            return {"text": text, "box": box, "size": size, "ink": ink, "align": align, "is": "name", **more}

        def row(kind, x, y, w, h, name, value="", **state):
            texts = [label(name, [x + (58 if "mark" in state else 22), y, w * .55, h], 44 if kind == "play" else 30, "red" if state.get("problem") and not value else "text", "center" if kind in ("tab", "answer", "leave") else "left",
                           heavy=kind == "play" or state.get("focus", False) or state.get("marked", False) and kind != "line")]
            if kind in ("tab", "answer", "leave"):
                texts[0]["box"] = [x, y, w, h]
            if value:
                texts.append({**label(value, [x + w * .45, y, w * .55 - 22, h], 30, "red" if state.get("problem") else "dim", "right", heavy=state.get("focus", False)), "is": "value"})
            canvas.row({"kind": kind, "box": [x, y, w, h], "texts": texts, **{k: v for k, v in state.items() if k != "problem"}}, None)

        for at, (name, state) in enumerate((("usual", {}), ("chosen", {"marked": True}), ("focus", {"focus": True}), ("mouse", {"hover": True}))):
            row("tab", 40 + at * 226, 24, 210, 64, name, **state)
        canvas.dress("title", (1888 - canvas.kit.rows["title"]["size"][0], 23, *canvas.kit.rows["title"]["size"]))
        row("play", 40, 120, 430, 120, "Play", focus=True)
        row("play", 496, 120, 430, 120, "Play")
        lines = (("Line, usual", "value  ›", {}), ("Line, focus", "‹  value  ›", {"focus": True}), ("Line whose values are open", "value", {"marked": True}), ("Under the mouse", "value  ›", {"hover": True}),
                 ("Needs HD On", "Needs HD On", {"off": True}), ("Something is wrong", "not found", {"problem": True}))
        for at, (name, value, state) in enumerate(lines):
            row("line", 40, 262 + at * 92, 886, 76, name, value, **state)
        for at, (name, value, state) in enumerate((("Step that is done", "done", {}), ("Step of now", "now", {"marked": True}), ("Step to come", "", {"off": True}))):
            row("step", 40, 822 + at * 64, 430, 60, name, value, **state)
        canvas.dress("scroll", (500, 826, 18, 190))
        canvas.dress("scroll.thumb", (500, 826, 18, 90))
        row("leave", 560, 826, 200, 56, "To Play")
        row("leave", 560, 896, 200, 56, "To Play", hover=True)
        for at, (name, state) in enumerate((("Choice, usual", {}), ("Choice that is taken", {"marked": True}), ("Choice in focus", {"focus": True}), ("Taken and in focus", {"focus": True, "marked": True}), ("Under the mouse", {"hover": True}), ("Cannot be used", {"off": True}))):
            row("choice", 1020, 160 + at * 84, 820, 72, name, mark=[1042, 184 + at * 84, 24, 24], **state)
        canvas.progress({"box": [1020, 684, 820, 36], "part": .36})
        canvas.say({"text": "Progress, 36 %", "size": 28, "align": "left", "ink": "text"}, (1020, 728, 500, 40))
        canvas.dress("rule", (1020, 778, 820, 6))
        for at, (name, marked) in enumerate((("Stage", False), ("Stage of now", True), ("Stage", False))):
            box = (1020 + at * 220, 800, 206, 46)
            canvas.dress("stage" + (".marked" if marked else ""), box)
            canvas.say({"text": name, "size": 26, "align": "center", "ink": "marked" if marked else "dim", "heavy": marked}, box)
        row("answer", 980, 890, 436, 88, "Go on", focus=True)
        row("answer", 1444, 890, 436, 88, "Stop")
        canvas.prompt_row({"text": 1, "elements": [{"kind": "text", "is": "build", "box": [32, 1000, 900, 74]}], "prompts": [{"signs": ["A"], "text": "Play"}, {"signs": ["Esc"], "text": "Back"}, {"signs": ["LB", "RB"], "text": "Pages"}]})
        sheets.append(canvas.image.convert("RGB"))

        # The rarer ones, and the rows of the first page over its picture.
        canvas = Launcher((1920, 1080), parts, style, colours)
        canvas.part("page", None, pixels=(0, 0, 1920, 1080))
        size = canvas.kit.rows["picture"]["size"]
        canvas.larger(975 / size[0], lambda to: canvas.dress("picture", to((0, 1007 - size[1] * 975 / size[0], 975, size[1] * 975 / size[0]))))
        canvas.dress("panel", (974, 102, 914, 900))
        for at, (name, state) in enumerate((("off", {"off": True}), ("chosen, off", {"off": True, "marked": True}))):
            row("tab", 32 + at * 226, 24, 210, 64, name, **state)
        row("play", 32, 120, 914, 120, "Play under the mouse", hover=True)
        over = (("Over the picture, usual", "value  ›", {}), ("Over the picture, under the mouse", "value  ›", {"hover": True}), ("Over the picture, refused", "Needs HD On", {"off": True}), ("Over the picture, wrong", "not found", {"problem": True}), ("Over the picture, refused and in focus", "Needs HD On", {"off": True, "focus": True}))
        for at, (name, value, state) in enumerate(over):
            row("line", 32, 262 + at * 92, 914, 76, name, value, free=True, **state)
        row("choice", 1014, 150, 834, 72, "Refused and in focus", mark=[1036, 174, 24, 24], off=True, focus=True)
        row("choice", 1014, 236, 834, 72, "Refused and taken", mark=[1036, 260, 24, 24], off=True, marked=True)
        row("choice", 1014, 322, 834, 72, "A press in focus", focus=True)
        row("answer", 1014, 408, 410, 88, "Answer")
        row("answer", 1438, 408, 410, 88, "under the mouse", hover=True)
        for at, lit in enumerate(((0, 1, 2), (4, 5, 6))):
            canvas.progress({"box": [1014, 530 + at * 52, 834, 36], "part": None, "lit": lit})
        canvas.say({"text": "No end is known: three lamps go from left to right", "size": 28, "align": "left", "ink": "text"}, (1014, 634, 834, 40))
        for at, (name, marked) in enumerate((("Stage", False), ("Now and wrong", True))):
            box = (1014 + at * 224, 700, 210, 46)
            canvas.dress("stage" + (".marked" if marked else ""), box)
            canvas.say({"text": name, "size": 26, "align": "center", "ink": "red" if marked else "dim", "heavy": marked}, box)
        canvas.say({"text": "What went wrong is said in red.", "size": 30, "align": "left", "ink": "red"}, (1014, 764, 834, 44))
        sheets.append(canvas.image.convert("RGB"))
    return sheets


def main():
    say = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    what = say.add_subparsers(dest="what", required=True)
    one = what.add_parser("compose")
    for name in ("layout", "theme", "parts", "out"):
        one.add_argument(name)
    one.add_argument("--picture", action="store_true")
    one.add_argument("--sample")
    one = what.add_parser("measure")
    one.add_argument("parts")
    one.add_argument("layouts", nargs="+")
    one = what.add_parser("states")
    one.add_argument("parts")
    one.add_argument("out")
    one = what.add_parser("read")
    one.add_argument("dump")
    one.add_argument("layout")
    args = say.parse_args()
    if args.what == "compose":
        put(args.layout, args.theme, args.parts, args.picture, args.sample)[1].save(args.out)
    elif args.what == "states":
        sheets = states(args.parts)
        whole = Image.new("RGB", (3860, 2180), "#101010")
        for at, sheet in enumerate(sheets):
            whole.paste(sheet, (at % 2 * 1940, at // 2 * 1100))
        whole.save(args.out)
    elif args.what == "read":
        pathlib.Path(args.layout).write_text(told(read(json.loads(pathlib.Path(args.dump).read_text()))))
    else:
        texts, targets, names, wrong = measured(args.parts, args.layouts)
        table(texts, targets, names)
        return 1 if wrong else 0
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
