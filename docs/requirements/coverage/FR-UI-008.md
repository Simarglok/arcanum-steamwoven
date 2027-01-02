# [FR-UI-008](../ui-media-lifecycle.md#fr-ui-008) — In-play menu, modal guard and consistent pause

Status: Implemented

## Implemented

The Menu pause only with the Esc menu open and its save and load lists (ARC-DEV-126, MIG12 S7, GQ3 A, TL23): a dialog, inventory, sheet, barter, log, schematics, reading, world map, palette and error report do not pause, the world runs behind them; modal windows block only the hero's input, the dialog's interlocutor and the merchant stand still.

The in-game menu on Escape (ARC-UI-012, checked against the exe, SF1–SF2): the original's window Save Game, Load Game, Quit, Continue, and on another's turn in a turn-based round Quit and Continue; the Quit question is in the original's dialog box (ARC-DEV-334, DB1–DB4); the menu is modal (the world is paused), Escape and Continue return to the game;

Escape opens it on the key's release, as the main loop does (ARC-INPUT-1124, 0x401705; a press alone opens nothing; the menu windows' own Escape, the quit box's and the save lists' act on the release too, ARC-INPUT-2647, SF6; so do the quit box's Return, the save lists' Up, Down, Return and Delete and the options window's O key, ARC-INPUT-2648);

Options opens the settings window (ARC-UI-013, OP1).

ARC-UI-1111: the top strip's clock window ([clock](../../rendering/terrain-viewer.md#clock-and-date-arc-ui-1111), GB8–GB12) shows the sky of the game time and the pointer entering it writes the time and the date into the message log (ARC-UI-6445); it opens no menu (the menu is Escape's, SF1).

The menu text in HD is sharper with ARC-UI-145 (the filter and the font tracing parameters, see FR-UI-001).

Over a dialog, the world map or a barter Escape opens the original's short menu (window 4, ARC-DEV-111).

ARC-GPAD-1375: while the gamepad interface plays, an open window (not a talk, ARC-GPAD-7129), target pick or radial raises the same pause outside a turn-based round ([rules](../../input/controller-schemes.md#pause-holds-and-sticks-arc-gpad-1375)); with the mouse and keyboard only the Esc menu pauses.

Evidence: smoke stage `menu`, `AreaMainMenuTests`.

## Left

None.

Reservation: the picture is not compared with the running original.

## Documents

[Lighting: controls](../../rendering/area-lighting.md#viewer-controls), [palette](../../input/diagnostic-palette.md), [Controller schemes experiment](../../input/controller-schemes.md) (epic #1371).
