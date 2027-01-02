# Controller schemes experiment: A Direct, B Pointer, C Touch+pad (2026-11-12)

> The interface parts of this concept are being reworked in [the gamepad interface pages](../ui/console-interface/README.md) under [#6417](https://github.com/Simarglok/arcanum-steamwoven/issues/6417).
> One concept was chosen: the schemes themselves will not be built and their open issues (#1371, #1378 to #1385, #1389 to #1391) are closed. What replaces each is in the
> [plan](../ui/console-interface/game-plan.md#the-old-issues-of-the-three-schemes). The foundation described here is built and stays in use.
>
> **Today** ([ARC-GPAD-6626](https://github.com/Simarglok/arcanum-steamwoven/issues/6626)): the [gamepad interface](#the-gamepad-interface-arc-gpad-6592) works without a setting as soon as a pad is in hand. Sections 0 to 3, 5 and 6 are the record of the experiment, not the state of the game.

Status: **concept accepted for building as an experiment** (owner request 2026-11-12), epic
[#1371](https://github.com/Simarglok/arcanum-steamwoven/issues/1371). It defines three schemes that sit
**next to** the original mouse + keyboard (which keeps the original scheme, owner-accepted; KM-01 in
[the original's controls](../requirements/original-keyboard-mouse.md): two adapters over one shared simulation), so they can be built into the
prototype (`./arcanum area` / packaged build) and compared by a person. The existing lab and its
presets ([gamepad presets](gamepad-presets.md)) are a reference only: owner decision 2026-11-12, nothing already built for the
gamepad has to be kept and the schemes may be rewritten from scratch where that is better. Of it the foundation is built (device recognition, prompt line, settings, evidence log:
[core](#foundation-core-arc-gpad-1373-merged-parts), [viewer](#foundation-in-the-viewer-arc-gpad-1374-merged-parts)), the schemes themselves are not; the
slices are in the [issue map](#issue-map).

Target segments:
- **H — handhelds**: Steam Deck class (7" 1280×800 touch screen, built-in pad, two trackpads, gyro,
  back grips); also Windows handhelds (ROG Ally, Legion Go) with touch.
- **P — PC/Mac + a connected pad** (Xbox / PlayStation / Switch Pro), no touch.

| Scheme | Idea | Segments | Closest references |
| --- | --- | --- | --- |
| **A. Direct** | No cursor in the world: the stick walks the hero, targets are picked by proximity, highlight and cycling; abilities on a radial; screens by focus. | P, H | BG3 default mode, Owlcat real-time, PoE/Deadfire console |
| **B. Pointer** | The original point-and-click kept as is, driven by an assisted virtual cursor (stick with magnetism; trackpad/gyro on the Deck as precision pointers). | P, H | BG3 Cursor Mode, Owlcat turn-based cursor, Destiny cursor assists, Steam Deck trackpad templates |
| **C. Touch + pad** | Touch for the world and windows (tap, long press, drag), pad for walking, hotkeys and camera; a magnifier and a confirm button for precision. | H only | DOS2 iPad, Deadfire Deck support |

Why these three: they span the real design space — *replace the cursor* (A), *assist the cursor*
(B), *replace the cursor with the finger* (C) — and differ in cost: B reuses the original windows
almost unchanged, A needs focus navigation for every window, C needs hit-area and gesture work.
The test should tell which one is primary per segment and which stays an option.

## 0. Shared foundation (build once, all schemes use it)

Every scheme is an **input adapter** that emits the same semantic commands to the session (KM-01).
The foundation is a precondition for any fair comparison:

1. **Scheme selector** in Options → Controls: `Original (mouse+keyboard)` always active;
   `Pad scheme: A Direct / B Pointer`; `Touch: Off / C Touch+pad` (built as one Controls line, [ARC-GPAD-1463](https://github.com/Simarglok/arcanum-steamwoven/issues/1463), which has [two values](#foundation-in-the-viewer-arc-gpad-1374-merged-parts) today). Switchable at run time without
   restart, persisted in user settings. Defaults for the test: none — the test script chooses.
2. **Active device detection** ("last meaningful input wins"; both devices always live):
   - pad becomes active on a button or a stick/trigger beyond the deadzone (drift ignored);
   - mouse becomes active on a click, a key, or accumulated motion > ~12 px within 100 ms;
   - touch becomes active on a touch event;
   - **pointer-from-pad exception**: mouse motion with no keyboard/click while the pad was used in
     the last 2 s (Deck trackpad or gyro mapped to mouse by Steam Input) keeps pad prompts and
     only shows the cursor (otherwise Deck Verified's "no M+KB glyphs when not active" breaks);
   - 250 ms hysteresis before the HUD re-skins; open windows and focus are never reset.
3. **Glyph families**: Xbox, PlayStation, Nintendo, Steam Deck, keyboard/mouse; detected from the
   pad name/GUID (`Input.GetJoyName/GetJoyGuid`, the lab already reads the name), with a manual
   override `Prompt style: Auto/Xbox/PlayStation/Nintendo/Deck`. Bindings must apply to **any
   device**, not device 0 (a known Godot-on-Deck failure: the Deck's built-in pad is not always
   index 0).
4. **Prompt strip**: a line at the bottom of every modal and a small prompt near the world target
   ("A Talk · X Examine"), reflecting remaps.
5. **Focus layer over the original windows**: every original window gets a declared list of focus
   targets (its existing hit regions) with up/down/left/right neighbours, a focus ring, LB/RB for
   tabs/pages, B back. Needed by A always, by B/C optionally (D-pad shortcut in menus).
6. **Real-time pause rules** (setting, default on for the test): opening a radial, a target pick
   or a window pauses real time; closing resumes.
7. **Accessibility switches** (XAG 107): hold ↔ toggle for every hold; no chord required for any
   action; per-stick deadzone and sensitivity ±50 %; prompts follow remaps.
8. **Test evidence log**: a local, opt-in session log of semantic commands, cancels, refused
   actions, wrong-target corrections and timings (no personal paths, never committed) — the
   metrics source for §5.
9. **UI scale on 1280×800**: the original windows at a whole scale that keeps the smallest text
   ≥ 9 px (Deck Verified minimum, 12 px recommended); hit areas may be larger than the art.

Platform prerequisites (owner decisions, see §6): the Deck runs our **Windows build through
Proton** today (packages are mac|win only). Under Proton the Deck touch screen most likely
reaches the game as **emulated mouse clicks** (Steam's "Touchscreen mode"), single-point, no
hover; real multi-touch needs a native Linux build with "Touch API pass-through" (reported for
other engines, unverified for Godot 4.7.2). Scheme C is therefore designed so its core works with
single-point emulated touch.

## 1. Scheme A — Direct (cursorless)

Takes the ideas of the ARC-GPAD-005 lab (Radial preset) into the game as a reference, not as a base. Precision moments (ground target,
area spell, turn-based step) use a **target reticle**, not a free cursor.

| Input | Exploration (real time) | Combat (real time) | Turn-based | Windows |
| --- | --- | --- | --- | --- |
| LS | Walk the hero (stick → short movement goals on the original pathing; lab "Nearby Goal") | Walk | Move the grid reticle; path + AP cost preview | Focus move |
| RS | Camera pan (inversion setting) | Camera pan | Camera pan | Scroll / item details |
| A | Default action on the highlighted target (talk, open, pick up, attack) | Attack / use on target | Confirm step / action | Activate |
| B | Cancel / back | Cancel targeting | Cancel preview | Back / close |
| X | Examine target (original examine text) | Examine | Examine | Secondary (drop, split) |
| Y | Hotkey radial (10 slots: spells, tech, items) | same, pauses RT | same | Compare / equip toggle |
| LB / RB | Hold: reveal all interactables with labels (toggle option) / cycle targets | Cycle enemies | Cycle targets in range | Previous / next tab |
| D-pad ←/→ | Previous / next target | same | same | Focus |
| D-pad ↑ | Party radial (F1–F5 follower orders) | same | same | — |
| D-pad ↓ | Repeat last action (original `A`) | same | same | — |
| LT / RT | Zoom out / in | same | same | Previous / next character page |
| R3 | Lock / unlock target | same | same | — |
| L3 | Recenter camera on the hero | same | same | — |
| View | Hub radial: inventory, character, logbook, world map, fate, sleep, quick save/load | same | End turn (hold, toggle option) | Close all |
| Menu | In-play window (original Escape) | same | same | — |
| — | RT ↔ TB toggle (original Space): in the hub radial and as a remappable binding | | | |

Targeting rules: the best target is scored by distance and facing within the original
interaction range; the highlight is **sticky** until the player moves away, cycles or cancels;
A never fires on a target the player cannot see highlighted. Spells/items that need a target
open a reticle that starts on the auto-target, D-pad/shoulders cycle, LS moves it freely for
ground/area targets, A confirms, B cancels — no effect before confirmation.

Windows: all through the focus layer (§0.5). Inventory: A picks an item into a "held" state,
LS moves the shaped footprint on the grid (snapping, invalid cells red), A places, B returns it.
Dialogue: vertical focus list, numbers still shown, A answers.

Expected strengths: comfortable long walks, couch play, no aiming fatigue. Risks: crowded scenes
(target cycling cost), area spells, inventory with many items, every window needs a focus map.

## 2. Scheme B — Pointer (assisted virtual cursor)

The original interaction model stays 1:1: a cursor and the original left/secondary actions.
The cursor is drawn by the game (the original action cursors, ARC-UI-005/056/057), moved by:

- **Stick** (LS by default, swappable to RS): response curve with a slow precision zone and
  acceleration after ~0.4 s of full deflection; **magnetism** (pull toward interactables and UI
  buttons inside a radius), **friction** (slower over targets), **press stabilisation** (cursor
  frozen for ~80 ms around an A press — stick jitter on confirm causes a large share of
  cursor misselections).
- **D-pad snap**: jumps the cursor to the next interactable / UI button in that direction
  (focus-like, no focus maps needed — uses screen positions of hit regions).
- **Deck right trackpad / gyro**: through Steam Input as mouse (absolute-ish precision); handled
  by the pointer-from-pad rule (§0.2). In-engine gyro is optional: motion-sensor support appears
  in Godot's development docs; check it for 4.7.2 before relying on it.

| Input | Action |
| --- | --- |
| LS | Move cursor (with assists) |
| RS | Camera pan; the cursor at the screen edge also pans (original edge scroll) |
| A | Original left click (move / default action / pick up / place / button) |
| X | Original secondary action (examine and the right-button uses in the KM table) |
| B | Cancel / close window (original Escape for windows) |
| Y | Hotkey radial (10 slots), selection puts the original item/spell cursor in place |
| LB / RB | Hold: reveal all interactables (toggle option) / snap cursor to the next target |
| D-pad | Snap cursor to the nearest target or button in that direction |
| LT / RT | Zoom out / in (hold RT + A = force walk, if the original has it) |
| L3 / R3 | Recenter camera / center cursor on the hero |
| View / Menu | Hub radial / in-play window (same as A) |

Long walks: hold A on the ground = continuous walk toward the cursor (the original's held-click
behaviour where it exists); the cursor follows the hero while held. Inventory: original drag,
done as A pick → move → A drop (no hold needed, XAG). The original windows are used without a
redesign; only the hit areas grow to the minimum size and the cursor gets magnetism to buttons.

Expected strengths: lowest build cost, full parity with original rules (every original action is
reachable), precise area targeting, good with Deck trackpad. Risks: slow stick cursor over long
distances, fatigue, small original buttons on 7".

## 3. Scheme C — Touch + pad (handheld hybrid)

The finger replaces the cursor for **pointing**; the pad keeps **walking, hotkeys and camera**.
Touch has no hover, so everything hover gives in the original (object names, action cursor
preview, tooltips) moves to long press or to the selection state.

| Gesture / input | Action |
| --- | --- |
| Tap on ground | Walk there (original left click) |
| Tap on object/NPC | **Select** it: highlight + name + action prompts ("A Talk · X Examine"); second tap on the same object or A = default action |
| Long press (~400 ms) | Examine / tooltip (original examine text, item description) |
| Tap in windows | Press the button / pick the item |
| Drag in inventory | Move an item (pick up after small movement, no long hold — DOS2 iPad rejected hold-to-drag) |
| Drag on world (one finger) | Camera pan *(only if it doesn't conflict with tap-to-walk in the test; otherwise RS only)* |
| Pinch / two-finger pan | Zoom / pan **only with native multi-touch** (Linux build or Windows handheld) |
| Magnifier button / hold LB | Magnified loupe under the finger for small targets (DOS2 iPad "magnifying glass") |
| Targeted spell / item | Tap target shows the preview; an on-screen **Confirm** button (or A) casts — no double-tap |
| LS / RS | Walk the hero (as A) / camera |
| Y / View / Menu / D-pad / LT-RT | As scheme A (radial, hub, in-play, cycling, zoom) |

Hit areas: on the Deck (≈216 ppi) 1 mm ≈ 8.5 px, so a 7 mm finger target ≈ 60 px at 1280×800.
Original buttons are smaller: extend their hit regions invisibly (not the art), resolve overlaps
to the nearest centre, and show a touch ripple on the hit. No action fires on touch-down: fire
on release, cancel by sliding off (XAG pointer rule).

Single-point fallback (Proton, emulated mouse): tap, long press (press duration), drag and the
loupe still work; pinch and two-finger pan are hidden. The device detector treats a click with no
preceding motion at a new spot as touch.

Expected strengths: the fastest way to point on a handheld, natural for inventory and windows.
Risks: hands move between grip and screen, fingers hide small sprites, Proton touch limits,
tap-to-walk vs drag-to-pan conflict.

## 4. What is shared, what differs (build map)

| Piece | A | B | C |
| --- | --- | --- | --- |
| Foundation §0 (detection, glyphs, prompts, selector, log, scale) | yes | yes | yes |
| Focus maps for every original window | **required** | optional (D-pad) | optional |
| Proximity targeting + sticky highlight + cycling (lab) | **required** | snap only | selection state |
| Virtual cursor with assists | reticle only | **required** | — |
| Hotkey radial and hub radial (lab) | yes | yes | yes |
| Touch hit areas, gestures, loupe, Confirm | — | — | **required** |
| Inventory grid move | focus + footprint | original drag | touch drag |

Suggested build order: foundation → B (cheapest, proves the foundation on original windows) → A
(reuses lab, adds focus maps) → C (needs the Deck run decided, §6).

## Issue map

All work items are GitHub issues under the epic [#1371](https://github.com/Simarglok/arcanum-steamwoven/issues/1371)
(task code `ARC-GPAD-<number>` unless the issue's label says another type). Build order: foundation, B, A, C.

| Piece | Issues |
| --- | --- |
| This document and coverage rows | [#1372](https://github.com/Simarglok/arcanum-steamwoven/issues/1372) |
| Foundation §0: core, viewer wiring (done), pause and accessibility, evidence log | [#1373](https://github.com/Simarglok/arcanum-steamwoven/issues/1373), [#1374](https://github.com/Simarglok/arcanum-steamwoven/issues/1374), [#1375](https://github.com/Simarglok/arcanum-steamwoven/issues/1375), [#1376](https://github.com/Simarglok/arcanum-steamwoven/issues/1376) |
| UI scale on 1280×800 | [#1377](https://github.com/Simarglok/arcanum-steamwoven/issues/1377) ([result](handheld-ui-scale.md)) |
| Focus layer; radials | [#1378](https://github.com/Simarglok/arcanum-steamwoven/issues/1378), [#1379](https://github.com/Simarglok/arcanum-steamwoven/issues/1379) |
| Scheme B Pointer | [#1380](https://github.com/Simarglok/arcanum-steamwoven/issues/1380), [#1381](https://github.com/Simarglok/arcanum-steamwoven/issues/1381) |
| Scheme A Direct | [#1382](https://github.com/Simarglok/arcanum-steamwoven/issues/1382), [#1383](https://github.com/Simarglok/arcanum-steamwoven/issues/1383), [#1384](https://github.com/Simarglok/arcanum-steamwoven/issues/1384), [#1385](https://github.com/Simarglok/arcanum-steamwoven/issues/1385) |
| Scheme C Touch+pad | [#1389](https://github.com/Simarglok/arcanum-steamwoven/issues/1389), [#1390](https://github.com/Simarglok/arcanum-steamwoven/issues/1390) |
| Deck build path; physical check of the lab (cancelled) | [#1386](https://github.com/Simarglok/arcanum-steamwoven/issues/1386), [#1388](https://github.com/Simarglok/arcanum-steamwoven/issues/1388) |
| Human test and decision | [#1391](https://github.com/Simarglok/arcanum-steamwoven/issues/1391) |

Requirements covered: FR-PRODUCT-002 (keyboard/mouse and semantic gamepad control), FR-UI-002,
FR-UI-003, FR-UI-004, FR-UI-005, FR-UI-006, FR-UI-007, FR-UI-008 (see the
[coverage matrix](../requirements/coverage.md)). The earlier issue
[#1173](https://github.com/Simarglok/arcanum-steamwoven/issues/1173) (gamepad in the game UI) is covered by
the focus-layer and window slices.

## Foundation core (ARC-GPAD-1373, merged parts)

The Godot-free parts of §0 live in `src/Arcanum.Input` and are tested in `tests/Arcanum.TerrainViewer.Tests`:

- `ControlSchemeSettings` (§0.1): `Choice`, what a pad in hand plays with (`Gamepad`, the default, or `Original`), `Prompts`
  Auto/Xbox/PlayStation/Nintendo/SteamDeck and the pad's switches. The mouse and keyboard are no value of it, so nothing can switch them off. A value outside its
  enum gives that field's default (`Validated`). The host owns storage: the saved game option lines (`AreaGameOptions`,
  [below](#foundation-in-the-viewer-arc-gpad-1374-merged-parts)).
- `ActiveDeviceTracker` (§0.2): "last meaningful input wins" over `DeviceSignal`s with the host's own time. Pad:
  a button, or an axis beyond the deadzone (0.3 by default; drift is ignored). Mouse: a click, a key, or motion over 12 px
  within 100 ms. Touch: a touch event. Pointer-from-pad: mouse motion alone within 2 s of pad use keeps the pad
  prompts and only reports `CursorVisible` (for 3 s). A click or key still switches. With emulated touch on (only on a Steam Deck host, the
  `SteamDeck` environment variable; a real touch event counts everywhere), a click that
  jumps more than 24 px from the last mouse position with no motion before it counts as touch (the Deck touch
  screen under Proton). A click or motion within 0.5 s of a touch is the engine's mouse echo of that touch and is ignored. A change shows after 250 ms and is dropped if the active device is used again within that time.
  The tracker holds no window or focus state, so its consumer must not reset open windows on `Changed` (checked in
  the viewer slice, [#1374](https://github.com/Simarglok/arcanum-steamwoven/issues/1374)). The pad id of the last pad signal is
  kept (`LastPadDeviceId`), never assumed to be 0.
- `GlyphFamilyDetector` and `ControllerGlyphs` (§0.3): family from the override, then a Deck name (or the Valve vendor id on a Deck host), then the vendor id in the GUID
  (Sony, Nintendo), then name words; an unknown pad is Xbox. A pad behind Steam Input reports a virtual Xbox pad, so
  on a Deck host (`SteamDeck` environment variable, read by the host) an Xbox-looking pad is the Deck. This is a
  heuristic and needs a check on a real Deck. Labels are text per physical position (Nintendo's bottom button is B).

## Foundation in the viewer (ARC-GPAD-1374, merged parts)

The viewer hosts the core (`src/Arcanum.Godot/Pad/ViewerPad.cs`, the Godot-free `ControllerFoundation` in `src/Arcanum.Input`):

- **The line Controls**, the first of the Options window's page Controls ([the page](#pause-holds-and-sticks-arc-gpad-1375)), says what a pad in hand plays with: **Pad Interface** (the default) or
  **Original Windows** (`ControlChoice`). It is saved as the line `controls` (`gamepad`, `original`) of the one settings file (`ViewerSettingsConfig`); without the line, or with another word, it is Pad Interface. The lines `pad scheme` and
  `touch scheme` of the three schemes are no longer read, and an old file keeps them. **An old choice of A, B, C or Off is not carried over:** every save of any setting wrote `off`, so it tells no choice of the player. The glyph family override is the `Prompt style` line
  (`prompt style`: Auto, Xbox, PlayStation, Nintendo, Steam Deck). Both act at once with no restart.
- **Device in hand.** Every input event of any pad (its device id, never assumed 0), the mouse, the keyboard and the touch screen
  goes to the `ActiveDeviceTracker` from `_Input` (`ObserveControllerInput`); `_Process` applies a change after the 250 ms
  hysteresis. The foundation holds no window or focus state, so a change of device or of a line resets no open window (checked in the
  options self-test and the options smoke). The glyph family is resolved each time from the name and GUID of the pad of the latest pad
  signal (`Input.GetJoyName/GetJoyGuid`), the `SteamDeck` environment variable and the Prompt style line.
- **When a pad is in hand:** from the first press of any button, or a stick or trigger pushed beyond 0.3 of its way, once that stood for 250 ms. A pad that is only plugged in, or whose stick drifts inside the widest deadzone the page Controls allows (0.3), never is, so a mouse player keeps the original's windows beside it. A click or a key
  takes it out of the hand after the same 250 ms; mouse motion does so when the pad rested for 2 s.
- **Prompts** come from the rows of the pad's layers and stand on their canvas. Over a window without a layer of the pad they are one line at the bottom of the screen (layer 90, ignores the mouse), in the original's text font. The mouse, the keyboard and a finger have none. **With Original Windows the pad gets no prompts of ours**
  while a game runs; the line that named the device and the scheme is gone. The main menu before a game keeps the pad's prompts with both values, so that the option can be reached.
- **Open, filed as issues:** the evidence log ([#1376](https://github.com/Simarglok/arcanum-steamwoven/issues/1376)) and the pause, hold and stick settings
  ([below](#pause-holds-and-sticks-arc-gpad-1375)) are built. The strip on a real Deck and with a real pad
  of each family is checked by a person (human gate of #1374).
  The evidence log's scheme and device fields follow the foundation (`TerrainViewerEvidence.cs`): the device in hand, and `direct` while the pad's interface plays, else `original`. The tokens `pointer` and `touch-pad` stay for old logs.

## Evidence log (ARC-GPAD-1376, merged)

The metrics source of the human test (§0.8, §5). Off at every start and never saved; the owner turns it on for a test session
in the game's Options window (Sound page since ARC-GPAD-6611, **Evidence Log** line: Off, On, then Task 1 to 8 of §5, ARC-UI-1797 merged the log and its task marker into this
one line) and steps it to the task before each task, so the log carries the task's start and end. While on, the viewer writes one file per session, `evidence-yyyyMMdd-HHmmss.jsonl`
(UTC in the name only), under `user://evidence/` of the device (the isolated folder in an automated run, `EVIDENCE_LOG_TEST_DIR` for
tests). Nothing is sent anywhere; the owner copies the file by hand (on the ROG Xbox Ally X and the Mac the folder is the game's
data folder, shown at start as `user=` in the run log).

- **Format** (`src/Arcanum.Input/EvidenceLog.cs`): a header line `{"format":"arcanum-evidence-v1"}`, then one JSON object per line
  with the keys `t` (milliseconds since the session start; no date or clock time), `k` kind (session-start, session-end, task-start,
  task-end, command, pause-on, pause-off), `c` semantic command (a closed list: walk, examine, attack, open-window, quick-save and
  so on, `none` for other kinds), `s` scheme (original, direct, pointer, touch-pad), `d` device (keyboard-mouse, pad, touch), `o`
  outcome (ok, cancelled, refused, wrong-target) and `n` task number (0 to 99). Every value is a token of a closed set or a number, so
  no path, name, item, save or text can be written (a test formats every combination and checks the characters); the reader refuses a
  line with another key or token. A session is bounded to 100 000 lines; a full or failing disk stops the session instead of
  throwing into the game.
- **Recording** (`EvidenceRecorder`): `RecordEvidence(command, outcome)` in the viewer is the one call a control layer makes. Wired
  today: window opens (refused ones as `refused`) and closes through the interface stack, target-mode opens, quick save and quick
  load; the command is logged when it is issued, so a save or load the game then refuses still reads `ok`, and a window a script opens (a dialog, sleep) is logged like one the player opened, so the input count is an upper bound until the scheme slices record the player's own commands. The scheme and device fields follow the controller foundation ([#1374](https://github.com/Simarglok/arcanum-steamwoven/issues/1374)): the schemes' own slices call `RecordEvidence`
  for their commands, cancels (`cancelled`) and wrong-target corrections (`wrong-target`), and the pause rules
  ([#1375](https://github.com/Simarglok/arcanum-steamwoven/issues/1375)) write `pause-on` and `pause-off`.
- **Summariser** (`tools/input/evidence_summary.py`, `--self-test` on a synthetic session): `python3 -B tools/input/evidence_summary.py FILE... [--json]`
  prints, per file and per task, the task time, inputs, wrong targets, cancels, refused actions and pauses, then the session totals. A
  line that does not match the format is counted as rejected and never echoed.

## Pause, holds and sticks (ARC-GPAD-1375)

The rules are in `src/Arcanum.Input` without Godot (table tests in `PadPreferencesTests`). They act only while a pad is in hand
and Controls is on Pad Interface. With the mouse or keyboard in hand, or with Original Windows, nothing changes (KM-01).

- **Pause** (`PadPauseRules`, `PadPauseSurface`). While a radial, a target pick (spell, skill, item, follower order) or a window of the game is open, real
  time stops. An open talk alone is no pause, as in the original and with the mouse: companions walk up, NPCs go on, lines over heads run their time, and a fight ends
  the talk by the same rule. The game menu, the Fate window or a question of the pad over the talk stops time, and so does a trade or another window that
  follows it. At the close time goes on with none caught up. The answer joins the menu's own reason in `WorldPause`, the one value both frame drivers get, so there is one pause path (FR-UI-008). A turn-based round is left alone. A rest and a world-map journey under way are not stopped, since they are the
  passing of time. The death screen, a movie, the diagnostic palette and the bug report do not count. Taking the mouse while a window is open lets the
  world run on. The evidence log gets `pause-on` and `pause-off`; the Esc menu writes neither.
- **Actions, holds and chords** (`PadActions` over `PromptBindings`). A layer's table has one row for an action: its one button or one trigger, its prompt and
  whether it is held. A row with two inputs is refused when the table is made, so no action needs a chord. Every held row works in both ways of `PadHoldMode`:
  on while the input is down, or on from one press to the next. The prompt says "Hold" only in the first.
- **Sticks** (`StickTuning`, one for each stick). Deadzone and sensitivity are sliders of 0 to 10; 5 is the normal value (deadzone 0.20, factor 1) and each
  step is 10 %, so the ends are half as much and half as much again. The keys on the same movement keep their speed.
- **Settings** (`PadPreferences`). They are the player's and in no save: the lines `pad pause` (0 or 1, default 1), `pad holds` (`hold` or `toggle`),
  `left stick deadzone`, `left stick sensitivity`, `right stick deadzone` and `right stick sensitivity` (0 to 10) of `arcanum.cfg`.
- **Page Controls of the options window** (owner decision 2026-12-27, relayed by the coordinator). A fifth word in the plaque, between Sound and Done, opens
  it; its letter is C. It holds eight lines: Controls and Prompt style, which left the Video page, then Pad Pause, Pad Holds, Left Deadzone, Left Speed, Right
  Deadzone and Right Speed. It is the same in both rule modes and with HD on and off, drawn by the window's own code with no new picture. The original has
  four words at y 221 + 40 × i; more at that step would run over the plaque's lower edge, so the six (with [Gamepad](#the-size-of-the-text-and-the-margin-arc-gpad-6627)) stand at 206 + 30 × i.

There is no setting to remap a button.

### The gamepad interface (ARC-GPAD-6592)

The gamepad interface of [#6417](https://github.com/Simarglok/arcanum-steamwoven/issues/6417) stands there [while a pad is in hand](#foundation-in-the-viewer-arc-gpad-1374-merged-parts), unless Controls is on Original Windows. No setting is needed (ARC-GPAD-6626). Its frame
is built; [the world](#the-target-in-the-world-arc-gpad-6595) with the [HUD](#the-hud-arc-gpad-6599) over it, the [talk](#the-talk-arc-gpad-6597), the [menus, saves and questions](#menus-saves-and-questions-arc-gpad-6598), [reading](#reading-arc-gpad-6607) and the [frame of the pages](#the-pages-the-list-the-quantity-box-the-logbook-arc-gpad-6603) have layers of their own. All of it but `ViewerPad` and the [canvas](#the-canvas-arc-gpad-6639) is free of Godot, in
`src/Arcanum.Presentation/Pad`:

- **A layer is data** (`PadLayer`): its rows (`PromptEntry`: button, word, action), first focus, whether it covers and whether it stops the world. Of two rows on one button the first that can act takes the press.
- **A page is behaviour** (`IPadPage`): what the layer shows (`PadElement`, in units of 1920 × 1080) and what its actions do, through a port of its own. The canvas, the focus and the size check use the same list of elements.
- **The registry** (`PadPages`) has one page for each screen, by the interface mode. A screen without one shows the original's window with the focus the pad has there today. **A new page or another layout is one entry there.**
- **The stack** (`PadStack`) follows the interface's mode stack and opens no window itself. Over the screen lie the pad's own layers (a question, a menu). Only the top one takes presses; a press or direction from before
  it opened does nothing until it is let go. B goes one layer back; in a choice of a target, which knew no way back on the pad, it drops the choice.
- **The focus** (`PadFocus`) is never lost: when its element goes, the next of the same list takes it. A list in one line goes round at a press, a grid and a held direction do not. Held, it repeats after 400 ms every 100 ms (`PadSteps`). Of two directions of the D-pad down at once the one pressed last counts, so a rolling thumb loses no press (ARC-GPAD-6778).
- **A row with a held action** (`PromptEntry.HeldId`) acts when it is let go and starts the held action after 0.45 s, or after the time the row names (`HeldAfter`); the share so far fills its prompt and is gone when the button is let go early. With Pad Holds on Toggle nothing has to be held: it acts at the press, so the held action needs a row of its own. A row that can only be held now names its held action alone and leaves the tap to the next row on the button.
- **Tests** play the layers with `PadDriver` and measure them by the [rules](../ui/console-interface/rules.md) with `PadLayerCheck` (`tests/Arcanum.Presentation.Tests/Pad`). A new page adds its way and its measuring there.

#### Which fight a new game starts with (ARC-GPAD-6626)

- **Rule** (`AreaGameSettings.ForNewGame`, owner 2026-12-28): a new game begun with the pad in hand starts with Default Combat Mode on Turn Based, as long as the player never chose the mode. The option shows it, and it stays for later games as any setting does. Both rule modes do the same: it is a setting of the player, no rule of the game.
- **What is a choice:** a change of Default Combat Mode, or Space (and the pad's own switch, which is the same). It is marked by the line `combat mode chosen` of `arcanum.cfg`; every other save writes the mark as it was. A file that has `turn-based` but no mark is older and counts as chosen. A loaded round turns the setting on, as before, and is no choice.
- **Never:** a chosen mode is not changed, a new game with the mouse or a key changes nothing, and neither a load nor a pad picked up in a running game switches anything.
- **Check:** `ViewerSettingsConfigTests`, the stage `pad-start` (a new game with a pad and no setting touched).

#### The canvas (ARC-GPAD-6639)

- **`PadPicture`** (`src/Arcanum.Presentation/Pad`) turns the layers into a list of marks: boxes, frames, lines of text, signs. **Every colour, distance and sign of the pad's interface is there**, free of Godot and tested.
  `PadCanvas` (`src/Arcanum.Godot/Pad`) only draws the marks. A page gives elements and never draws.
- **Pictures of things** are drawn with textures of the pad's own (`PadThingPictures`), one for each thing and drawn size, never with those of the game's windows: a texture keeps one HD copy, made for one size, so a second size takes the first one's copy off the screen. A page only names the thing. At most 256 are kept, more only while they are on the screen; all go with the game.
- **An element** (`PadElement`) has a kind, a box, a text and its size, and on wish `Detail` (a second text at the right edge: a price, a number), `Button` (a sign before the text: LB at the tabs, A at a thing in the world), `Centred` and `Grey`.
  A text breaks between words as far as its box is high; the rest ends in three dots. Text of a layer that does not cover the world gets a dark plate by itself unless a panel lies under it.
- **The focus** has a light fill, heavy dark text and a frame of 4 units on a dark ground. On a layer below it is a light border. What cannot act is grey, its border is weaker and its focus dull; [no frame is dashed](../ui/console-interface/look.md).
- **Prompts** stand right-aligned at one place, 48 units high, in the order A, X, Y, B. A held action is named in words and fills its prompt while the button is held.
- **Which layers show:** all from the topmost that covers the world (`CoversWorld`) up. That one paints the whole view and so hides the strips and windows of the original, which stay open and unchanged behind it. A layer that stops the world without covering it shades what lies behind.
- **The device in hand:** the pad shows the canvas; the mouse or a key takes it away, and the original interface stands there with the window that is open. A finger keeps the pad in hand ([touch](#touch-arc-gpad-6625)). The focus stays with the layer. The pointer is hidden while the canvas shows.
- **Sizes** are units of 1920 × 1080 and go with the view: `min(width / 1920, height / 1080)`, in the middle. The font is Alegreya ([file](../../assets/fonts/alegreya/README.md), Latin and Cyrillic); its size is the height from a tall to a hanging letter, as the
  [rules](../ui/console-interface/rules.md) count it, rounded up to a whole pixel.

With HD Off the text is drawn in the virtual screen and reduced with it: 18 units are 18.8 px at 1920 × 1080 and 12.6 px at 1280 × 800.

| View | 18 units | 22 units | 26 units |
| --- | ---: | ---: | ---: |
| 1920 × 1080 | 18.9 px | 22.9 px | 26.9 px |
| 1280 × 800 | 12.9 px | 14.9 px | 17.9 px |

- **The window:** no 4:3 picture, see [the whole window](#the-whole-window-arc-gpad-6646).
- **Touch:** a finger uses the prompts and the elements ([touch](#touch-arc-gpad-6625)).
- **Check:** `./arcanum smoke pr --stages pad`; `--env ARC_PAD_CAPTURE=PREFIX` saves pictures of a sample layer and of a talk.

#### The size of the text and the margin (ARC-GPAD-6627)

- **Two options**, Pad Text on the page **Gamepad** of the options and Pad Margin on the page **Video** (since ARC-GPAD-7032, as the page Gamepad has eight places and no ninth), saved in `arcanum.cfg`: **Pad Text** (`pad text`: `normal`, `larger`, `largest` for 100, 125 and 150 %) and **Pad Margin** (`pad margin`: `screen`, `television`). They act at once, also on the page that is open. 100 % and Screen are the default and change nothing of the picture.
  The last line of the page is **Theme** (`pad theme`: `wood`, `glass`, `auto`), the [look of the gamepad interface](../ui/console-interface/look.md#the-setting-and-auto).
  The page also holds Walk and Run, Answers Wait and Near Slots, which stood on the page Video, [Answers](#the-talk-arc-gpad-6597) and Empty Slots. It is there in both rule modes; the original's own lines stay where they were.
- **`PadLook`** is the choice as the layouts read it: the factor of the text, and the margin: 32 units, or 96 at the sides and 54 above and below. Units are those of 1920 × 1080 and go with the view.
- **A page names the usual size of a text, never the larger one.** `Measure` of its port takes the usual size and gives the width the text has now. Then one of two holds:
  - `PadGrowth` lays the page out for the larger text by itself: a box grows with its text and pushes what lies below it, a question grows around its middle, a column that no longer fits scrolls with the focus, and one with a text to read with the right stick or a finger on "Right stick: more". The tabs share their line and shrink, at most to the usual size.
  - A page with `FitsText` lays itself out with the look of its port: the world, the turn, the choice of a target and its menu, the slots, the talk, reading.
- **Prompts** stay in one line at every size. Where they have no room they are smaller than chosen, never smaller than 22. So is the plate of a target that would lie on the HUD, the slots or the hero: it takes the largest size at which it stands free, at the least the usual one, and keeps it while the same target is named.
- **The talk** widens the line and the answers with the text (to at most 1728 units), so they break where the usual size
  does and the answers stay under the feet of the two who talk.
- **The margin** of a television moves what stood nearer to the edge: the talk and the page that puts a thing on a button. The other pages and the HUD keep 96 and 54 with either margin.
- **The launcher** takes both options too, for mouse and keys as well ([launcher screen](../rendering/terrain-viewer.md#launcher-screen-arc-ui-014)).
- **On a television** the [rules](../ui/console-interface/rules.md) ask for 26 for labels too. Labels have 22 at 100 %, so choose 125 % there (27.5).
- **Not changed by the options:** the original's windows, and the main menu, the ready heroes, the new character, the options and the saves, which keep the original's pictures.
- **Check:** `PadTextSizeTests` lays out every page at three sizes and two margins and finds texts that are cut, that meet, that leave the margin or that no scrolling shows. The stage `pad` changes both options over every open page; the stages `options` and `menu` change and save them. `--env ARC_PAD_LOOK=150-tv` with `ARC_PAD_CAPTURE` or `ARC_PAD_TURN_CAPTURE` saves the pictures at a size (`125`, `150`) and with the margin (`-tv`).

#### The talk (ARC-GPAD-6597)

`PadTalkPage` (`src/Arcanum.Presentation/Pad`) shows the open conversation and orders the window of the talk through `IPadTalkPort` (`ViewerPadTalk` in the client), as a click or a digit does. So sounds, scripts and the windows an answer opens are the same.

- **The picture** (ARC-GPAD-7032) is near the original's and has no frames. The line stands on a soft dark ground over the heads of the two, in the middle over the speaker, with the speaker's name over it in the accent colour. The answers stand on one half-transparent band along
  the lower edge, in the order of the talk, without numbers, skills or prices; the one in focus has the accent colour, heavy letters and a thin mark at its left, one that cannot be given a mark in pieces. All text is 26 units high. The parts are those of
  [the kit](../ui/console-interface/look.md#the-kit-in-the-game) (`style/talk.json`).
- **The name** is the one the map shows for them (`AreaHoverIndex`, `IViewerPadPort.TalkName`), so a stranger is called by the description of one the hero has not met, and by their own name from the next talk on.
- **Which heads stay free:** the line stands over the higher one of the two heads that would be under its ground. A long line gets wider rows when it covers no head then, and one that is longer still shows as many rows as stand over the heads, at least three, and goes on with the right stick. A talk that is too high for the screen gets wider answers too; every installed line fits with its five longest
  answers (`PadTalkPageTests`, opt-in `DAT_ROOT`). **What remains:** a line may still cover a head where the two stand close under the upper edge, since the ground does not go on below, and where three rows of the largest text have no room. Other people near
  them may be covered too.
- **The world behind it** has nothing of the original's: neither strips nor small windows, and not the pad's HUD either ([who has the screen](#the-hud-arc-gpad-6599)). It stands higher while the talk is open (`PadTalkPage.Lift`, `ViewerPadTalk.LiftWorld`,
  `TerrainCameraController.Lift`), so that the band of five short answers leaves the two speakers free, as far as the name and a line of three rows still fit over the heads and the ground does not end below. The height is the same for every line of a talk, and the line stands at its
  final place while the world still glides there (`PadTalkGlide`). The view of the game itself does not move, so nothing is put back: with the mouse or a key in hand the picture stands as before at once. More or longer answers may still cover somebody.
- **The original's band and bubble** are open but not drawn while the pad is in hand (`AreaConversationPanel.StandsBack`); with the mouse or a key, and behind a screen without a layer such as the game menu, they stand there as before. Other people's bubbles stay.
- **Answers** (page Gamepad of the options, line `answers` of `arcanum.cfg`: `words`, `leads`; owner, 2027-01-02) is "The words alone" at first, as in the original. "Where they lead" puts at the right end of an answer, smaller and quieter, what the talk itself says it leads to (`PadTalkPage.LeadsTo`:
  "ends the talk", "trade", "training", "healing", "the map" and so on, "not now" for one that cannot be given), and an answer given already in this talk is quieter. An answer that leads to more talk has no word, and may still end it. What was asked is known only to the open talk: it is not saved,
  another talk begins anew, and answers given by mouse or digit do not count.
- **A new line** comes up 8 units out of the ground under it in 120 ms and can be read from the first frame; the first line of a talk stands there at once. **A line longer than its place** goes on with the right stick, which the prompts tell ("RS Read on"); its bar stays out of the margin too.
- **Against the prototype** (`tools/pad_prototype`, scene `talk`, 1.3): prompts that cannot act are left out and the Menu button has none, as on every layer of the game, where the prototype shows them dull. "Trade" stands for "his goods", since the word has to fit every merchant, and the second value of the option is shorter, so that it fits its field.
- **A** gives the answer in focus; a new line, or other answers to the same line, begins at its first answer. **Answers Wait** (page Gamepad of the options, line `answers wait` of `arcanum.cfg`: `off`, `quarter`, `half`; 1/4 second by default) is the time after a new line, and after a menu or a question over the talk closed, in which no answer is taken, and a press that began before the line or in that time never
  gives one. Mouse and digits do not wait. With the mouse or a key in hand, A over a talk that waits for an answer only takes the pad in hand.
- **B** moves the focus to the last answer with the transition `Exit`, `ScriptLine` or `FinalLine`, else to the last one, and gives none. An answer the runtime cannot run is grey and skipped. A talk that is over, never began or has no answer to give shows "Close".
- **Check:** the stage `pad` plays a talk to its end in both rule modes, with HD on and off; the stage `altar` gives the answer that opens the world map in a talk a script opened,
  and both look at every drawn frame of the windows a talk opens (`--env ARC_TALK_MAP_CAPTURE=PATH` saves the first frame of the map in `altar`).

#### The whole window (ARC-GPAD-6646)

Owner decision 2026-12-29 ([#6646](https://github.com/Simarglok/arcanum-steamwoven/issues/6646)): with the pad's interface in force the game never stands in a 4:3 picture.

- **When.** `PadWindow` follows "the pad's interface plays", but only after the device stayed for `PadWindow.Settles` (0.75 s, the one delay, after the tracker's 0.25 s). Two devices touched in turn change nothing. No setting is written.
- **HD On.** The game stands as with the screen "Full width", whatever the launcher's Screen line says.
- **HD Off.** The Original look keeps its scale and its place; its virtual screen runs on to the window's edges (`OriginalComposition.WholeWindow`: 2134 × 1200 for 1920 × 1080, 1920 × 1200 for 1280 × 800). So the hero, the strips and an open window
  stay where they are on the screen and only the border is new; in a window narrower than 4:3 the strips move to its upper and lower edge. A zoom that only the wider view's limit raised goes back with the picture. The art stays the original's.
- **With the mouse or a key** the picture of the settings is back. An open window, an item in the hand and the pointer's place on the screen are kept both ways.
- **What depends on the wider view:** the out-of-sight tests of the monster generators, of the restock and of its merchant search take the shown view, as in a wide HD window; the Original look's fixed 800 × 400 holds only in its 4:3 picture. So nothing
  appears before the player's eyes at the sides. What the hero notices, who acts and which sectors live do not read the view.
- **Not the pad's:** the launcher keeps the window's own pixels.
- **Check:** the stage `pad` at 1920 × 1080 and 1280 × 800, HD on and off; `--env ARC_PAD_WINDOW_CAPTURE=PREFIX` saves the world, a window, the map, the menu, a talk, the loading picture and a movie with both devices.

#### Menus, saves and questions (ARC-GPAD-6598)

- **The Menu button** is a row of the frame (`PadStack.Menu`), so every screen has it without a row of its own. It opens what Escape opens, by the same function and the same refusals (`InPlayMenuMayOpen`, `OpenInPlayMenuOverWindows`), and closes the menu from any window of it,
  the list of saves included. It does nothing in a question, on the death screen, in a movie and in the main menu (`PadLayer.MenuActs`). The diagnostic palette has no button of the pad, and a press that only takes the pad in hand opens nothing; with Original Windows the button opens the palette.
- **Menu, options and saves keep the original's picture** (`PadMenuPage`, `PadSavesPage`). Their layers draw only prompts, and the focus is the one the window has: a page takes the directions itself (`IPadPage.Move`), so there is no second focus.
- **Place of their prompts** (`PadStripScreen`, `IPadPage.LineRoom`; ARC-GPAD-7055): in the ready heroes, a new character and the lists of saves the line gives way to the round buttons of the bottom strip. Where it is as high as they are, as with HD at every size, the prompts stand in the
  middle of the message window between the two buttons, and at its lower edge, under the words, while the game tells something there. With HD Off and room under the picture they keep their line. The words on the prompts do not matter, so nothing jumps with the focus. Checked by `PadMenuPagesTests` and the stages `pad-start` and `pad`.
- **Options:** up and down choose, left and right change, LB and RB turn the page. Held, a slider goes on, a list changes once. B leads back to the menu, though the original's window has no Escape; options the O key opened alone end with B.
- **Quick save:** the in-play menu has the line "Quick Save" while the pad plays by its layers (`AreaMainMenu.PadInHand`). It saves as F7 does, after a frame without the menu, so the preview shows the game. The short menu (talk, trade, map, another's turn) has no line to save, as in the original.
  The six lines have the middle of the original's five (the first at y 118 instead of 143, `AreaMenuArtLayout.Button`), and the line in focus stays lit when the pointer only trembles (ARC-GPAD-7015).
- **Saves:** A saves or loads, X deletes, B goes back. A new save needs no name; on its row Y [types one](#typing-arc-gpad-6623).
- **A question of the game is one layer over all others** (`PadQuestionPage`, `ViewerPadMenu.Question`): to the main menu, out of the program, over a save, of a save to delete, and the box of an unusable HD pack. A chooses, B gives the second answer. It opens on the first answer, and on the second when the first loses something (a save, play that is not saved): `firstLoses`. The original's box stays open
  but unseen, and is there again with the mouse in hand; then it answers a press of the pad itself, but an A that would lose something only takes the pad in hand. Behind the bug report and the owner checks nothing is asked. **A new question is one entry of `PadMenuQuestions.All`.**
- **Check:** `./arcanum smoke pr --stages pad` (`--env ARC_PAD_MENU_CAPTURE=PREFIX` saves pictures of the in-play menu), `PadMenuPagesTests`.

#### From the start to the end (ARC-GPAD-6624)

- **Before the game the pad always has its layers:** in the main menu with everything that belongs to it (movies, options, saves, letters, editor, opening shop), whatever the line Controls says, as long as a pad is in hand (`ViewerPad.LayersRule`, `IViewerPadPort.BeforeGame`). Otherwise the option could not be reached.
  Mouse and keyboard see the original's windows, also with a pad lying plugged in. In the game itself the line Controls decides.
- **Main menu** (`PadMenuPage`): the original's pictures and their own lit line. B leads back and does nothing at the first window, also as the press that takes the pad in hand; the way out is "Exit Game". Escape is unchanged. Ready heroes: every direction turns, A starts. New character: up and down choose the row from top to bottom as the window shows them (portrait, name, gender, race, background, then Accept and Cancel; `AreaNewCharacterRow`, a test compares them with the places in the layout), left and right go through its values both ways, A goes on to the next one, types the name or accepts.
  The line in focus is lit again when the pad is taken in hand after the mouse had moved, and stays lit when the pointer only trembles, also the row of the new character (ARC-GPAD-7016).
- **The mark** (`AreaFocusMark`, ARC-GPAD-7051): a light outline drawn by code round the whole row of the new character and round the control in focus in the options, where the lit arrows or the red label alone were hard to see. The arrow keys have it too (up, down, left, right and Enter act on the new character as the pad does; the first key after the mouse only shows the mark). With the mouse in hand neither has one. The lines of the menus are lit as a whole, the chosen save is gold, the questions are boxes of the pad: none of them needs it.
- **Movies and slides** (`PadShowPage`): A or B skips one movie, as a key does; at slides A goes on and B leaves the show. The prompts stand over the movie and only while a press does something, so never over the loading picture. The start-up movies hear the pad before the world's frames run, the press that takes it in hand included.
- **Death:** by the rules Steamwoven the question to load the newest save is a question of the pad (an entry of `PadMenuQuestions.All`); Original asks nothing and shows only the slide.
- **Launcher** (`LauncherPanelPad`, `LauncherWay`, `LauncherPrompts`; [the screen](../rendering/terrain-viewer.md#launcher-screen-arc-ui-014), ARC-UI-6744): View held while the game starts opens it, on any pad (ARC-UI-6737). The engine moves the focus and A presses; a held cross or stick goes on through the rows with the repeat of the game's lists (`PadSteps`, ARC-UI-6745), without leaving them for the pages. On a line with values left and right change the value, one step for each press of cross or stick, and held on as a list does; on any other right leads to its presses. A leads to the values of a line, B from there back to it, from a page below another to the line that opened it, from every page to Play, and from there to Quit, which it does not press; during an installation it goes to Cancel, which asks first, and in a question B keeps everything as it is (ARC-UI-6743). The right stick scrolls details that are longer than their place. LB and RB turn the pages; one RB from Play is the line Window, and their signs stand at the ends of the row of pages. The prompts at the bottom right name only what a button does now. On the keyboard Enter, Esc, Q and E are A, B, LB and RB.
- **Folders and files in the launcher** (ARC-GPAD-6707; `LauncherFolderList`, `LauncherPanelFolders`; a page like the others since ARC-UI-6745): a button that asks for one opens the launcher's own list when the pad pressed it, and the system's window when mouse, key or
  finger did. The last press decides, since the pad counts as in hand only 250 ms after its first press. The list begins at the best folder known, else at the places: home, downloads and every drive (Windows), `/Volumes` (macOS) or `/`. A folder that passes the check of what is asked for begins on "Use this folder", any other on its first entry. Above the list stands what it is asked for and the folder shown, at the right the whole path of the row in focus. A opens or takes, B goes up one folder, from a
  place to the places, and closes there, back on the line that asked; LB and RB go ten rows. Another page above, pressed with the mouse or a finger, picks nothing either. Files show only where one is asked for, of that kind. A folder that cannot be read says so and the list stays. It only reads: "Use a new folder here: Arcanum" gives a path that the installer makes. What is picked goes on as
  a signal of the system's dialog, so through the same check. The engine's own `FileDialog` was tried with a pad and not taken: in its default view A opened no folder, B did not go up, and the focus went into text fields.
- **NOT READY:** "Install from Steam" needs a command pasted into Steam's console, so a keyboard.
- **Check:** the way in two parts that meet at the main menu: the stage `launcher` presses Play with A and finds the main menu, `./arcanum smoke pr --stages pad-start` goes on from there (`--env ARC_PAD_START_CAPTURE=PREFIX` saves pictures, `ARC_PAD_START_SIZE=2134x1200` lays the game out for a size, `ARC_PAD_START_HD=1` draws in HD, `ARC_PAD_LOOK=150-glass` takes the size of the text and the theme), the launcher part of the self-test (`ARC_LAUNCHER_FOLDERS_SHOTS=DIR` saves the list of folders), `LauncherModelTests`, `PadMenuPagesTests`, `LauncherFolderListTests`.

#### The target in the world (ARC-GPAD-6595)

- **What shows:** the thing the hero faces has a plate with its name, the word of what A does, and under it the lines of the game's hover window; the ring on the ground marks it. An examine script that keeps a thing silent keeps the name and the lines away; the ring and the word stay.
- **The ring** is the original's own, from the same drawer as under the mouse (`ViewerHoverRing`, [rings](../rendering/terrain-viewer.md); ARC-GPAD-6777): its key is what the pointer is on with the mouse and `ViewerPad.MarkedTarget` with the pad, so the two never show together; a pointer that moved a little and is seen for a moment while the pad stays the device in hand marks nothing. A creature or a trap has both rings
  with the art and colour the pointer would give it. With the pad they follow the moment: the combat mode at once, the reaction within 0.25 s (`AreaHoverRingDecision`), because a target stays the same for long. A thing that has no ring in the original (item, door, chest, furniture) is drawn brighter as under the pointer
  and has the lower ring alone, in white, at its place on the ground but drawn over it, for a wall with its door or a chest would hide it. The same holds for a choice of a target, the names and the target of a turn; a cell keeps the mark of the ground. The plain ring drawn in code stays for what the map draws no body of (a known trap without a picture) and for a folder without the ring's art.
- **Buttons:** A acts when it is let go; D-pad left and right take the previous and the next target; B stops a hero who walks by himself, else it drops the target, which stays dropped until he moves.
- **No rule of its own.** `ViewerPadWorld` (`src/Arcanum.Godot/Pad`) reads `PadNear`, lets `PadTarget` choose, asks `AreaObjectPress.WouldDo` for the word (`PadTargetWords`) and presses with `PressByKey`. When the answer changed since the word was drawn, the
  press does nothing and the new word shows. Under a finger on A and under the question the target does not change.
- **A at the dead in combat mode** goes with Alt, so it searches; nothing else gets Alt. What the click refuses is said in grey ("a companion, no attack", "not your turn", and "not now" during a cast or with a thing on the cursor), and A does nothing.
- **An attack on somebody who is no foe** (he neither fights the hero nor is hostile to him) is asked first, with the focus on the harmless answer; once in a fight for each person. A bed with somebody asleep counts as him. While a question or another layer lies over the world, the sticks move its focus and neither the hero nor the view, until they were let go; only under [the names](#the-names-of-everything-near-arc-gpad-6600) and over [the choice of a target](#the-choice-of-a-target-arc-gpad-6610) the right one still moves the view. This question is the pad's; the mouse asks nothing.
- **Who stands behind others** ([#6784](https://github.com/Simarglok/arcanum-steamwoven/issues/6784)). The mouse goes round a body with the pointer, the pad cannot. So a living creature whose whole picture lies behind critters, walls, scenery or things is in the list of `PadNear`, and with it in the turn, among the names and in the choice of a target, when the hero sees it
  by the game's own sight (0x4AF260 with the hero turned toward it, `AreaAiHost.HeroSees`: his Perception and a line that no wall and no living critter stops), or when in combat mode a press of the mouse without Alt goes through what covers it (0x551F80: followers and the dead), also while a spell or another choice is open. Unnamed stays what the hero does not see, what a closed roof covers, what is hidden or invisible, and what prowls.
  The sight is asked only for who is covered, again after 0.25 s or a step. The plate lies over the world, and where what is drawn over the target hides its whole picture, bodies alone or together with a roof, both parts of [the ring](#the-target-in-the-world-arc-gpad-6595) are drawn over the bodies, under a roof as before.
  That goes by what the map drew last (`TerrainCanvas.AreaBodyHidden`), so the hero himself, scenery the pointer goes through, a target that is the hero and a known trap count too ([#6799](https://github.com/Simarglok/arcanum-steamwoven/issues/6799)); a translucent or additive body, the rows of a body that stand in water, a faded wall and eye candy hide nothing.
  The ring goes up within 0.1 s and comes down when the target stayed in view for 0.5 s (`PadRingCover`), so it does not jump while the hero walks or turns before it. It changes nothing in what the pad may name, and with the mouse the ring keeps the original's order. `./arcanum smoke pr --stages pad-covered` checks the names and the ring; `--env ARC_PAD_COVERED_CAPTURE=PREFIX` saves pictures.
- **Any other covered target** stays for 0.5 s after another body hides it (`PadTargetWeights.CoveredSeconds`), unless the hero, steered by the stick, faces another that is clearly better, as beside a target in view; one that is gone, dead, hidden or out of reach is lost at once.
- **The plate** (`PadPlate`) covers neither the target, the hero, a text over a head nor the pad's HUD (its usual places, `PadWorldPage.HudPlaces`, and what it shows now) nor what a refused page tells, and keeps its side while that fits: over the target, over what stands there, under it, right, left.
- **Cost** in a debug build in the town: 0.04 to 0.1 ms a frame. The word is asked again every 0.1 s and at once when the target, his death, the combat mode or the turn changes, because at a body the question takes 0.4 to 0.6 ms.
- **Prompts:** five at most. "Next" stands in the line while nothing is chosen; with a target the D-pad goes on all the same, and the line names A, B, LB, Nearby and, while somebody follows, Companions.
- **Check:** `./arcanum smoke pr --stages pad-target`; `--env ARC_PAD_TARGET_CAPTURE=PREFIX` saves pictures, `ARC_PAD_TARGET_SIZE=1920x1080` lays the game out for a size and `ARC_PAD_TARGET_HD=1` draws its interface in HD.

#### Typing (ARC-GPAD-6623)

`PadTypingPage` (`src/Arcanum.Presentation/Pad`) lays letters over whatever waits for a text: twelve keys in a row, digits first, then the capitals, the alphabet, space, delete and done. A types, X deletes (held: all of it), Y is the space, the right trigger is done, B goes back.
The first letter of an empty text is a capital; the key "Abc" goes on to "ABC", which stays, and to "abc".

- **It keeps no text.** A field (`IPadTextField`, `PadTextFields.cs`) reads and changes the game's own. So a keyboard types into the same field at any time: the key takes the keyboard in hand, the letters go and the original's window stands there; with the pad they are back with the text as it is now.
  The press that takes the pad in hand does nothing else, whichever button it is. **A new field is one entry in `ViewerPad`.**
- **Length and letters are the field's own rule:** a key it does not take is grey, and Cyrillic is offered only where all of it is taken.

| Field | Opens | Length | Letters | Done | B |
| --- | --- | ---: | --- | --- | --- |
| Name of a save (`AreaSaveList.Description`) | Y on the row of the new save; A there saves without a name | 80 | Latin, Cyrillic | saves, as Enter | back to the list, the text stays |
| Name of a hero (`AreaNewCharacter`) | the game types the name | 22 | code page 1252: no Cyrillic | as Enter | as a click beside the field |
| Note of a map (`MapNoteEntry`) | the map waits for the note | 49 | one byte a letter: no Cyrillic | keeps the note, as Enter | as Escape |

- **The keyboard of the system.** Godot 4.7.2 has no virtual keyboard on Windows (`DisplayServerWindows::has_feature` does not name `FEATURE_VIRTUAL_KEYBOARD`, and `LineEdit` asks for none without it), so the game opens none. One the player opens sends keys, which count as a keyboard.
  Not known without the device: whether it opens by itself, and whether the pad's buttons reach the game as well while it is open.
- **Orders typed to companions** stay with the keyboard.
- **Check:** `PadTypingPageTests`, `./arcanum smoke pr --stages pad`.

#### The choice of a target (ARC-GPAD-6610)

- **One layer for all** (`PadChoicePage`): a spell, a thing used on something, lockpicks, the skills Pick Pocket and Disarm Traps, a throw, a follower's orders Attack and Walk. The game's own mode opens it and closes it, whichever way that mode was entered, so nothing has to open the page. The world, its HUD and the camera of the right stick stay.
- **Buttons:** the D-pad goes to the previous and the next thing; the left stick moves a mark over the ground cell by cell, on while it is held (where the act takes no ground it goes through the things). A acts, B leaves, as the right button does. LB spares the party or strikes it too, only at a spell that harms.
  Where nothing but ground fits, the D-pad moves the mark as well.
- **What may be meant** is what the mouse's press there would take: `ViewerPadChoiceAsks.Fits` asks the spell's and the item's own pick (`PickTarget` with the mask, `PickAt`), the throw's, the lock's, the trap's, the pocket's and the order's own test. "Myself" is an entry where the spell or thing takes the hero.
- **Which is first** (`PadChoice.Order`): a foe for what harms, a throw and an attack; a friend for what helps, himself after the others; else the nearest. Whoever goes away or dies gives his place to another of the wanted side, never to somebody else, and A presses only the one that was meant, in the choice that was drawn: once an act has closed it, a second press in the same frame does nothing.
- **The mark** starts at the nearest foe that is in view and allowed, else at the hero or beside him. When the right stick moves the view away it stays at the edge of the view. The ground the act reaches is drawn from the record of the spell (`SpellTargetRules.Form`): a radius, the line of a wall, or one cell; a thrown thing that casts where it lands shows that spell's.
- **The plate** has the name, the word of A, the [chance](../world/rule-modes.md) and what would refuse the act: "Too far", "No clear line", "Not enough strength for it". A spell asks `SessionSpellCaster.ForecastCast`, the checks of the cast itself without its costs; a throw its own range. They are told and never keep A back, but for a throw in a round: the plate tells the points it takes, and where the turn does not pay for them A does nothing, since the game would take the turn (`ViewerPadTurn.Throw`). The Original rules tell no chance and no such refusal (`ActionChancesHidden`), but the points of a round.
- **The points of a round** (ARC-GPAD-6702) stand first on the plate, in both rule modes: "Takes 7 of 8 points", the way and the act together, by the plan of the turn (`ViewerPadChoiceAsks.Plan` over `PadTurn`, in the words of `PadTurnWords.Warned`). Lockpicks and a theft take the way and 4 points, as in the menu of a target, and a body the way and the search; under the Original rules a body the hero sees opens on the spot, so no points are told, and one he does not see is no target (ARC-SKILLS-6728).
  A thing walks up as `AreaItemAimHost.Forecast` says and takes the points of its use: none for a trap device, 4 for each spell it casts, else 4. A spell and the disarming take 4 from where the hero stands. What the points do not reach stands right under them, "too far for this turn", "too few points" or "no way there", and fatigue in their place "Too few points: takes 2 fatigue".
  It only warns: but for a throw A does what the game allows. A follower who would pick the lock "cannot in your turn", and orders to followers take nothing of the hero's. Outside a round nothing of it is told.
- **The press** goes the mouse's own way: `WorldRouteClick` with an aim (`ViewerPressAim`) where the pointer's pick would be asked, so every guard, message and cancel is the mouse's. After a spell the choice stays open, as the game's cursor does; an item, a skill, a throw and an order close it.
- **Shift and Alt** are parameters of `ActivateSpell`; the keys still set them for the mouse. All 564 activations of the spells with each of their four states are compared in the stage.
- **The pause** of the scheme does not hold the world while the last cast plays or its missile flies; a thing in hand for a throw counts as a choice (`AreaPadPause`).
- **Code:** a new kind of choice gets its value in `PadChoiceFor` and its line in each method of `ViewerPadChoiceAsks`; the page and the drawing need nothing.
- **Cost** in a debug build in the town: 0.06 ms a frame, 4.9 ms for a new list of 13 things, every 0.25 s.
- **NOT READY:** over an open inventory or loot window the choice is still the original's (the bag is [#6604](https://github.com/Simarglok/arcanum-steamwoven/issues/6604)). A thing without a name is not offered; the mark reaches its cell. A pocket has no chance before its window opens, and an item tells neither reach nor sight, because the hero walks to its target.
- **Check:** `./arcanum smoke pr --stages pad-choice`; `--env ARC_PAD_CHOICE_CAPTURE=PREFIX` saves pictures, `ARC_PAD_CHOICE_SIZE=1920x1080` lays the game out for a size and `ARC_PAD_CHOICE_HD=1` draws its interface in HD. Without Godot: `PadChoicePageTests`, `PadChoiceTests`.

#### The ten slots and the two last actions (ARC-GPAD-6611)

- **The same records** as the keys 1 to 0 and the bar of the original (`QueryHotkeys`), in that order: 1 to 4 lie on X, Y, RB and RT, 5 to 10 on X, Y, RB, RT, A and B with LT. The two last actions lie on D-pad left and right with LT, the names of everything near on D-pad up, the companions on D-pad down. The game remembers as a last action only what was chosen from its lists of spells and skills, never what a slot did.
- **In view** stand the four near ones as pictures alone (ARC-GPAD-7119, play 2.3 of the [prototype](../ui/console-interface/pad-prototype.md)): the [picture](#the-pictures-of-the-slots-arc-gpad-7021), over its upper edge the sign of the button, in the corner how many of the thing are left. Name, cost and the reason why it cannot act are told by the press. The line **Near Slots** (page Gamepad of the options, `near slots` in `arcanum.cfg`: `always`, `fight`; always by default) hides them outside a fight; their buttons work all the same.
- **The empty ones** of those four (ARC-GPAD-7062) stand there by the line **Empty Slots** of the same page (`empty slots` in `arcanum.cfg`; it acts at once, and Near Slots goes first):
  - `briefly`, the default: for 3 seconds, then they fade within half a second. The time (`PadEmptySlotsClock`) begins when the player comes back to the play screen from the bag, the character, the spells, the screen that puts something on a button or a trade, when a game begins or is loaded, and when something else lies on one of the ten slots, so also when the last potion is used up. Another count, a reason or a last action is no such change. Any page opened meanwhile begins it anew on the way back; what lies over the world does not: the choice of a target, LT, the names, the menu of a target, the companions. Where Near Slots hides the slots outside a fight, the time begins when the fight brings them. It is time of the screen: no pause of the game stops it.
  - `always`, and `never`.
  - The button of an empty slot tells how it is filled and shows the empty ones for the same time, with `never` too.
  - Filled slots keep their places. What is out of view is not laid out, so its room belongs to the world, for a finger and for the name of the target too. The small plate of LT, its sign alone, goes with the empty ones when none of the slots 5 to 10 holds something. LT shows all of its slots in every choice.
  - Fading lays nothing out anew: the canvas draws the marks with `PadMark.Fades` with less strength.
- **LT** held brings the others until it is let go; a tap (under 0.3 s) keeps them open for one use, and a second tap closes them. With Hold: Toggle every press counts as a tap. The world goes on under them and the left stick still walks; in a fight without rounds it stands still, as Pad Pause has it.
- **A press** goes the way of the key (`PressHotkey`, `PressRecentAction`), so every guard, message and cost is the key's. What needs a target opens [the choice](#the-choice-of-a-target-arc-gpad-6610); there the slot's own button does what A does (the slots 5 to 8 with LT, and without it when LT was only tapped or Hold: Toggle is on), and another slot that chooses a target takes the place of the choice; prowling, or a thing that is put on, leaves it open with the slot that opened it. B always leaves, so slot 10 is confirmed with A. The rule of two quick presses holds for A and for the slots: the same button pressed again within `PadStack.QuietAfterA` does nothing when the slot did something and opened no choice, also when it is another slot by then (5 after a tap of LT, then 1).
- **Grey** is what cannot act now, with the reason (`PadSlots.Of`): dead, unconscious, not your turn, few points, too tired, no use here. Every reason is an answer of the game's own test; "too tired" is `ForecastCast`, which the Original rules do not tell, and which refuses only a spell that would take the hero more than 15 under nothing. A grey slot is still pressed through the game, and the whole reason is told unless the game posted a message itself.
- **An empty slot** says how it is filled: with Y in the bag or on the page of spells ([below](#a-spell-a-thing-or-a-skill-on-a-button-arc-gpad-6613)).
- **Place** (`PadSlots`): four squares of 96 on a cross in the order of the buttons, right below; the six with LT in the same places and two more of them, the two last actions on a second cross at the left. A name of the target and the names of everything near keep free of them.
- **Code:** `PadSlots` and `PadSlotsPage` (`src/Arcanum.Presentation/Pad`), `ViewerPadSlots` (`src/Arcanum.Godot/Pad`). `IPadPage.Watch` gives a page the raw frame before its actions, for the time LT is held.
- **NOT READY:** in the bag, where a spell or a thing chooses a thing there, the slot's own button does not confirm; A does.
- **Check:** `./arcanum smoke pr --stages pad-slots`; `--env ARC_PAD_SLOTS_CAPTURE=PREFIX` saves pictures, with `--env ARC_PAD_SLOTS_PICTURES=active` only those of the play screen and the active spells. Without Godot: `PadSlotsPageTests`, `PadEmptySlotsTests`.

#### The look of the HUD (ARC-GPAD-7027)

Plates, bars, slots, prompts and the signs of the buttons are parts of a kit in one of two themes ([the kit in the game](../ui/console-interface/look.md#the-kit-in-the-game), [the signs of every pad](../ui/console-interface/look.md#the-signs-of-every-pad)).
The places and sizes below do not depend on it. Without the kit, or without one of its parts, the same things are drawn with plain lines.

#### The pictures of the slots (ARC-GPAD-7021)

- **What is shown:** a spell its icon, a thing its picture in the bag, a skill the icon of the original's bar (`PadSlot.Picture`, a name; `ViewerPadSlots.PictureOf`). The canvas finds the picture by its name as on every page, so they are the same ones, in HD or the original's, and no copies of files. An empty slot has none.
- **Where:** in the four near slots, the six with LT and the two last actions the picture alone, 76 units in a square of 96. On the screen that puts something on a button it stands at the left end of the slot, 88 units wide, with the button's sign on its corner (`PadElement.SignOnPicture`) and name and count at the right.
- **Dimmed** (`PadPicture.Dimmed`) is the picture of a slot that cannot act now; its frame and sign are grey too.
- **Size:** a slot is 96 x 96 at every size of the text. The four near ones with the HUD in calm play cover less of the screen than the limit of the test, 11.5 %, and growth over it is a finding; the hero, the line of prompts and the strip of experience stay free (`PadSlotsPageTests`). The two last actions stand side by side, since a third column would reach the hero.
- **Each frame** the HUD's canvas asks for its few pictures and draws again only when one is another (`PadCanvas.Stand`), so a change of HD shows at once; the stage `pad-slots` measures the cost and fails above 0.2 ms.

#### A spell, a thing or a skill on a button (ARC-GPAD-6613)

- **The screen** (`PadPutPage`, a layer over the page that asked) shows the ten slots as they lie under the thumb: 1 to 4 at the left, 5 to 10, which need LT, at the right. It opens with Y on a thing of the bag, on a known spell and on a spell of the held thing (every one its pane lets the mouse drag), with "Put on a button" in the menu of X in the bag, and with X on a skill of the page Character.
  Any page opens it with `ViewerPad.Put.Open(HotkeyEntry)`; the skills come so from the page Character ([#6618](https://github.com/Simarglok/arcanum-steamwoven/issues/6618)).
- **Buttons:** A lays it on the place in focus; X, Y, RB and RT lay it on theirs, and with LT held or tapped X, Y, RB, RT, A and B on the others. B leaves. The press ends there: nothing of it reaches the page or the world. The button that opened the screen, Y or X, is one of them too: pressed again within 0.25 s (`PadStack.QuietAfterA`) it lays nothing, and the time begins anew.
- **Emptying:** the right stick pushed in empties the place in focus. X is the first slot and nothing else, so it acts at the press.
- **The focus** begins where the entry lies already, else on the slot that has a thing of the same kind, else on the first empty one.
- **The rules are the game's** (`AssignHotkey`, `MoveHotkey`, `ClearHotkey`; `QueryHotkeyRefusal` tells beforehand what `AssignHotkey` would refuse, by the same code, `SessionHotkeyFit`): no worn thing, no gold and no ammunition, one kind of thing on one slot. A thing leaves the grid; what lay on the slot comes back into it. What lies on a slot already changes places with the
  other one, so the pad lays a spell on one slot only, though the mouse can lay it on several.
- **A refusal says why** beside the prompts, and in the menu of X the entry is grey with the reason. A spell, a skill and the emptying wait for the hero's turn, as the mouse's drag does.
- **Check:** `PadPutPageTests`, `PadBagPageTests`, `PadSpellsPageTests`, `HotkeyStateTests`; the stage `pad-slots` in both looks and rule modes.

#### The turn (ARC-GPAD-6615)

While a round runs the world has another page, `PadPages.Turn`, whoever acts. It orders only in the hero's own turn, when he does nothing else.

- **The marker** goes by cells with the left stick, from the hero or from what is meant. A cell with a thing or somebody on it means that one. D-pad left and right go through the foes in view, the nearest first; up and down choose the part of the body. B brings the marker back to the hero, or stops him while he walks. After a foe falls nobody else is chosen. When a foe is chosen the view goes to him, within its bounds, until he stands clear of the HUD (`ViewerPadTurn.Roomy`).
- **What is drawn** comes from the plan of the turn (`PadTurn`), the same that is ordered: the way, the ground the points reach (lit where a blow is left, dark where only the walk is paid; [the marks of a fight](../ui/console-interface/fight-marks.md)), and at the target what it takes, what the running costs in fatigue, the chance and the part of the body. Under "Your turn" and the points, those the plan leaves ("3 points left") or lacks ("2 points short"), in the panel to the right of health and fatigue, lie the twenty lamps of the points (`PadHud.TurnAt`, `PadTurnLamps`, by `ActionPointRules` of the mouse's combat bar, CH2 to CH5): green for what is left after the plan, orange for what A takes, red for what it takes beyond his points, dark for the rest ([the look](../ui/console-interface/look.md#parts-for-every-element), ARC-GPAD-7030). In another's turn three green lights run along them, one step in 0.1 s. They stand there under the choice of a target too, with what it takes. What the choice asks stands over that panel, and higher where companions stand. No reach is shaded under a closed roof.
- **A** walks, or walks up and acts: strikes, picks up, opens, searches. He runs, as after any press on a thing; the left stick pressed (L3) makes an own walk a slow one. When the way is too long A says "Go nearer" and is an ordinary walk to the last cell the points pay for: it costs no fatigue for points and never the turn. The menu of the target (A held) prices each order by a plan of its own (`PadTurnMenu`), the way included and always as a run, whatever gait the hover window counts with. The lock and the pocket take the way to it and 4 points; to look into a pocket takes nothing, so its points are those of one theft. A trap is disarmed from any distance for 4 points. What the points do not reach is grey ("too far for this turn", "too few points"); where fatigue is paid for missing points the entry says how much. A thing is attacked only from where the weapon reaches it, else "go up to it first".
- **Prowling** is A held with the marker at the hero (with Pad Holds on Toggle one press starts its time and another stops it), or a [slot](#the-ten-slots-and-the-two-last-actions-arc-gpad-6611) that holds the skill. A blow planned from where the hero stands counts the backstab; after a way it does not, since the foe may turn.
- **LB** ends the turn as the key E does. With points left it has to be held for a second (`PadLayer.LongHold`), and the prompt "Hold: End turn" fills meanwhile; let go before, nothing happens, and nothing asks ([#6785](https://github.com/Simarglok/arcanum-steamwoven/issues/6785)). Without points a press does it at once. With Pad Holds on Toggle one press starts the time and a second one stops it. One hold ends one turn, also where the next one is the hero's at once.
- **The line of prompts** begins at least 14 units behind the panel of the points, in each size of the text and with the signs of every pad (`PadHud.PromptsFrom`, ARC-GPAD-7111). Its five prompts fill that place at the smallest text, 22 units, so their words are short: "End turn", "Next", and for A "Nearer" and "Go" where the plate of the target says "Go nearer" and "Go there". In a window where the letters, a whole number of pixels high, come out wider than that, each prompt gives up to 4 of the 16 units behind its words. `PadTurnPromptsTests` lays them with the widths of the font; a longer word there or in the choice of a target in a turn turns it red.
- **Early presses:** an order counts only when the hero could act for 0.25 s. A button held from the world, or from another's turn, orders nothing.
- **Somebody the player does not see** is not given away: way, points, word, chance and reach are told as if nobody stood there. `PadTurn.AsSeen` plans the same order again over the ground and the line of fire without them, for a walk, a blow, a shot and every act at a thing. The hero goes by the true plan: round them, or as near on the way told as the points pay for. The menu of the target does the same. Where they shut the way right beside him, or stop a shot told from where he stands and no other place for it is in reach, both do nothing.
- **By rule mode:** the order of turns stands above, in the [chosen style](../ui/console-interface/fight-marks.md#the-order-of-the-turns), under the Steamwoven rules and nowhere in Original (`TurnOrderListHidden`); in Original the chance is the number of the original's panel, which knows no part of the body, and a fast walk ends after one row of cells.
- **Cost:** the search for the reach takes about 3 ms a frame, and the reach is drawn when it is whole; the plan is asked again when something changed, else every 0.25 s.
- **Code:** `PadTurnPage` (buttons and picture), `PadTurnChoice` (what is meant and what A does, without Godot), `ViewerPadTurn` (what the running game says).
- **Orders to companions** are at LT and D-pad down, because down alone aims, and at "Give an order" in the menu of a companion the marker stands on. They take none of the hero's points and leave him his turn ([the page](#the-companions-and-their-orders-arc-gpad-6617)).
- **Check:** `./arcanum smoke pr --stages pad-turn` plays a fight in both rule modes, normal and fast; `--env ARC_PAD_TURN_CAPTURE=PREFIX` saves pictures, `ARC_PAD_TURN_SIZE=1920x1080` lays the game out for a size and `ARC_PAD_TURN_HD=0` draws it without HD. Without Godot: `PadTurnTests`, `PadTurnPageTests`.

#### Combat, and the fight without rounds (ARC-GPAD-6616)

- **LB in the world** does what the key R does (`AreaHeroCombatHost.ToggleCombatMode`), and its prompt says which: "Combat" or "End combat". Under attack the game keeps the weapon ready, and its own line (`intgame.mes` 24) stands beside the prompts. When LB ended the last turn of a round, a second LB within 0.25 s does nothing: it was meant for that turn.
- **With rounds on** the ready weapon begins one, and there LB ends the turn. No round of the game ends by itself, so with the marker at the hero and nobody near fighting him or his followers (`QueryCanExitCombatMode`) **B** is "End combat" and ends the rounds. A second quick B after one that let the target go does not.
- **Without rounds** the target and A are those of calm play. In combat mode D-pad left and right go over the living, and over bodies, doors and things only where nobody lives nearby; the names (D-pad up) reach everything.
- **Pad Pause** also holds real time while the six other slots are open in combat mode; in calm play the world goes on under them. The choice of a target holds it as before.
- **Rounds on and off:** Options, Game, Default Combat Mode. No button of the pad switches them in the world.
- **Check:** the last part of `./arcanum smoke pr --stages pad-turn`; without Godot `PadWorldPageTests`, `PadTurnPageTests`, `PadTargetTests`, `PadMenuPagesTests`.

#### The menu of a target (ARC-GPAD-6602)

- **Buttons:** A held for 0.45 s opens it, with the share so far in the prompt "More", and then does not do what A alone does; X opens it only at the [names](#the-names-of-everything-near-arc-gpad-6600) (D-pad up, then X), so nothing has to be held; in the world X is the first of the [slots](#the-ten-slots-and-the-two-last-actions-arc-gpad-6611). With Pad Holds on Toggle nothing is held, so the names are the only way. Up and down choose, A orders, B goes back. The world's sticks rest while it is open. It closes when its target goes.
- **Entries** (`PadTargetMenu`), each only where it has a place: what A does, look closely, pick the pocket, pick the lock (the hero holds lockpicks), disarm the trap (the party knows it), attack, draw it nearer, without walking up. What cannot be done now is grey with the reason. Look closely shows the lines of the hover window in the
  same place and nothing more.
- **No rule of its own.** `ViewerPadTargetMenu` (`src/Arcanum.Godot/Pad`) asks the game for every entry and orders through the functions behind the mouse's press: `PickPocketOn`, `PickLockOn` and `DisarmOn` take the key of the thing, and `AreaObjectPress` attacks (`AttackByKey`) or presses with Shift (`FromHere` tells whether that reaches). An
  order whose entry has gone or turned grey since does nothing.
- **Who acts:** with Follower Skills on, the entry names the better follower and tells his chance; "Pick it myself" and "Disarm it myself" keep the job for the hero, as Ctrl does with the mouse. The [chance](../ui/console-interface/game-plan.md#chances) is `GameSessionOwner.Chances`, so the Original rules show none (`PadChance`). The pocket never tells one: it
  differs with each thing. The game refuses the pocket of somebody the hero does not see (0x572370: he turns to them, then sight 0x4AF260: a free line and the reach of his Perception), the mouse too; the entry says which it is, for the picture may show them.
- **Its place** is that of the plate. A menu that has room on no side slides along the target, and covers a part of the HUD before the hero and never the target (`PadPlate`).
- **The lock** stands at every door, window and container and does not tell whether it is locked.
- **An attack** readies the weapon first. On somebody who is no foe, or on a companion, it asks first, with the question of the target in the world; "Let be" leads back into the menu.
- **In a round** the entries stay and show their points, as the game counts them for the pointer, the way included; "without walking up" counts the act alone. A follower's pick is grey then, because the game refuses his start in the hero's turn. In another's turn all but the look and the way to the orders is grey.
- **At a companion** "Give an order" leads to [the orders](#the-companions-and-their-orders-arc-gpad-6617) with this one chosen.
- **Check:** `./arcanum smoke pr --stages pad-target-menu` (the variables of `pad-target` work here too), `PadTargetMenuTests`, `AreaObjectPressTests`.

#### The companions and their orders (ARC-GPAD-6617)

- **D-pad down** opens the page (`PadCompanionsPage`) over the world, which stands still; LT and D-pad down does the same. In [the turn](#the-turn-arc-gpad-6615) down alone aims, so there LT and down opens it. It opens while somebody follows the hero, or waits near enough to be called.
- **Who** stands at the left: "Everyone", then the companions in the order of the portraits (`QueryParty().Followers`), the summoned ones too, each with health and fatigue as number and column, "down", "poisoned" and "too far to hear" (over 10 cells). D-pad left and right choose one. One who dies or leaves while the page is open stays chosen as "no longer with you", with every order grey, until the player chooses another; "Everyone" says "nobody follows you" when the last one goes. So A never orders somebody who was not meant.
- **What** stands at the right in the words of the game's own menu (`mes/follower_ui.mes`; a row it does not have is missing here too). Up and down choose, A orders and closes the page, B goes back.

| Order | Mouse and keys | For everyone | For one |
| --- | --- | --- | --- |
| Walk, Attack | F1, F2; the menu at the portrait | the choice of a target | the choice of a target |
| Stay Close, Spread Out, Back Off | F3, F4, F5; the menu | at once | at once |
| Follow | F6, in Steamwoven alone | at once, those who wait nearby too; not there under the Original rules | the game has none |
| Wait, Inventory, Character Sheet | the menu | grey, "choose one" | at once; the belongings open as [their page](#the-exchange-screen-arc-gpad-6606), the sheet as the page Character |
| Leave, move and the other typed words | the typed order | keyboard only | keyboard only |
| Talk | a click on the portrait | | A at the companion in the world |

- **No rule of its own.** An order to one is the press on the entry of the original's menu (`FollowerMenuChosen`), one to everyone the preset of the key (`OrderEveryone`, `CompanionOrderRules.Preset`). An order that waits for its target (`_pendingOrder`) may now be for everyone; the mouse never makes such a one. F1 to F6 are as they were.
- **Grey** with its reason: another's turn (for "Everyone" only: an order to one is the menu's and is taken then, its walk or attack waits for the hero's turn to choose the target, [R6892](../research/ledger/ARC-UI-6892.md)), a hero who is down (walk and attack), a mind held by a spell (wait), belongings that do not open, and an order nobody would hear, which `CompanionOrderRules.PortraitReceiver` and `AllInReach` answer.
- **After an order** the companion answers as always, and the pad tells beside the prompts what was ordered.
- **Check:** `PadCompanionsPageTests`, `./arcanum smoke pr --stages pad`; `--env ARC_PAD_ORDERS_CAPTURE=PREFIX` saves pictures.

#### The names of everything near (ARC-GPAD-6600)

- **What shows:** D-pad up lays the names of what is near over the world, those of the list of `PadNear`, nearest first. Up to six stand over their things; a name that would cover another, the HUD or a spoken text goes up, at most as far as the plate of a target does
  (`PadNamePlaces`). More than six, or names that moving up does not part, are a list at the right with the steps to each thing. It becomes one also while it is open, and then stays one until it is closed, so it does not jump back and forth. A line below the names tells which one has the focus.
- **The thing in focus is the marked target** in place of the faced one: the ring of the target is at it, beside the list also its plate. So a name costs nothing of the game's: only the thing in focus is examined, as when the pointer enters it. One whose script keeps it silent then reads "Something".
- **Buttons:** the D-pad and the left stick move the focus; LB and RB go to the next name, in the list to the next filter (all, people, things, doors and chests; the rest, such as scenery, is under "all" alone). A does what A does in the world with that thing, the question before an attack included, and
  closes the names; B closes them and leaves the target as it was, and so they go when the mouse or a key is used. X opens the [menu](#the-menu-of-a-target-arc-gpad-6602) of the one in focus, who is the target then; B leads from it into the world.
- **The world goes on.** The names follow the things and the view, which the right stick still moves; the hero does not walk by the stick meanwhile. What is gone, hidden or out of reach loses its name at once, the thing in focus after the 0.5 s of a covered target, and the next one gets the focus.
- **Code:** `PadNamesPage` (`src/Arcanum.Presentation/Pad`) over `PadList` and the strip of `PadPageFrame`; `ViewerPadWorld` answers it.
- **Check:** the stage `pad-target` with the pictures `names` and `names-list`.

#### The sticks in the world (ARC-GPAD-6596)

- **Walk and run.** A push up to the border walks, beyond it runs: from 0.8 of the way between the deadzone and the edge, and a walk again below 0.7 (`PadGait`), at once, also [within a tile](../world/gait-runtime.md#the-stick-within-a-tile-arc-gpad-7024). The stick's speed setting does not move the border. It holds from the first push on, also when the mouse was used last.
  The option **Walk and Run** (`pad gait`: `tilt` or `switch`) makes it a switch on the left stick instead, which walks at first. It stands on the page Gamepad. The choice goes into
  the hero's held walk ([gait](../world/gait-runtime.md)); what he then does is the game's.
- **Any angle.** The option **Stick Walks** (page Gamepad, `stick way`; 8 directions by default) lets him go [where the stick points](../world/gait-runtime.md#the-line-of-the-stick-arc-gpad-7025) instead of along the nearest of eight directions.
- **Gliding.** Two more values of that line let his body [glide and stop where the stick is let go](../world/gait-runtime.md#the-body-that-glides-arc-gpad-7026), not in the middle of a tile.
- **Left stick pressed:** the skill bar's Prowling button, or the switch.
- **Right stick:** it pans. Pressed it shows the next step of the zoom, after the last the first: the whole steps of the Steamwoven look, else 1, 2 and 4 times. Held it centres the view on the hero, as the key Home does. With Pad Holds on Toggle
  nothing is held, so it only zooms; the view goes back to the hero when he walks.
- **Held, it walks on** (ARC-GPAD-6790). One push is enough: round a bush, past a companion in combat mode, over a move of the map's window, after a window of the game closed. [How](../world/gait-runtime.md#the-held-stick-arc-gpad-6790).
- **On a page** neither stick reaches the world, also in the pane of spells, which leaves the world free; after it a stick works again once it was let go.
- **The triggers** do not zoom while the interface plays. With another choice on the line Controls all of this is as it was.
- **Code:** `PadWorldPage` holds the two sticks as quiet rows, which act and are named by no prompt, beside the rows of the [target](#the-target-in-the-world-arc-gpad-6595). A, B and the D-pad left and right are the target's; the other buttons of the world still go to the original, and a new action of the world is a row there.

#### The stick at a door (ARC-GPAD-6789)

- **What it does:** the left stick held at a shut door that is not locked opens it, and the hero goes on through it. `StickDoorPush` (`src/Arcanum.World/Locks`) starts the hero's door goal 11 (`OpenDoorRequest`), so the lock, the door's trap and script, the sound
  and the 2 points of a round are those of A on the door. The held walk is asked for no tile behind a shut door.
- **A push** lasts more than 250 ms, the time after which the original takes a button for held. Straight at the door it counts from where the stick was turned, so a hero who walks up to it does not wait there.
- **Aslant:** a door stands on the edge of a tile, and four of the stick's eight directions, among them straight up on the screen, meet that edge at its corner, where the wall shuts the step. On the tile before the door such a push means the door; aslant it counts from
  that tile on. The hero turns to the door and takes the one step through it, also when it stood open. Farther along the wall the held walk slides him to the door's tile, where the push means the door; where no slide leads there nothing happens.
- **Once for each push:** a door that stays shut (locked, held, a trap noticed now, a script) tells it once and is left alone until the stick is let go or the hero goes elsewhere. A door whose trap he knows is not tried; A opens it. A window is no door.
- **Unchanged:** A and its word, and the pad's own turn of a round, where the stick moves the marker.
- **Check:** the stages `stick-door` (the town) and `stick-door-inside` (an interior), `StickDoorPushTests`.

#### The pages, the list, the quantity box, the logbook (ARC-GPAD-6603)

- **The frame** (`PadPageFrame`): Inventory, Character, Spells, Schematics, Logbook, Map, Rest, Fate. View opens the last page that was open, LB and RB go round through all eight ([six names](#the-look-of-the-pages-arc-gpad-7031) in the row), View and B lead back to the world. Which page is open is told by the interface's mode stack; the frame remembers the last one and,
  since the pane of spells is no mode, that the pad opened it as a page. A pane opened with the mouse is no page.
- **Opening** goes through the function of the bar button or key (`ViewerPadPages.Open`), so refusals, sounds and scripts are the game's. A page that refuses is told beside the prompts for five seconds (in the world behind the values of the HUD), in the words of the game's own message where it posts one, and the frame goes on to the next. When all others refuse, the page that was open is opened again (when it now refuses too, the world is left with the notice). In the turn of another no page opens and the open one stays, as with the keys; the quantity box then takes no press either. The map waits
  for the hero to end the step, as with its key: the world stands there until it opens by itself.
- **A page that is not built** shows the original's window; the prompt line names LB, RB, View and B. **A page is built** by one entry in `ViewerPadPages.Pages`: its layer comes from `PadPageFrame.Layer`, its two lines of tabs from `PadPageFrame.Elements`, LT and RT from `PadParts`, which keeps the focus of each part. The signs of these
  buttons stand at the tabs, so `PadLayer.Unnamed` keeps them out of the prompts. The bag has its own picture too, [below](#the-bag-arc-gpad-6604), and so has [the exchange screen](#the-exchange-screen-arc-gpad-6606).
- **The list** (`PadList`): rows of 60 units, scrolled with the focus; rows out of sight are elements too (`PadElement.Hidden`). It goes round at a press, not while a direction is held; an empty one says so in a row that has the focus. The row chosen last stays marked while the focus is beside the list. A row of a thing carries its picture
  (`PadListRow.Picture`, the item's own from the bag, HD or original), all in one column and in their own proportions.
- **The quantity box** (`PadAmountPage`) answers the game's own question (interface mode 13, `QuantityBar`) over any window that asks: left and right by one, up and down by ten, Y all, from 0 to the pile. It opens on 0, as the game's does. A page starts the move, nothing more.
- **The logbook** (`PadLogbookPage`): the seven parts of `AreaLogbook` and the last ten messages. Colours and struck lines are those of `AreaLogbook`; beside each colour or line stands the quest's state or a word ("blessing", "curse", "settled", "healed"). The page and the original's book have one open part.
  - **Quests** stand in four groups by their state: Active, Heard of, Completed, Failed. A heading tells how many it has; A on it folds and unfolds. An achieved quest stands first in its group, since it only waits to be told. X opens the filter (`PadLogbookFilterPage`): a tick for each group and one for the groups themselves. A on a quest shows it large (`PadLogbookEntryPage`).
  - **Order:** Y goes through newest, oldest and by name, for rumours, quests and messages apart. The other parts keep the game's order.
  - **Kept:** orders, filter and folds lie in the player's settings (`PadPreferences.Logbook`, the lines `logbook ...` of `arcanum.cfg`), in no save. A finished quest has its line in the list only, not at the right, where it is read.
- **The rest** (`PadRestPage`, ARC-GPAD-6622; its look ARC-GPAD-7123): the lengths of the game's window (`AreaRestRules`) as plates, eight, or seven where the hero can only wait, each with the hour it ends at (`AreaRestRules.HoursOf`, by the end tests of a step; until morning from 7 on is a whole day).
  Beside them stands the clock of a day (`PadRestClock`): midnight below, noon above, the night dark, its hand the time of the game and its arc the hours of the plate in focus. Under the plates: the date at the end, where the hero rests (ground, bed, or only waiting), and the health and fatigue of now. It foretells no health; "until healed" has no hour and no arc.
  A presses the button of the length. This page does not stop the world by itself (`StopsWorld` is off); the open window does, until a rest runs. The refusals (a town without a bed, a fight, the script of a bed) are the game's and are told by the frame, or in the world by the messages.
- **The hours that pass** (`PadRestPassing`, ARC-GPAD-7123) lie over that page as long as the game rests, whoever began it: the clock with the hours gone ("3 of 8 hours"), health and fatigue as the game heals them, and B alone, as "Stop" (LB, RB and View do nothing there): it closes the window, which stops the rest. The canvas stays at full light meanwhile,
  and the world is dark behind it. The game goes on by whole hours, one in 200 ms after the two seconds in which the screen goes dark; between them the hand runs on (`PadRest.Coming`), and with the motion of the interface at Calm or Off it steps. Afterwards the frame tells for some seconds how long it was ("You rested 8 hours", "You stopped after 3 hours").
- **The fate points** (`PadFatePage`, ARC-GPAD-6622; its look ARC-GPAD-7123): the twelve kinds with the game's line and a text of the pad's own, the points left and what waits. A lamp stands for each point, a dark one for each that was given to what waits, twelve at most; the number stands over them.
  A presses the button of the kind (`FateWindow.Press`): it calls or takes back; without a point only what waits can act. Before the healing, which has no way back, the pad asks (`PadQuestionPage`), with the focus on "Not now".
- **The schematics** (`PadSchematicsPage`, ARC-GPAD-6619): the part "Can be built" and one for each of the eight crafts, each sheet with its picture, learned or found, and its state, which is that of the game's button (`AssemblyButton`): can be built, part missing, skill too low (the skill comes first, as in the game). `AreaSchematics.Book` reads all sheets at once by the
  function that makes a page of the window. The sheet in focus tells its two parts with how many of them the builder has that would serve (`SchematicAssemblyRules.Count`: not worn, broken or changed, ammunition by its units), what comes out, the skill, who builds, and the game's word on it. A opens the window at that sheet and presses its button (`AssembleSheet`): it builds at once, or the game's
  refusal is told beside the prompts. The builder is not chosen; when a talk or a script opened the window for an NPC, the page shows the sheets, parts and name of that one. A record of the data that does not read has no row (the window shows an empty sheet).
- **NOT READY:** the game keeps no lines of a talk that were said before, so the logbook does not hold them and the talk has no button for them.
- **Check:** the stage `pad` goes through the pages in both rule modes, with HD on and off (`ARC_PAD_CAPTURE_ONLY=rest` beside `ARC_PAD_CAPTURE` saves the pictures of the rest and the fate points alone in half a minute; such a run checks nothing and ends red); `PadPageFrameTests`, `PadListTests`, `PadLogbookPageTests`, `PadRestPageTests`, `PadFatePageTests`, `PadSchematicsPageTests`; in the stage also that no text of the installed schematics is cut and, with `ARC_HD_PACK`, that the pictures of the schematics are the pack's.

#### The look of the pages (ARC-GPAD-7031)

- **Drawn with the kit** ([the look](../ui/console-interface/look.md#the-kit-in-the-game)): the logbook with its filter and its large entry, and the sheet of a document that is read, with their ground, tabs, rows, scroll bars and panels. The layers stand in `assets/pad-kit/style/pages.json`, those of the other pages in the style file of their group (`things`, `hours`, `sheets`, `talk`); a page no group names is plain.
- **The upper row has six names:** Inventory, Character, Logbook, Map, Rest, Fate. Spells and Schematics are still pages of their own, and LB and RB go through all eight; while one of them is open, the place of Character shows its name. They become tabs of Character with [#7147](https://github.com/Simarglok/arcanum-steamwoven/issues/7147).
- **Tabs:** a thin upright line stands in the middle of the gap between two names, in both rows and in every other line of names, 12 units shorter above and below; none beside the open one and none at LB, RB, LT and RT. It is an element of the layout (`PadPageFrame.Dividers`), so it moves with the names at every size of the text. A plain page shows none.
- **Lists:** the scroll bar stands 12 units from the rows (`PadList.ScrollGap`), clear of the frame of the focus. A row may have its own height, a mark that it is open, folded, ticked or not (`PadHead`), and stand further in. A square picture fills its row evenly and has a soft dark edge (`PadSoftEdge`).
- **No dashes:** what cannot act is grey with a weaker frame, its focus is dull, and what is empty is a hollow.
- **NOT READY:** the entry of the logbook and a document that is read stand on a panel; paper, the kinds of writing and the page that turns are [#7122](https://github.com/Simarglok/arcanum-steamwoven/issues/7122).
- **Check:** `PadPageFrameTests`, `PadListTests`, `PadLogbookPageTests`, `PadKitTests` (parts, thin lines and contrast in both themes); `./arcanum smoke pr --stages pad --env ARC_PAD_CAPTURE=PREFIX`, with `--env ARC_PAD_THEME=glass` for the dark theme and `--env ARC_PAD_KIT=` a folder without a kit for the plain drawing.

#### The bag (ARC-GPAD-6604)

- **The page** (`PadBagPage`) has no list (the owner, 2026-12-29, [#6604](https://github.com/Simarglok/arcanum-steamwoven/issues/6604)): the body with its nine places, the 10 × 12 cells with the same things in the same places as the original's window (`AreaInventoryView.Grid`), and what the game says of the thing in focus. Under the body stand gold, ammunition, load and speed
  ([their look](#the-look-of-the-things-arc-gpad-7033)). Putting in order is the first prompt of the row.
- **The walk** (`PadWalk`): a step goes to the nearest thing that lies wholly on the pressed side, what lies aside counts three times; where that would leave a thing out of reach one step is turned to it. Left and right cross between bag and body, only where nothing more lies on that side; a held direction stops there. A thing that goes hands
  the focus to the nearest one.
- **LT and RT** choose a filter by the type of the item. What does not fit is dim and passed over; nothing leaves its place.
- **The details** are the lines of the item window (`AreaItemWindowLines`), beside them those of what is worn where the thing would go. The focus counts as the pointer at rest: the examine script of a thing runs once when the focus comes to it, anew after each opening of the bag, and may decline the lines; the name and the weight stay.
- **Orders** go through `AreaInventoryPanel.Order`, which raises the requests of the window itself, so wearing, sounds, scripts and refusals are the mouse's. An occupant that the mouse would get on its pointer is put back at once. A wears (a ring asks which hand), takes off, reads, uses or takes the lockpicks; what is used up waits for A held; X opens the menu with the rest.
  Nearly every use of the game asks for a target: food and what heals go to the hero at once, as by the right button, and "Use on another" asks; a scroll or a device asks first, as by the window's sign of use, and "Use on yourself" is the right button. Repair tells what it mends and what is lost for good, under the Original rules nothing ahead (`ActionChancesHidden`). What the game answers stands beside the prompts: its own message where it posts one, else the words below; what the script of a thing prints when the focus comes to it comes after such an answer and goes with the focus.
- **What is told after an act** ([#6685](https://github.com/Simarglok/arcanum-steamwoven/issues/6685)) comes from `PadExchangeWords`, as on the exchange screen, for wearing, taking off, moving, dropping, repairing and putting in order: "You now wear Sword. Dagger is back in your bag", "You dropped 10 gold", "Boots stays on: there is no room in your bag". It is read from the bag before
  and after the act and from what the session answered (`AreaMoveAnswers`). A message the game posts about the act comes first, what a script of the thing printed stands behind either. The line of the window's status, for the mouse and the log, is unchanged.
- **What is told after a use** ([#6686](https://github.com/Simarglok/arcanum-steamwoven/issues/6686)) comes from `PadUseWords`, by how the use ended (`AreaUseAnswer`, noted by `AreaItemAimHost` and the reading): "You used Bread. It is used up", "You healed 5 hit points. Bandages can be used 3 more times", "You cannot use Wand here", "You are not intelligent enough to use Scroll".
  A schematic is told in the words of the game's own files. The choice of a thing tells from the pick and the cast (`AreaChoiceEnd`): the thing cannot be chosen, nothing can be done now, or the spell was cast on it, after which it waits for the next one. What a use script printed stands alone where nothing but the script ran. A use that closes the bag is told over the world, unless a cursor or a book shows how it goes on or the game posted a message.
- **The choice of a thing** (`PadPages.BagChoice`): while a spell or an item waits for a thing of the bag, the same page lights only what the press would take (`ViewerHeroItems.Fits`). A gives it, B drops the choice.
  In a round the points stand over the details of the thing, in the words of the choice over the world: "Takes 4 of 8 points", and what is missing under them (`ViewerPadChoiceAsks.CostOfThing` over `PadTurn.Here`, `PadTurnWords.Warned`). They only warn.
- **Moving** ([#6605](https://github.com/Simarglok/arcanum-steamwoven/issues/6605)): the right stick pressed, or "Move in the bag" in the menu, takes a thing of the bag in hand (`PadBagMovePage`, a layer over the page). The D-pad or the left stick moves it cell by cell inside the grid, its own cells stand empty meanwhile. Where it fits its outline is light; where
  it does not, the outline is of red dashes, a line names what is in the way (`AreaInventoryDrag.InTheWay`) and A does nothing. A sends the release the mouse would make there (`PadBagReleases`), so the game's own checks, scripts and sounds follow; B sends the release that puts it back. A worn thing is taken off first.
- **Drop** in the menu is the window's sign of dropping: the game asks how many of gold and ammunition, and what came of it, or why a thing cannot be dropped, stands beside the prompts. The menu opens at its first entry each time, never at the last one used.
- **In order:** the left stick pushed in for a second (`PadLayer.LongHold`) asks what the release of the window's own button asks, with its sound (`ArrangeHeroGrid`, its two layouts in turn); what the mouse still held goes back first. The first prompt of the row tells it and fills meanwhile (`PromptEntry.Leads`: it stands before the others and is not one of their five). Let go early, it empties and nothing happens. With Pad Holds on Toggle one press
  starts the filling and a second one stops it (`PromptEntry.HeldToggles`), and the word "hold" is not there. The focus stays on its thing. A stick that is pushed in moves no focus, nor afterwards until it is back in the middle (`PadSteps`). The game keeps no old order and splits no pile, so neither is here.
- **Throwing** ([#6684](https://github.com/Simarglok/arcanum-steamwoven/issues/6684)): a thing whose use is a throw (item flag 0x10000, the grenades) has "Throw" on A held and first in the menu. It goes the way of the window's sign of use: the thing comes in hand, the page closes and [the choice of a target](#the-choice-of-a-target-arc-gpad-6610) opens. There A throws it once and B puts it back
  into its cells; nothing is spent before. A thing that cannot leave the hero is told: "You cannot throw Grenade". In a round the menu tells the points of the throw (`PadTurnFromHere`, 2 under the Steamwoven rules, none under the Original's) and is grey with the reason where the turn does not pay for it. A thing on a [slot](#the-ten-slots-and-the-two-last-actions-arc-gpad-6611) opens the same choice.
- **NOT READY:** any other thing can be thrown with the mouse from the bag, a sword or a coin; with the pad only what a slot takes in hand (`HotkeyItemAction.Hold`).
- **Check:** the stage `pad` in both rule modes, with HD on and off; `PadBagPageTests`, `PadWalkTests`, `PadBagPlacesTests` (pad and mouse save the same places).

#### The look of the things (ARC-GPAD-7033)

- **The body** has the places of the original's window in cells of the size of the bag's. What is worn stands there at its own size, arms and armour with the original's worn picture; an empty place has the shape of the original's window, faint. The same worn pictures stand in a companion's belongings and in trade; the bag and the panel keep the picture of the bag (`PadThingNames`, `ViewerPadPages.ItemPicture`).
- **The ground** of every cell is the original's `#080808` in both themes (`PadPicture.Well`). The focus, a marked thing, a thing that is off and what a thing in hand covers are parts of the kit in [`style/things.json`](../../assets/pad-kit/style/things.json); what cannot be sold or moved has the dull focus, never the red one.
- **The count** of a pile lies inside the lower right corner, 7 units from the edge, in every size of the text.
- **The sums** (`PadSums`): gold and the kinds of ammunition are the original's signs with a number, in its order; a kind of which there is none is dim.
- **The panel** (`PadThingPanel`): picture, name, and the numbers of the thing in rows, each with the difference to what is worn in its place (`AreaItemFigures`, from the same input as the lines of the item window): green is better, red is worse, for weight and noise less is better. For damage the middle of the range counts.
- **Holds:** A held uses what is used up (`PadBagPage.Spend`, `Throws`); a short press uses nothing. Y held for a second takes the thing off its quick button, whose sign stands in the corner of the thing. View held is More. What A, X, Y or View is held on has to keep the focus: once it goes elsewhere the hold is off, and letting go does nothing either (`PadActions.Miss`). In the window of search A held takes a paper and reads it; for a pocket it does not, since the attempt is made later, in the world.
- **The window of search** stands at the left over the world for a chest, a body and a pocket, one side at a time: LT theirs, RT the bag, left and right do the same. The panel with the thing stands beside it. A companion's belongings and trade keep the whole page, with eleven rows that end level with the cells.
- **A pocket** tells its two chances as scales, "It works" and "You are noticed", where the rules tell them.
- **NOT READY:** the view does not move to make room beside the window ([#7146](https://github.com/Simarglok/arcanum-steamwoven/issues/7146)); B on the sheet of a paper taken from a chest leads into the world and not back to the chest ([#7148](https://github.com/Simarglok/arcanum-steamwoven/issues/7148)); the shapes of the empty places are the original's or those of the HD interface, the kit has none of its own; what is off is paler but keeps its colours; nothing here is animated.
- **Check:** the stage `pad`; `PadKitTests` (every page with things is drawn wholly with the kit, in both themes and every size of the text), `PadBagPageTests`, `PadExchangePageTests`, `PadTradePageTests`, `PadPocketPageTests`, `PadTextSizeTests`.

#### The character (ARC-GPAD-6618)

- **The page** (`PadCharacterPage`) has three parts on LT and RT: Attributes, Skills, and crafts with colleges, which gives way to the tabs Spells and Schematics with [#7147](https://github.com/Simarglok/arcanum-steamwoven/issues/7147).
  Who the hero is, the points and the panel that explains the line in focus stand on the first two alike: the game's own text of the pointer, the value, what the next step brings or costs and, before any press, what is missing.
- **How it looks** (`PadCharacterLook`, ARC-GPAD-7034): as the [prototype](../ui/console-interface/pad-prototype.md) has it, with the parts of `style/sheets.json`. An attribute has its two letters, a skill its sign and a glass tube of five steps, one for a point, red as far as it is kept and orange where it is not (`PadInstruments`).
  While an attribute has the focus, the values that follow from it are lit and say what they become with one point more (`PadAttributeWords`, by the rules of the game); the panel names the skills that lean on it, the level they can reach and what opens next.
  The alignment is a dial and the aptitude a ruler with the coloured figures of the game's own two buttons at its ends, cut out while the game runs (`PadAptitude`, `ViewerPadSheetPictures`). As many lamps burn as there are points, up to what the field holds; the last one blinks when there are more.
  In a larger text the two columns keep their places and the resistances become lines; only the panel scrolls.
- **The lines** (`PadCharacterSheet`) are built from the pages of the original's sheet (`AreaStatsPage`, `AreaSkillsPage`, `AreaTechPage`, `AreaSpellsPage`). What a step would answer comes from `GameSessionOwner.QueryHeroPoint`, which runs the rules of `SpendHeroPoint` and `RefundHeroPoint` and changes nothing; the words of a refusal are those of `AreaSheetRefusals`.
  A stat changed by an effect has its colour and its own value in brackets.
- **A and X** press the + and the − of the original's window (`ViewerPadCharacter`). The floor of X is the session's (`OpenHeroEditor`); one step back at a skill can return several points. Neither is offered where the rules refuse it.
- **Leaving** by B, View, LB or RB with points spent asks (`PadAnswersPage`): keep, stay here, take back. It is the pad's question alone: a sheet closed with the mouse, a key or by the game keeps the points silently, and under the game menu the sheet stays open. "Take back" gives back every step the rules allow until none is left.
- **Y** lists the levelling schemes; a choice buys nothing now.
- **Another person's sheet**, a companion's or one from a talk or a spell, is the same page to look at, with the name in the place of the tabs. LB and RB lead to the next companion, as the arrows of the original.
- **A new character:** the editor in the main menu is the same page over the draft (`PadPages.NewCharacter`), with "Go on" in the panel for the original's Accept. B goes back and asks first when points were given, since the way back drops the character. The windows before it keep the original's picture ([the way from the start](#from-the-start-to-the-end-arc-gpad-6624)).
- **A skill on a button:** X on prowling, pick pocket, disarm traps and repair, where nothing was spent on it now, opens [the choice of the button](#a-spell-a-thing-or-a-skill-on-a-button-arc-gpad-6613). Its sign stands on the line then, and X held for a moment frees the button again. Where X has just taken a point back it does nothing more until the focus has moved. The draft of a new character and another person's sheet have none.
- **Check:** the stage `pad` in both rule modes, with HD on and off, with two companions and the editor; `PadCharacterPageTests`, `PadCharacterLookTests`, `PadKitTests`.

#### The exchange screen (ARC-GPAD-6606)

- **One page** (`PadExchangePage`) for a search, a look into a container and a companion's belongings. For the first two it is a window over the world that shows one side at a time ([its look](#the-look-of-the-things-arc-gpad-7033)). On the page at the left the things of the other as the common list (`PadList`: picture, name, count, one word at the edge), in the middle the thing in focus (`PadThingPanel`, shared with the bag), at the right the hero's bag with the cells and the size of `PadBagPage` (the owner, 2026-12-29).
- **The sides:** LT and RT, or left and right at the edge of a side, go across; each side keeps its focus, and a held direction stops there. Each opening begins at the first of their things. What goes hands the focus to the next row or to the nearest thing in the bag.
- **What a move would meet** (`AreaExchangeForecast`) is asked ahead: the receiver's insert check, which the right button asks before it lifts anything (0x57431D), and the first free place, which is outlined in the bag with the thing's faint picture. What cannot go is grey, a word in its row and a sentence in the middle say why, and A does nothing. Coins, ammunition and keys that join what the hero has get no outline.
  A bag with free cells none of which do for the thing says so and does not call itself full. A refusal by a script or by the no-drop flag comes only with the move.
- **What is told after an act** (`PadExchangeWords`) is read from what both sides hold before and after it and from what the session answered (`AreaMoveAnswers`, which the moves of the window note): "You put 10 gold in", "You gave Fancy Ring to Virgil", "10 gold went to the ground: ...", "Boots stays there". A message the game posts about the act comes first; what a script of the thing printed stands behind. The window's status line is for the log and the mouse and is not shown.
- **Orders** are the releases of the mouse in the open window (`PadExchangeReleases`): A is the right button, so gold and ammunition ask how many where the game asks: on the way in, and with a companion both ways. Y is the window's Take all; what stays is named. X has "Wear at once" (the drag onto the hero's body; from a companion only onto an empty place, as the window rules) and, on
  the hero's side, the order of the bag. The hero's worn things are not on this screen: they are taken off in the bag first.
- **A companion's belongings** (`PadPages.Belongings`) are the window of trade on a companion, where nothing has a price. LB and RB press its own buttons, which pass over those who refuse (0x575080); the line of names shows these grey.
- **See Contents** (`AreaInventoryView.Contents`) is the same page with B alone.
- **The way** to a companion's belongings is [his orders](#the-companions-and-their-orders-arc-gpad-6617), or a talk.
- **Check:** the stage `pad` in both rule modes, with HD on and off, where the right button must lead to the same places; `PadExchangePageTests`, `AreaExchangeForecastTests`.

#### Pockets (ARC-GPAD-6609)

- **The page** (`PadPocketPage`, the steal mode of the window) is the exchange screen: at the left what the victim carries, worn things included, at the right the hero's bag for planting. There is no "take all" and nothing is worn on the way, because a stolen thing goes into the bag wherever it is let go.
- **The chance** for the thing in focus and the one to be noticed stand in the middle, the first also in each row of theirs (`ActionChances.PickPocket`). They hold for this moment: a victim who becomes aware of the hero while he walks up makes it harder. Under the Original rules none is told (`ActionChancesHidden`); the question comes all the same.
- **A** asks before each attempt, with both chances, the part of a pile one attempt moves (100 coins, 20 units) and the points in a round. The focus is on the answer that tries nothing.
- **The attempt** is the right button on the thing (`PadExchangeOrder.Take`, `Plant`), so what has no weight or room is refused before the hero moves. Then the pocket closes, as in the original, and he walks up and tries in the open map (ARC-UI-6645); an attempt that cannot start leaves the page. Its layer does not stop the world (`StopsWorld` is false); the pause of an open window does.
- **What came of it** (`PadPocketWords`) is read from the session's answer. The notice stands in the world. For another attempt the pocket is opened anew. B leaves without one.
- **The way there** is the entry "Pick the pocket" in the menu of a person ([the menu of a target](#the-menu-of-a-target-arc-gpad-6602)), or the armed skill and the choice of a person.
- **NOT READY:** the hero's worn things are not on this screen.
- **Check:** the stage `pad` steals and plants by the pad and steals by the right button, in both rule modes, with HD on and off, and compares what both sides hold; then it tries until an attempt is noticed. `PadPocketPageTests`.

#### Trade, stakes, services and the opening shop (ARC-GPAD-6608)

- **Trade** (`PadTradePage`) is the exchange screen with prices. Each row of the merchant's list has the price of one from `AreaBarter.View`; what he does not sell has the words "not for sale", and what he wears stands last, marked "worn". What he does not buy is dim in the bag. A thing that costs more than the hero has, or for which there is no weight or room, keeps its price and is grey.
- **The middle part** gives the thing's lines, then the price in large text, then the merchant's own words, then whether the thing can go. The large picture is left out here, the row and the cell show it. The surcharge in per cent stands with the price only where `TradeLineRules.Markup` gives one, with haggling trained. The words are drawn once for each rest of the focus (`AreaBarter.Hover`), as for the pointer; a rest of the
  mouse in between makes the page ask again.
- **A** is the right button on the thing: one thing at once, ammunition asks how many and the box names the price of one and of all. A sale for less than the price, because the merchant has no more (`TradeRules.SalePayment`), asks first.
- **Stake coins for it** (X) asks the bet box's gate (`AreaBarter.CheckGamble`). A refusal is the merchant's line. Otherwise his line with the price is the question, with the chance of `ActionChances.Stake` below it; under the Original rules no chance is told (`ActionChancesHidden`). The answer is the release on the bet box, so a pile asks how many and `MerchantCoinsAreAFreeBet` holds as with the mouse.
- **The questions** of a poor sale, a stake and a shop left after a deal open with the focus on the answer that changes nothing, so two quick presses neither sell for less nor stake. "Start the game" opens on the start.
- **What is told after a deal** is read from its result (`AreaBarterText.Trade`, `Bet`), not from the window's report for the log.
- **Identifying and repairing** by a townsperson (`PadServicePage`): what the hero carries with the price of the service in each row, or why there is none. The focus is the rest of the pointer, A the click, which pays. A grey row takes no press, so a price kept from another thing (`ServiceKeepsStalePrice`, Original rules) is never paid by the pad. A townsperson who knows little of repair mends a part, and the page says so.
- **The opening shop** (`PadPages.Shop`) is the trade screen over the main menu. Y starts the game after a question; B leads back to the character and asks first when something was dealt, because the game undoes it. Its things answer through `ViewerShopItems`: no examine script of theirs runs and nothing is used there, as with the mouse; a ware can be bought and worn at once (#6760).
- **Where:** the pages in `src/Arcanum.Presentation/Pad`; `ViewerPadTrade` and `ViewerPadService` in `src/Arcanum.Godot/Pad`. Without the game's art the original's window takes the presses (`PadPages.PlainWindow`).
- **NOT READY:** the hero's worn things and the sale onto the merchant's body, which the mouse has, are not on this screen; a worn thing is taken off in the bag first.
- **Check:** the stage `pad` sells, buys, stakes and pays for both services by the pad and by the original window's own presses, in both rule modes, with HD on and off, and compares the purses and who has the thing; the stage `menu` plays the opening shop; `PadTradePageTests`.

#### The map of the land (ARC-GPAD-6620)

- **The page** (`PadLandMapPage`): at the left the known places by name and after them the points of the way, under them the way (how many of 30 points, its hours), at the right the original's map, one of its pixels for one unit of 1920 × 1080, with HD on in HD. It opens on the hero, the list on the place nearest to him, and moves only as far as the focus asks. Names stand in our font; one that
  finds no room is left out until its place has the focus. The way is drawn from point to point, as the original draws it.
- **Buttons:** A sets a point at a place, or takes the point in focus back; X frees the cursor (`PadMapCursor`, a layer over the page: left stick, D-pad by small steps, X takes back the point under it or the last); Y travels. On the way only B acts: the hero stops where he stands. Where no journey starts, points are only taken back (ARC-UI-6970).
- **Rules:** `AreaWorldMap` keeps every one. `ViewerPadLandMap` orders what a click on the original's window orders and tells the game's own message, else the line of that window. Where the original is silent the page speaks itself: at the thirty-first point, and when the next point cannot be reached without the one that should go.
- **A teleport spell** opens the same page: A is the choice of its place, without cursor and journey.
- **Parts:** LT and RT lead to [the map of the town and the notes](#the-map-of-the-town-and-the-notes-arc-gpad-6621). The map of a spell has none.
- **Opening:** refused in the words of the game (after an encounter, under attack, in a blocked place). While the map's files are still read the pad says so and the map opens by itself.
- **Look:** the map is never seen in another look first. It opens when its data, its pictures and, in a town, the map of the town are read or cannot be read, from a talk as from the button, and with the mouse too.
  A window the game itself opens in the course of a frame (this map, or trade, a person's sheet, schematics and the services after a talk) has the pad's page in the same frame.
- **Check:** `PadLandMapPageTests`; the stage `pad-map` plays an encounter, a stop, an arrival and a teleport on the installed land (`--env ARC_PAD_MAP_CAPTURE=PREFIX` saves pictures).

#### The page of spells (ARC-GPAD-6612)

- **What stands there** (`PadSpellsPage`): the sixteen colleges as a list, the five spells of the chosen one beside it with the pane's own icons, below them the kept-up spells and, when the hero holds a weapon with spells of its own, those with its charges; at the right the explanation of what has the focus, in the game's own text.
- **Known and not** come from `AreaSpellsPage.Build`, whose cost is the one of `AreaSpellCasting.Known`: a known spell tells its cost and "kept up"; one that is not learned is dim, and the explanation says that it is learned on the page Character, with the level and the willpower it asks.
- **The college** is the one the pane of spells remembers and the save keeps (ARC-MAGIC-5785). The focus that comes to a college chooses it, as a press on its button does; what the mouse chose meanwhile stays. Up and down beside the colleges stop at the first and the last row, so they never lead into them.
- **A** casts: the page closes first, then the press goes the pane's way (`PressPaneSpell`, the weapon's `ActivateItemSlot`), so the last action, the refusals and the choice of a target are the game's. A spell for a thing opens the bag through `OpenInventoryForSpell`. A spell that is kept up can be cast again, on somebody else, as in the pane.
  When the game refuses without a message of its own, the pad tells why beside the prompts.
- **A on a kept-up spell** ends it (`StopMaintainSlot`, the click on its place of the bar) and asks nothing. The heading tells how many of the open places are taken; one whose end was asked already is dim.
- **In the turn of another** nothing is cast, ended or chosen, as on the bar.
- **What it does and takes now** (ARC-GPAD-6920, ARC-GPAD-6922): the explanation tells harm or healing first, then the effects and the creature it brings, then what the cast and each upkeep take, all by the hero's stats of this moment (`SpellAmountText`, [how each is counted and what each spell tells](../world/spell-amounts.md)), also for a spell not learned and one the held thing casts, which takes charges. A number that follows his aptitude stands with the most it can become: "15 (max 40)". The page asks each time it is drawn. Under the Original rules it tells only the cost and upkeep of the original's own window.
- **Check:** the stage `pad` plays it in both rule modes with HD on and off; `PadSpellsPageTests` without Godot, one of them with `DAT_ROOT` over every installed name and explanation.

#### The map of the town, and the notes (ARC-GPAD-6621)

- **The page** (`PadTownMapPage`) is the part "The town" of the page Map, and the map opens on it where the game does: in a sector with a town map. At the left the hero's place, the notes and the points of the way; the game has no names of places in a town.
  At the right the town's picture, one of its pixels for two units of 1920 × 1080 (562 × 369 pixels in sight, the original's window shows 501 × 365), the tiles nobody walked yet black or fading as in that window. Where there is no town map the part says so.
- **Buttons:** A sets a point at a note, or at the hero's place once the way has another point (the game knows no way from a place to itself), or takes the point in focus back; X frees the cursor; Y closes the map and walks the way. Six points at most; the seventh and a point without a way are refused in the game's words (messages 611 and 610).
  LT and RT lead to the land; it can only be looked at from a town, and its notes can be written.
- **Notes, on both maps:** R3. At the cursor over free ground it writes a note, whose text [the letters](#typing-arc-gpad-6623) type; without a text none is made. At a note of the player's, in the list or under the cursor, it asks: change the text, or remove the note.
  A note that a thing of the town made stays, and the game says so. The plate on the map shows a note's whole text while it is in focus or under the cursor. A new note has the marker chosen last on the original's strip; the pad does not choose it.
- **What the original has:** its window has lists of notes and the presses of a quill for the town, the map and the whole continent, but nothing in the retail executable takes the quill in hand (ledger WM92, WM126, WM128). There only things of a town make notes, by themselves (WM127).
  The quill of this project (key Q, WM131, WM132) is there under the Steamwoven rules only, and the pad gives the same press. Under the Original rules the pad has no R3 on the maps, and the notes are read only (`InterfaceRuleProfile.MapQuillUnreachable`, ARC-UI-6688). The notes of the continent view are a list of their own there and are not on the pad's page.
- **Rules:** `AreaTownWaypoints` and `AreaTownNotes` keep every one. `ViewerPadTownMap` and `ViewerPadLandMap` order what a click on the original's window orders. The two parts share the picture (`PadMapView`), the cursor (`PadMapCursor`) and the notes (`PadMapNotes`).
- **Check:** `PadTownMapPageTests`, `PadLandMapPageTests`; the stage `pad-town` plays points, a refusal, notes on both maps and a walk in the installed town (`--env ARC_PAD_TOWN_CAPTURE=PREFIX` saves pictures).

#### The HUD (ARC-GPAD-6599)

With the pad in hand the values of the original's two strips stand over the world as small plates, and the strips do not. `PadHud` lays them out as elements, `PadHudFacts` reads them from the running game, `PadHudMessages` keeps the
messages for their seconds (`src/Arcanum.Presentation/Pad`); `ViewerPadHud` (`src/Arcanum.Godot/Pad`) decides when they stand.

| Today on the strips | In the HUD |
| --- | --- |
| Health and fatigue with their numbers, poison | Left below, 384 wide at every size of the text: a bar with word and number over it. Below 20 % the word is "Health, low"; poison has a plate with its number and turns the column green |
| Counter beside the weapon | Left, over the health: "Bullets 24", "Mana 50" or "Gold 312", what the strip counts |
| Fate points | Right above, beside the clock, with the number of armed ones, which the strip does not tell |
| Clock with sun and moon | Right above: "Day, 14:05", "Night, 23:10" (day from 6 to 18). The date is still only on the original's clock, under the pointer |
| Lit buttons of character, logbook, bag, map | Right: "New: level up, logbook, bag, map", until the window was opened |
| Places of the kept-up spells | Left, right over the health: [the active spells](#the-active-spells-arc-gpad-7119) |
| Message window | Left above: each new message of the log for 4 seconds and one more for every 18 letters, three at once; also the lines it shows and does not keep (a script's line, the note of a save, a refusal). Explanations of what lies under the pointer are not shown, nor what the notice beside the prompts tells already (why a page did not open) |
| Frames of the followers (not on the strips) | Left, over the values: name, health as a number, columns of health and fatigue; only while one is hurt, poisoned or down, or a fight goes on. "!" is low health, "down" is dead or unconscious |
| Lamps of the points in a round | The panel to the right of health and fatigue: what the plan takes and what is left, or who acts, and the lamps ([styles](../ui/console-interface/fight-marks.md#the-points)). Cost, order of the turns and the button to end it: [the turn](#the-turn-arc-gpad-6615) |
| Combat button | The sign "Combat" while the hero is in combat mode or a round runs |
| (told nowhere on the strips) | The sign "Prowling" |
| Ten hotkeys | Right below: the [slots](#the-ten-slots-and-the-two-last-actions-arc-gpad-6611) |
| Buttons of windows, spells, skills, sleep | No values; the pages and slots of the pad take their work |
| Experience strip | Along the lower edge, under everything: [the way to the next level](#the-way-to-the-next-level-arc-gpad-7018) |
| Lamp of the hotkeys (Shift is held) | Nothing: it belongs to the keyboard |

- **When it stands:** on every screen whose layer has `ShowsHud`: the world and the choice of a target. A page for one of them sets it. It goes with a window of the original, a typed order or an open menu of a follower, which need the strips; the strips do not
  flash up behind a fade, a question over the world, a movie or the cover of a death. K and Enter work on the strips: they bring them back at once, before the keyboard counts as the device in hand.
- **Who has the screen:** `ViewerPadHud.Stands` says that the HUD is there, `HasScreen` that the pad's interface has the screen, with the HUD or without it. It has it while the pad plays, unless the screen under the layers is one of the original's
  (`PadLayer.OriginalWindow`), a layer covers the world (behind it the strips stay unseen, since the note of a map needs them), or a typed order, the menu of a follower, the palette or one of the keys above needs the strips. While it has the screen nothing of the
  original's interface is drawn. There is no list of screens, so a new page needs no entry; the stage `pad` holds every layer it opens to it after each frame.
- **Messages while the HUD does not stand** on such a screen, as in a talk, wait and are told once when it stands again, three at a time; one the HUD showed when it went keeps the time it has left, as when a talk ends in a trade. With the mouse or a key in hand the original's message window tells them instead.
- **The pointer** is hidden in the world, beside the HUD and the target, and explains nothing; a trackpad or the gyro shows it while it moves, without the floating text.
- **What is hidden with the strips:** the vials, the lamp panel with the list of turns, the frames of the followers and, when the player hid the bar with F10, its small windows. F10 itself is not touched: `InterfaceBarVisibility` keeps its state for mouse and keyboard.
- **Its canvas** is a second `PadCanvas` on layer 0, under the texts over the heads, the numbers of damage and the bars of life (layer 1), so no plate covers them. The pad's own layers stay on layer 10. What they mark on the ground (`PadPicture.OnGround`: the reach, the way, the area of a spell or a throw, the ring of a target) is drawn by the canvas of the HUD, under its plates (ARC-GPAD-6714); without the HUD their own canvas draws it, under all else.
- **The plate of the time** tells the date behind it as the original's clock writes it (`AreaClockText.Date`, in the order of the machine; owner, 2027-01-01, ARC-GPAD-7028). What stands under it keeps its place, and the order of the turns takes the room up to the plate of the fate points.
- **Size:** in calm play the plates cover less than 3 % of the world and the strip 2.5 %, and with the four near slots all together 11.3 %, at most 11.5 %; the tests measure it. The middle stays free.

#### The active spells (ARC-GPAD-7119)

Owner, 2027-01-02: spells that are kept up cost fatigue all the time, so they are always seen, and one reaches them fast to read and to end them. The look is that of the scenes `play` and `fight` of the [prototype](../ui/console-interface/pad-prototype.md#the-active-spells).

- **The row** (`PadActiveRow`) stands over Health and is as wide as it. It has as many places as the hero's intelligence opens (`MaintainBarRules.OpenSlots`), in the order of the original's bar; a used one shows the picture of its spell. What all cost in a minute stands beside the number of the fatigue, in a round inside its plate. A hero with no spell kept up who knows none that can be has no row.
- **Empty places** follow the option Empty Slots with a clock of their own (`PadEmptySlotsClock`): a spell that came or ended counts as a slot that was filled or emptied. The layer and a hold without a spell show them too. A used place is always seen.
- **The numbers are the session's own.** `SessionSpellCaster.ForecastUpkeep` plays the kept-up runs ahead by `SpellRunRules.Stage`, each at its own period and price, with the fatigue the hero recovers and what his load takes, until it is used up or 10 minutes are over. It does not foresee what the hero does meanwhile, nor a mana store that is filled. Under 30 s the cost and the frames turn orange. The frames pulse and the words stay bright, at least 4.5:1 at every moment; with Calm and Off the frames are still, and "fatigue for 20 s" stands beside the row. This counts under both rule modes: it tells what the game does and changes nothing.
- **The D-pad held down** leads to them, in the world and in the hero's turn, and the world waits; pressed it does what it did, now when it is let go (Companions, Aim lower). In the layer (`PadActiveSpellsPage`) left and right go from spell to spell, a plate tells what the spell does, costs, and how long the fatigue lasts; A held for a second ends it, X held for a second ends all, as a click on the original's bar does (`StopMaintainedSpell`), for no points of a turn. B leads back, and the last spell that ends closes the layer.
- **Differs from the prototype:** the hold fills its prompt, as every hold of the game does, and no ring around the picture. With Hold: Toggle the D-pad down keeps its press alone, as More has no hold there either, and the words beside the row are gone; a spell then ends on the page of the spells.
- **Check:** `SpellUpkeepForecastTests` (cost and time against the session as it runs on), `PadActiveSpellsTests`, `PadTextSizeTests`; the stages `pad-slots` (the world) and `pad-turn` (the hero's turn).

#### A paper, and More on View (ARC-GPAD-7119)

- **A held on a written thing** takes it and reads it; its plate and the prompt say so. It is taken and read by the rules of the game (`ViewerPadPapers`): when it is refused nothing opens and the game tells why. A let go takes it. In the bag and among the names nothing changed; the window of search has the same hold ([holds of the bag](#the-bag-arc-gpad-6604)).
- **View held is More** on every target, also where A held does the same; on a paper it is the one way. View let go opens the pages; without a target the press counts at once.
- **A paper just received** in a talk or from a script has a plate for 9 s (`PadGivenPlate`) at the free place nearest to the middle above; Menu held reads it, Menu let go opens the menu. Where no place is free only the message stands. What the hero took himself has none. With Hold: Toggle there is no such hold and so no plate.
- **Check:** `PadWorldPageTests`, `PadTurnPageTests`; the stages `pad-target` (from the ground) and `pad-slots` (given).

#### The way to the next level (ARC-GPAD-7018)

Owner, 2027-01-01, after playing on the Ally X: the strip of experience was missed, and its place is the lower edge.

- **What it counts** is what the strip of the mouse's bar counts ([experience strip](../rendering/terrain-viewer.md#experience-strip-arc-ui-1365), ledger GB13, GB14), by the same code (`AreaExperienceStripLayout.Split`): the way has eleven parts. Each of the ten lamps is lit or dark; the thin line under
  them fills from the left, and when it is full the next lamp lights and the line begins again. After the tenth lamp it runs once more, and then the level is reached (owner, 2027-01-01, ARC-GPAD-7028, after a strip whose next lamp was lit in part).
- **Its place** (`PadHud.Strip`) is 30 units high, as wide as the HUD, and ends at the margin the player chose: ten lamps that stand by themselves, 33 apart and 12 high, without a common holder (ARC-GPAD-7119), and 4 under them the line, 6 high. The prompts, the values, the slots, the lamps of a round and what a choice
  asks stand higher while the HUD stands, by 14 units with Screen and by 36 with Television (`PadLook.Raise`, `PadStack.LineRaise`), so that 6 units lie between them and the strip; the pages without the HUD stay as they were.
- **Its colours and its motion** are those of the strip of the bar in HD, in both themes (owner, 2027-01-01): red lamps, an orange line. On a gain the line runs, a new lamp blinks and burns, sparks fall at the line's end; at rest the lamps tremble faintly and a current runs in the line
  (`PadStripLight`, with the rules of `StripMotionRules`; a new lamp dims only by half between its blinks).
  As in round 7 of the prototype (owner, 2027-01-01) each lamp that is won has a run of its own (`PadStripRun`), for several lamps all within 1.2 seconds; of a gain that wins more than fits there only the last run is shown, with "Experience +N" in the line over the bars, where "New level: N" stands for 2.6 seconds too.
  The player's strengths of these movements on the launcher's tab HD effects hold here too, with HD off as well; without Glow or Animation the light stands still.
- **It follows** a gain in the next frame and starts afresh with a level. Level 50 is the highest: there it fills once more and is dark again, since the game puts the experience back to the begin of that level (XP5). Without the data of the levels no strip stands.
- **Drawn** with the parts `long`, `line` and their dark ones of the [kit](../ui/console-interface/look.md#parts-for-every-element), no art of the original, the same with HD on and off. Without the kit the lamps are plain.
- **Check:** `PadHudTests` and `PadTextSizeTests` (three sizes, two margins, both screens); the stage `pad` holds it to the game before and after a gain.

#### Touch (ARC-GPAD-6625)

An addition to the pad's interface: while the pad's interface plays a finger does what the pad would. With the mouse or a key in hand a finger is the mouse, as before.

- **An element** gets the focus and, a frame later, A. A sign, a tab, the name of a slot and a prompt at the lower edge are their button. What A cannot do is refused with the words the pad gets.
- **The world:** a finger on the ground is the click's walk (`WalkTo`), one on a thing chooses it as target and presses A on it. The hit is the pointer's own (`AreaPointerPick`), so what it reaches is what the mouse reaches.
- **In a round and in the choice of a target** the first tap moves the marker and the second, on the same place, does it. In a choice outside a round a tap on something that fits does it at once; one on the ground moves the mark first, and so does one on the hero when the ground can be meant too.
- **The maps:** a finger on a name, a mark or a point is its row, one beside them sets a point there. In the bag it moves the thing in hand to the square; on a thing dimmed by the filter it shows all again.
- **When:** nothing acts while the finger is down, but for the sign it has to hold (below). It acts at the lift, and not when it slid off, a second finger came, the system took it away or another layer opened. After a tap that acted, a second one on the same place within 0.25 s orders nothing on A or on the ground and does not lead back once more; Y, X and the other signs count each time. Nor does it press anything in a menu window, a movie or a menu that the first one brought (`IPadPage.Window`); quick taps in one window, as on the arrows of an option, all count.
- **Sizes:** what is drawn smaller than 48 units is taken as 48; the drawn box under the finger wins over an enlarged neighbour.
- **The echo:** the engine sends a mouse of its own before each touch and Windows another one after it. `ViewerPadTouch` swallows both, and neither changes the device in hand. On a Steam Deck host a touch arrives as a plain click and is still taken for the touch scheme's, so there it brings the original interface.
- **Windows of the original** under the pad (`OriginalWindow`) get the finger as the mouse. The game menu and the saves show the original's picture with the pad's prompts: there a prompt is its button and the picture a click at the lift. Over a movie or a slide a finger anywhere does what A does (`PadShowPage.Touch`).
- **Only with the pad:** the menu of the target (A held) and the scrolling of a list by a swipe. Where a prompt has only a held action, a tap gives it, except at "Hold: End turn": there the finger stays on the sign for the second, as the button would (`PromptEntry.FingerHolds`), and with Pad Holds on Toggle a tap starts the time and another stops it.
- **Code:** `PadTouch` (what lies under the finger, without Godot), `PadElement.Tap` and `IPadPage.Touch` (what a page adds), `ViewerPadTouch` (the events of the engine).
- **Check:** `PadTouchTests`; `./arcanum smoke pr --stages pad,pad-target,pad-turn` sends touches through the engine, with the echo.

#### Reading (ARC-GPAD-6607)

`PadReadingPage` (`src/Arcanum.Presentation/Pad`) shows the document of the open reading window (interface mode Book) and orders that window through `IPadReadingPort` (`ViewerPadReading` in the client). What is read, its use script, its cost in a round and its sounds are the game's.

- **The sheet:** the whole text at 28 units, with the name of the thing or, for a newspaper and a telegram, the name the document gives itself. Up and down scroll, held line by line; LT, RT, left and right turn a sheet; the title line counts the sheets. Each opening begins with the text at its start.
- **The text** (`PadReadingText`) is every word of the document in its order. A book's own headings stay heavy and centred. A telegram's message comes before the print of its form. A newspaper has as many of its fillers as the original's columns have room for
  (`AreaReadingFlow.NewspaperFillers`), but whole. A drawing, which the original writes as a letter of an art font (744 in books, 488 in the newspaper), is "(a drawing)"; the picture shows it. Empty lines in a row and the lines around a newspaper's headings are layout and go.
- **X** changes to the original's picture and back. There the layer draws its prompts alone, and LT, RT, left and right turn the picture's own pages with their sound. A document without text is its picture alone, without X.
- **The original's window** is open but not drawn while the sheet stands there (`AreaReadingPanel.StandsBack`); with the mouse or a key, and behind the game menu, it stands there as before.
- **A and B** close it with the game's sound. After a thing read in the hero's own bag the page Inventory opens again (`PadPageFrame.Return`; the game itself closed the bag for the window). After one read from a quick slot or beside an open chest comes the world, which is where the game leaves the hero. What a script opens ends in the world: its opener ends the window or the talk it came over, as in the original (ledger SA40), so there is no talk to go back to.
- **Check:** the stage `pad` reads a book, a note, a newspaper and a picture in both rule modes, with HD on and off; `PadReadingPageTests`, with every installed document opt-in (`DAT_ROOT`); `--env ARC_PAD_CAPTURE=PREFIX` saves pictures.

## 5. Test protocol (human test)

**Devices.** P: Mac + Xbox Series pad (owner's) — schemes A, B. H: Steam Deck — schemes A, B, C
(Windows build via Proton unless a Linux build exists). Original M+KB is the baseline on the Mac.

**Content.** Only what the prototype already has: Crash Site exterior/cave, hero, interface bars,
inventory and loot, item cursor, character sheet, logbook, world map, save/load, combat with
health/fatigue and turn-based AP.

**Tasks** (each timed from the log; same order inside a scheme):
1. Walk from the crash site to a named point (long walk).
2. Find and examine three objects in a cluttered spot (targeting precision).
3. Loot a container, move two items into the inventory, equip a weapon (grid + drag).
4. Open character sheet → logbook → world map → back to play (window navigation).
5. Real-time fight: attack one enemy, use an item from a hotkey slot on it.
6. Switch to turn-based, move with AP preview, use an item on a target, end turn.
7. Quick save, quick load.
8. Handheld only: read a written item / examine text at the Deck's default scale (legibility).

**Order.** Rotate scheme order between sessions (Latin square: ABC, BCA, CAB); a 5-minute free
warm-up per scheme; same save file at start.

**Metrics.**
- Objective (from the evidence log): task time, wrong target / misclick count, cancels, refused
  actions, number of inputs, pauses.
- Subjective per task: Single Ease Question 1–7; per scheme: short raw NASA-TLX (mental, physical,
  frustration) and "what annoyed you" note; final ranking per device.
- Device checks: prompts always match the device in hand; no M+KB glyphs while on pad/touch; no
  ghost actions on pad connect/disconnect or window focus loss.

**Decision rule** (proposal): per segment, the primary scheme is the one with the best median
task time without a worse error count, unless the owner's ranking strongly disagrees; the
runner-up stays as a selectable option; a scheme that loses on both segments is retired, its
reusable parts (e.g. reticle, loupe) kept.

## 6. Open points for the owner

1. **Deck build path** ([#1386](https://github.com/Simarglok/arcanum-steamwoven/issues/1386)): test the Windows build under Proton (no native multi-touch) or add a
   Linux export to the package flow for real touch? Scheme C's full form depends on it.
2. **Followers** (related [#1352](https://github.com/Simarglok/arcanum-steamwoven/issues/1352)): party radial needs F1–F5 orders implemented in the session; until then it is
   a stub in all schemes.
3. **Text legibility on 7"** ([#1377](https://github.com/Simarglok/arcanum-steamwoven/issues/1377)): which UI scale of the original windows is acceptable on the Deck
   (relates to ARC-RES-093/094).
4. ~~Physical check of the existing lab~~ ([#1388](https://github.com/Simarglok/arcanum-steamwoven/issues/1388), cancelled 2026-11-12: the lab is no longer the base).
5. Whether the test may record the evidence log on the owner's devices (local, not committed, [#1376](https://github.com/Simarglok/arcanum-steamwoven/issues/1376)).

**Owner decisions 2026-11-12:** (1) the Deck runs the Windows package under Proton first, scheme C is built on
single-point emulated touch, a Linux export is not planned now; (2) the UI scale of the original windows is a whole
number with the smallest text at least 9 px; (3) the physical check of the old lab is cancelled, the schemes are
checked on the new builds, and the lab is a reference only; (4) the followers' party radial item stays a stub; (5) the
evidence log may be recorded on the owner's devices (local, opt-in, never committed).

## Sources

- Larian/Elverils — Adapting DOS2 DE for iOS (touch decisions: no hover, long press info,
  magnifier, Confirm instead of double tap, two-finger scroll, no hold-to-drag):
  https://www.gamedeveloper.com/game-platforms/in-depth-adapting-divinity-original-sin-2-definitive-edition-for-ios
- Game UX: the cursor that wasn't supposed to be there (magnetism, smoothing, when a cursor fits):
  https://uxdesign.cc/game-ux-the-cursor-that-wasnt-supposed-to-be-there-f9369dafc451
- PlayStation Blog — BG3 direct and Cursor Mode, radials:
  https://blog.playstation.com/2023/09/05/how-baldurs-gate-3-adapts-its-expansive-rpg-gameplay-for-your-dualsense-controller/
- Wccftech — Pathfinder: Kingmaker console (no cursor in real time, cursor in turn-based):
  https://wccftech.com/pathfinder-kingmaker-console-preview/
- GamingOnLinux — PoE/Deadfire controller beta, Deck and on-screen keyboard (2026-11):
  https://www.gamingonlinux.com/2026/11/pillars-of-eternity-and-pillars-of-eternity-ii-deadfire-get-major-updates-with-controller-support-in-beta/
- Steamworks — Steam Deck compatibility review (glyphs, text size, text input):
  https://partner.steamgames.com/doc/steamdeck/compat
- Unity forum — Steam Deck touch: emulated click vs Touch API pass-through, Proton limits:
  https://discussions.unity.com/t/touchscreen-on-steamdeck-not-working/896903
- Godot forum — Linux build input on Deck broken by Device0 bindings:
  https://forum.godotengine.org/t/linux-build-inputs-break-on-steam-deck-but-windows-builds-work-on-steam-deck/139250
- Microsoft — Xbox Accessibility Guideline 107 (holds, chords, pointer up-event, sensitivity):
  https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/107
- Repo: [the original's controls](../requirements/original-keyboard-mouse.md) (KM-01, KM-02), [gamepad presets](gamepad-presets.md),
  [viewer status](../project/status/viewer.md) (current windows and HUD).
