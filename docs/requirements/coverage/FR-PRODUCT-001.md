# [FR-PRODUCT-001](../content-product.md#fr-product-001) — Modern resolutions, HiDPI and a readable UI

Status: Partial — in the viewer

## Implemented

Display lab: resolutions, scale, window modes, layout.

The viewer's game windows are drawn by the original's layout on an 800×600 screen with the window scale; interface bands wider than 4:3 stay in the center (ARC-UI-096); the `launcher` line of `arcanum.cfg` stores the window mode and the monitor (`LauncherDisplay`); the launcher screen lists the attached monitors when there are two or more, and the game opens on the chosen one, fullscreen or as a window inside its usable area;

one that is not attached falls back to the system's choice and stays stored (ARC-UI-5789, `LauncherMonitors`, `LauncherMonitorsTests`; two real monitors are a step of the owner's recheck list); the HD interface pack also holds redraws of the portrait bitmaps (entry kind `portrait`, [format](../../formats/hd-pack.md#portrait-entries-arc-ui-2865)), which every portrait draw site shows at the bitmap's own size when the HD setting is on and falls back to the BMP per file (ARC-UI-2865).

The same pack holds redraws of the world-map bitmaps (entry kinds `worldmap` for the 64 tiles and `map-zoomed`, [format](../../formats/hd-pack.md#world-map-entries-arc-render-3079)): the window draws a tile or `Map_Zoomed` of the pack's size (x4: 1000 and 1460 pixels) into the original's 250 × 250 and 365 × 365 rectangles, with its dots, hover box and clicks unchanged, and the original pixels without the HD setting or an entry (ARC-RENDER-3079; the picture itself, the 64 tiles and `Map_Zoomed` at 4x, is installed in the local pack by ARC-RENDER-3065, [#3065](https://github.com/Simarglok/arcanum-steamwoven/issues/3065)).

And the town-map tiles (entry kind `townmap`, one per tile of a town rendered by our engine at scale 1.0, 256 × 128 at the 4× pack, [format](../../formats/hd-pack.md#town-map-entries-arc-render-3106)): the town map draws a tile's redraw into the original's 64 × 32 grid from the area copy of the window's device scale, and the original BMP tile without the HD setting or an entry (ARC-RENDER-3106; Ashbury is staged, the other towns are [#3107](https://github.com/Simarglok/arcanum-steamwoven/issues/3107)).

ARC-UI-3143, ARC-UI-3142 ([#3143](https://github.com/Simarglok/arcanum-steamwoven/issues/3143), [#3142](https://github.com/Simarglok/arcanum-steamwoven/issues/3142)): the launcher has no generated-interface row and the settings file no longer writes the `generated interface` line (an old line reads without error and stays in the file);

HD On is the Steamwoven interface, drawn from the HD pack's frames of the original art where the kit lacks a part (the generated chrome is removed), HD Off the Original look; the World zoom row is shown with HD On.

The Original look and the Steamwoven interface are one centred 4:3 composition at any window size (ARC-UI-2936, -2890), fullscreen is the default (ARC-UI-2771), the launcher fits 1280 × 800 (ARC-UI-3432) and no text is under 9 px on the handheld size (ARC-GPAD-1377, ARC-UI-1462).

Status raised by ARC-RES-5366: the viewer is the host now.

## Left

The launcher names monitors on macOS and Windows (ARC-UI-5796, `LauncherWindowsMonitorsTests`); elsewhere the list says "Monitor N". Two real monitors on Windows are a step of the owner's recheck list.

Smoothness at fractional scales is [#3025](https://github.com/Simarglok/arcanum-steamwoven/issues/3025); readability on a real handheld screen is [#1174](https://github.com/Simarglok/arcanum-steamwoven/issues/1174); the kit parts of the Steamwoven interface still missing are the epics [#3544](https://github.com/Simarglok/arcanum-steamwoven/issues/3544), [#3545](https://github.com/Simarglok/arcanum-steamwoven/issues/3545) and [#3546](https://github.com/Simarglok/arcanum-steamwoven/issues/3546).

## Documents

[Display lab](../../input/display-ui-validation.md)
