"""The eight interface fonts that still use the Codex redraw beside ready free fonts (ARC-UI-6519, issue #6519).

One sheet per font: the role's own texts, places and colours on its real window (the installed Steamwoven kit's baked parts, or the HD
pack's picture where the kit has none), ORIGINAL | CODEX (now) | the candidates, at 2560x1440 and 1920x1080 in real size, one hard word
enlarged 4x, and a table of measures. Called by `font_pilot.py interface-measure` and `interface-compose`; offline, the game is not changed.
"""
from __future__ import annotations

from dataclasses import dataclass, field
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

import font_pilot as fp
import metrics

STEPS = {"2560x1440": "x2-3", "1920x1080": "x1-2"}  # the kit's baked folder of a screen
STRENGTH = {27: 1.5, 327: 1.5}  # AreaTextFontLayout.TitleStrength, AreaMenuArtLayout.LetterStrength
WHITE, GOLD, YELLOW, GREY, BLACK = (255, 255, 255), (255, 210, 0), (255, 255, 0), (128, 128, 128), (0, 0, 0)
# An option on the sheet: the same redraw through the area copy with this strength, because its ink is far below the original's.
STRONGER = {28: 1.3, 171: 1.5, 230: 1.5, 301: 1.5, 327: 2.2, 371: 2.0, 483: 1.3}
HAZE_CUT = 16  # of 255: S loses the redraw's faint haze (more than 2 of its pixels from a letter, nearly all below 16) before the gain shows it as a rim
STEM_LETTERS = "ilIT1"  # one straight stem in the middle of the height
SHEET_BYTES = 8 * 1024 * 1024

# text, x, y of the line's top, colour, centred on x, shadow (drawn first, one pixel right and down)
Text = tuple[str, float, float, tuple[int, int, int], bool, bool]


@dataclass(frozen=True)
class Role:
    art: int
    name: str
    place: str
    box: tuple[int, int, int, int]  # the shown part, original pixels of the screen or window
    texts: list[Text]
    corpus: str  # the real texts the width is fitted to
    hard: str
    colour: tuple[int, int, int]
    parts: list[tuple[str, float, float]]  # kit parts (id, x, y), bottom first; "pack:N" is the HD pack's picture of art N
    reference: str = "x"  # a letter without descender or ascender
    capital: str = "E"
    fixed: list[tuple[int, str, float, float, tuple[int, int, int], bool]] = field(default_factory=list)  # other fonts' texts
    fills: list[tuple[int, int, int, int]] = field(default_factory=list)  # opaque black rectangles
    menu: bool = False  # the menu's three passes
    lower: float = 0.0  # the candidates' baseline below the measured one, original pixels (the original's feet are soft)
    note: str = ""
    size: float = 1.0  # the candidates' size against the one that keeps the text width


def newspaper_article(data: "fp.Data", number: int) -> tuple[str, str]:
    lines = data.messages("mes/gamenewspaper.mes")
    title, body = lines[number], lines[number + 1]
    return title.split(" ", 1)[1].strip("_ "), body.split(" ", 1)[1]


