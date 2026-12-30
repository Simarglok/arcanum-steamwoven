# App icon

`steamwoven-icon-1024.png` (1024 x 1024, RGBA, transparent ground) is the icon of Arcanum Steamwoven, picked by the
owner (ARC-UI-3456, [#3456](https://github.com/Simarglok/arcanum-steamwoven/issues/3456)). The packaged builds take it
as their icon (ARC-DEV-3457, [packaging](../../docs/workflow/packaging.md#what-makes-the-package-different-from-a-developer-build)):
Godot makes the converted copies during the export, so none is committed.

## Status

This picture is **derived from the original game's emblem** and is the one exception to the rule that nothing derived
from original art goes into git ([owner decision 2026-11-28](../../docs/architecture/decisions.md)). It may ship in the
packages. The exception covers this icon, with the resized or converted copies of it that packaging needs and the
[one copy in the repository root](#copy-in-the-repository-root), the [two macOS tiles and the icon on them](#the-macos-icon-document), the [copies in the Godot projects](#copies-in-the-godot-projects), and nothing else. The project's MIT licence does not grant rights to the original game's emblem; the game and its marks
belong to their owners.

## Provenance

- Source: a high-quality picture of the emblem supplied by the owner, recoloured into a layout input.
- Drawing: Codex image generation (`gpt-6.1-sol`, reasoning effort `medium`), 2026-11-28: the wheel of an earlier
  candidate with the blue shape drawn as woven steam (candidate H2, 1254 x 1254).
- Ground removal: cut from that output without repainting (alpha from the distance to the dark ground, the wheel's
  outline fitted as straight edges and arcs), then reduced to 1024 x 1024.
- SHA-256: `9fafdf042929e2f0d2fd4c9094e6646f47e5ed54f7291ec6e35d58ebc012e8f4`

## The macOS icon document

[`AppIcon.icon`](AppIcon.icon/icon.json) is an Icon Composer document (ARC-DEV-3468, ARC-DEV-3472). The macOS packages show the wheel on a
tile from it ([packaging](../../docs/workflow/packaging.md#the-macos-icon-in-the-systems-styles-arc-dev-3472)); Windows keeps the
transparent icon.

| Layer | File | Shown |
| --- | --- | --- |
| Wheel | `wheel.png`, not committed: the builder copies `steamwoven-icon-1024.png` under this name | always |
| Tile | `Assets/tile-parchment.png` | every icon style but Dark |
| Tile | `Assets/tile-iron.png` | the Dark icon style |

- The tiles are not derived from any picture: [`make_tiles.py`](make_tiles.py) calculates them (noise, fibres, scratches, light from
  the upper left). The owner chose them on 2026-12-30 and extended the exception to them and to the icon on them.
- SHA-256: parchment `a5fb53646eb4718f256092dd624944e5a6ef8269eb57351aa59a530b1916d030`, iron `a58adcbcc7675d53e7f05134b4392b20234096cc16073a2c680aa79192510e78`
- To open the document in Icon Composer, copy it elsewhere and add the wheel as `Assets/wheel.png`.

## Copies in the Godot projects

`src/Arcanum.Godot/ProjectArt/` and `tools/terrain-viewer/Godot/ProjectArt/` hold the same two copies (owner decision
2026-12-30, ARC-DEV-3467, [use](../../docs/workflow/packaging.md#what-makes-the-package-different-from-a-developer-build)):

- `icon.png`: the file of the repository root, below.
- `splash.png` (1600 x 1600, the icon at 896 x 896 in the middle, transparent margins), SHA-256
  `ce65a3f536fbaeedc7ed241f8b65f9b80728f696143df1f3e2899aee968a035f`:

  ```sh
  magick assets/app-icon/steamwoven-icon-1024.png -filter Lanczos -resize 896x896 -background none -gravity center \
    -extent 1600x1600 -strip -define png:compression-level=9 -define png:exclude-chunks=date,time PNG32:splash.png
  ```

## Copy in the repository root

[`icon.png`](../../icon.png) (384 x 384, RGBA, transparent ground) is this icon made smaller, not redrawn. Orca shows it
as the project's icon (owner request 2026-12-26, ARC-DEV-6093, [#6093](https://github.com/Simarglok/arcanum-steamwoven/issues/6093)).
Orca takes a picture of at most 262144 bytes; the 512 x 512 copy was 267093 bytes, so the copy is 384 x 384. Packaging
does not use it.

- Made with ImageMagick 7.1.2-35 from the repository root:

  ```sh
  magick assets/app-icon/steamwoven-icon-1024.png -filter Lanczos -resize 384x384 -strip \
    -define png:compression-level=9 -define png:exclude-chunks=date,time PNG32:icon.png
  ```

- SHA-256: `ac73380df0fc2690d7af4dfc5cf48fd0e837a22bde21d30126f3fcf4a69b1a90`

## Local files

Briefs, raw outputs, the other candidates and the cutting script stay local in the task's image archive.
