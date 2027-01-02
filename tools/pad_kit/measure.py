"""Measures how well the texts of a theme stand out: python measure.py [KIT] (assets/pad-kit unless another is named)

Each kind of text is laid on the parts that carry it, over a white and over a black world, because the parts of the HUD let a little of the
world through. The ground is read pixel by pixel, and the number is the contrast that 99 of 100 pixels reach in the worse of the two
worlds (WCAG 2 relative luminance). The demands are those of docs/ui/console-interface/rules.md.
Then it measures how bright the parts are, which decides whether a theme is one for a dark room."""

import json
import pathlib
import sys

import numpy as np
from PIL import Image

from compose import KIT, Canvas, read_style, rgb
from surface import linear

BOX = (300, 300, 840, 210)
ROW = (320, 360, 800, 62)

# What carries the text, in which box, where the text lies in it, its ink, and the contrast rules.md asks for.
CASES = [
    ("page", "text on the page", [], ROW, "text", 4.5), ("page", "second text on the page", [], ROW, "dim", 4.5),
    ("page", "heading on the page", [], ROW, "heading", 4.5), ("page", "title in a panel", [("panel", BOX)], ROW, "title", 4.5),
    ("page", "book text in a panel", [("panel", BOX)], ROW, "text", 7), ("page", "second text in a panel", [("panel", BOX)], ROW, "dim", 4.5),
    ("page", "row", [("row", ROW)], ROW, "text", 4.5), ("page", "second text in a row", [("row", ROW)], ROW, "dim", 4.5),
    ("page", "row that is off", [("row.grey", ROW)], ROW, "off", 3), ("page", "row in focus", [("row.focus", ROW)], ROW, "focus", 4.5),
    ("page", "off and in focus", [("row.focus.grey", ROW)], ROW, "focus.off", 3), ("page", "chosen tab", [("tab.marked", ROW)], ROW, "marked", 4.5),
    ("page", "blue quest", [("panel", BOX)], ROW, "#9cc4ff", 7), ("page", "green quest", [("row", ROW)], ROW, "#8cd99a", 4.5),
    ("page", "red quest", [("row", ROW)], ROW, "#ffa59c", 4.5),
    ("world", "HUD plate", [("plate", ROW)], ROW, "text", 4.5), ("world", "second text on a plate", [("plate", ROW)], ROW, "dim", 4.5),
    ("world", "plate that is off", [("plate", ROW)], ROW, "off", 3), ("world", "menu over the world", [("panel", BOX), ("row", ROW)], ROW, "text", 4.5),
    ("world", "menu row that is off", [("panel", BOX), ("row.grey", ROW)], ROW, "off", 3), ("world", "prompt", [("prompt", (320, 360, 400, 48))], (372, 360, 330, 48), "text", 4.5),
    ("page", "sign of a button", [("sign", (320, 360, 42, 42))], (320, 362, 42, 38), "sign", 4.5), ("page", "sign that is off", [("sign.grey", (320, 360, 42, 42))], (320, 362, 42, 38), "sign.grey", 3),
    ("world", "line of a talk", [("speech ground", (280, 300, 920, 216))], (340, 374, 800, 112), "speech", 7),
    ("world", "name of the speaker", [("speech ground", (280, 300, 920, 216))], (440, 332, 600, 44), "speaker", 4.5),
    ("world", "answer", [("band", (-60, 600, 2040, 540))], (280, 678, 1360, 280), "answer", 7),
    ("world", "answer that was asked", [("band", (-60, 600, 2040, 540))], (280, 678, 1360, 280), "answer.asked", 4.5),
    ("world", "what an answer leads to", [("band", (-60, 600, 2040, 540)), ("answer.focus", (280, 736, 1360, 52))], (1300, 740, 330, 44), "answer.detail", 4.5),
    ("world", "the same of one that is off", [("band", (-60, 600, 2040, 540)), ("answer.focus.grey", (280, 736, 1360, 52))], (1300, 740, 330, 44), "answer.detail.grey", 3),
    ("world", "answer that is off", [("band", (-60, 600, 2040, 540)), ("answer.grey", (280, 736, 1360, 52))], (298, 740, 1100, 44), "answer.grey", 3),
    ("world", "off and in focus, answer", [("band", (-60, 600, 2040, 540)), ("answer.focus.grey", (280, 736, 1360, 52))], (298, 740, 1100, 44), "answer.focus.grey", 3), ("page", "count of a thing that does not fit", [("count", (320, 340, 60, 40))], (320, 340, 60, 40), "off", 3),
    ("page", "name over a thing", [("thing", (320, 340, 150, 120))], (320, 340, 150, 120), "dim", 4.5), ("page", "count on a thing", [("count", (320, 340, 60, 40))], (320, 340, 60, 40), "count", 4.5),
    ("world", "chosen answer", [("band", (-60, 600, 2040, 540)), ("answer.focus", (280, 736, 1360, 52))], (298, 740, 1100, 44), "answer.focus", 7),
]


