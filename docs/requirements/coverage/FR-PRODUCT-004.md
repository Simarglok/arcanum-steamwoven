# [FR-PRODUCT-004](../content-product.md#fr-product-004) — Legacy and a future upscale share one world

Status: Partial — in the viewer

## Implemented

The HD pack format (ARC-DATA-014), the HD path for characters, objects, walls and ground with a per-frame fallback (ARC-RENDER-014/016; dormant since ARC-RENDER-2175, owner decision 2026-11-15: under HD the world draws Legacy unless the developer variable `ARC_HD_WORLD_SPRITES=1` is set), the Legacy/HD switch with no effect on the session snapshot (ARC-UI-006), a before/after view (ARC-RENDER-015);

the `interface` slice with the slice's own alpha and the interface ART key, import of local interface redraws into the pack (fitting, lock, Legacy alpha with a smoothed edge ARC-UI-111; ARC-DEV-242), premultiplied HD textures of the character window and gray HD spell icons without a Legacy substitution (ARC-UI-114);

drawing in the viewer (a separate "HD interface" row on the Game page, Off by default, ARC-UI-095; since ARC-UI-2174 the one HD Off/On launcher row, the `hd` line, covers it together with the relit lighting; `InterfaceHd`, `HdInterfaceTexture` with the Legacy size, tiles at the sides of bands wider than 4:3 are written but switched off in ARC-UI-096: without their own side art the world is visible at the sides of the bands; ARC-UI-089);

filtered minification of the HD interface below 4× (trilinear mipmaps through the `CanvasTexture` of each HD frame, over the Nearest parent; Legacy frames and fonts stay Nearest) is done in ARC-UI-112; for the world HD path (bodies, objects, walls, ground) minification below 4× is not done; import of a frame with an alpha mask (`alphaMask`/`ellipse` in the plan, the `masked` mode of the pack record), so that a button keeps only the circle without pieces of the frame and corners of the original, is done in ARC-UI-113.

Bitmap font text (ARC-DEV-361): local 4× glyph coverage frames (`tools/hd_font`, ARC-DEV-355) enter the pack as ordinary `interface` records with the `masked` mode (the `coverage` mode of the importer plan, `hd_pack.py fonts-plan`; the pack format did not change), and `AreaArtFontFace` draws the Coverage-mode glyphs from them when HD interface is on, in the same Legacy-size rectangle and with the same integer advances (bilinear without mipmaps since ARC-UI-145, trilinear mipmaps before);

a glyph without a record, the Additive/Multiply modes and a switched-off HD draw the Legacy frame; the frames were added to the installed pack on 2026-11-11 (manifest 478fbb920b80 → fce5572c2e77, 1113 records, iCloud copy updated); how they look in the windows has not been checked by eye.

The main menu windows with a table background (main, Single Player, New Game, the in-game menu) draw the pack's 16:9 `main-menu-16x9.png` with the HD option on, in every layout, and the 4:3 table-scene art otherwise (ARC-UI-122, ARC-DEV-344; dropped by ARC-UI-3003 and restored by ARC-UI-3483, owner decision of #3483);

the Options window and the windows with their own art stay as they are.

The HD pack source is chosen by the HD pack row of the settings window (ARC-DEV-350): by default Auto takes the iCloud folder if it exists on the device and the pack in it is intact and downloaded (online-only files are not read), otherwise the installed copy; Game and Custom set the source explicitly.

## Left

The kit of the Steamwoven interface is unfinished ([#2446](https://github.com/Simarglok/arcanum-steamwoven/issues/2446) with [#3544](https://github.com/Simarglok/arcanum-steamwoven/issues/3544), [#3545](https://github.com/Simarglok/arcanum-steamwoven/issues/3545), [#3546](https://github.com/Simarglok/arcanum-steamwoven/issues/3546)), as are the HD town maps ([#3179](https://github.com/Simarglok/arcanum-steamwoven/issues/3179), [#3180](https://github.com/Simarglok/arcanum-steamwoven/issues/3180)).

The pack can only be built by the owner: the build commands are deferred; another device installs the archive of it (ARC-DEV-6658) ([#2362](https://github.com/Simarglok/arcanum-steamwoven/issues/2362)).

World sprites in HD are out of the plan (owner decision 2026-11-15).

## Documents

[HD contract](../../rendering/hd-presentation-contract.md), [HD pack](../../formats/hd-pack.md), [HD path](../../rendering/terrain-viewer.md#hd-render-path-arc-render-014), [decisions](../../architecture/decisions.md)
