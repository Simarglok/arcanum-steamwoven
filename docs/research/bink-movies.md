# Bink movies: the movie list, the callers and the decoder options

Status: **Research**, work item ARC-RES-1108 (issue #1108, plan slice
[E7-r](../project/missing-systems-plan.md#e7-media-endings-and-credits), 2026-11-12). It unblocks
ARC-RENDER-1170 (issue #1170, E7-a: movie player, movie steps, View Intro). Docs only: no code, no decoder, no
video file or frame is in git.

Requirements: [FR-MEDIA-001](../requirements/ui-media-lifecycle.md#fr-media-001) (starting and playing movies);
FR-MEDIA-002 is E7-b and is not touched. The owner allowed an external LGPL dependency for the Bink read on
2026-11-10 ([decisions](../architecture/decisions.md), row "Missing systems work order"); the scope of the movie
player is still the owner's (issue #1170 carries `owner-decision`), so section 6 names the choice.

## Evidence discipline

- **Data (D)**: the installed retail 1.0.7.4 game (GOG layout). The numbers below are container header fields
  read from the ten `.bik` files and the 8 rows of `movies.mes`, and the operands of script lines read from the
  script files. Nothing but numbers and the file names the original itself uses is written here; no text, frame or
  sound of a movie.
- **Exe (E)**: the retail `Arcanum.exe` (SHA-256 `9bd80511…78d52`), read in the private Ghidra export
  ([toolchain](../workflow/toolchain.md#ghidra-text-export-arc-dev-377)): the functions 0x531530, 0x5317D0,
  0x40DEE0, 0x40DE70, 0x404810, 0x5445F0, the movie branches of 0x4D3460 and of the script action switch in 0x447220
  (case 0x67), the Bink import list and `binkw32.dll`'s header. Level F2 for the rows of section 3.
- **Web (W)**: FFmpeg's `libavcodec/bink.c` and `libavformat/bink.c` on its master branch, read on 2026-11-12 for the
  licence header, the accepted revisions and the audio flags; the status of Bink 2 from FFmpeg's issue tracker (a
  search, not a source read).
- **Not done:** no movie was decoded (no `ffmpeg` on the owner's Mac, and none was installed for this study), so
  "FFmpeg plays these files" rests on the header match of section 2 and on the decoder's documented revision list,
  not on a run. The licence reading is an engineering reading, not legal advice.

## 1. The movie list

`modules/Arcanum/movies/movies.mes` is the movie table: eight numbered rows, number 0 reserved ("the empty
non-movie to scripts"). The exe builds the path `movies\<name>` from the row and hands it to the content layer
(0x52F410), which resolves it like any resource. The two logo movies are not in the table: the exe names them by
path. This installation holds the files loose (`modules/Arcanum/movies/` and `data/TIGCache/movies/`; the logos are
also inside `arcanum3.dat`). **Ten files, 167 MB** ([data census](data-census.md) says 18 movies and 351 MB; those
figures were not reproduced here, the installation has ten).

| No. | File | Size (MB) | Frame size | Frames at fps | Length (s) | Audio tracks (ids) | Who plays it |
| ---: | --- | ---: | --- | --- | ---: | --- | --- |
| 1 | `00069.bik` | 27.3 | 720×346 | 1,460 at 15 | 97 | 1 (0) | View Intro; new-game start (first movie) |
| 2 | `51169.bik` | 5.4 | 800×400 | 302 at 15 | 20 | 1 (0) | scripts 1105 (line 89), 2863, 3061 |
| 3 | `91568.bik` | 6.5 | 800×400 | 363 at 15 | 24 | 1 (0) | scripts 1105 (line 92), 2862 |
| 4 | `02112.bik` | 41.2 | 800×400 | 2,100 at 15 | 140 | **2 (0, 1)** | script 1093 with track 1, script 1109 with the default track |
| 5 | `G0021.bik` | 8.2 | 800×400 | 414 at 15 | 28 | 1 (0) | scripts 2862, 2863, 3061 |
| 6 | `A0021.bik` | 43.1 | 800×400 | 2,432 at 15 | 162 | 1 (0) | script 1105 (line 101) |
| 7 | `01138.bik` | 26.8 | 720×346 | 1,371 at 15 | 91 | 1 (0) | View Intro; new-game start (second movie) |
| 8 | `50000.bik` | 3.9 | 800×600 | 171 at 15 | 11 | 1 (0) | start-up, before the first menu |
| — | `SierraLogo.bik` | 2.2 | 800×400 | 201 at 27.8 | 7 | 1 (0) | start-up (module init), by path |
| — | `TroikaLogo.bik` | 2.8 | 800×400 | 221 at 15 | 15 | 1 (0) | start-up (module init), by path |

(A comment in `movies.mes` labels number 2 as one character's death; treat it as a label of the file. What each
movie shows was not looked at.)

Header facts shared by all ten files: container magic `BIK` with revision letter **`i`** (a late Bink 1
revision), no alpha flag, one video stream, audio **44.1 kHz stereo** with the track flag word 0xE000 (stereo bit set,
the DCT bit clear, so the RDFT audio codec in FFmpeg's terms). The player library the exe loads, `binkw32.dll`
(263,168 bytes), carries a PE time stamp of April 2000 and exports the Bink 1 API; this matches the Bink 1 era.
Movie 4 is the only multi-track file: its two tracks carry the ids 0 and 1.

## 2. Where the movies are called

All calls go through one player; there is no other video path in the exe.

| Id | Caller | What it asks for |
| --- | --- | --- |
| MV1 | start-up 0x401000, right after the default module has loaded and before the first menu loop | movie 8, flags 8, default track. The only condition is its table row (read in ARC-RENDER-1242, section 7); the study itself had not read it. |
| MV2 | game-module init 0x4020F0 through 0x404810 | the two logo movies by path (Sierra, then Troika), flags 0; the [loading picture](startup-loading-picture.md) follows them and stays until movie 8 (ARC-UI-3501) |
| MV3 | menu "View Intro" 0x5445F0 (the single player window 10) | movie 1, then movie 7, flags 0, then the menu returns to window 5 |
| MV4 | teleport process 0x4D3460 (the [change of place](../architecture/change-of-place.md) CP3) | the request's first movie (flag 0x1, number in the request) and second movie (flag 0x40), flags 0, default track; skipped in a network host game. The new game's request (flag word 0x45) carries movies 1 and 7. |
| MV5 | script action 103 (`fade`, operands: seconds, sound, movie, a flag) in 0x447220 case 0x67; the whole action (fade, time advance and movie) is skipped in a network host game, like MV4 | fade-out, time advance when seconds are positive, then **movie by number** (the `sound` operand, when positive, is the audio track id; when the movie is 0 the same operand plays a sound instead), then the last operand picks how the screen is brought back (not read further) |
| MV6 | script action 102 (`fade_and_teleport`) | passes its movie operand to the teleport request as the first movie (CP9) |

The shared steps of the player (the 0x40DEE0 wrapper and 0x531530 itself):

1. The wrapper resolves the path (0x52F410), **locks the sound system** (0x41C610: scheme loops stop and new sound
   requests are refused, [audio SN10](audio-evidence.md)), calls the player, unlocks (0x41C660). Caller flags 4 / 1 / 2 / 8 become
   player flags 1 (not skippable) / 2 (clear before) / 4 (leave the screen blank after) / 8 (do not restore the display); the shipped
   callers use only 0 and 8, so **every movie is skippable**.
2. The player takes the DirectDraw surface type, passes the audio track (only when the caller gave one,
   `BinkSetSoundTrack`), opens the file (`BinkOpen`), clears the screen, then loops: `BinkWait`, `BinkDoFrame`,
   `BinkCopyToBuffer` into the display surface (0x5317D0, which restores a lost surface), `BinkNextFrame`, and pumps
   the message queue. **A key press ends the movie** (the event kind read is 5 with its down flag; that a mouse button also maps to it
   was not checked); the player then waits for the key release, closes the movie and
   restores the screen. It returns a small error code on failure (a null path, an unusable surface type, an open
   failure); every failure just returns, nothing hangs or aborts. The pause and time clocks stand still for the whole
   movie ([TL25](../architecture/original-time-loop.md)).
3. Only the Bink calls `BinkOpen`, `BinkClose`, `BinkSetSoundTrack`, `BinkDDSurfaceType`, `BinkWait`,
   `BinkDoFrame`, `BinkCopyToBuffer`, `BinkNextFrame` (and `BinkOpenMiles`, `BinkSetSoundSystem`: the binder 0x5314F0 is the last entry of the engine-library init table that 0x51F130 runs at start-up, so movie audio plays through the Miles sound system, which is why the sound lock around a movie matters) are imported: a plain file-in, frames-and-audio-out use.

### Scripts

Read from the 2,399 installed script files (the winners of the content stack; the attachment of each script to an
object, sector or dialog was **not** resolved here, see section 7).

- **Action 103 (`fade`), 21 lines in 13 scripts.** 11 lines in **6 scripts carry a movie** (the operand is a literal
  number in every case): script 1093 (movie 4 on track 1), 1105 (movies 2, 3, 6), 1109 (movie 4, default track),
  2862 (movies 3, 5), 2863 (movies 2, 5), 3061 (movies 2, 5). The file names of these scripts suggest story
  movies. The other 10 lines are fades without a movie.
- **Action 102 (`fade_and_teleport`), 29 lines in 14 scripts: the movie operand is 0 in every one.** Shipped
  scripts never start a movie through a teleport. The only movies of the change-of-place plan are therefore those
  of the new game start (1 and 7).
- **Maps** carry no movie field: no map list, `mapinfo.txt` or start-location file names a movie. The new game's
  movies are fixed in the exe (MV4).
- The credits and ending *slides* are not movies: the scripts 997 (end slides) and 999 (credits) contain no fade
  with a movie ([FR-MEDIA-002](../requirements/ui-media-lifecycle.md#fr-media-002), slice E7-b).
- Steamwoven today: the change-of-place plan carries the movie steps and the viewer skips them with the line
  "NOT READY: no Bink playback" ([ARC-DEV-204](../architecture/change-of-place.md)); the scripts' action 103 was not in
  any admission set (section 7 now admits it); the menu's intro button is hidden with a reason; no start-up movie plays.

## 3. Registry rows of this reading

The rows of [`functions.csv`](../verification/functions.csv) for 0x531530, 0x5317D0 and 0x5445F0 point here at level
F2, and the wrappers 0x40DE70, 0x40DEE0 and the logo launcher 0x404810 gained rows (all `out of scope` or
`not implemented`: no method of ours implements them).

| Function | Reading |
| --- | --- |
| 0x40DE70 | movie by number: asks the module's movie table (the handle at 0x59F02C) for the number's row, builds `movies\<row>` and calls 0x40DEE0. Number not in the table: nothing happens. |
| 0x40DEE0 | movie by path: resolve, lock sound, run the player (flag map above), unlock. A path that does not resolve plays nothing and does not lock. |
| 0x404810 | the two logo movies, by fixed path, called from the game-module init. |
| 0x531530 | the player loop (steps 2 and 3 above). |
| 0x5317D0 | one frame: wait for the frame to be due, decode, copy to the surface, advance; returns 0 at the last frame. |
| 0x5445F0 | View Intro: movies 1 and 7, then back to window 5. |

## 4. Decoder options and licences

What a decoder must give (from sections 1 and 2): Bink 1 revision `i` video (up to 800×600, 15 fps, up to 162 s,
8 files plus logos); Bink audio (RDFT, 44.1 kHz stereo) with **a track selectable by id** (movie 4); frames in
step with the audio; a key skip; a failed open that leaves the game running.

| Option | Licence and obligations | What it takes | Verdict |
| --- | --- | --- | --- |
| **O1. FFmpeg as an external program** (`ffmpeg` found on the player's machine, run as a child process: raw frames on one pipe, 16-bit PCM of the chosen audio track on another) | FFmpeg's Bink demuxer and decoder are LGPL-2.1-or-later (headers read, W). A separate program the player installs (Homebrew, a Windows build) is not linked; Steamwoven ships no FFmpeg code. A build with `--enable-gpl` is GPL as a whole, which does not matter for a separate process. | A locator (`./arcanum setup` records an optional input: path, version, build line), a movie service in the viewer (spawn, read frames into a texture, PCM into a stream player, kill on skip), a no-FFmpeg fallback. Frame size, frame rate and the track are all read from the header or from `ffprobe`. | **Recommended first.** Cheapest, no ABI coupling, licence-clean, nothing derived lands on disk. |
| **O2. FFmpeg libraries loaded at run time** (`libavformat`, `libavcodec`, `libswscale`, `libswresample` through P/Invoke) | LGPL-2.1+ and dynamic: allowed when the libraries stay replaceable; if a package ships them it carries their licence text and a source offer. | An in-repo binding for a pinned FFmpeg major version (the C structs change between majors) and the same viewer service as O1, in process. | Later, only if packages must carry an LGPL build (owner decision, below). |
| **O3. An own MIT decoder in C#** (Bink 1 video plus RDFT audio) | Clean-room is possible from the public format notes; **porting FFmpeg's decoder makes the port LGPL** (the ScummVM port is GPL). | Roughly 2,000 lines (an estimate) plus an FFT, test fixtures we cannot generate (no free Bink encoder exists, so the only test input is the player's own file). | Not recommended: size L, high risk, little gain over O1. |
| **O4. Transcode once to Theora/Vorbis and use Godot's own player** | Godot plays Ogg Theora natively (to be checked on the pinned 4.7.2). The transcode is a derived copy of the original video: local only, never in git or a package, like the HD pack. | The O1 locator plus an import step (a few hundred MB per transcode, lossy to lossy) and the two audio tracks of movie 4 as separate files. | Second choice to O1 if live decoding proves too slow or hard to keep in step; worse for quality and disk. |
| **O5. The original `binkw32.dll`** | proprietary RAD library, in the player's installation, not redistributable | 32-bit Windows only; cannot be loaded into the 64-bit game process. | Out. |
| **O6. No video** (stills or a fade only) | none | the movies have no stills in the data and a still would be a derived frame; the audio needs the decoder as well | The status quo. Valid only as the **fallback** when no decoder is found. |

Other notes:

- **Bink 2** (`KB2…`) is a different, later format that FFmpeg does not decode (its demuxer reports it as not
  implemented; long-standing tracker tickets, status after 2022 not confirmed). It does not matter here: all
  ten files are Bink 1 (`BIKi`).
- **Patents**: not assessed. Bink 1 dates from 1999 to 2000; FFmpeg has shipped its independent decoder since 2009.
  This is the owner's call if the question ever matters.
- **The decoder match**: FFmpeg's demuxer accepts `BIK` followed by `b f g h i k` and the decoder has branches for
  the revisions up to `k`, so `i` is covered; its audio selector picks RDFT when the DCT bit 0x1000 is clear
  and stereo from bit 0x2000, which is what these headers set; and it exposes each header audio track as its own
  stream, which is what movie 4's two tracks need.
- **A synthetic test file is impossible**: there is no free Bink 1 encoder, so a unit test cannot feed a `.bik`.
  Tests of the player drive its decoder interface with a synthetic raw-frame and PCM stream (the O1 pipe contract);
  only an opt-in real-data run uses the installed files.

## 5. What the player must reproduce

- Every movie is skippable by a key press; the game and
  the session clock stand still for its whole length (frozen frame, [TL25](../architecture/original-time-loop.md), the same
  host rule as the death slide, ARC-DEV-126).
- The sound system is locked for the length of a movie and unlocked after it
  (the viewer's playback calls [`SoundDomain.Lock`/`Unlock`](../world/session-sound-runtime.md#the-movie-lock-in-play-arc-ui-3604), ARC-UI-3604).
- A failed open or a missing file plays nothing and returns control, never a black screen or a hang.
- The audio track operand of action 103 selects a header track by id; 0 or absent means the default track.
- Display: the frame sizes (720×346, 800×400, 800×600) are drawn on a game screen of at least 800×600; the exe
  hands the frame to the display surface and the placement and scaling were not read (the viewer's own window size
  is a choice; E7-a reads 0x5317D0's destination rectangle if it must match).

## 6. Recommendation and the owner's choice

Recommended scope for #1170 (E7-a), in this order, each slice its own task:

1. **Decoder service (O1).** Optional input `ffmpeg` in `./arcanum setup`, a movie service behind an interface
   (`IMoviePlayer`: open by number or path and track, frames, PCM, skip), the missing-decoder fallback that keeps
   today's "not shown" behaviour (log line, no black screen), tests over the synthetic pipe contract.
2. **The callers that exist in the shipped data:** View Intro (movies 1 and 7), the new game's first and second
   movie steps, script action 103 (admitted with its time advance and track operand), the start-up movie 8 and the
   two logos (the exe has no switch; read in ARC-RENDER-1242: the logos play unconditionally from the game-module init, movie 8 plays after the modules loaded and its only condition is its table row, 0x40DE70).
3. **Bundling** (O2 or shipping an LGPL FFmpeg build in the packages): only if the owner wants movies for players
   without their own FFmpeg.

Owner's choices (they are put to the owner through the coordinator, not decided here): **(a)** whether movies are
in scope at all or the fallback (O6) stays; **(b)** if in scope, O1 for the alpha (recommended) or also a bundled
LGPL build; **(c)** whether the start-up logos and movie 8 play in the viewer.

## 6a. Owner's decision and the implementation (ARC-RENDER-1170, 2026-11-12)

The owner chose: **(a)** movies are in scope; **(b)** O1, ffmpeg as an external program the player installs; **(c)** the start-up movie 8 and the logos are not needed in the viewer (at most a separate smoke stage); on the same day the owner clarified that movies play only in the game build and in the dedicated smoke stage, so ARC-RENDER-1242 plays the logos and movie 8 in the game build too. On 2026-11-27 the owner asked for a switch that skips those three (ARC-UI-3453: a launcher checkbox, off by default, and the `--skip-startup-movies` argument; the original has no such switch). The first
implementation plays movies 1 and 7 from View Intro and from a new game's start, with the player in `Arcanum.Presentation.Movies` (`FfmpegMovieSource`,
`MoviePlayback`), the movie table in `Arcanum.World.AreaMovieTable` and the movie screen in the viewer; see [FR-MEDIA-001](../requirements/coverage/ui-media-lifecycle.md) and the
[movie decoder](../workflow/toolchain.md#movie-decoder-arc-render-1170) section. The first thing the study asked for was done on the owner's Mac (ffmpeg 9.0.2): `ffprobe` and a full decode of all ten
files give the header numbers of section 1 (the eight numbered files are opened by the opt-in real-data test; movie 50000.bik decodes to exactly its 171 frames; movie 4's two audio tracks decode
to equal lengths and differ), so "FFmpeg plays these files" is now a run, not a header match. Script action 103 followed in ARC-SCRIPT-1241 (section 7).

## 7. Script action 103 in the engine (ARC-SCRIPT-1241, 2026-11-12)

Action 103 is admitted (`ScrAdmissionSet.S35`, S34 plus fade) and the interpreter hands one `ScrFade(seconds, sound, movie, flag)` per action to the host. The dialog host and the use host
(use, tile, sector and dying scripts) apply it with `AreaScriptFades`: the game clock jumps by seconds × 1000 ms (32-bit, only above 0; TL26), then a non-zero movie number goes to the viewer with
the sound operand as its audio track (above 0; else the default track), and with no movie a sound above 0 plays as an effect sound (dialog host). The viewer starts the movies one at a time
through `PlayMovies` (`SyncScriptFades`). ARC-DEV-4769: it takes the runs' movies and end game through `AreaScriptFades.Take`, which the headless talk tests call too (`AreaTalkStateTests`,
`QuestScenarioTalkRealDataTests`). The screen's fade out and in is not drawn and the flag operand is carried, not used (the exe schedules a fade event after flag × 1000 ms, or fades in at once for 0; what the event does was not read further).
The action is skipped in a network host game; the single-player host is never one.

**The attachment walk (D, probe `--script-attachments` and a scan of every script for calls to the six).** Where the six scripts run and what blocks each (first refusal of S35 and of the host sets):

| Script | Movies (movie, track, seconds, flag) | Attached to | Blocked by |
| --- | --- | --- | --- |
| 1093 | 4, track 1, 0 s, flag 0 | not attached: called by 1092 (Kanhua's dialog on the Caladon-Panarrii temple map, catalogue 5058) through call script (7), and 1093 calls 1092 back at line 11 | admitted whole by S35 and, since ARC-SCRIPT-2198, by the dialog sets (call script 7); 1092 itself needs attack (36) |
| 1105 | 2, 3 (5 s each, flag 2) and 6 (10,800 s = 3 game hours, flag 2) | dialog point (9) of Kerghan, prototype 27387 and its map object on the Void, Kerghan's castle map (catalogue 5072); 107 lines | none since ARC-SCRIPT-2198: the dialog sets admit it whole (see below); its ending lines 88 and 91 run through the dialog host |
| 1109 | 4, default track, 0 s, flag 0 | not attached: called by 1108 (Nasrudin's dialog on the main map) through call script (7) | admitted whole by S35 and, since ARC-SCRIPT-2198, by the dialog sets (call script 7) |
| 2862 | 3 and 5, 0 s, flag 0 | use point (1) of a type-14 object on the Vendigroth underground map (catalogue 5032) | end-game slides (132), play script eye candy (120) |
| 2863 | 2 and 5 | dying point (12) of Kerghan, prototypes 27387 and 27389 | end-game slides (132), play script eye candy (120) |
| 3061 | 2 and 5 | dying point (12) of Kerghan, prototype 27388 | end-game slides (132) |

Since ARC-RENDER-1171 the dying set admits end-game slides (132) and play script eye candy (120), so Kerghan's two dying scripts (2863 and 3061) run whole through the dying run: both play movies 2 and 5 and
ask for the end of the game (ARC-RENDER-1879: `AreaEndingScriptsRealDataTests`, and the smoke stage `slides`, which plays the two installed movies through the real decoder and then the whole end-game show and the
reset to the menu; ARC-RENDER-2660: the stage runs 3061 too, in a new game whose quest 1058 is completed and flag 1016 set, so the chain of script 2928 shows six slides). `ScriptFadeRealDataTests` still pins that the generic set S35 refuses 132; the host sets admit it. 2862 runs from a use point: ARC-RENDER-2197 walked it through the use host (`AreaUseScriptHost.RunUseScript`, the opt-in test `AreaEndingScriptsRealDataTests`, and the smoke stage `slides`). The script's first line tests whether its extra object is named 6711 (the item the Vendigroth device takes, the object used on it): used with that item it plays movies 3 and 5 and asks for the end game, then asks to float its DLG line 1 over its attachee (the installed game holds no readable dialog file for 2862, so nothing floats, as in the original where the load fails); used with nothing the test finds no extra object, no movie and no end game. The use set admits float line (23) for it since that task.

**Kerghan's dialog script 1105 (ARC-SCRIPT-2198).** While the shown map's use host answers, the dialog sets (`AreaScriptHost.TalkAdmission`, `SkillTalkAdmission`) admit 1105 whole: the loops over the critters in the vicinity (18, 19, 20 with focus kinds 8, 9 and 10), play script eye candy (120),
change script (99; a slot of another object is stored through the use host as a use run's call-ex slots are, a slot with no loaded element refuses the run whole), critter disband (22) and create item (66; the use host's plan and apply), call script (7) and call-ex (81), and transform (40; ARC-SCRIPT-2440, ledger TI5b/TI5c: the speaker becomes a created critter of prototype 27368 on its tile and is destroyed, and the later lines of the run, three eye candies and the deferred call of line 86, name the new critter). Exe read of the call-script runner (0x44B030): the callee runs through the event runner 0x4449B0 at the **caller's point** (read from the caller's invocation), by script number and never through the attachee's slot, once per (triggerer, attachee)
pair and with fresh flags and counters of its own header; so at the dialog point the callee meets the same gates as an event (a dead NPC without the callee's death-speech file flag, a surrendered one without its surrender-speech flag run nothing; a mind-controlled one runs 2188), and a dialog action in it stores its flags and counters in the attachee's slot
of that point. The interpreter's `Call` applies the gates at the dialog point (as `CallEx` did), and the dispatcher no longer refuses a dialog-point run whose set holds call script. Not read: what the dialog callback does if a dialog is open already, and the field 0x118 bit 0x80000 check at the top of 0x4449B0 (none is modelled for
call script or events). The opt-in test `AreaEndingScriptsRealDataTests` runs 1105 from its ending lines 88 (movie 2) and 91 (movie 3) through the dialog host: each plays its movie (5 s clock jump, flag 2) and asks for the end of the game, which reach the viewer through `TakeFades` and `TakeEndGame` (`SyncScriptFades`). ARC-SCRIPT-2440: the callee 2719 (line 53, the battle: loops over the vicinity with disband, attack and float line) runs through the dialog host over a populated vicinity (the opt-in tests build one) and applies; every entry line of 1105 runs and applies without a refusal (ARC-SCRIPT-2505: line 57's loop reads each critter's reaction through the use host's standard reaction). The viewer smoke stage `kerghan-talk` (ARC-SCRIPT-2504, `./arcanum smoke pr --stages kerghan-talk --hero human-male`) walks the installed dialog: seven replies of the story talk end on script line 100 (the clock moves by 10,800 s, movie 6 plays or is passed over without ffmpeg), and the talk from DLG node 618 ends on line 80 (the change of shape, the deferred call of line 86 playing movie 3 with global flag 2674 and asking for the end of the game). Still open: what the transform still leaves out (issue #2519); the first talk after the task, whose reply 614 or 615 needs an item named 5616 or 2008, is entered at node 618 by the stage.

## 8. Open items and limits

- **Attachment of the six movie scripts:** resolved in section 7 (ARC-SCRIPT-1241).
- **The show condition of start-up movie 8** was read in ARC-RENDER-1242: none besides its table row (0x40DE70 checks the table and the row; 0x401000 calls it unconditionally after the UI module data loaded). The placement of the frame on the surface was not read.
- **Decoding:** done by ARC-RENDER-1170 (section 6a); the study itself ran none.
- The movie contents (what each shows, which script is which ending) were not looked at; the labels above come from
  file names, script names and the table comment.

## 9. The project's own FFmpeg, and what shipping it asks for (ARC-DEV-5787)

On 2026-12-25 the owner decided that the packages carry FFmpeg ("Да, включи ffmpeg", "yes, include ffmpeg"), which replaces the part "the player installs it" of section 6a. The program is
our own build: [Own FFmpeg build](../workflow/toolchain.md#own-ffmpeg-build-arc-dev-5787) has the script, the pins and the configure lines. Since ARC-DEV-5788 the packages
[carry it](../workflow/packaging.md#ffmpeg-in-the-packages-arc-dev-5788), with its source archive and licence texts in the same folder.

**What is in it.** The Bink demuxer, the Bink video decoder and both Bink audio decoders, raw video and 16-bit PCM out, the `file` and `pipe` protocols, the `scale` and
`aresample` filters, and the eleven small filters the `ffmpeg` program selects for itself. `ffmpeg` and `ffprobe` are 6.05 and 5.64 MB for macOS (both architectures; arm64 alone 2.96 and 2.77), 3.16 and 2.96 MB for Windows.

**Checked on the player's ten movies (2026-12-25, macOS program against the installed 9.0.2, with the arguments of `FfmpegMovieSource`):** the header fields, the number of
frames, every frame and every sound track are the same. The longest movie (2,432 frames, 162 s) decodes in 1.1 to 1.7 s (two runs, other work on the Mac),
at least 1,400 frames a second where 15 are needed.

**The Intel half of the macOS program (ARC-DEV-5788, 2026-12-25, under Rosetta; no Intel Mac was at hand):** the same header fields, numbers of frames and lengths of sound for all ten
movies. The last conversions round differently from the arm64 program's: in every tenth frame no colour value differs by more than 3 of 255 (over half of the values differ by something), and about 1 to 5 of 10,000
sound samples (first track) differ by 1 of 32,768. The longest movie decodes in 2.2 s, over 1,100 frames a second. The arm64 half still gives exactly the frames and sound of the installed 9.0.2.

The Windows program cannot run here. Its nearest stand-in on the Mac is the same build without any assembly code: the macOS configure line plus `--disable-asm`, made by hand once on
2026-12-25 and not kept, run with the arguments of `FfmpegMovieSource` (the thread number by `-threads 1`) and compared value by value with a throwaway script: 1.7 s for the longest movie, 2.2 s on one
thread. That is no measurement of a Windows PC, but it leaves a wide margin. The stand-in also shows what may differ: it decodes every movie to the same video as the Mac program, and only the
last conversions round differently: colour values to RGBA by at most 3 of 255 (every seventh byte of twelve frames per movie, from frame 100), and about 1 to 5 of 10,000 sound samples (first track) by 1 of 32,768.
So RGBA or PCM hashes of the Windows program need not equal those of the Mac, and that is no fault.

**What the licence asks of us when we ship it.** Read on 2026-12-25: FFmpeg's [legal page](https://www.ffmpeg.org/legal.html), the `LICENSE.md` of the 9.0.3 source and the
[LGPL 2.1](https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html) (sections 1, 4, 6 and 10). This is an engineering reading, not legal advice.

- **The build stays LGPL.** FFmpeg is LGPL-2.1-or-later unless its GPL parts are switched on (`--enable-gpl`); `--enable-nonfree` would make it undistributable and
  `--enable-version3` would raise it to version 3. The script uses none of them, links no external library and fails when configure decides otherwise.
- **We pass on FFmpeg itself, not a program linked with it.** The game starts it as a separate process. So the rules for passing on object code apply (section 4), not
  those for a program linked with the library (section 6), and the game's own MIT licence is not touched. The checklist's advice on dynamic linking is about linked programs.
- **Source.** Whoever gets the programs must get the exact source they were built from: in the package, or from the same place the package is downloaded from (section 4). A
  link to ffmpeg.org alone is not that. So `ffmpeg-9.0.3.tar.xz` (12 MB) is in every package. We change nothing in
  it; a change of ours would have to be published and marked too.
- **How it was built.** The checklist asks for the configure line in a text file with the source: `SOURCE.txt` holds it, in the
  same folder as the archive.
- **Licence text and notices.** The LGPL text (`COPYING.LGPLv2.1`) goes with the programs, and FFmpeg's notices stay. The checklist asks for the sentence "This software uses
  libraries from the FFmpeg project under the LGPLv2.1" in the about box and a sentence with a link to the source on the download page. The game has no about box: `SOURCE.txt`, the player's instruction and `THIRD-PARTY-NOTICES.md` say it.
- **No further restriction.** Our texts may not forbid replacing, changing or examining the program (section 10; the checklist adds reverse engineering), and may not claim to own
  FFmpeg. The files keep the names `ffmpeg` and `ffprobe`. A player who replaces them should still get a running game.
- **Windows runtime.** The Windows programs hold small static parts of the mingw-w64 runtime and of LLVM's runtime. The first asks for its notices in binary
  distributions, so `COPYING.MinGW-w64-runtime.txt` goes with them; the second is Apache-2.0 with the exception for compiled-in parts, and its text is kept beside it.
- **IJG.** `LICENSE.md` asks for a credit to the Independent JPEG Group when its three DCT files are in the programs. They are compiled into the static library but not linked
  into the programs (checked in the symbols of the stand-in's `ffmpeg`, which has the same components), so there is none to give.
- **Name.** FFmpeg is a trademark of Fabrice Bellard; we name it only to say what the program is.
- **Patents stay unassessed**, as in section 4. FFmpeg's own page says its authors cannot tell which patents exist.
