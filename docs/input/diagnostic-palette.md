# Diagnostic palette and the WORLD keyboard/mouse route (ARC-INPUT-001)

**Status:** delivered by ARC-INPUT-001 in the Terrain Viewer WORLD modes
(`world-diagnostic` and `area`). Diagnostic tool, **not** original UI and
not a game control scheme. Physical keyboard/controller verdict: owner validation
ARC-INPUT-002 **passed 2026-10-17** (checklist and result below). Requirements: [original keyboard and mouse](../requirements/original-keyboard-mouse.md)
KM-01, KM-02, KM-05, KM-06, KM-07, KM-09 (variant B, chosen 2026-10-04), KM-10, KM-11.

## What changed in WORLD

| Before | Now |
| --- | --- |
| F1 / HUD button / gamepad Start opened "input settings" | **Ctrl+Shift+F9**, the HUD button "Diagnostic palette (Ctrl+Shift+F9)" or gamepad **Start** opens the diagnostic palette (with a pad in hand and Controls: Pad Interface, the default, Start opens the [game menu](controller-schemes.md#menus-saves-and-questions-arc-gpad-6598)) |
| `F` Fit, `R` reset scene, `L` reload | palette buttons **Fit**, **Reset scene**, **Reload current source** |
| wheel and `+`/`-` world zoom | palette exact zoom: **100% (1.00)**, **200% (2.00)**, 300% (3.00) and the numeric editor (current zoom) |
| W/A/S/D moved the actor by screen sectors | keyboard has **no actor route**; the gamepad left stick keeps the eight screen sectors |
| left drag panned the camera; LMB could act as Confirm | LMB never drags or confirms; in `area` an LMB press on the ground sets the [click-to-move goal](../world/click-route-runtime.md#viewer-binding-stage-2) (ARC-WORLD-007), in `world-diagnostic` it does nothing |
| arrows panned with the camera inversion setting | arrows pan with **one fixed direction** (KM-05); inversion applies to the right stick only |
| Escape left fullscreen | Escape is the reserved original game-menu key; F11 still toggles fullscreen as a host window control |

Gamepad behaviour is unchanged: left stick movement, right stick camera, camera and
actor inversion settings, neutral gate/Follow/recenter, LT out / RT in zoom, Start.
The Gamepad Lab keyboard scaffolding (`GodotInputAdapter` with
`WorldRoute = false`) keeps its historical lab keys; they are not an
original-controls gate.

## Showing and hiding the diagnostic panel (ARC-DEV-050, ARC-DEV-052)

The diagnostic HUD panel (the text panel at the top of the window: the mode and DIAGNOSTIC lines, the status detail, the
reserved-key notice and the palette button) starts **hidden** unless the run is in the debug mode (`--debug-mode` or the
launcher's Debug mode box) or automated (`--self-test`, `--native-smoke`, `--world-settings-test`, and the self-test's own
bootstrapped apps), which show it from the start (ARC-DEV-052). While it is hidden, a start or load failure (the
`failure stage=… code=…` status) stays on screen as a separate line at the top of the window; a later status clears it,
and showing the panel hides the line, as the panel holds the same text. Ctrl+Shift+F9 opens the palette whether the panel is
shown or not.

**Ctrl+Shift+F10** shows the panel and hides it again, in every mode and window, with or without the debug mode. It is
per run: every start begins hidden or shown again as above. The
HUD consumes the chord's press (and its release while Ctrl and Shift are still held) before the world's key routing, so F10
alone stays the original's interface key; a later bare F10 release does nothing, as the toggle acts only on the release of a press it saw. The panel's text keeps updating while it is hidden.

While a window with a lens (the round view: inventory, loot, barter, character sheet, logbook, map, reading, schematics, identify and repair) shows it, the panel is
transparent and takes no pointer or focus (ARC-UI-4487), as under a diagnostic window (ARC-UI-3353): the lens copies what is drawn under the
window, and the original's copies the game view alone ([ledger IW33](../research/ledger/ui-audio.md#round-view-arc-ui-054)). It comes back when the lens is gone.
The failure line of a hidden panel does not yield (a failure stays readable), so a lens opened over it would copy it.

## Palette

One bounded modal surface (`DiagnosticInputSettingsPanel`), opened and closed by any
of: Ctrl+Shift+F9, the HUD button, gamepad Start; inside it also Escape (Cancel) or
its Close button. Contents:

- **Fit (session view only)**, **100% / 200% / 300%** and the numeric zoom editor:
  camera ratio only (not world size, simulation, UI scale or physical 1:1). Startup /
  preferred zoom, persistence and Fit semantics are those of ARC-GPAD-004.
- **Reset scene**: actor and Follow return to the diagnostic spawn after the accepted
  step settles; preferences are kept.
- **Reload current source**: the generation-aware reload of the loaded source after the
  accepted step settles; a failed reload is shown as a failure and the old scene is not
  republished. Without a loaded source the palette says "Reload unavailable".
- **Game time +1 hour** and **Ambient lighting on/off** (ARC-RENDER-010,
  `area` only): wait one game hour on the session clock (ARC-WORLD-010; this
  works while the open palette pauses time) or switch the ambient multiplier off/on; a
  status line shows time, DAY/NIGHT, whether time flows or is paused, and the scheme.
  Elsewhere they report "unavailable". See [area lighting](../rendering/area-lighting.md).
- **HD Off/On (H)** (only in a run started with HD On, and for that run, ARC-UI-6534; ARC-UI-006, ARC-UI-2174: the one HD setting, interface art and fonts and the relit lighting together): requests the other profile, like `H`; the line
  under it shows the active profile, a pending switch, the pack and the save outcome
  ([viewer](../rendering/terrain-viewer.md#visual-profile-setting-and-toggle-arc-ui-006)).
- **Always Run on/off** (ARC-WORLD-020): the original's Always Run option, saved; the line under
  it shows the option, the Num Lock state, what the next ground click does and the current gait
  ([walking and running](../world/gait-runtime.md)).
- **Prowl (stealth) on/off** (ARC-SKILLS-008): the original's skill-bar prowling button; toggles the
  session hero's concealment and its followers'. While concealed, a run is a walk unless the hero is
  a master of prowling with fatigue left ([stealth](../world/stealth-runtime.md)).
- **Pick pocket (then press an NPC)** (ARC-SKILLS-010): the original's skill-bar pick-pocket button; arms the skill, and the next left
  press on an NPC in map mode opens the inventory window in steal mode at sight distance (Steal and Plant buttons, one attempt
  each, which walks the hero to reach 1 first), or floats the refusal, or loots a dead NPC (from where the hero sees it under Original, after a walk by goal 81 in Steamwoven); it needs the map's AI host ([pick pocket](../world/pick-pocket-runtime.md)).
- **Save game (save list)** and **Load game (save list)** (ARC-UI-010): close the palette and open the save or
  load window of the session's save list; without an AREA game session the line under the actions says so
  ([save list](../rendering/terrain-viewer.md#save-list-arc-ui-010)).
- **Sound test: next interface sound** (ARC-UI-040): plays the next of the original's fixed interface
  sounds by id from the area module's sound catalogue; the line under it shows the output device,
  the three channel settings, the catalogue and the last result ([viewer audio](../audio/viewer-audio.md)).
- **Effects / Voice / Music volume** (ARC-UI-044): the original's three settings, 0–10, applied at
  once and saved outside game saves ([interface sounds and volumes](../audio/interface-sounds.md)).
- **Show passability (read-only)**: the [passability overlay](../rendering/passability-overlay.md)
  checkbox (ARC-RENDER-008), OFF at launch, navigable while a movement session exists;
  without one it reads "unavailable" and is not navigable. The host binds it through
  `DiagnosticInputSettingsPanel.BindOverlay(available, on, text)` and receives one
  `OverlayToggled` event per user toggle.
- The status line reports how a palette action ended: "Reset scene done", "Reload
  done: generation N published", or "Scene FAILED: stage=… code=…" (the old scene is not
  republished).
- Input preferences (the deadzones act with Controls: Original Windows only, the pad's interface has its own on the options page Controls; deadzones, sensitivities, camera image X/Y and actor screen X/Y
  inversion) and **Reset preferences** (input defaults and zoom 2.00; the scene is
  not reset).
- A short diagnostic summary (area kind, committed cell, phase, camera mode, last step
  assessment) and a status line for the last palette action.

Modal policy is the existing WORLD one: while the palette is open, new actor/camera
intent is gated, an accepted step finishes by its lifecycle, then the neutral gate
needs two complete neutral frames. Opening or closing the palette is not a reset or
reload and does not change grid authority, evidence, facing, camera, Follow or zoom.
No new pause/time rule exists: opening the palette mid-step gives the same movement
trace as releasing the stick at that time (self-test "equal modal trace").

## Keyboard routing

Engine-free seam: `src/Arcanum.Input/OriginalWorldKeyboard.cs`
(`WorldKey`, `WorldKeyRole`, `OriginalWorldKeyboard`, `DiagnosticPaletteChord`);
Godot boundary: `GodotInputAdapter.WorldRoute`/`PaletteOpen`/`ToWorldKey` and the
WORLD host (`TerrainViewerWorld.cs`).

1. **Chord first.** Every key event first meets `DiagnosticPaletteChord`. Only
   Ctrl+Shift+F9 with no Alt/Meta toggles the palette, once per fresh press. The
   consumed F9 owns its whole down/up pair: echo/auto-repeat and the release are
   consumed even when a modifier is released first, so no late F9, quick-slot or
   other action can leak. A press whose release is lost to a focus change never blocks
   the next chord. The chord opens only when the window is focused and no text entry or
   other UI owns focus; an open palette may always be closed by its chord (also from its
   numeric editor). Both Ctrl/Shift sides are accepted (Godot reports the modifier state
   on the F9 event).
2. **World route (palette closed).** Arrows: camera pan, fixed direction (the
   false/false image sign). Original keys from M/Q and KM-02 are **reserved, not
   implemented**: Escape, F1–F5, F7, F8, F12, NumLock, Enter, Space, Home, 1–0, A, C, F,
   I, L, O, R, S, T, V, W, and F6, F10, E, K, M (not checked in the executable, F0), plus held `,` `.` `/`.
   A reserved key has no debug action and is not redirected; the HUD names the last
   one ("V = Version information (original; NOT IMPLEMENTED)") at the end of its
   detail text and, since ARC-INPUT-003, in the sticky header above the scrolled detail
   ("Reserved: V = Version information (NOT IMPLEMENTED)"), visible without scrolling
   until the next key press (at window heights below about 550 px the header may then
   take the whole HUD panel). Exception: while
   `area` has a game session, F7/F8 are the original quick save/load on key
   release ([ARC-WORLD-011](../rendering/terrain-viewer.md#quick-save-and-quick-load-arc-world-011); F7 writes the
   auto-save and F8 loads the newest save, [ARC-UI-010](../rendering/terrain-viewer.md#save-list-arc-ui-010)),
   and while its session inventory exists I toggles the inventory window on key down
   ([ARC-UI-004](../rendering/terrain-viewer.md#inventory-window-pickup-and-loot-arc-ui-004)); while it has a game
   session C toggles the character sheet, L the logbook and T the schematic window on key down
   ([ARC-UI-007](../rendering/terrain-viewer.md#character-sheet-arc-ui-007),
   [ARC-UI-008](../rendering/terrain-viewer.md#logbook-arc-ui-008),
   [ARC-TECHNOLOGY-005](../rendering/terrain-viewer.md#schematic-window-arc-technology-005)); in map mode W opens the
   world map on key down ([ARC-UI-048](../rendering/area-map-mode.md#world-map-arc-ui-048)).
   `H` without modifiers (not an original key) in a run started with HD On switches HD Off/On for that run (the visual profile, the HD interface and the relit look together, ARC-UI-2174) on a fresh press
   while the world owns input ([ARC-UI-006](../rendering/terrain-viewer.md#visual-profile-setting-and-toggle-arc-ui-006));
   the palette holds the same action. In `area` Num Lock flips the original always-run lock and
   Ctrl+LMB on the ground runs once ([ARC-WORLD-020](../world/gait-runtime.md)); while it has a game session R
   toggles the combat mode ([ARC-COMBAT-004](../rendering/terrain-viewer.md#combat-mode-arc-combat-004)); while its session party is
   wired F1–F6 send the original's follower order presets on key release
   ([ARC-WORLD-046](../world/companion-orders-runtime.md#area-viewer)); while it has a game session F10 hides and shows
   the interface bar on key release ([ARC-UI-3623](../rendering/terrain-viewer.md#interface-bar-toggle-arc-ui-3623)). So in `area` with a
   session, its inventory and its party the keys still reserved are Escape, F12, Enter, Space, Home, 1–0, A, E,
   F, K, M, O, S, V, W and held `,` `.` `/` (I too when the inventory seed was refused, F1–F6 too while the session party is
   not wired); without a session
   (`world-diagnostic`, or a map or exterior drawn without a session clock) F1–F8, F10, I, C, L, R and T are reserved
   too, and Num Lock in `world-diagnostic`. Every other key is unmapped. Reserved/unmapped keys are not keyboard input-method events either.
   The original's character letters A, C, F, I, L, R, S, T and W act bare or with Shift only: with Ctrl, Alt or Command
   held (alone or with Shift) they open, close or toggle nothing and are not reported as reserved, because the
   original reads them from WM_CHAR, where Ctrl makes a control code and Alt no character
   ([ARC-INPUT-004](../research/ledger/ui-audio.md#window-key-modifiers-arc-input-004), `OriginalWorldKeyboard.CharacterKeySilenced`).
3. **Palette route (palette open).** Up/Down navigate, Enter/Space activate,
   Escape/Backspace cancel (close); the numeric editor keeps its native digits,
   Backspace, Enter and Tab. W/S/Q/E/F1 are not palette keys.
4. **Enforcement.** The adapter route and a host-side filter
   (`WorldKeyboardRouting`) both remove any keyboard actor vector and lab pulses, so raw
   events, held-level sampling and the reducer cannot bypass the route. Bare modifiers
   and Ctrl/Shift/Alt+mouse outside the palette are not consumed.

Mouse: LMB press/drag/release in the world creates no intent; the wheel and `+`/`-`
do not zoom; palette/HUD clicks belong to native GUI dispatch and never become world
intent.

## Evidence

Software only (synthetic Godot InputEvents and simulated controller levels):

- Unit tests `tests/Arcanum.World.Tests/DiagnosticPaletteRoutingTests.cs`:
  chord ownership, exact modifiers, text/unfocused gating, lost release, reserved
  table, palette keys, bounded trace, fixed-sign arrows vs stick inversion; ARC-INPUT-004: each character letter
  silenced by Ctrl, Alt, Command and Ctrl+Shift but not by Shift, and no other key silenced.
- ARC-INPUT-004 in the `ARC-UI-008` AREA self-test (production key route, synthetic session): L, C, I, T, R and W
  with Ctrl, Alt, Command or Ctrl+Shift change no window, status, notice or reserved report; Shift+C/T/R act as
  bare; Shift+L opens and closes the logbook and Ctrl+L does not close it (the other windows' close gates share the code
  but are not driven: without a hero the sheet and schematic window do not open, and the fixture has no inventory host). The palette chord matrix's held-modifier
  check (held Ctrl+Shift + F1–F5, R, F, L, 1, 0, WASD) failed in its former `ARC_AREA_GRID_PROBE` run in `area`
  from ARC-UI-008 until this fix (Ctrl+Shift+L opened the logbook).
- Godot self-test (`--self-test`, headless and graphical): `ARC-INPUT-001 palette chord
  matrix PASS` (order, modifier-first release, echo, re-press, both sides, partial/extra
  modifiers, held modifiers + original keys, text entry, palette text, focus loss,
  Start/keyboard, equal modal trace; leak check through the routed trace) and
  `ARC-INPUT-001 palette UI PASS` at **1280x800** and **2560x1440** (chord open,
  containment, field focus, overlay row unavailable, native clicks 1.00/2.00/Fit/Close,
  surface click, inert world LMB, opaque pixels when graphical). The WORLD lifecycle,
  modal, settings, zoom and grid matrices run on the new route; movement scripts use the
  selected controller's stick.
- Original-data regressions keep their reports; the `grid-original` report now carries
  `keyboardRoute: original-world`, a 96-case stick matrix and 24 `keyboardInert` cases
  (all eight former W/A/S/D sector chords at three viewports create no movement event).
- Export: literal task `ARC-INPUT-001` in the closed terrain endpoint, with every
  ARC-RENDER-007 gate (see [toolchain](../workflow/toolchain.md) and
  [local development](../workflow/local-development.md)); the synthetic gates require the
  ARC-INPUT-001 markers. Its ordinary mode is `area`; `./arcanum area`
  then preferred the current ARC-INPUT-001 build over ARC-RENDER-007 (since ARC-RENDER-028 it is map mode on the main world map).

**Owner-verified (L3, ARC-INPUT-002, 2026-10-17):** native macOS delivery of
Ctrl+Shift+F9, a physical Mac keyboard and a physical controller (see the result below).
**NOT VERIFIED:** other keyboard layouts and models; a physical F1–F12 press on the owner's
keyboard with and without Fn (finding below); synthetic injection is not a physical press. No original gameplay key is implemented:
click-to-move, Followers, quick slots, game screens and called shots remain future work.

## Owner checklist (ARC-INPUT-002)

Run the exported ARC-INPUT-001 app (`./arcanum area`) on an ordinary Mac keyboard and
controller, then record the verdict in the ARC-INPUT-002 task.

1. **Chord:** Ctrl+Shift+F9 opens and closes the palette exactly once per press, with
   left and right Ctrl/Shift where the keyboard has them (Fn may be needed for F9).
2. **Release:** releasing keys in any order causes no second or late action; plain F9,
   F1–F5 and 1–0 do nothing in the world.
3. **Text field:** typing in the zoom editor stays in the field; keys do not reach the
   world, and the chord still closes the palette.
4. **Fit/zoom:** Fit, 100% (1.00) and 200% (2.00) give the expected view.
5. **Controller:** Start opens the palette; left stick movement, right stick camera,
   inversion and LT/RT zoom work as before.

### Result (2026-10-17)

The owner ran `./arcanum area` (the current `area` build, which contains the
ARC-INPUT-001 route) on the owner's Mac with a physical keyboard and controller (models not recorded),
following a 7-step version of the checklist (owner step numbers in brackets). Verdict:
**PASS**, with one unconfirmed HUD finding. The owner answered each step in one line; "works" is
the owner's word, and nothing beyond it was reported.

| Step | Owner result |
| --- | --- |
| Launch: `git pull`, `./arcanum status`, `./arcanum area` (owner 1) | works |
| 1 Chord (owner 2) | works |
| 2 Release (owner 3) | no other problem reported (no second or late action and no world reaction noticed). **Finding:** the HUD hint "last reserved key: … (original; NOT IMPLEMENTED)" was not seen. **Cause confirmed and fixed (ARC-INPUT-003):** in a 1280x800 `area` source run, an F1 pushed through the viewport's input path set the hint, but it stood about 390 px down the HUD detail text, whose scroll area showed 140 px at scroll 0: below the fold. The hint is now also a line in the sticky header, shown without scrolling until the next key press, and the native smoke checks it (`ARC-INPUT-003 native-smoke reserved-key hint PASS`, exterior and map mode). A second cause remains possible: on the owner's Mac "Use F1, F2, etc. keys as standard function keys" is off (`com.apple.keyboard.fnState` 0), so on an Apple keyboard plain F1–F12 send their media actions and only Fn+F1 reaches the viewer as F1; which keys were pressed is not recorded. A focused GUI control is unlikely: closing the palette releases GUI focus |
| 3 Text field (owner 4) | works; the typed zoom value is applied on Enter, as the numeric editor (Godot `SpinBox`) commits it on Enter or focus loss, which is the editor's purpose and not a key leak |
| 4 Fit/zoom (owner 5) | works |
| Mouse and arrows: wheel and +/- do not zoom, arrows pan, LMB on the ground sets the click-to-move goal (owner 6) | works; the first physical-mouse check of the LMB goal (hover cursor and route preview do not exist yet) |
| 5 Controller (owner 7) | works |