def roles(data: "fp.Data") -> dict[int, Role]:
    texts, tech, menu, stat = (data.messages(f"mes/{name}.mes") for name in ("charedit", "tech", "mainmenu", "stat"))
    names, spells = data.messages("mes/schematic_text.mes"), data.messages("mes/spell.mes")
    found: dict[int, Role] = {}

    level, race, gender = f"{texts[1]}: 5", f"{texts[4]}: {stat[33]}", f"{texts[5]}: {stat[29]}"
    points, following, age = f"{texts[0]}: 2", f"{texts[2]}: 2650", f"{texts[6]}: 27"
    found[27] = Role(27, "morph15font", "character sheet: name, level, race; window headers", (200, 6, 290, 92),
                     [("Virgil", 212, 15, GOLD, False, False), (level, 212, 34, WHITE, False, False), (points, 212, 53, WHITE, False, False),
                      (following, 212, 72, WHITE, False, False), (race, 337, 34, WHITE, False, False), (gender, 337, 53, WHITE, False, False),
                      (age, 337, 72, WHITE, False, False)],
                     " ".join([level, race, gender, points, following, age, texts[7], texts[8], *[stat[i] for i in range(8)]]),
                     texts[7], WHITE, [("backdrop.char_maint", 0, 0), ("fixture.sheet_name_box", 106, 2)])

    rows, ranks = [], [0, 3, 6, 10, 15]
    for row, (minimum, colour) in enumerate(zip(ranks, (WHITE, WHITE, YELLOW, GREY, GREY))):
        rows.append((f"{texts[44]}: {minimum}", 503 + 59, 63 + (97, 145, 192, 240, 287)[row], colour, False, False))
    name_rows = [(27, spells[20 + row], 503 + 59, 63 + (76, 124, 171, 219, 266)[row], (WHITE, WHITE, GOLD, GREY, GREY)[row], False) for row in range(5)]
    found[28] = Role(28, "pork12font", "character sheet, spells page: the line under a spell's name", (503, 132, 235, 144), rows[:3],
                     " ".join(row[0] for row in rows), texts[44], WHITE, [("sheet.char_spells", 503, 63)], fixed=name_rows[:3], capital="L")

    found[171] = Role(171, "cloister18font", "bottom strip: coins, health; the same font has fatigue, ammunition, aptitudes", (0, 500, 190, 100),
                      [("1250", 129, 512, WHITE, True, True), ("45", 29, 575, WHITE, True, True)],
                      "0123456789 1250 45 120 78 36", "1250 378", WHITE, [("board.intbotom", 0, 441)], reference="0", capital="0",
                      fills=[(15, 578, 29, 13), (104, 512, 50, 21)])

    found[230] = Role(230, "flare14font", "combat panel: hit chance on the bullseye", (200, 494, 190, 98),
                      [("95%", 247, 544, WHITE, True, False), ("64%", 247 + 95, 507, WHITE, True, False)],
                      "0123456789% 95% 64% 100% 37% 82%", "64% 95%", WHITE,
                      [("board.intbotom", 0, 441), ("pack:582", 207, 498), ("pack:582", 207 + 95, 498)], reference="0", capital="0",
                      note="Penalty icons, which the game shows under the upper number, are left out.",
                      fixed=[(229, data.messages("mes/intgame.mes")[20], 247, 526, WHITE, True)])

    herbs = [names[number] for number in (10, 12, 14, 16, 18, 20, 22)]
    header = f"{tech[0]} {tech[10]}"
    found[301] = Role(301, "nick16font", "character sheet, technology page: discipline and schematic names", (503, 120, 235, 200),
                      [(header, 503 + 118, 63 + 69, WHITE, True, False),
                       *[(name, 503 + 46, 63 + 94 + 33 * row, (WHITE, WHITE, YELLOW, GREY, GREY)[row], False, False) for row, name in enumerate(herbs[:5])]],
                      " ".join([header, *herbs, *[tech[number] for number in range(16)]]), herbs[1], WHITE, [("sheet.disciplines_window", 503, 63)])

    lines = [menu[number] for number in (10, 12, 13, 14)]
    found[327] = Role(327, "morph30font", "main menu: the four lines", (290, 130, 240, 200),
                      [(line, 410, 143 + 50 * row, (100, 0, 0), True, False) for row, line in enumerate(lines)],
                      " ".join([*lines, *[menu[number] for number in (50, 51, 52, 53, 54, 30, 33, 34)]]), menu[12], WHITE, [("pack:329", 0, 0)], menu=True)

    found[371] = Role(371, "casablancaantique30font", "schematics window: name of the shown schematic", (205, 14, 392, 112),
                      [(names[10], 261, 30, BLACK, False, False), (names[46], 261, 78, BLACK, False, False)],
                      " ".join(names[number] for number in (10, 46, 96, 100, 104, 108, 114, 86)), names[96].split()[0], BLACK,
                      [("backdrop.schematic_base", 0, 0), ("fixture.schem_page", 193, 6)],
                      note="The window shows one name; the second line is another, longer name.")

    original = data.faces(483)[0]
    title, body = newspaper_article(data, 12)
    title2, body2 = newspaper_article(data, 10)
    story: list[Text] = []
    fixed = []
    for x, head, text in ((460, title2, body2), (592, title, body)):
        fixed.append((492, head, x + 60, 104, BLACK, True))
        for row, line in enumerate(metrics.wrap(text, 120, original.advance)[:11]):
            story.append((line, x, 126 + 10 * row, BLACK, False, False))
    found[483] = Role(483, "garmond9font", "newspaper: the articles", (452, 100, 268, 140), story, " ".join((body, body2)), "Parliament",
                      BLACK, [("sheet.newsbackground", 132, 0)], fixed=fixed, capital="H", size=0.92, lower=0.4)
    return found


