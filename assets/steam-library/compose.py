"""Puts the Steam pictures together: python compose.py OUT. Reads paintings/, draws the rest (town.py), about a minute and a half.

Needs Python with Pillow, NumPy and SciPy. Nothing of the original game is read.
"""
import concurrent.futures
import pathlib
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

import town

HERE = pathlib.Path(__file__).resolve().parent
TALL, WIDE, HERO, BANNER = (600, 900), (920, 430), (3840, 1240), (1920, 620)
FULL = WIDE[0] / WIDE[1]


def cut(picture, left, top, width, size):
    """A part of the picture, this wide, at this size; a little sharper where it is made larger."""
    part = picture.convert("RGB").resize(size, Image.LANCZOS, box=(left, top, left + width, top + width * size[1] / size[0]))
    larger = size[0] / width
    return part.filter(ImageFilter.UnsharpMask(1.2 * larger, 18, 4)) if larger > 1 else part


def dim(picture, where, force):
    """A soft fall into the dark under the name; where(x, y) gives its strength, x and y from 0 to 1."""
    pixels = np.asarray(picture, float)
    y, x = np.mgrid[0:picture.height, 0:picture.width]
    amount = (town.smooth(where(x / picture.width, y / picture.height)) * force)[..., None]
    return Image.fromarray((pixels * (1 - amount) + np.array((8, 4, 2)) * amount + .5).astype("uint8"))


def put(picture, logo, width, cx, cy):
    """The name, this wide, with its middle here."""
    logo = logo.resize((width, round(logo.height * width / logo.width)), Image.LANCZOS)
    picture = picture.convert("RGBA")
    picture.alpha_composite(logo, (round(cx - logo.width / 2), round(cy - logo.height / 2)))
    return picture.convert("RGB")


def brass_line(picture, at):
    """A thin line of brass let in around the cover, dark wood outside it."""
    framed = picture.point(lambda value: int(value * .30))
    framed.paste(picture.crop((at, at, picture.width - at, picture.height - at)), (at, at))
    draw, right, low = ImageDraw.Draw(framed), framed.width - at, framed.height - at
    draw.rectangle((at - 2, at - 2, right + 1, low + 1), outline=(20, 9, 3), width=5)
    draw.rectangle((at, at, right - 1, low - 1), outline=(196, 148, 78))
    draw.line((at, at, right - 1, at), fill=(236, 196, 120))
    draw.line((at, at, at, low - 1), fill=(236, 196, 120))
    return framed


def mend(picture, left=1120, top=130):
    """The fourth nozzle of the painted loom had its jet beside its mouth. The sixth jet stands in the same slant before the same dark
    ground, so its lane is laid over that of the fourth, with soft edges."""
    pixels = np.asarray(picture.convert("RGB"), float).copy()
    source, x = pixels[top:top + 130, left:left + 260].copy(), np.arange(260)
    for y in range(49, 130):
        down = max(y - 54, 0)
        lane = np.clip((x - 93 + down * .40) / 4, 0, 1) * np.clip((121 - down * .17 - x) / 4, 0, 1) * np.clip((128 - y) / 34, 0, 1)
        if y < 54:
            lane = lane * ((x < 103) | (x > 117))
        for k in range(3):
            pixels[top + y, left:left + 260, k] = source[y, :, k] * (1 - lane) + np.interp(x + 49.5, x, source[y - 1, :, k]) * lane
    return Image.fromarray(pixels.clip(0, 255).astype("uint8"))


def inlaid_town(logo, upright, across):
    tall = cut(upright, 290 * 4, 0, 451 * 4, TALL)
    wide = dim(cut(across, 880, 0, 1240 * FULL, WIDE), lambda x, y: np.clip((.66 - x) / .35, 0, 1) * np.clip((1.02 - y) / .2, 0, 1), .72)
    return brass_line(put(tall, logo, 520, 300, 128), 14), brass_line(put(wide, logo, 424, 250, 150), 12), across


def woven_city(logo, upright, across):
    tall = dim(cut(upright, 0, 0, 1024, TALL), lambda x, y: (y - .70) / .16, .80)
    wide = dim(cut(across, 335, 0, 724 * FULL, WIDE), lambda x, y: np.clip((y - .40) / .38, 0, 1) * np.clip((.80 - x) / .3, 0, 1), .84)
    hero = dim(cut(across, 232, 26, 1940, HERO), lambda x, y: np.clip((y - .36) / .34, 0, 1) * np.clip((.47 - x) / .22, 0, 1), .74)
    return put(tall, logo, 530, 300, 786), put(wide, logo, 500, 288, 312), hero


def steam_loom(logo, upright, across):
    across = mend(across)
    tall = dim(cut(upright, 0, 0, 1024, TALL), lambda x, y: (y - .66) / .18, .84)
    wide = dim(cut(across, 190, 0, 724 * FULL, WIDE), lambda x, y: np.clip((.52 - x) / .3, 0, 1), .55)
    hero = dim(cut(across, 0, 8, 2172, HERO), lambda x, y: np.clip((y - .40) / .34, 0, 1) * np.clip((.44 - x) / .24, 0, 1), .62)
    return put(tall, logo, 530, 300, 780), put(wide, logo, 366, 208, 160), hero


def main(out):
    with concurrent.futures.ProcessPoolExecutor(3) as pool:
        upright, across, logo = (job.result() for job in [pool.submit(draw) for draw in (town.tall_town, town.wide_town, town.name)])
    logo = logo.crop(logo.getbbox())
    logo = logo.resize((1280, round(logo.height * 1280 / logo.width)), Image.LANCZOS)
    out.mkdir(parents=True, exist_ok=True)
    logo.save(out / "logo.png", optimize=True)

    def painted(name):
        return Image.open(HERE / "paintings" / f"{name}.jpg")

    for series, pictures in (("inlaid-town", inlaid_town(logo, upright, across)),
                             ("woven-city", woven_city(logo, painted("city-tall"), painted("city-hero"))),
                             ("steam-loom", steam_loom(logo, painted("loom-tall"), painted("loom-hero")))):
        folder = out / series
        folder.mkdir(exist_ok=True)
        tall, wide, hero = pictures
        tall.save(folder / "tall.png", optimize=True)
        wide.save(folder / "wide.png", optimize=True)
        hero.save(folder / "hero.jpg", quality=92, subsampling=0)
        put(hero.resize(BANNER, Image.LANCZOS), logo, 620, 400, 440).save(folder / "banner.jpg", quality=92, subsampling=0)


if __name__ == "__main__":
    main(pathlib.Path(sys.argv[1]))
