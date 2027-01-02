# Pictures of the README

ARC-DEV-7056, [#7056](https://github.com/Simarglok/arcanum-steamwoven/issues/7056). The pictures of the [README](../../README.md) and of [the new look in pictures](../../docs/player/new-look.md), made
small for the web: WebP, at most 1600 wide, none over 700 KB, together at most 3 MB. No package takes this folder.

## Frames of the game

**An exception with bounds.** Nothing of the original game lies in this repository, apart from the [app icon](../app-icon/README.md) and the frames in this table
([owner decision 2027-01-01](../../docs/architecture/decisions.md)). They may be used in the README, its page of pictures and the announcement, and nowhere else. At most
eight, of our own build, without HD, of play that gives away no turn of the story, without a personal name, path or debug text. A new frame takes the place of an old one.

| Picture | What it is |
| --- | --- |
| `town-day.webp`, `town-night.webp`, `trade.webp` | Frames of the build as it is, with the mouse interface |
| `play-wood.webp` | Frame of the build of 2027-01-01, with the gamepad, before the strip and the bars of [#7028](https://github.com/Simarglok/arcanum-steamwoven/issues/7028) |
| `play-glass.webp` | The same with the theme Dark Glass, before its blue accent |
| `bag-wood.webp`, `talk-wood.webp`, `round-glass.webp` | **Designs** of [#6629](https://github.com/Simarglok/arcanum-steamwoven/issues/6629): a frame or item pictures of the game with parts of the new look. The speaker's name and the words of the talk are our own example |

The art seen in them belongs to the owners of *Arcanum: Of Steamworks and Magick Obscura*. The project's MIT licence **does not cover** these eight pictures and gives no right to use them.

## Everything else

| Picture | Source |
| --- | --- |
| `banner.webp`, `steam-a.webp`, `steam-b.webp`, `steam-c.webp` | Our [pictures for a Steam library](../steam-library/README.md), made smaller and put side by side |
| `launcher-wood.webp`, `launcher-glass.webp`, `launcher-screen-wood.webp`, `launcher-question-wood.webp` | Frames of the [launcher](../../docs/ui/console-interface/launcher-look.md) as it is, from its self-test (`ARC_LAUNCHER_PROBE=shots`, in glass with `ARC_PAD_THEME=glass`), with HD off on the first page. Nothing of the game is in them; folders and dates are examples |
| `launcher-installing-glass.webp`, `logbook-glass.webp` | **Designs** put together by the scripts of the [kit of parts](../../docs/ui/console-interface/look.md#making-the-parts) from the layouts that lie with them. |
| `sheet-wood.webp`, `sheet-glass.webp` | **Designs** by the same scripts, of the places and numbers of the running game. They hold no picture of the game. The help text is ours; the names of the numbers and of the ready-made hero are those the game uses |

They are the project's own work under the [MIT licence](../../LICENSE); what holds for the paintings in series B and C is in the [note of that folder](../steam-library/README.md#licence).

## Make them again

A frame comes from a capture of our own build with HD off, at 1920 × 1080 (`trade.webp` at 1280 × 800, and it is not enlarged); the accepted captures stay in the image archive of ARC-DEV-7056 (those of the launcher: ARC-UI-6420 and ARC-UI-7054), outside git. Each picture is then made small:

```sh
magick SOURCE.png -resize 1600x -strip PNG:- | cwebp -q 80 -m 6 -sharp_yuv -o NAME.webp -- -
```