# As shown to the owner; what was chosen is in docs/ui/hd-interface-fonts-pilot.md. The recommendation (first line of the sheet) and the order of the candidates, the best first.
CHOICES: dict[int, tuple[str, tuple[str, ...]]] = {
    27: ("keep CODEX. No free font found has this alphabet; A is the nearest in rhythm",
         ("almendra-sc", "metamorphous", "modern-antiqua", "macondo-swash")),
    28: ("take A, EB Garamond (B is as near). CODEX made the faint low feet of i, n, m into hard ones", ("eb-garamond", "linden-hill", "milonga")),
    171: ("keep the CODEX digits, drawn stronger (S). A has the right weight but plain shapes", ("halant-semibold", "unifraktur-cook", "medieval-sharp")),
    230: ("keep the CODEX digits, drawn stronger (S). If a ready font is wanted: A, Cantora One", ("cantora-one", "farro-bold", "halant-bold")),
    301: ("keep CODEX, drawn stronger (S). The found fonts have small letters 12 to 30 % larger", ("fanwood-text", "fell-double-pica", "bellefair")),
    327: ("keep CODEX, drawn stronger (S): today it is thinner than the original. No free font has this alphabet",
          ("almendra-sc", "metamorphous", "modern-antiqua")),
    371: ("keep CODEX, drawn stronger (S). If a ready font is wanted: A, IM Fell Double Pica", ("fell-double-pica", "goudy-bookletter", "caslon-condensed")),
    483: ("take A, EB Garamond. CODEX spaces the letters unevenly, stronger or not", ("eb-garamond", "crimson-text", "libertinus")),
}


# --- faces and measures --------------------------------------------------------------------------------------------------

def candidate_faces(data: "fp.Data", role: Role, original) -> list[tuple[dict, "fp.VectorFace"]]:
    faces = []
    for item in fp.load_candidates()["interface_candidates"]:
        if str(role.art) not in item["fonts"]:
            continue
        path, weight = fp.usable_font(item), item["fonts"][str(role.art)]
        probe = fp.VectorFace(path, weight, 20.0, original.baseline)
        size = metrics.fit_size(original.width(role.corpus), probe.width(role.corpus) / 20.0) * role.size
        faces.append((item, fp.VectorFace(path, weight, size, original.baseline + role.lower)))
    order = CHOICES.get(role.art, ("", ()))[1]
    rank = {name: place for place, name in enumerate(order)}
    chosen = [pair for pair in faces if not order or pair[0]["id"] in rank]
    return sorted(chosen, key=lambda pair: rank.get(pair[0]["id"], 0))


def rendered(face, text: str, k: float) -> np.ndarray:
    layer = Image.new("L", (int((face.width(text) + 12) * k) + 4, int(48 * k)), 0)
    face.draw(layer, text, 6, 4, k)
    return np.asarray(layer, dtype=float) / 255


def stroke(face, k: float, letters: str = STEM_LETTERS) -> float:
    """Mean ink across the straight stems on the screen, in original pixels: the thickness the player sees, paleness included."""
    found = []
    for letter in letters:
        cover = rendered(face, letter, k)
        rows = np.nonzero(cover.max(axis=1) >= 0.3)[0]
        if len(rows):
            top, bottom = rows[0], rows[-1] + 1
            band = cover[int(top + (bottom - top) * 0.5):max(int(top + (bottom - top) * 0.75), int(top + (bottom - top) * 0.5) + 1)]
            found.append(float(np.median(band.sum(axis=1))) / k)
    return float(np.mean(found)) if found else 0.0


def height(face, letter: str) -> float:
    """Height of a letter that stands on the line, from its first to its last row with a quarter of cover or more (the original's rasters are soft)."""
    scale = 8
    rows = np.nonzero(rendered(face, letter, scale).max(axis=1) >= 0.25)[0]
    return float(rows[-1] + 1 - rows[0]) / scale if len(rows) else 0.0


