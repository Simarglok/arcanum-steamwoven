"""The HD text fonts an exported viewer carries (ARC-UI-4283, ARC-UI-4332), for every export of it: the player's packages
(package.py) and the export gates of the tool project (validate-macos.sh, ARC-DEV-6587), so both offer the same fonts.

res:// cannot reach assets/, so the free-licensed fonts of the commit are copied into the exported project's hd-text/. A font keeps a
non-font extension so Godot does not import it, its licence goes beside it as ID-OFL.txt, and the preset's include_filter exports the folder.
Runs on the system's Python 3.9, which validate-macos.sh uses.
"""
from __future__ import annotations

from pathlib import Path
import shutil
import sys

try:
    from . import pad_kit
except ImportError:  # run as a script
    import pad_kit  # type: ignore[no-redef]

# Each row: the folder under assets/fonts, the font's file and its packaged name (the viewer's AreaHdTextFontSpec, AreaHdFontPlaces
# and PadLetters name the same three; a unit test compares them).
TEXT_FONTS = (
    ("alegreya", "Alegreya[wght].ttf", "alegreya-wght.bin"),
    ("cantora", "CantoraOne-Regular.ttf", "cantora-regular.bin"),
    ("yrsa", "Yrsa[wght].ttf", "yrsa-wght.bin"),
    ("gentium", "GentiumBookPlus-Bold.ttf", "gentium-bold.bin"),
    ("grenze", "Grenze[wght].ttf", "grenze-wght.bin"),
    ("ebgaramond", "EBGaramond[wght].ttf", "ebgaramond-wght.bin"),  # ARC-UI-6533: two places of the interface (AreaHdFontPlaces.ProjectFiles)
    # ARC-UI-6554: the other variants of the places; Halant has two files under one licence.
    ("almendrasc", "AlmendraSC-Regular.ttf", "almendrasc-regular.bin"),
    ("bellefair", "Bellefair-Regular.ttf", "bellefair-regular.bin"),
    ("librecasloncondensed", "LibreCaslonCondensed[wght].ttf", "librecasloncondensed-wght.bin"),
    ("crimsontext", "CrimsonText-SemiBold.ttf", "crimsontext-semibold.bin"),
    ("fanwoodtext", "FanwoodText-Regular.ttf", "fanwoodtext-regular.bin"),
    ("farro", "Farro-Bold.ttf", "farro-bold.bin"),
    ("imfelldoublepica", "IMFELLDoublePica-Regular.ttf", "imfelldoublepica-regular.bin"),
    ("goudybookletter1911", "GoudyBookletter1911.ttf", "goudybookletter1911-regular.bin"),
    ("halant", "Halant-Bold.ttf", "halant-bold.bin"),
    ("halant", "Halant-SemiBold.ttf", "halant-semibold.bin"),
    ("libertinusserif", "LibertinusSerif-SemiBold.ttf", "libertinusserif-semibold.bin"),
    ("lindenhill", "LindenHill-Regular.ttf", "lindenhill-regular.bin"),
    ("macondoswashcaps", "MacondoSwashCaps-Regular.ttf", "macondoswashcaps-regular.bin"),
    ("medievalsharp", "MedievalSharp.ttf", "medievalsharp-regular.bin"),
    ("metamorphous", "Metamorphous-Regular.ttf", "metamorphous-regular.bin"),
    ("milonga", "Milonga-Regular.ttf", "milonga-regular.bin"),
    ("modernantiqua", "ModernAntiqua-Regular.ttf", "modernantiqua-regular.bin"),
    ("unifrakturcook", "UnifrakturCook-Bold.ttf", "unifrakturcook-bold.bin"),
    # ARC-GPAD-7122: the letters of the writings on the gamepad's page for reading (the viewer's PadLetters; docs/ui/console-interface/writing-fonts.md).
    ("anton", "Anton-Regular.ttf", "anton-regular.bin"),
    ("besley", "Besley[wght].ttf", "besley-wght.bin"),
    ("courierprime", "CourierPrime-Regular.ttf", "courierprime-regular.bin"),
    ("gelasio", "Gelasio[wght].ttf", "gelasio-wght.bin"),
    ("leaguegothic", "LeagueGothic[wdth].ttf", "leaguegothic-wdth.bin"),
    ("manufacturingconsent", "ManufacturingConsent-Regular.ttf", "manufacturingconsent-regular.bin"),
    ("marckscript", "MarckScript-Regular.ttf", "marckscript-regular.bin"),
    ("smythe", "Smythe-Regular.ttf", "smythe-regular.bin"),
)
ROOT = Path("assets/fonts")
TARGET = "hd-text"


class TextFontError(Exception):
    pass


def files() -> tuple[tuple[Path, str], ...]:
    """Every file the HD text fonts ship as: (path under the commit, name in the project), the licence of each beside it."""
    return tuple(dict.fromkeys(item for font, name, packaged in TEXT_FONTS
                               for item in ((ROOT / font / name, packaged), (ROOT / font / "OFL.txt", f"{font}-OFL.txt"))))


def place(source: Path, project: Path) -> None:
    """The fonts and their OFL licences of the checkout `source`, copied into its Godot project `project`. A font whose folder
    the commit lacks is older than it and is not offered (the viewer falls back to the bitmap font); a folder that has the
    font without its licence, or the licence without the font, fails."""
    for font, name, packaged in TEXT_FONTS:
        folder = source / ROOT / font
        if not folder.is_dir():
            continue
        target = source / project / TARGET
        target.mkdir(parents=True, exist_ok=True)
        for file, shipped in ((name, packaged), ("OFL.txt", f"{font}-OFL.txt")):
            if not (folder / file).is_file():
                raise TextFontError(f"the commit has {ROOT / font} but no {ROOT / font / file}: the licence and the font ship together")
            shutil.copyfile(folder / file, target / shipped)


def main(arguments: list[str]) -> int:
    if len(arguments) != 2:
        print("usage: text_fonts.py CHECKOUT PROJECT (a folder of the checkout)", file=sys.stderr)
        return 2
    try:
        place(Path(arguments[0]), Path(arguments[1]))
        pad_kit.place(Path(arguments[0]), Path(arguments[1]))  # the export gates have the package's gamepad kit too
    except (TextFontError, pad_kit.PadKitError, OSError) as error:
        print(f"text_fonts: FAIL {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
