# [FR-MEDIA-001](../ui-media-lifecycle.md#fr-media-001) — Starting and playing movies

Status: Partial — in the viewer

## Implemented

The movie player (ARC-RENDER-1170): the installed Bink movies of the movie table `movies\movies.mes` are decoded by `ffmpeg` as a separate program: the project's own build inside the macOS and Windows packages (ARC-DEV-5788; its start is checked on the packaged macOS app), before it `ARC_FFMPEG`, after it the search path or the usual install folders (nothing is linked, no decoded frame is written to disk);

a movie screen covers the window with the frame centred and scaled, the audio plays from the chosen track (movie 4 has two), any key press ends a movie, the game clocks stand still (a frozen frame, TL25) and the scene and menu sounds stop for it; a missing decoder, table or file plays nothing and the caller goes on.

Movies play only in the game build (a packaged build) and in the smoke stage `movies` (owner 2026-11-12, ARC-RENDER-1242); the source viewer and the other smokes play none, and View Intro is then hidden with the reason.

Callers: the start-up before the first menu (the Sierra and the Troika logo by path, the loading picture, then movie 8; played in full, a key skips a movie), the main menu's View Intro (movies 1 and 7, the button is shown only when this is the game build and a decoder and the table are found) a new game's start (movies 1 and 7) and, since ARC-SCRIPT-1241, script action 103 (`fade`: the dialog, use, tile, sector and dying scripts jump the game clock by its seconds and the viewer plays its movie with the audio track operand; see [Bink movies](../../research/bink-movies.md) section 7 for the scripts that reach it).

The header numbers of all eight installed movies and the two tracks of movie 4 are checked by an opt-in real-data test; the smoke stage `movies` runs the player on generated test movies, the start-up queue and the refusal outside the game build.

The movie lock (ARC-UI-3604): the playback locks the session's music and ambience for the length of a movie queue and unlocks them when it ends (`LockSound`/`UnlockSound`, ARC-WORLD-040), so a scheme request is dropped and the world pair returns; combat music keeps playing, and a movie during combat loses the pre-combat pair in the Original setting only (SN40).

Also: the place change plan's movie steps (`ChangeOfPlaceStep.PlayFirstMovie`/`PlaySecondMovie`).

ARC-UI-3453 (owner request 2026-11-27): the three start-up movies can be skipped by a launcher checkbox (off by default) or the `--skip-startup-movies` argument; checked by the launcher self-test and the `movies` stage.

ARC-UI-3501 ([start-up loading picture](../../research/startup-loading-picture.md)): between the second logo and movie 8 the viewer shows one of the installed `art\splash` bitmaps in the original's place on its 800 × 600 screen, picked by the original's saved `splash` rotation (not at random); it stays exactly while the start-up loading runs under it (ARC-UI-3507: the settings and the audio come before the logos, the HD pack choice, the world, the menu's art and the first load run under the picture; no minimum time, no key ends it), it shows without a movie decoder too and with the start-up movies skipped, and with HD interface art on the pack's 16:9 redraw `splash/<name>-16x9.png` is drawn, centred on black.

The logos and movie 8 play once a run before the first menu; the original's condition for movie 8 is only its table row (read, ARC-RENDER-1242), and a failed table read also skips the logos here (the original plays them by path without the table).

The game build's start (the three movies in full, then the menu) was watched once on the owner's Mac on a viewer stamped as a package, with the installed files (a manual run, not an automated check); the daily package build runs no movie (automated runs play none).

Action 103 is admitted (set S35) but Kerghan's dying scripts play movies 2 and 5 (ARC-RENDER-1879) and, since ARC-SCRIPT-2198, so does his dialog script 1105 under the dialog host (movies 2 and 3 and the end of the game from its ending lines; the dialog set holds loops, change script, disband, create item, call script and call-ex, and a transform of the speaker is refused whole, issue #2440);

the dialog host now runs call script, so 1092 → 1093 and 1108 → 1109 are admitted (their own gates are other issues); the Vendigroth use script 2862 is walked since ARC-RENDER-2197 (through the use host with its item; the use set admits float line, 23, for it; the screen's fade out and in is not drawn).

A movie locks the session's sound (ARC-UI-3604).

## Left

The movies were not yet seen and heard on a Windows PC ([#5624](https://github.com/Simarglok/arcanum-steamwoven/issues/5624)).

A teleport's own movie number is only logged; the installed scripts give none (no issue).

Reservation: the place and scale of the picture on the original's screen were not read.

## Documents

[Session sound](../../world/session-sound-runtime.md), [Bink movies](../../research/bink-movies.md)
