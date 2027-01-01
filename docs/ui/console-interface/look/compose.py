"""Puts a screen of the gamepad interface together from the parts of the kit.

    python compose.py LAYOUT.json THEME PARTS OUT.png [--size 1920x1080] [--under WORLD.png] [--things FOLDER]

Four things that know nothing of each other meet here:
  LAYOUT.json         what stands where: the elements as src/Arcanum.Presentation/Pad hands them to the canvas (id, kind, box, text, state)
  style/*.json        which parts each kind and state has, for all themes: base.json for what many screens share, and a file for each group of
                      screens with the layers it dresses and the parts it alone uses
  themes/THEME.json   the colours of the texts and values of one theme
  PARTS               the folder parts.py made: parts.json for all themes and a folder of pictures for each
So an element is moved or widened in the layout alone. The order of drawing and the rules for texts are those of PadPicture.cs.
"""
import argparse
import json
import math
import pathlib

import numpy as np
from PIL import Image, ImageDraw, ImageFont

from surface import linear, srgb

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[3]
FONT = ROOT / "assets" / "fonts" / "alegreya" / "Alegreya[wght].ttf"
WIDTH, HEIGHT, PITCH, PADDING, MARGIN, SIGN = 1920, 1080, 1.45, 18, 4, 40
# The height from the top of a tall letter to the bottom of a hanging one, and the part over the base line, as parts of the em.
LETTERS, TALL = 0.0, 0.0


def rgb(text):
    return tuple(int(text[i:i + 2], 16) for i in (1, 3, 5))


class Kit:
    """The parts at the size of one screen."""

    def __init__(self, folder, theme, scale):
        self.folder, self.scale, self.held = pathlib.Path(folder) / theme, scale, {}
        self.rows = json.loads((pathlib.Path(folder) / "parts.json").read_text())

    def has(self, name):
        return name in self.rows

    def picture(self, name, tint=None):
        key = (name, tint)
        if key not in self.held:
            row, image = self.rows[name], Image.open(self.folder / (name + ".png")).convert("RGBA")
            size = tuple(max(1, round(side * self.scale)) for side in row["size"])
            if size != image.size:
                image = smaller(image, size)
            if tint:
                pixels = np.asarray(image).astype(float)
                shade = pixels[..., :3] / 255
                pixels[..., :3] = np.clip(np.where(shade < .8, shade / .8 * np.array(tint), np.array(tint) + (255 - np.array(tint)) * (shade - .8) / .2 * .8), 0, 255)
                image = Image.fromarray(pixels.round().astype(np.uint8), "RGBA")
            self.held[key] = image
        return self.held[key]


def smaller(image, size):
    """Another size in linear light with the alpha taken in, as the bake of the mouse kit does it."""
    data = np.asarray(image).astype(np.float32) / 255
    alpha = data[..., 3]
    planes = [linear(data[..., i]) * alpha for i in range(3)] + [alpha]
    planes = [np.asarray(Image.fromarray(plane.astype(np.float32)).resize(size, Image.Resampling.LANCZOS if min(size) > 8 else Image.Resampling.BOX)) for plane in planes]
    alpha = np.clip(planes[3], 0, 1)
    colours = [srgb(np.clip(plane / np.where(alpha > .002, alpha, 1), 0, 1)) for plane in planes[:3]]
    return Image.fromarray((np.stack(colours + [alpha], -1) * 255 + .5).astype(np.uint8), "RGBA")