def measures(role: Role, faces: list[tuple[str, object]], k: float) -> list[dict]:
    letters = "".join(dict.fromkeys(ch for ch in fp.LETTERS + "0123456789%" if ch.isalpha() or role.reference == "0"))
    original = faces[0][1]
    base = {ch: found for ch in letters if (found := original.glyph(ch)) is not None}
    ink = rendered(original, role.corpus, k).sum()
    rows = []
    for name, face in faces:
        report, glyphs = fp.report(face, letters)
        rows.append({"name": name, "stroke": stroke(face, k, "1" if role.reference == "0" else STEM_LETTERS), "ink": rendered(face, role.corpus, k).sum() / ink,
                     "x": height(face, role.reference) / height(original, role.reference), "cap": height(face, role.capital) / height(original, role.capital),
                     "width": face.width(role.corpus) / original.width(role.corpus), "feet": report.baseline_range, "tops": report.xtop_range,
                     "gap_sd": report.gap_sd, "gap_error": metrics.gap_error(glyphs, face.advance, base, original.advance, role.corpus)})
    if role.reference == "0":  # digits: feet, tops and spacing of the digits themselves
        for row, (_, face) in zip(rows, faces):
            row |= digit_measures(face, original)
    return rows


def digit_measures(face, original) -> dict:
    digits = "0123456789"
    found = [metrics.edges(face.glyph(ch)) for ch in digits]
    theirs = [metrics.edges(original.glyph(ch)) for ch in digits]

    def gaps(edges, source) -> np.ndarray:
        return np.array([source.advance(digits[a]) - edges[a][1] + edges[b][0] for a in range(10) for b in range(10)])

    mine, reference = gaps(found, face), gaps(theirs, original)
    return {"feet": metrics.spread([edge[3] for edge in found])[0], "tops": metrics.spread([edge[2] for edge in found])[0],
            "gap_sd": float(mine.std()), "gap_error": float(np.sqrt(np.mean((mine - reference) ** 2)))}


def columns_of(role: Role) -> tuple[tuple[str, str, str], ...]:
    """A font of numbers has one height, of its digits."""
    return tuple((title if key != "x" else "digit height", key, form) for title, key, form in COLUMNS if key != "cap") if role.reference == "0" else COLUMNS


COLUMNS = (("stroke, px", "stroke", "{:.2f}"), ("ink", "ink", "{:.0%}"), ("small letters", "x", "{:.0%}"), ("capitals", "cap", "{:.0%}"),
           ("text width", "width", "{:.0%}"), ("spacing error, px", "gap_error", "{:.2f}"), ("feet jitter, px", "feet", "{:.2f}"),
           ("top jitter, px", "tops", "{:.2f}"))


# --- drawing -------------------------------------------------------------------------------------------------------------

def background(data: "fp.Data", role: Role, kit: Path, screen: str) -> Image.Image:
    k = fp.SCREENS[screen]
    left, top, width, height_ = role.box
    canvas = Image.new("RGBA", (round(width * k), round(height_ * k)), (0, 0, 0, 255))
    for name, x, y in role.parts:
        if name.startswith("pack:"):
            picture = fp.pack_picture(data, int(name[5:]))
            picture = picture.resize((round(picture.width / fp.HD_SCALE * k), round(picture.height / fp.HD_SCALE * k)), Image.BOX)
        else:
            picture = Image.open(kit / STEPS[screen] / f"{name}.png").convert("RGBA")
        layer = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
        layer.paste(picture, (round((x - left) * k), round((y - top) * k)))
        canvas.alpha_composite(layer)
    draw = ImageDraw.Draw(canvas)
    for x, y, w, h in role.fills:
        draw.rectangle(((x - left) * k, (y - top) * k, (x + w - left) * k - 1, (y + h - top) * k - 1), fill=(0, 0, 0, 255))
    return canvas.convert("RGB")


def put(image: Image.Image, face, text: str, x: float, y: float, k: float, colour, menu: bool) -> None:
    passes = [(-1, -1, BLACK, False), (1, 1, (97, 61, 42), True), (0, 0, colour, False)] if menu else [(0, 0, colour, False)]
    for dx, dy, tone, additive in passes:
        layer = Image.new("L", image.size, 0)
        face.draw(layer, text, x + dx, y + dy, k)
        if additive:
            cover = np.asarray(layer, dtype=float)[..., None] / 255
            image.paste(Image.fromarray(np.clip(np.asarray(image, dtype=float) + cover * np.array(tone), 0, 255).astype(np.uint8)))
        else:
            fp.ink(image, layer, tone)


