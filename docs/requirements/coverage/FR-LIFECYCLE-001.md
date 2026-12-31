# [FR-LIFECYCLE-001](../ui-media-lifecycle.md#fr-lifecycle-001) — Start, new session, continuing the latest save and exit

Status: Implemented

## Implemented

`./arcanum setup` finds the installation, `./arcanum area`/`map` launches the viewer with a new session, with `--hero` with a premade hero; it works on any installation (ARC-DEV-015); the main menu with `--main-menu` (ARC-UI-011): a new game with a premade hero, "Last Save" (the newest save), load, exit;

with ARC-UI-012 `./arcanum area` opens the main menu on an ordinary launch (`--no-main-menu` or `--hero` without the menu; a build older than the menu is rejected with a hint); return to the menu from the game (SF3): Quit with confirmation loads the starting scene again with a fresh session, as at launch, and opens the main menu, saves are not touched;

a new game from any scene goes through the starting scene; a launch without arguments (the player's build) opens the launcher screen (ARC-UI-014) before the main menu on the first launch, a missing folder, a changed installation, "show always" and on request (`--launcher`, Shift): the game folder, the rules mode, Play, settings reset, exit;

the player's build for macOS (`./arcanum package mac`, ARC-DEV-047) launches this way without arguments and shows the build commit in the launcher and the menu; the build for Windows 11 x64 (`./arcanum package win`, ARC-DEV-048) is built the same way and has been started on one Windows 11 device, a handheld PC; a close request (Cmd+Q, Alt+F4, the close button) asks the original's quit question (message 5100) before the program ends, and a held Cmd+Q quits without it (ARC-DEV-2270, [viewer](../../rendering/terrain-viewer.md#quit-question-arc-dev-2270)).

The stored window mode and monitor apply at start (ARC-UI-2771, ARC-UI-5789).

Evidence: `LauncherSettings` tests, smoke stages `launcher` and `menu`.

## Left

None.

When the starting scene fails to load, an error screen stays where the original ends the game: a deliberate difference.

## Documents

[Launcher](../../workflow/local-development.md#project-launcher)