class Canvas:
    def __init__(self, size, kit_folder, style, theme, under=None, things=None):
        self.size = size
        self.scale = min(size[0] / WIDTH, size[1] / HEIGHT)
        self.x0, self.y0 = (size[0] - WIDTH * self.scale) / 2, (size[1] - HEIGHT * self.scale) / 2
        self.kit, self.style, self.theme, self.things = Kit(kit_folder, theme["name"], self.scale), style, theme, things
        self.image = Image.open(under).convert("RGBA").resize(size) if under else Image.new("RGBA", size, "#101010")
        self.fonts, self.cutting = {}, False
        self.fitting()

    def fitting(self):
        global LETTERS, TALL
        font = self.face(200, False, raw=True)
        top, bottom = font.getbbox("d", anchor="ls")[1], font.getbbox("p", anchor="ls")[3]
        LETTERS, TALL = (bottom - top) / 200, -top / 200

    def face(self, pixels, heavy, raw=False):
        key = (pixels, heavy)
        if key not in self.fonts:
            font = ImageFont.truetype(str(FONT), pixels)
            font.set_variation_by_axes([750 if heavy else 500])
            self.fonts[key] = font
        return self.fonts[key]

    def font(self, size, heavy):
        return self.face(max(1, math.ceil(size * self.scale / LETTERS - .01)), heavy)

    def measure(self, text, size, heavy):
        return self.font(size, heavy).getlength(text, features=["lnum"]) / self.scale

    def on(self, box):
        x, y, w, h = box
        left, top = round(self.x0 + x * self.scale), round(self.y0 + y * self.scale)
        return left, top, round(self.x0 + (x + w) * self.scale), round(self.y0 + (y + h) * self.scale)

    # ---- Parts

    def paste(self, image, at, box=None):
        """Only what lies in the box is drawn."""
        if box:
            layer = Image.new("RGBA", (max(0, box[2] - box[0]), max(0, box[3] - box[1])))
            if 0 in layer.size:
                return
            layer.paste(image, (at[0] - box[0], at[1] - box[1]))
            image, at = layer, box[:2]
        # What of the picture lies on the screen.
        left, top = max(0, -at[0]), max(0, -at[1])
        right, bottom = min(image.width, self.size[0] - at[0]), min(image.height, self.size[1] - at[1])
        if right > left and bottom > top:
            self.image.alpha_composite(image.crop((left, top, right, bottom)), (at[0] + left, at[1] + top))

    def part(self, name, box, tint=None, pixels=None):
        """Lays a part over the place of an element as its row in parts.json says."""
        if not self.kit.has(name):
            return False
        row, image = self.kit.rows[name], self.kit.picture(name, tint)
        left, top, right, bottom = pixels or self.on(box)
        out = round(row["out"] * self.scale)
        left, top, right, bottom = left - out, top - out, right + out, bottom + out
        if row["stretch"] == "fixed":
            self.paste(image, (left, top))
        elif row["stretch"] == "tile":
            spread(self, image, (left, top, right, bottom))
        else:
            cut = row["cut"] if isinstance(row["cut"], list) else [row["cut"]] * 4
            cut = [round((side + row["out"]) * self.scale) for side in cut]
            across = pieces(left, right, cut[0], cut[2], image.width)
            down = pieces(top, bottom, cut[1], cut[3], image.height) if row["stretch"] == "nine" else [(0, image.height, top, top + image.height)]
            for sy0, sy1, ty0, ty1 in down:
                for sx0, sx1, tx0, tx1 in across:
                    if tx1 > tx0 and ty1 > ty0:
                        spread(self, image.crop((sx0, sy0, sx1, sy1)), (tx0, ty0, tx1, ty1), fit=True)
        return True

    def dress(self, name, box, tint=None):
        """All parts a style lays over each other for one kind and state; each with its inset. False when the look has none."""
        layers = self.look(name)
        drawn = False
        for layer in layers or []:
            layer = {"part": layer} if isinstance(layer, str) else layer
            inset = layer.get("inset", 0)
            x, y, w, h = box
            if layer.get("place") == "middle":
                row = self.kit.rows[layer["part"]]["size"]
                x, y, w, h = x + (w - row[0]) / 2, y + (h - row[1]) / 2, row[0], row[1]
            drawn |= self.part(layer["part"], (x + inset, y + inset, w - 2 * inset, h - 2 * inset), tint or (rgb(layer["tint"]) if "tint" in layer else None))
        return drawn

    def look(self, name):
        return self.style["parts"].get(name)

    def ink(self, name):
        inks = self.theme["ink"]
        return rgb(inks.get(name) or inks.get(name.split(".")[0]) or inks["text"])

    # ---- Texts

    def text(self, text, x, y, size, heavy, ink):
        font = self.font(size, heavy)
        at = (self.x0 + x * self.scale, round(round(self.y0 + y * self.scale) + TALL * font.size))
        halo = self.theme.get("cut")
        layer = ImageDraw.Draw(self.image)
        if halo and ink == self.ink("focus") and self.cutting:
            # Letters cut into metal have a light lower edge.
            light = Image.new("RGBA", self.size)
            ImageDraw.Draw(light).text((at[0], at[1] + max(1, round(self.scale))), text, font=font, fill=rgb(halo) + (120,), anchor="ls", features=["lnum"])
            self.image.alpha_composite(light)
            layer = ImageDraw.Draw(self.image)
        layer.text(at, text, font=font, fill=ink + (255,), anchor="ls", features=["lnum"])

    def short(self, text, width, size, heavy):
        if self.measure(text, size, heavy) <= width:
            return text
        while text and self.measure(text.rstrip() + "…", size, heavy) > width:
            text = text[:-1]
        return text.rstrip() + "…"

    def lines(self, text, width, size, heavy, most=999):
        lines = []
        for paragraph in text.split("\n"):
            line = ""
            for word in paragraph.split(" "):
                longer = word if not line else line + " " + word
                if line and self.measure(longer, size, heavy) > width:
                    lines.append(line)
                    line = word
                else:
                    line = longer
            lines.append(line)
        if len(lines) > most:
            lines = lines[:most - 1] + [lines[most - 1] + "…"]
        return [self.short(line, width, size, heavy) for line in lines]

    # ---- Signs of buttons

    def sign_width(self, label):
        return SIGN if len(label) <= 1 or drawn(label) else max(56, self.measure(label, 22, True) + 20)

    def sign(self, label, x, middle, state="", ink=None):
        width = self.sign_width(label)
        box = (x, middle - SIGN / 2, width, SIGN)
        pad = drawn(label)
        if pad and pad.startswith("pad"):
            self.pad(pad, box, state)
            return width
        name = "sign" + state if self.look("sign" + state) else "sign"
        if not self.dress(name, box):
            left, top, right, bottom = self.on(box)
            ImageDraw.Draw(self.image).rounded_rectangle((left, top, right - 1, bottom - 1), (bottom - top) / 2 if width == SIGN else 9 * self.scale, outline=ink or self.ink("text"), width=max(1, round(3 * self.scale)))
        colour = self.ink("sign" + state if "sign" + state in self.theme["ink"] else "sign") if self.look(name) else ink or self.ink("text")
        if pad:
            self.shape(pad, box, colour)
            return width
        size = 22
        font = self.font(size, True)
        at = (self.x0 + (x + width / 2) * self.scale, self.y0 + (middle + .33 * size / LETTERS) * self.scale)
        ImageDraw.Draw(self.image).text((at[0] - font.getlength(label) / 2, round(at[1]) + 1), label, font=font, fill=colour + (255,), anchor="ls")
        return width

    def shape(self, name, box, colour):
        """The two drawn signs, View and Menu."""
        left, top, right, bottom = self.on(box)
        cx, cy, unit, width = (left + right) / 2, (top + bottom) / 2, (bottom - top) / 40, max(2, round(3 * self.scale))
        draw = ImageDraw.Draw(self.image)
        if name == "menu":
            for y in (-7, 0, 7):
                draw.line((cx - 9 * unit, cy + y * unit, cx + 9 * unit, cy + y * unit), fill=colour, width=width)
        else:
            draw.rectangle((cx - 10 * unit, cy - 8 * unit, cx + 4 * unit, cy + 3 * unit), outline=colour, width=width)
            draw.line([(cx - 4 * unit, cy + 8 * unit), (cx + 10 * unit, cy + 8 * unit), (cx + 10 * unit, cy - 3 * unit)], fill=colour, width=width)

    def pad(self, name, box, state):
        part = "sign.pad" + state
        if not self.dress(part, box):
            part = "sign.pad"
            self.dress(part, box)
        left, top, right, bottom = self.on(box)
        cx, cy, unit = (left + right) / 2, (top + bottom) / 2, (bottom - top) / 40
        turn = {"pad.up": (0, -1), "pad.right": (1, 0), "pad.down": (0, 1), "pad.left": (-1, 0)}[name]
        big = Image.new("L", (400, 400))
        draw = ImageDraw.Draw(big)
        def at(along, side):
            return 200 + 10 * (turn[0] * along - turn[1] * side), 200 + 10 * (turn[1] * along + turn[0] * side)
        draw.polygon([at(15.5, 0), at(9.5, -3.6), at(9.5, 3.6)], fill=255)
        mask = big.resize((right - left, bottom - top), Image.Resampling.LANCZOS)
        self.image.alpha_composite(Image.merge("RGBA", [Image.new("L", mask.size, c) for c in self.ink("sign.arm")] + [mask]), (left, top))

    # ---- Elements

    def plated(self, covers, elements, element):
        return element["Kind"] == "Entry" or not covers and self.alone(elements, element)

    @staticmethod
    def alone(elements, element):
        x, y, w, h = place(element)
        return element["Kind"] != "Panel" and (element["Text"] or element["Detail"]) and not any(
            p["Kind"] == "Panel" and p["Box"]["X"] <= x and p["Box"]["Y"] <= y and p["Box"]["X"] + p["Box"]["Width"] >= x + w and p["Box"]["Y"] + p["Box"]["Height"] >= y + h for p in elements)

    def element(self, element, focus=False, top=True, plated=False, free=False):
        kind, box = element["Kind"], place(element)
        x, y, w, h = box
        if kind == "Scroll":
            self.dress("scroll", box)
            self.dress("scroll.thumb", place(element, "Thumb"))
            return
        if kind == "Gauge":
            self.gauge(element, box)
            return
        if kind == "Grid":
            self.grid(element, box)
            return
        if kind in ("Ring", "Ground", "Reach", "Land", "Line", "Cursor", "Spot"):
            return
        on = self.cutting = focus and top
        if kind == "Thing":
            self.thing(element, box, focus, on)
            return
        role = element.get("Role")
        if role:
            state = (".focus" if on else "") + (".grey" if element["Grey"] else "")
            self.dress(role + state, box) or self.dress(role + (".focus" if on else ""), box)
            if kind == "Panel":
                return
        elif kind == "Panel":
            # A plate that is too small for the corners of a panel, as a bar of the HUD, is a plain one.
            state = ".slot" if element["Id"].startswith("slot") or min(w, h) < self.style["panel_from"] else ""
            self.dress("panel" + state + (".grey" if element["Grey"] else ""), box) or self.dress("panel" + state, box) or self.dress("panel", box)
        elif plated:
            strip = element.get("Strip")
            base = "tab" if strip else "row" if kind == "Entry" else "plate"
            state = ".focus.grey" if on and element["Grey"] else ".focus" if on else ".held" if focus else ".marked" if element["Marked"] else ".grey" if element["Grey"] else ""
            if free and self.look(base + ".free" + state):
                base += ".free"
            self.dress(base + state, box) or self.dress(base, box)
            if element["Part"] > 0:
                self.dress("held", (x, y, w * element["Part"], h))
        if element.get("SignOnPicture"):
            self.slot_head(element, box)
            return
        label = button(element)
        text, detail = element["Text"], element["Detail"]
        if not text and not detail and not label and element["Picture"] is None:
            return
        name = ("focus.off" if element["Grey"] else "focus") if on else "off" if element["Grey"] else "title" if kind == "Title" else "marked" if element["Marked"] else None
        own = element["Ink"] and "#%02x%02x%02x" % tuple(element["Ink"][c] for c in "RGB")
        ink = self.ink(role + (".focus" if on else "") + (".grey" if element["Grey"] else "")) if role else self.ink(name) if name and not (own and kind == "Title") else rgb(self.theme["colours"].get(own, own)) if own else self.ink("text")
        second = ink if on else self.ink("off") if element["Grey"] else ink if own else self.ink("dim")
        if role:
            second = ink
        side = PADDING if plated or kind == "Panel" else 0
        left, right = x + side, x + w - side
        if label:
            left += self.sign(label, left, y + h / 2, ".grey" if element["Grey"] else "", ink) + 10
        if element["Picture"] is not None:
            if element["Picture"]:
                self.picture(element["Picture"], (left, y + MARGIN, 88, h - 2 * MARGIN))
            left += 102
        size, heavy = element["TextSize"], on or element.get("Heavy") or role == "heading" or kind == "Title" or element["Marked"]
        pitch = size * PITCH
        most = max(1, int((h - 2 * MARGIN + pitch - size) / pitch)) if size else 1
        if detail:
            detail = self.short(detail, right - left, size, heavy)
            width = self.measure(detail, size, heavy)
            self.text(detail, right - width, y + h / 2 - size / 2, size, heavy, second)
            right -= width + 14
        if not text or right <= left:
            return
        lines = self.lines(text, right - left, size, heavy, most)
        at = y + (PADDING / 2 if plated else 0) if kind == "Reading" else y + h / 2 - ((len(lines) - 1) * pitch + size) / 2
        for line in lines:
            start = (left + right - self.measure(line, size, heavy)) / 2 if element["Centred"] else left
            self.text(line, start, at, size, heavy, ink)
            if element.get("Struck") and line:
                from_x, from_y, to_x, to_y = self.on((start, at + size * .58, self.measure(line, size, heavy), 2))
                ImageDraw.Draw(self.image).rectangle((from_x, from_y, to_x - 1, max(from_y, to_y - 1)), fill=ink)
            at += pitch

    def slot_head(self, element, box):
        """The picture of a slot with its button on the corner, as PadPicture.SlotHead."""
        x, y, _, h = box
        grey = element["Grey"]
        well = (x + 6, y + 6, 88, h - 12)
        self.dress("slot.picture", well)
        self.picture(element["Picture"], (x + 9, y + 9, 82, h - 18), .45 if grey else 1)
        self.sign(button(element), x - 4, y - 4 + SIGN / 2, ".grey" if grey else "")

    def gauge(self, element, box):
        x, y, w, h = box
        colour = tuple(element["Colour"][c] for c in "RGB")
        colour = rgb(self.theme["colours"].get("#%02x%02x%02x" % colour, "#%02x%02x%02x" % colour))
        if element["Id"].startswith("experience"):
            dark, lit = "strip.lamp.off", "strip.lamp"
            self.dress(dark, box)
            if element["Part"] > 0:
                self.partly(lit, box, element["Part"])
            return
        if h > w:
            self.dress("lamp.off", box)
            if element["Part"] > 0:
                lit, self.image = self.image, self.image.copy()
                self.dress("lamp", box)
                full, self.image = self.image, lit
                left, top, right, bottom = self.on((x - 12, y - 12, w + 24, h + 24))
                # A point that will be spent burns in its lower part alone.
                if element["Part"] < 1:
                    top = self.on((x, y + h * (.94 - .88 * element["Part"]), w, h))[1]
                self.image.paste(full.crop((left, top, right, bottom)), (left, top))
            return
        self.dress("trough", (x - 1.5, y + h / 2 - 4.5, w + 3, 9))
        left, top, right, bottom = self.on((x, y + h / 2 - 3, w * element["Part"], 6))
        if right > left and self.look("fill"):
            self.part(self.look("fill")[0], None, colour, (left, top, right, bottom))

    def partly(self, name, box, part, ends=None):
        """The lit part over the dark one, from the left as far as the value goes."""
        x, y, w, h = box
        before = self.image.copy()
        self.dress(name, box)
        if part < 1:
            left, top, right, bottom = self.on((x - 12, y - 12, w + 24, h + 24))
            # Between its two ends, which the smallest gain is not to vanish under.
            ends = min(h / 2, 6) if ends is None else ends
            edge = self.on((x + ends + (w - 2 * ends) * part, y, 0, 0))[0]
            self.image.paste(before.crop((edge, top, right, bottom)), (edge, top))

    def grid(self, element, box):
        # A grid that is scrolled is a part of a whole one: its cells keep their places and only what lies in the box shows.
        x, y, w, h = place(element, "WholeGrid") if element.get("WholeGrid") else box
        shown = self.on(box)
        columns, rows = element["Cells"]["Item1"], element["Cells"]["Item2"]
        for row in range(rows):
            for column in range(columns):
                cell = self.on((x + column * w / columns, y + row * h / rows, w / columns, h / rows))
                picture = self.kit.picture(self.look("cell")[0])
                size = (cell[2] - cell[0], cell[3] - cell[1])
                if cell[3] <= shown[1] or cell[1] >= shown[3]:
                    continue
                # A cell is 61 units and the part 60, so it is brought to the size of its cell; side by side as they are they would leave the things.
                fitted = picture if picture.size == size else picture.resize(size, Image.Resampling.LANCZOS)
                self.paste(fitted, cell[:2], shown)
        self.dress("cells", box)

    def thing(self, element, box, focus, on):
        x, y, w, h = box
        state = ".focus.grey" if on and element["Grey"] else ".focus" if on else ".grey" if element["Grey"] else ".marked" if focus or element["Marked"] else ""
        if element["Id"].startswith("worn") and not element["Picture"] and not on and self.look("thing.empty"):
            state = ".empty"
        elif element["Id"] == "picture" and self.look("thing.shown"):
            state = ".shown"
        elif element["Id"].startswith("worn") and not on and self.look("thing.worn"):
            state = ".worn"
        self.dress("thing" + state, box) or self.dress("thing", box)
        x, y, w, h = x + MARGIN, y + MARGIN, w - 2 * MARGIN, h - 2 * MARGIN
        if element["Detail"]:
            name = self.short(element["Detail"], w, 22, on)
            self.text(name, x + w / 2 - self.measure(name, 22, on) / 2, y, 22, on, self.ink("off" if element["Grey"] else "focus" if on else "dim"))
            y, h = y + 26, h - 26
        if element["Picture"]:
            self.picture(element["Picture"], (x, y, w, h), .3 if element["Grey"] and not on else 1)
        if element["Text"]:
            size = element["TextSize"]
            wide = self.measure(element["Text"], size, True)
            count = (x + w - wide - 8, y + h - size - 5, wide + 8, size + 5)
            self.dress("count" + (".focus" if on and not element["Grey"] else ""), count)
            self.text(element["Text"], count[0] + 4, count[1] + 2, size, True, self.ink("off" if element["Grey"] else "focus" if on else "count"))

    def picture(self, name, box, strength=1.0):
        file = pathlib.Path(self.things or ".") / ("".join(c if c.isalnum() else "_" for c in name) + ".png")
        if not file.exists():
            return
        image = Image.open(file).convert("RGBA")
        left, top, right, bottom = self.on(box)
        fit = min((right - left) / image.width, (bottom - top) / image.height)
        image = smaller(image, (max(1, round(image.width * fit)), max(1, round(image.height * fit))))
        if strength < 1:
            image.putalpha(image.getchannel("A").point(lambda a: round(a * strength)))
        at = (round((left + right - image.width) / 2), round((top + bottom - image.height) / 2))
        self.paste(image, at)

    def prompts(self, prompts):
        words = [("Hold: " + p["HeldText"] if not p["Text"] else ("Hold: " if p["Lasts"] else "") + p["Text"] + (f", hold: {p['HeldText']}" if p["HeldText"] else "")) for p in prompts]
        widths = [4 + self.sign_width(p["Sign"]) + 8 + self.measure(word, 22, False) + 16 for p, word in zip(prompts, words)]
        x = 1824 - sum(widths) - 12 * (len(widths) - 1)
        for p, word, width in zip(prompts, words, widths):
            self.dress("prompt", (x, 978, width, 48))
            if p.get("Held"):
                self.partly("prompt.held", (x, 978, width, 48), p["Held"], 0)
            sign = self.sign(p["Sign"], x + 4, 1002)
            self.text(word, x + 4 + sign + 8, 1002 - 11, 22, False, self.ink("text"))
            x += width + 12

    def ground(self, element):
        """What lies on the ground: drawn with lines, no part."""
        x, y, w, h = place(element)
        layer = Image.new("RGBA", (self.size[0] * 2, self.size[1] * 2))
        draw = ImageDraw.Draw(layer)
        def at(px, py):
            return 2 * (self.x0 + px * self.scale), 2 * (self.y0 + py * self.scale)
        line = rgb(self.theme["colours"].get("ground", "#9cc4ff"))
        if element["Kind"] == "Reach":
            cx, cy = x + w / 2, y + h / 2
            def cell(a, b):
                # PadGroundArea.At: one step along the first axis goes left and down, along the second right and down.
                return at(*ground_at((x, y, w, h), a, b))
            for row in element["Reach"]["Rows"]:
                v, a, b = row["Item1"], row["Item2"], row["Item3"]
                draw.polygon([cell(a - .5, v - .5), cell(b + .5, v - .5), cell(b + .5, v + .5), cell(a - .5, v + .5)], fill=line + (36,))
            for edge in element["Reach"]["Edges"]:
                draw.line([cell(edge["Item1"], edge["Item2"]), cell(edge["Item3"], edge["Item4"])], fill=line + (200,), width=max(2, round(4 * self.scale)))
        elif element["Kind"] == "Ring":
            for ink, width in (((17, 17, 17), 9), (rgb(self.theme["colours"].get("ring", "#f2f2f2")), 5)):
                left, top = at(x, y)
                right, bottom = at(x + w, y + h)
                draw.arc((left, top, right, bottom), -90 + 57, 270 - 57, fill=ink + (255,), width=round(2 * width * self.scale))
        self.image.alpha_composite(layer.resize(self.size, Image.Resampling.LANCZOS))

    def shade(self):
        self.image.alpha_composite(Image.new("RGBA", self.size, rgb(self.theme["colours"].get("shade", "#000000")) + (115,)))