def luminance(colours):
    return linear(np.asarray(colours, float)[..., :3] / 255) @ np.array([.2126, .7152, .0722])


def ratio(one, other):
    return (np.maximum(one, other) + .05) / (np.minimum(one, other) + .05)


def measure(parts, style, theme, case):
    """The contrast of one kind of text, in the worse of two worlds."""
    where_it_lies, _, layers, where, ink, _ = case
    found = []
    for world in ("#ffffff", "#000000"):
        canvas = Canvas((1920, 1080), parts, style, theme)
        canvas.image = Image.new("RGBA", canvas.size, world)
        if where_it_lies == "page":
            canvas.part("page", None, pixels=(0, 0) + canvas.size)
        for name, box in layers:
            canvas.dress(name, box)
        ground = luminance(cut(canvas, (where[0] + 12, where[1] + 10, where[2] - 24, where[3] - 20)))
        colour = rgb(theme["colours"].get(ink, ink)) if ink[0] == "#" else canvas.ink(ink)
        found.append(np.percentile(ratio(luminance(colour), ground), 1))
    return min(found)


def cut(canvas, box):
    return np.asarray(canvas.image.crop(canvas.on(box)))


# What shines: a name, the parts that are laid down, and the place that is read.
BRIGHT = [
    ("Ground of a page", [], ROW), ("Ground of a panel", [("panel", BOX)], ROW), ("Plate in focus", [("row.focus", ROW)], (340, 375, 760, 32)),
    ("Frame of the focus", [("row.focus", ROW)], (340, 353, 760, 2)), ("Chosen tab", [("tab.marked", ROW)], (340, 372, 760, 40)),
    ("Lit lamp of the experience", [("long", (320, 360, 167, 12))], (340, 361, 127, 10)), ("Lit lamp of a point", [("lamp", (320, 360, 18, 18))], (323, 363, 12, 12)),
    ("Sign of a button", [("sign", (320, 360, 42, 42))], (326, 366, 28, 28)), ("Mark of the chosen answer", [("answer.focus", (320, 360, 1360, 48))], (321, 366, 4, 36)),
]


def brightness(parts, style, theme, case):
    """The mean relative luminance, in hundredths of white."""
    canvas = Canvas((1920, 1080), parts, style, theme)
    canvas.part("page", None, pixels=(0, 0) + canvas.size)
    for name, box in case[1]:
        canvas.dress(name, box) or canvas.part(name, box)
    return 100 * luminance(cut(canvas, case[2])).mean()


def main():
    parts = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else KIT
    style = read_style(parts / "style")
    themes = [json.loads((parts / "themes" / name / "theme.json").read_text()) for name in ("wood", "glass")]
    if any(set(theme["ink"]) != set(themes[0]["ink"]) for theme in themes):
        raise ValueError("The themes do not name the same inks.")
    low = 0
    head = " | ".join(theme["name"] for theme in themes) + " |\n| --- | ---: |" + " ---: |" * len(themes)
    print("| Text | Asked | " + head)
    for case in CASES:
        values = [measure(parts, style, theme, case) for theme in themes]
        low += sum(value < case[5] for value in values)
        print(f"| {case[1][0].upper() + case[1][1:]} | {case[5]} | " + " | ".join(f"{value:.1f}" + (" **low**" if value < case[5] else "") for value in values) + " |")
    print("\n| Part | " + head.replace("| ---: | ---:", "| ---:", 1))
    for case in BRIGHT:
        print(f"| {case[0]} | " + " | ".join(f"{brightness(parts, style, theme, case):.1f}" for theme in themes) + " |")
    for name, ink in (("Text", "text"), ("Title", "title"), ("Heading", "heading"), ("Text in focus", "focus")):
        print(f"| {name}, its ink | " + " | ".join(f"{100 * luminance(rgb(theme['ink'][ink])):.1f}" for theme in themes) + " |")
    return 1 if low else 0


if __name__ == "__main__":
    sys.exit(main())
