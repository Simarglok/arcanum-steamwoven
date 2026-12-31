# [FR-LIFECYCLE-004](../ui-media-lifecycle.md#fr-lifecycle-004) — User settings versus save-bound state

Status: Implemented

## Implemented

Settings outside saves: input and zoom, Always Run, volumes, HD Off/On (the one `hd` line, ARC-UI-2174); the separate rendering thread (experimental, off by default, a launcher line applied by one restart, ARC-RENDER-3420; not applied with Metal on macOS, ARC-DEV-4696, nor with OpenGL, so not on Windows, ARC-RENDER-6655); difficulty, turn-based mode and auto attack of the settings window (ARC-UI-013, the original's names and defaults, saved on change);

the rules mode is a setting, not snapshot state.

**One settings file (ARC-UI-1130):** `user://arcanum.cfg`, in the original's `name=value` format (ledger OP8, OP9; `ArcanumConfig`): the original's settings keep its names (`difficulty`, `turn-based`, `auto attack`, `always run`, `text floaters`, `float speed`, the three volumes), the project's have project names (`hd interface`, `generated interface`, `hd pack`, `hd pack path`, `visual profile`, `launcher`);

a missing line or an out-of-range value reads as that setting's default alone; a save changes its own lines only, through a temporary file and a rename; the earlier files (`game_settings_v1.json`, `audio_volumes_v1.json`, `always_run_v1.json`, `visual_profile_v1.json`, `launcher_v1.json`) are moved in once and left untouched.

The launcher settings (ARC-DEV-046), the `launcher` line: the game folder, launcher display, rules mode, the screen at startup, debug mode (ARC-DEV-050, off by default); writing is atomic, unknown keys are kept, a file of another schema is not overwritten (except by the reset on the launcher screen);

the rules mode from there is applied on every ordinary launch (ARC-UI-014).

The HD, HD pack and generated interface rows (ARC-DEV-350, ARC-UI-095, ARC-UI-2174) are on the launcher screen before the game starts (ARC-UI-143), removed from the settings window (ARC-UI-146): the `visual profile`, `hd interface`, `generated interface`, `hd pack` and `hd pack path` lines, saved at once, the launcher reset does not touch them.

The skip of the start-up movies (ARC-UI-3453, off by default) is a `launcher` line setting too.

Evidence: `AreaGameOptionsTests`, smoke stage `options`.

## Left

None.

The settings are written at once, not at exit.

## Documents

[Rules modes](../../world/rule-modes.md), [palette](../../input/diagnostic-palette.md)
