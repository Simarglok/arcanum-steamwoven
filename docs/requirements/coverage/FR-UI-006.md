# [FR-UI-006](../ui-media-lifecycle.md#fr-ui-006) — Available gameplay, video, text and audio settings

Status: Partial — in the viewer

## Implemented

The original's settings window (ARC-UI-013, checked against the exe by two readings, OP1–OP8) from the main menu and the in-game menu: the Game, Video and Sound pages with the game's texts; difficulty (reaches the session), the default combat mode (real time, turn-based or fast turn-based, through the hero's toggle; ARC-COMBAT-5427: the settings file's `turn-based` and `fast turn-based` lines, the fast one makes the hero's turn in place instant in its own turn of a round, and its walk covers the tiles at once: ARC-COMBAT-5524; an NPC's and a follower's too, outside combat mode also without the option: ARC-COMBAT-5628), auto attack, Always Run, the level and speed of floating text (Video, ARC-UI-021), the Combat taunts line (Video, ARC-AI-1527, default on: the followers' comment at the end of a hit), the Follower Skills line (Game, ARC-COMBAT-1777, default on, the settings file's `follower skills` line: OH4), the Violence Filter (Game, ARC-UI-1737: no pool of blood, the fall-down for every death, the clean hit effect index) and Brightness (Video, ARC-UI-1737: the final colour multiply 1.0 + 0.1 × value, 0–9, over the whole picture) and the Effects/Voice/Music volumes 0–10 change at once (lists cycle, sliders go to the edge);

the Rules row (ARC-UI-014) switches the Steamwoven/Original rules mode in the game and saves it in the launcher settings; the launcher screen (ARC-UI-014) chooses the game folder, the mode and, with two or more attached, the monitor (ARC-UI-5789); the HD pack row (ARC-DEV-350: Auto/Game/Custom) chooses where the game takes the HD pack from (by default the iCloud folder, if it is on the device and the pack in it is fully downloaded, otherwise the installed copy; Custom opens a folder dialog), it takes effect from the next launch;

the HD row (ARC-UI-2174: one Off/On value for the interface art, fonts and relit lighting, replacing the HD graphics and HD interface rows of ARC-UI-089 and ARC-UI-095; ARC-UI-2221: the H key and the palette action toggle from the run's value, not from the canvas profile; ARC-UI-6534: they work only in a run started with HD On and save nothing).

In the palette: Always Run, three volumes, Legacy/HD, zoom, input axes and sensitivity.

ARC-GPAD-1374, ARC-GPAD-1463: the Controls line (Pad Interface, Original Windows; [ARC-GPAD-6626](../../input/controller-schemes.md#the-gamepad-interface-arc-gpad-6592)) and the Prompt style line of the page Controls, project lines saved with the game settings and switched at run time with no restart; the page also holds the pad's pause, holds and stick sliders (ARC-GPAD-1375, [page](../../input/controller-schemes.md#pause-holds-and-sticks-arc-gpad-1375)).

Text Duration sets how long a text bubble stays (ARC-UI-1997), and the violence filter, brightness, combat taunts, automatic weapon switch and follower skills have their lines and readers (ARC-UI-1737, ARC-AI-1527, `AreaGameOptions`).

## Left

**Fast Turn Based** covers the hero alone: an NPC still walks tile by tile where the original jumps ([#5628](https://github.com/Simarglok/arcanum-steamwoven/issues/5628)).

A choice of module is not offered (no issue; one module is supported).

Reservation: the picture is not compared with the running original.

## Documents

[Settings window](../../rendering/terrain-viewer.md#options-window-arc-ui-013), [palette](../../input/diagnostic-palette.md), [interface sounds and volume](../../audio/interface-sounds.md), [Legacy/HD](../../rendering/terrain-viewer.md#visual-profile-setting-and-toggle-arc-ui-006), [Controller schemes experiment](../../input/controller-schemes.md) (epic #1371).