def ground_at(box, a, b):
    x, y, w, h = box
    return x + w / 2 + (b - a) * w / 2, y + h / 2 + (a + b) * h / 2


def pieces(start, end, first, last, size):
    """The corner, the middle and the other corner along one side: (from, to) in the part and on the screen."""
    if end - start < first + last:
        half = round((end - start) * first / (first + last))
        return [(0, half, start, start + half), (size - (end - start - half), size, start + half, end)]
    return [(0, first, start, start + first), (first, size - last, start + first, end - last), (size - last, size, end - last, end)]


def spread(canvas, image, box, fit=False):
    """Lays a picture side by side over a box of the screen. The last one is cut; with fit the picture is drawn out or in a little, so
    that a whole number of them fills the box and no seam shows (AxisStretch.TileFit in Godot). A box shorter than one takes a part of it."""
    left, top, right, bottom = box
    if fit:
        size = tuple(side if room < side else round(room / max(1, round(room / side))) for side, room in zip(image.size, (right - left, bottom - top)))
        if size != image.size:
            image = image.resize(size, Image.Resampling.BICUBIC)
    layer = Image.new("RGBA", (right - left, bottom - top))
    for y in range(0, layer.height, image.height):
        for x in range(0, layer.width, image.width):
            layer.paste(image, (x, y))
    canvas.paste(layer, (left, top))


