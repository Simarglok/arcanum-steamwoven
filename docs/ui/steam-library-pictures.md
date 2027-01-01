# Pictures for a Steam library

ARC-UI-7042, [#7042](https://github.com/Simarglok/arcanum-steamwoven/issues/7042), epic [#1174](https://github.com/Simarglok/arcanum-steamwoven/issues/1174).
A game that is added to Steam by hand has no cover and no background until somebody gives it some. This page says which pictures Steam takes and how
pictures are cut from the player's own files.

**Scope:** sizes, file names, our own series and a rule. **Not ready:** nothing puts the pictures into Steam yet ([#7043](https://github.com/Simarglok/arcanum-steamwoven/issues/7043)). Series D is [made by the launcher's code](#how-the-launcher-makes-them), but no page of it asks for it yet.

## The choice

Owner decision 2027-01-01, relayed by the coordinator and confirmed by the owner in the task's own session: «Я бы сейчас оставил все 4, и версию A по умолчанию - она такая же как лаунчер. Перед установкой в Steam предпросмотр и выбор в лаунчере».

| Series | Idea | Where it lies |
| --- | --- | --- |
| A, **the default** | The inlaid town of the launcher's first page | [`assets/steam-library/inlaid-town/`](../../assets/steam-library/README.md) |
| B | A city whose steam weaves itself into cloth in the sky | `assets/steam-library/woven-city/` |
| C | A loom that weaves steam | `assets/steam-library/steam-loom/` |
| D | The game's own menu frame and engine | Nowhere in the repository: [made on the device](#pictures-from-the-players-own-game) |

The launcher shows all four before it adds the game to Steam, and the player chooses there (#7043).

## Sizes

Read on 2027-01-01 from Valve's page [Library Assets](https://partner.steamgames.com/doc/store/assets/libraryassets?l=english).

| Picture | Size | Asked of it |
| --- | --- | --- |
| Tall cover (library capsule) | 600 × 900 | Name easy to read on it; no other text |
| Wide cover (library header) | 920 × 430 | The same; shown among the recent games |
| Background (library hero) | 3840 × 1240 | **No text.** The middle 860 × 380 is never cropped, so what matters stands there |
| Logo (library logo) | 1280 wide, or 720 high, or both | Only the name, with a mark if wanted, on clear ground. Lies over the background |
| Icon | 256 × 256, our choice | The page names no size. Shown very small in the list of the desktop client |

## File names for a game added by hand

They lie in `userdata/<user>/config/grid/` of the Steam folder. `<id>` is the number Steam gives the added game.

| File | Picture | Source |
| --- | --- | --- |
| `<id>p.png` | tall cover | [steamgrid](https://github.com/boppreh/steamgrid), its README |
| `<id>.png` | wide cover | the same |
| `<id>_hero.png` | background. Ours is a JPEG, so whoever writes this file converts it | the same; `_hero` is also in the client |
| `<id>_logo.png` | logo | the same; `_logo` is also in the client |
| `<id>.json` | place of the logo | keys read in the client's own script; **the file name is not confirmed** |

The place of the logo is `{"nVersion": 1, "logoPosition": {"pinnedPosition": "BottomLeft", "nWidthPct": 50, "nHeightPct": 50}}`. These are the client's own
default values (client of macOS, read 2027-01-01). Other places are `UpperLeft`, `UpperCenter`, `CenterCenter` and `BottomCenter`. Series A, B and C keep `BottomLeft`: B and C are
darkened there for the name.

None of these names was tried in a running client here. Whoever writes the files checks them there first.

## Pictures from the player's own game

This is series D. The rule is ours, the pictures are not. They are made on the player's device from the files of their own game and stay there: **never in git, in a package, in a
release, in a pull request or in the README.** Only our name and the app icon are laid over them.

| Picture | From the HD pack | Without an HD pack | Cut, in parts of the source |
| --- | --- | --- | --- |
| Tall cover | `main-menu-16x9.png` | `art/interface/mainmenuback.art`, 800 × 600 | Whole height, 2:3, middle at x 0.519 (0.515 without HD): the empty frame of the menu fills the cover. In it the app icon 262 wide with its middle at (286, 300), the name 344 wide at (286, 552); without HD both at x 300. Darkened at the right, so the lamp there is not cut |
| Wide cover | `splash/splash1-16x9.png` | `art/splash/splash1.bmp`, 800 × 400 | From the upper left corner, 0.72 of the height, without 0.005 of the width at the left, where the original has a dark strip. Darkened at the upper right; the name 430 wide at (672, 104) |
| Background | the same | the same | From 0.10 of the height; the whole width but 0.005 at each side |
| Logo | ours | ours | Pinned at `UpperCenter`, so the engine stays free |
| Icon | the app icon | the app icon | As it is |

- Places are pixels of the finished cover and mean the middle of the thing.
- The app icon on the tall cover is first cut to what is visible of it (all pixels that are not wholly clear), and that part is 262 wide.
- Darkening goes before the icon and the name are laid on. It is `dim` of [`compose.py`](../../assets/steam-library/compose.py): towards the colour (8, 4, 2), by `force × t × t × (3 - 2t)`. Here x and y run from 0 to 1 over the cover and `clip` keeps a value between 0 and 1:
  - tall: force 0.93, `t = clip((x - 0.945) / 0.02)`;
  - wide: force 0.66, `t = clip((x - 0.35) / 0.25) × clip((0.62 - y) / 0.3)`.
- A cut that is made larger is sharpened a little, as `cut` of the same file does.
- Both cuts of the start-up picture leave out its words "Loading Arcanum...".
- `splash2` is a magazine cover with a name of its own and `splash3` has its words at the top, so neither is used.
- Without an HD pack the background is enlarged 4.8 times and looks coarse.
- The files are found in the order of [content precedence](../research/content-precedence.md), and only read.

### How the launcher makes them

ARC-DEV-7058. `LauncherSteamPictures.SeriesD(module, pack, done)` is the one call for the page of #7043. It works beside the window and hands over the four files, or null
when the series is not offered. The rule and the drawing are `SteamSeriesD` and `SteamPictureCanvas`, without the engine; our name and the icon lie in the program.

- **Where:** `steam-pictures/series-d/` in the user folder: `tall.png`, `wide.png`, `hero.png`, `logo.png` and `made.txt`. All PNG, so the background needs no conversion.
- **When again:** `made.txt` names what the files came from (the rule's number, the pack, the bytes of its two pictures and of the game's two) and the files themselves. Anything else there makes all four anew.
- **Two sources:** a picture the pack lacks, or that is broken there, is taken from the game. Only when the game's is missing or broken too is the series not offered: one line in the log
  names the file, and files of an earlier call are removed. A picture under 300 high, or of a shape the cuts do not fit, counts as broken.
- **Time:** about 0.7 s without and 1 s with the HD pack on the owner's Mac (release build, 2027-01-01), plus the opening of the game's archives.
- **Against the sheets of #7042:** the covers are the same. The sheets' background reached the right edge of the source; here it ends 0.005 before it, as the table says.