def panel(role: Role, face, k: float, ground: Image.Image, others: dict[int, object]) -> Image.Image:
    image = ground.copy()
    left, top = role.box[0], role.box[1]
    for art, text, x, y, colour, centred in role.fixed:
        other = others[art]
        put(image, other, text, x - left - (other.width(text) / 2 if centred else 0), y - top, k, colour, False)
    for text, x, y, colour, centred, shadow in role.texts:
        start = x - left - (face.width(text) / 2 if centred else 0)
        if shadow:
            put(image, face, text, start + 1, y - top + 1, k, (10, 10, 10), False)
        put(image, face, text, start, y - top, k, colour, role.menu)
    return image


def enlarged(role: Role, face, k: float, width: float, line: int, ground: Image.Image) -> Image.Image:
    """The hard word as the screen shows it at 2560x1440, every device pixel four times larger."""
    size = (round(width * k), round((line + (9 if role.art in STRENGTH else 4)) * k))
    tone = tuple(int(value) for value in np.asarray(ground).reshape(-1, 3).mean(axis=0))
    image = Image.new("RGB", size, (0, 0, 0) if role.colour == WHITE and not role.menu else tone)
    put(image, face, role.hard, 3, 2, k, role.texts[0][3] if role.menu else role.colour, role.menu)
    return image.resize((size[0] * 4, size[1] * 4), Image.NEAREST)