def place(element, name="Box"):
    box = element[name]
    return box["X"], box["Y"], box["Width"], box["Height"]


def drawn(label):
    return {"D-pad Up": "pad.up", "D-pad Down": "pad.down", "D-pad Left": "pad.left", "D-pad Right": "pad.right", "View": "view", "Menu": "menu"}.get(label)


def button(element):
    names = {"DpadUp": "D-pad Up", "DpadDown": "D-pad Down", "DpadLeft": "D-pad Left", "DpadRight": "D-pad Right"}
    if element["Button"] not in (None, "None"):
        return names.get(element["Button"], element["Button"])
    return {"Left": "LT", "Right": "RT"}.get(element["Trigger"])


USUAL = {"Text": "", "TextSize": 0, "Detail": "", "Button": "None", "Trigger": "None", "Picture": None, "Grey": False, "Marked": False, "Centred": False, "Hidden": False,
         "Ink": None, "Struck": False, "Part": 0, "Strip": None}


def read_style(folder):
    """The files of the style as one. A kind stands in one file alone, so groups of screens are built beside each other."""
    style = {"parts": {}, "layers": set()}
    for file in sorted(pathlib.Path(folder).glob("*.json")):
        rows = json.loads(file.read_text())
        twice = set(rows["parts"]) & set(style["parts"])
        if twice:
            raise ValueError(f"{file.name} names {sorted(twice)} again")
        style["parts"].update(rows.pop("parts"))
        style["layers"] |= set(rows.pop("layers", []))
        style.update(rows)
    return style


