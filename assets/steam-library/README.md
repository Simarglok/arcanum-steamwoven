# Pictures of Steamwoven for a Steam library

ARC-UI-7042, [#7042](https://github.com/Simarglok/arcanum-steamwoven/issues/7042). Three series of our own pictures. The sizes, the owner's choice and the
fourth series, which is made on the player's device, are on [the page](../../docs/ui/steam-library-pictures.md).

| Series | Folder | Made |
| --- | --- | --- |
| A, inlaid town (**the default**) | [`inlaid-town/`](inlaid-town) | By script, from the town of the launcher's first page |
| B, city under woven steam | [`woven-city/`](woven-city) | Generated painting, our cut and lettering |
| C, the steam loom | [`steam-loom/`](steam-loom) | Generated painting, our cut and lettering |

| File | Size | Use |
| --- | --- | --- |
| `tall.png` | 600 × 900 | Tall cover |
| `wide.png` | 920 × 430 | Wide cover |
| `hero.jpg` | 3840 × 1240 | Background, without text. JPEG to keep the repository small |
| `banner.jpg` | 1920 × 620 | The background with the name on it, for the README and announcements |
| [`logo.png`](logo.png) | 1280 × 450, clear ground | The name, one for all series |

The icon of every series is the [app icon](../app-icon/README.md). No copy of it lies here.

## Make them again

```sh
python compose.py OUT
```

It needs Python with Pillow, NumPy and SciPy and takes about a minute and a half. [`town.py`](town.py) draws the name and the town with the scripts of the
[launcher's look](../../docs/ui/console-interface/look), so a change to the letters or the town there changes them here. [`compose.py`](compose.py) cuts the
pictures, darkens the ground under the name and lays the name over them.

## Where they come from

- **Nothing of the original game** was read, traced or sent, by the scripts or to the generator. The app icon is the one exception, and it is not in these pictures.
- **Name and town:** our own numbers, no font and no picture.
- **Paintings** of B and C ([`paintings/`](paintings)): Codex image generation, model `gpt-6.1-sol`, reasoning effort `medium`, 2027-01-01. Seven pictures were made in two batches.
- **Prompts:** [`prompts/`](prompts). `NAME.txt` made the painting. `NAME.repair.txt` changed a few places of it, with our own first painting as the only picture sent. They name no game, studio, character or artist.
- **After the generator:** the paintings are kept as JPEG, quality 95. `compose.py` mends one nozzle of the loom (`mend`).
- The generator made no letters. All lettering is ours.

## Licence

The scripts and series A are under the project's [MIT licence](../../LICENSE). For the paintings the same holds as far as the project has rights in generated
pictures; what the generator's terms say is in the [third-party notices](../../THIRD-PARTY-NOTICES.md#what-openais-terms-say-about-the-pictures). The licence gives no rights to the name of
the original game, which belongs to its owners. Steamwoven is an independent project and needs the player's own copy of that game.
