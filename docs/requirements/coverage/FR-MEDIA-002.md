# [FR-MEDIA-002](../ui-media-lifecycle.md#fr-media-002) — Scripted slides, death, endings and credits

Status: Implemented

## Implemented

Slide shows of all three types (ARC-RENDER-1171).

The hero's death as in the original (ARC-UI-026, checked against the exe, PD1–PD9): after 5 s the windows close (an open menu closes, and the death comes again after 0.3 s), a 2 s fade-out, the default death slide from `rules\slide.mes` of the installed game (picture `slide\death.bmp`, voice from `sound\speech\slide\`, `DwarvenMusic.mp3` under the slides, fade-in and fade-out of 2 s each), the slide ends with the voice, a key or a mouse button, Escape breaks the show;

then a reset of the game to the starting scene and the main menu opened again, which fades in.

In Steamwoven mode, if the dead hero has a save, over the faded-in slide the original's common yes/no window (art `DialogueBox`, buttons `Lil_Accept` and `Lil_Cancel`, font `Flare12Font`, checked against the exe, DB1–DB4) asks whether to load the last save of this hero: "Yes" (Y, Return, check mark) loads it, like F8, while the slide fades out, and the game fades in;

"No" (N, Escape, cross) fades out the slide and resets the game; without a save of this hero the show and reset are as in the original (ARC-UI-028, owner decision ARC-WORLD-120; the Original mode does not ask).

The 5 s count from the end of the hero's dying goal (31), which lasts while its fall plays (ARC-COMBAT-1741; the original's UI callback is the goal's last node, PD1).

The cover (fade, slides, the yes/no window) is a frozen frame (TL25): the session clock does not run and the pause is not raised (ARC-DEV-126, MIG12 S7).

ARC-RENDER-1171 (SS1–SS6): the slide scripts run: the death's slide comes from script 998 (slide 2 with global flag 2632, else slide 0), the end game (script action 132, 50 ms later; script 997 and the ending scripts 2921–2928 queue the slides by flags and quest states, no default slide, then the death's reset and menu fade-in, no load box) and the main menu's Credits button (script 999: slides 45 to 55, then the screen fades back in over the menu, no reset) use the same show loop;

queue slide (131) and end game (132) are script actions (set S58).

ARC-RENDER-1879: the ending path is walked on the installed data by the smoke stage `slides` (Kerghan's dying script 2863 through the dying run, its movies 2 and 5 through the real decoder, the end-game show of script 997's queue with the installed pictures, fades and voices, the reset and the menu fade-in) and the opt-in test `AreaEndingScriptsRealDataTests` (2863 and 3061).

ARC-RENDER-2197: the stage also walks three more endings (the use script 2862 used with its item, with flag 2053: slide 3; the end game with flag 2632: slide 1 and with flag 2050: slide 4) and the opt-in test `AreaEndingQueuesRealDataTests` pins the queues of fifteen flag and quest-state sets down the chain 997 → 2928 → 2927.

ARC-RENDER-2660: a fifth ending walks a multi-slide chain through the viewer (quest 1058 completed and flag 1016: slides 6, 10, 20, 33, 39, 44) from Kerghan's dying script 3061; the other chain rows stay pinned by the opt-in test only. the hero's bloody dying animations (17, 18 and 19 by the killing blow) are played by the human bodies (ARC-COMBAT-1793) and by a monster body whose species has the ART (ARC-COMBAT-1865), else the hero falls plain (7).

Evidence: smoke stage `slides`, `AreaEndingScriptsRealDataTests`, `AreaEndingQueuesRealDataTests`.

## Left

None.

The endings reached by playing the whole game are checked by [#4341](https://github.com/Simarglok/arcanum-steamwoven/issues/4341).

## Documents

[Viewer](../../rendering/terrain-viewer.md#hero-death-arc-ui-026), [ledger PD1–PD9](../../research/ledger/ui-audio.md#hero-death-arc-ui-026), [SS1–SS6](../../research/ledger/ui-audio.md#slide-shows-end-game-credits-and-the-queue-arc-render-1171)