def screen(layout, style, theme, parts, size, under=None, things=None):
    """A layout may leave out what is usual."""
    canvas = Canvas(size, parts, style, theme, under, things)
    layout = {"canvases": [], "prompts": [], **layout}
    strange = [layer["id"] for layer in layout["layers"] if layer["id"] not in style["layers"]]
    if strange:
        raise ValueError(f"no group of the style dresses the layers {strange}")
    for elements in [layer["elements"] for layer in layout["layers"]] + [c["hud"] or [] for c in layout["canvases"]]:
        for element in elements:
            for key, value in USUAL.items():
                element.setdefault(key, value)
    hud = next((c["hud"] for c in layout["canvases"] if c["hud"] and c["visible"]), None)
    layers = layout["layers"]
    covered = any(layer["covers"] for layer in layers)
    for layer in layers:
        for element in layer["elements"]:
            if element["Kind"] in ("Reach", "Ring", "Ground") and not covered:
                canvas.ground(element)
    if hud and not covered:
        for element in hud:
            canvas.element(element, plated=Canvas.alone(hud, element), free=True)
    for layer in layers:
        if layer["covers"]:
            for name in canvas.look("page") or []:
                canvas.part(name, None, pixels=(0, 0) + size)
        elif layer["stops"]:
            canvas.shade()
        elements, top = layer["elements"], layer is layers[-1]
        for element in elements:
            if element["Id"] != layer["focus"] and not element["Hidden"]:
                canvas.element(element, plated=canvas.plated(layer["covers"], elements, element), free=not layer["covers"] and Canvas.alone(elements, element))
        for element in elements:
            if element["Id"] == layer["focus"] and not element["Hidden"]:
                canvas.element(element, True, top, True, not layer["covers"] and Canvas.alone(elements, element))
    canvas.prompts(layout["prompts"])
    return canvas.image.convert("RGB")


def main():
    say = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    for name in ("layout", "theme", "parts", "out"):
        say.add_argument(name)
    say.add_argument("--size", default="1920x1080")
    say.add_argument("--under")
    say.add_argument("--things")
    args = say.parse_args()
    size = tuple(int(side) for side in args.size.split("x"))
    layout, theme = (json.loads(pathlib.Path(file).read_text()) for file in (args.layout, HERE / "themes" / (args.theme + ".json")))
    picture = screen(layout, read_style(HERE / "style"), theme, args.parts, size, args.under, args.things)
    picture.save(args.out)


if __name__ == "__main__":
    main()