def sheet(data: "fp.Data", role: Role, kit: Path) -> tuple[Image.Image, list[dict]]:
    original, codex = data.faces(role.art)
    codex.strength = STRENGTH.get(role.art)
    pairs = candidate_faces(data, role, original)
    faces = [("ORIGINAL", original), ("CODEX (now)", codex)]
    if role.art in STRONGER:
        faces.append(("S. CODEX, stronger", fp.BitmapFace(codex.art, codex.images, STRONGER[role.art], HAZE_CUT)))
    faces += [(f"{'ABCDE'[place]}. {item['name']}", face) for place, (item, face) in enumerate(pairs)]
    rows = measures(role, faces, fp.SCREENS["2560x1440"])
    others = other_faces(data, role)
    big, label, small = (ImageFont.load_default(size) for size in (30, 20, 16))
    decide = CHOICES.get(role.art, ("no recommendation yet", ()))[0]
    blocks: list[tuple[str, list[tuple[str, Image.Image]], int]] = []
    grounds = {screen: background(data, role, kit, screen) for screen in fp.SCREENS}
    for screen, k in fp.SCREENS.items():
        found = [(name, panel(role, face, k, grounds[screen], others)) for name, face in faces]
        blocks.append((f"REAL SIZE at {screen}: view at 100 %", found, 3))
    word = max(face.width(role.hard) for _, face in faces) + 8
    line = max(frame.height for frame in original.art.frames)
    zooms = [(name, enlarged(role, face, fp.SCREENS["2560x1440"], word, line, grounds["2560x1440"])) for name, face in faces]
    blocks.append((f"\"{role.hard}\" at 2560x1440, enlarged 4x", zooms, 3 if 3 * (zooms[0][1].width + 16) <= 2800 else 2))
    width = max(1500, *(columns * (found[0][1].width + 16) + 16 for _, found, columns in blocks))
    heights = [40 + -(-len(found) // columns) * (found[0][1].height + 36) for _, found, columns in blocks]
    table_top = 96 + sum(heights)
    image = Image.new("RGB", (width, table_top + 28 * (len(faces) + 1) + 24 * (len(pairs) + 5) + 24), (24, 24, 28))
    draw = ImageDraw.Draw(image)
    draw.text((16, 12), f"DECIDE: {decide}", font=big, fill=(255, 226, 130))
    draw.text((16, 56), f"ARC-UI-6519   font {role.art} ({role.name}): {role.place}.   Offline model on the real window, not a game capture.", font=label, fill=WHITE)
    y = 96
    for (heading, found, columns), tall in zip(blocks, heights):
        draw.text((16, y + 6), heading, font=label, fill=(150, 200, 255))
        for place, (name, picture) in enumerate(found):
            x, row = 16 + place % columns * (picture.width + 16), y + 40 + place // columns * (picture.height + 36)
            draw.text((x, row), name, font=label, fill=(255, 215, 120))
            image.paste(picture, (x, row + 26))
        y += tall
    left = 330
    for place, (title, _, _) in enumerate(columns_of(role)):
        draw.text((left + 145 * place, table_top), title, font=small, fill=(150, 200, 255))
    for index, row in enumerate(rows):
        line = table_top + 28 * (index + 1)
        draw.text((16, line), row["name"], font=label, fill=(255, 215, 120))
        for place, (_, key, form) in enumerate(columns_of(role)):
            draw.text((left + 145 * place, line), form.format(row[key]), font=label, fill=WHITE)
    line = table_top + 28 * (len(rows) + 1) + 6
    notes = [("Lengths in original pixels (x 2.4 = screen pixels at 2560x1440); percentages are of the original. "
             + ("Each candidate is sized so that the role's real texts keep the original's width." if role.size == 1 else
                f"Each candidate has {role.size:.0%} of the size that keeps the text width: at the full size the lines stand too close."))]
    if role.note or role.fixed:
        notes.append(" ".join(filter(None, (role.note, "The texts in other fonts are today's HD ones in every panel." if role.fixed else ""))))
    if role.art in STRONGER:
        notes.append(f"S. The same CODEX drawing without the faint haze around the letters (cover up to {HAZE_CUT} of 255), the rest multiplied by {STRONGER[role.art]}; the game draws fonts 27 and 327 so today, by 1.5 (included in their CODEX panel).")
    for place, (item, face) in enumerate(pairs):
        weight = item["fonts"][str(role.art)]
        notes.append(f"{'ABCDE'[place]}. {item['name']} {item['version']}{f', weight {weight}' if weight else ''}, em {face.size:.1f} px: SIL Open Font License 1.1 "
                     f"(may be used, changed, bundled and passed on); {item['copyright']}")
    for note in notes:
        draw.text((16, line), note, font=small, fill=(210, 210, 210))
        line += 24
    return image, rows


def other_faces(data: "fp.Data", role: Role) -> dict[int, object]:
    """The neighbouring texts keep the face the player sees now: the HD frames, for ART 229 the launcher's default Alegreya."""
    found: dict[int, object] = {}
    for art in {entry[0] for entry in role.fixed}:
        original, hd = data.faces(art)
        hd.strength = STRENGTH.get(art)
        found[art] = hd
        if art == fp.BODY_ART:
            item = next(item for item in fp.load_candidates()["candidates"] if item["id"] == "alegreya")
            found[art] = fp.VectorFace(fp.usable_font(item), item["weight"], 12.4, original.baseline)
    return found


def run(data: "fp.Data", out: Path | None, kit: Path | None, arts: list[int] | None) -> None:
    known = roles(data)
    for art in arts or sorted(known):
        if art not in known:
            raise fp.PilotError(f"font {art} is not one of {sorted(known)}")
        role = known[art]
        if out is None:
            original, codex = data.faces(art)
            codex.strength = STRENGTH.get(art)
            stronger = [("Codex, stronger", fp.BitmapFace(codex.art, codex.images, STRONGER[art], HAZE_CUT))] if art in STRONGER else []
            rows = measures(role, [("Original", original), ("Codex (now)", codex), *stronger,
                                   *[(item["name"], face) for item, face in candidate_faces(data, role, original)]], fp.SCREENS["2560x1440"])
        else:
            image, rows = sheet(data, role, kit)
            target = out / f"ARC-UI-6519-font-{art}.png"
            image.save(target, optimize=True)
            if target.stat().st_size > SHEET_BYTES:
                raise fp.PilotError(f"{target} is larger than {SHEET_BYTES} bytes")
            print(target, image.size, target.stat().st_size)
        print(f"{art} {role.name}: " + ", ".join(title for title, _, _ in columns_of(role)))
        for row in rows:
            print(f"  {row['name']:28} " + "  ".join(form.format(row[key]) for _, key, form in columns_of(role)))
