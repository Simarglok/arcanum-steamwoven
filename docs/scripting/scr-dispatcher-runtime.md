# SCR dispatcher core

## Status and boundary

Work item ARC-SCRIPT-008, slice **S2** of the
[SCR event dispatcher plan](../research/scr-event-dispatcher.md#10-proposed-implementation-slices).
`Arcanum.Scripting.Scr.ScrDispatcher` decides, runs and reports one script event:
an object's slot for an attachment point, a tile script, or a sector script. It
runs a script line by line; a command outside the run's admitted set fails its own
line ([per-line failure](#per-line-failure-and-the-computed-goto-arc-script-3527)),
so wherever a section below says a script is refused or not run for such a
command, only that line is. It reads the game through a host port and changes
nothing itself: the result carries every change, for the caller to apply as one
step. Godot-free, net10.0, synchronous. No session binding, no engine event fires
it yet (see [Not ready](#not-ready)).

Sources: rows E1–E13 of the dispatcher research (a reading of the original's
functions, F0 unless the ledger lists them), the
[verification ledger](../research/original-verification-ledger.md) for the
original 1.0.7.4 executable, and the rule modes of
[Steamwoven and Original](../world/rule-modes.md). Original-executable parity
beyond the rows named here is **NOT_VERIFIED**.

## API

| Call | Event | Writeback |
| --- | --- | --- |
| `RunObject(ScrObjectEvent, IScrHost, ScrRunOptions?)` | point 0..35 on an attachee (triggerer and extra optional), start line ≥ 0 | the attachee's slot for the point when its number, local flags or counters changed; a trap object whose script became 0 is destroyed instead |
| `RunTile(ScrTileEvent, IScrHost, ScrRunOptions?)` | the tile's slot, the entering critter; point use, line 0, no attachee | the tile's slot, unless `TileScriptChangesDiscarded` (Original, X3 tile) |
| `RunSector(ScrSectorEvent, IScrHost, ScrRunOptions?)` | the sector's slot, the player; point use, line 0, no attachee | the sector's slot in both modes (the original, ledger X3 sector) |

`IScrHost` answers reads only: the attachee's slot (`ScrSlot`: number, local
flags, counters), a script by number (`ScrScriptLookup`: found program, missing,
unreadable), global flag 0..3199, the story state, and the object questions of
the gates below. A host answers from one consistent state for the whole call.

`ScrRunOptions`: `Rules` (`ScrRuleProfile`, from `GameRules.Scripts`, read at
each call), `Admission` (default `S2`; a set the interpreter cannot run is an
`ArgumentException`) and `MaxExecutedLines` (1..1,000, default the original's
1,000). Invalid options throw; an event never does.

`ScrRunResult`: `Outcome` (`RunDefault` or `SkipDefault`), `Stop` (why it
ended), `Script` (the number that ran, 2188 for a mind-controlled NPC),
`StopLine`, `LineFailures` (the clauses that failed alone, each once, with the
script and the `ScrRefusal`), `Trace` (one `ScrTraceStep` per executed line:
line, condition, held, action, next line or null, failed) and `Effects`.

`ScrEffects`: the slot `Writeback` (source, attachee or null, point, new slot)
or `DestroyTrapObject`, the changed `GlobalFlags` (final values, ascending, only
those that differ from the host's), the new `StoryState`, the conversation to start (`Dialog`), the deferred `Calls`
the printed `Lines` (S6), the `Sounds` (S7) and the `Teleports` (S4). A run reads its
own writes back from an overlay. Effects made before a stop are kept, as the
original applies them as it goes.

### The admission chain (ARC-SCRIPT-1881)

The numbered sets `ScrAdmissionSet.S1` .. `S66` are one linear chain: each set is built on the one before it (`S4` follows `S7`, `S40` follows `S38`, `S58` follows `S56`; numbers that never landed are gaps) and holds every type and kind of it.
`ScrAdmissionSet.Latest` names the top of the chain (now `S66`): it is the one maximum the interpreter runs (`ScrRunOptions` refuses any set outside it) and the one the host-set tests check against.
A later slice builds its set on `Latest` and moves that one property, and the sentences "the interpreter runs at most Sn" below are the maximum as each slice left it, not the current one.
`ScrAdmissionChainTests` finds the sets by reflection and fails when the chain forks or `Latest` is not the top.

## Decision order of an object event

Each step returns at once when it applies (the original's object script
dispatch 0x441980 and script executor 0x4449B0):

1. Point outside 0..35, the dialog-override slot (31, it names a DLG), a
   negative line or a default (empty) object reference: `SkipDefault`,
   `InvalidEvent`.
2. No slot, or script 0: `RunDefault`, `NoScript` (E2). Under Steamwoven the
   slot of three dying and raise points is the one `ScrPlacements` names
   ([R6956](../research/ledger/ARC-SCRIPT-6956.md)).
3. A use event with a triggerer: the host's trap spot; `Spotted` gives
   `SkipDefault`, `TrapSpotted` (E2).
4. Missing or unreadable script: `SkipDefault` (E4).
5. A trap script, number 30000..30007 with a trap file flag (0x1 or 0x2), as
   the original's trap script test (0x4BCB70) checks: `SkipDefault`,
   `TrapScript`. The trap domain ([trap state](../world/trap-state-runtime.md), ARC-WORLD-076) runs it and must reproduce what the original does
   afterwards: the seven installed trap scripts carry the auto-removing flag, so
   the slot clears and a trap object is destroyed through E3 (E4). A trap flag on
   any other number is an ordinary script.
6. A monster generator attachee: `RunDefault` (E5).
7. Dialog point only (E6). The host reports any combination of dead,
   surrendered and mind-controlled, and the gates test them in the original's
   order (0x444A95–0x444B17): dead without the death-speech flag, then
   surrendered without the surrender-speech flag: `RunDefault`; then
   mind-controlled: script 2188 runs on the NPC's slot instead, its own number is
   kept afterwards, and a missing 2188 gives `RunDefault` (X5).
   Under Steamwoven the scripts of `ScrSpirits` pass the dead gate without the
   flag, in this event only. The same gates of a called line (call script, call
   script ex) read the file's flag alone, on purpose
   ([R6955-4](../research/ledger/ARC-SCRIPT-6955.md)).
8. The run, then the writeback (E3).

## The run

A run starts at the event's line with ten local variables at 0 and a private
copy of the slot's local flags and counters (E7, E11). Each line evaluates its
condition (the always-true condition runs only its true action) and runs one
action. Read in the original at 0x444B8E–0x444C4D:

| End | Stop | Default | Auto-removal |
| --- | --- | --- | --- |
| return and skip default (1) | `ReturnSkipDefault` | skip | yes |
| return and run default (2) | `ReturnRunDefault` | run | yes |
| the last line continues | `FellOffEnd` | skip | yes |
| a goto to −4 | `GotoRunDefaultKept` | run | no |
| a line outside the script: a goto to the line count, beyond it or below −4, a start line outside it, an empty script | `LineOutOfRange` | skip | no |
| 1,000 executed lines (or the option's lower budget) | `Budget` | skip | no |
| a computed global flag number outside 0..3199 | `IndexOutOfRange` | skip | no |

Auto-removal (file flag 0x4 of the attachment's own script) sets the number to 0.
Remove this script (5) and change this script (6) take effect after the run and
win over auto-removal; a computed change to −1 is the original's "no change",
and any other computed value is stored as the original does (E10). Admission
refuses a literal change outside 0..99999, −1 included (project strictness, no
installed script has one). A computed local flag number uses its low five bits,
as the original's `shl` does (0x4473C2, 0x4473F5): 32 is flag 0 and −1 flag 31.
The `IndexOutOfRange` stop is a fix in both modes: the original would read or
write outside its global flag store.

Values: a counter reads and writes its byte; a local variable its slot; a number
is itself; a global flag reads 0 or 1. Add, subtract and multiply wrap as 32-bit
integers. Get story state stores the current value; set story state only ever
raises it (original 0x4450A0).

## Rule-mode differences and fixes

| ID | Original 1.0.7.4 | Steamwoven | Original setting |
| --- | --- | --- | --- |
| X7 divide | signed quotient, nothing for divisor 0 (ledger X7) | as the original | as the original |
| X7 edge | `int.MinValue / −1` faults the original's `idiv` | stores `int.MinValue` (both fixed: crash) | stores `int.MinValue` |
| X8 counter write | masked to the counter's byte (ledger X8) | as the original | as the original |
| X10 global-flag write (and the hero's PC flag write, GV4) | clears the flag, ORs the whole value shifted to its bit into the 32-flag word (2 sets the next flag, a negative value every higher one) | the value's low bit into the flag only (D2 fix) | `GlobalFlagWriteSpills` |
| X3 tile writeback | the unmodified tile record is stored back | changes persist, as for objects and sectors (D2 fix) | `TileScriptChangesDiscarded` |
| X3 sector writeback | number, flags and counters persist (ledger X3 sector) | as the original | as the original |
| X6 negative goto | −1..−4 are control codes | as the original (ARC-SCRIPT-3527) | as the original |
| global flag number outside 0..3199 | reads or writes outside the flag store | `IndexOutOfRange` stop (both fixed: out of bounds) | the same stop |

Set and clear global flag (100, 101) write 1 and 0 and never spill. The D2 fixes
above are recorded by this slice; `ScrRuleProfile` is part of
`GameRules` (`Scripts`).

## Dialogue (ARC-SCRIPT-009, slice S3)

- **Region admission** (`ScrAdmission.AdmitFrom`, a diagnostic since
  ARC-SCRIPT-3527): the lines a run from an entry line can reach (the next line,
  a goto's target, every line for a computed goto; a path ends at a return or a
  dialog action) checked against a set. The whole-script `Admit` stays for the
  census and tools.
- **`ScrAdmissionSet.S3`** (the default of `ScrRunOptions`) is S2 plus condition
  18 (the first object's leader is the second object) and 39 (a jilted NPC),
  action 4 (dialog) and the single-object focus kinds triggerer, attachee,
  extra object and player. The host answers `Player`, `Leader`, `IsJilted` and
  `IsPc`. An object operand naming a role the event does not have (no
  triggerer, attachee, extra or player) stops the run with `MissingObject`
  (skip default); the original would pass a null handle (both fixed).
- **Dialog action (4).** It ends the run with `Stop = Dialog` and skip default;
  auto-removal applies as for a return. When the triggerer is a PC, `Effects.Dialog`
  (`ScrDialogStart`: PC, NPC, script, line, node) asks the caller to start the
  DLG of the run's script (2188 for a mind-controlled NPC) at the node after it
  applied the writeback: the original stores the slot before its start callback
  (X1 in the original: flags to flags).
- **Resumption.** A DLG end of 0 resumes the dialog script at the action's line
  + 1, −N at line N: the caller dispatches a dialog event with that line, and the
  region is admitted from it.

The AREA viewer's conversation host (`AreaConversationHost`) now runs the talk
request and the resumption through the dispatcher with `AreaScriptHost`
(`tools/terrain-viewer/Core`): the speaker's dialog slot is its effective area
attachment overridden by the session's entity map changes `dialog.lf`,
`dialog.counters` and `dialog.script` (since ARC-DEV-096 fields of the object, found by its
identity and saved in `objects.state`, schema 66; a value equal to the
loaded one clears its key where the record sits); global flags are the session's; the PC leads a
following speaker. It runs `S3` (until ARC-SCRIPT-019 without the story-state actions, which
now read and raise the session's story-state number). Run default is the original's generic greeting (ARC-DEV-324: the greeting builder's line floated over the NPC, no window;
`AreaConversationStart.GreetingLine`); a skip default without a dialog action ends the talk (since ARC-SCRIPT-4143 the viewer opens
no window for it and leaves an open one, as the talk callback 0x57CC70 does, ledger SU15; the run's floating line is what shows). Since ARC-SCRIPT-4156 (ledger SU21) the talk request asks nothing before point 9: the dialog
start's refusals and the combat-mode leave come with the dialog action, and the run-default greeting asks only can speak. The session applies
global flags and the slot as separate steps (it has no transaction across its
flag owner and its map changes); a refused step stops the later ones and is
reported as `ScriptEffectsRejected`. Since ARC-SCRIPT-011 the scripts and the
DLG come from the game's content stack ([script content](script-content.md)):
the original's name for each script number, the winning copy, the DLG by the
script's name; `SourceChanged` is a file that changed after its first read, and
`ContentUnavailable` a content that could not be opened. A resumption that finds
no script in the slot (it removed itself) is `ScriptRemoved`. The DLG node must
be an NPC record.
In the Godot viewer only the player's close of a finished conversation resumes
the script; a reset, reload or map change closes the panel without resuming.

## Deferred calls (ARC-SCRIPT-010, slice S5)

- **`ScrAdmissionSet.S5`** (the default of `ScrRunOptions`) is S3 plus call
  script in (54) and remove script call (125). ARC-SCRIPT-2824 adds call
  script at (55) (ledger TQ17, TE2): the same call request, its delay the
  seconds from the clock's time of day, counted from the module's start hour
  (`ScrGameTime.SecondsSinceStartHour`, answered by `IScrTimeQueries`), to the
  operand's time of day (the operand reduced to a day, one day added when the
  difference is negative), in game milliseconds with no factor 8 and 0 raised
  to 1. The Original switch `CallDelayWraps` keeps a negative operand's
  remainder (the 32-bit count read unsigned); Steamwoven reduces the operand to
  0..86399 first. A host with no clock fails that line.
- **Call script in** asks for a call (`ScrEffects.Calls`, in action order):
  script, line, triggerer and attachee (an absent role is stored as absent, as
  the original stores a null handle) and a game delay of the seconds × 8000 ms
  (real seconds at the 8× game rate). The original makes a 32-bit millisecond
  count of `seconds × 1000`, raises 0 to 1 and multiplies by 8 (call-in case
  0x44867B, millisecond helper 0x45A950), so 0 seconds is 8 ms. TE1, an original bug at the
  edges: that count wraps above 536,870 s and a negative count gives weeks.
  Steamwoven computes without wrapping and reads a negative count as 0 (8 ms);
  the Original setting wraps (`ScrRuleProfile.CallDelayWraps`). Not modelled:
  the later wrap of the unsigned millisecond sum when the queue adds the delay
  to the current time of day (from about 526,070 s, depending on the hour).
- **Remove script call** asks to remove the first pending call of a script whose
  attachee is the named object.
- **`ScrDispatcher.RunCall(ScrCallEvent)`** runs a call that came due: the named
  script from its file header (initial local flags and counters), at the stored
  line, as a use event with the stored roles and no extra object; a missing or
  trap script and a monster generator attachee end it as for an object event; a
  role an operand reads but the call does not have stops it with
  `MissingObject`. A deferred call has no attachment, so nothing is written
  back, with the original's one exception: a dialog action (PC triggerer)
  stores the run's local flags and counters into the attachee's **use** slot
  (the run's point) before the conversation starts, when they differ, keeping
  the slot's number (0x447282). In the installed data most call-in targets an
  S5 run reaches are such delayed conversations. The conversation's "return to
  script" end resumes the NPC's **dialog** slot (the original's DLG end runs
  `SAP_DIALOG` of the NPC), which may be another script than the call's;
  `ScrDialogStart` says so.

The session keeps the calls on its event queue as the kind `scr.call`
([event queue](../world/game-event-queue-runtime.md#session-wiring-arc-world-024)):
the caller applies `ScrEffects.Calls` with `ScheduleScriptCall` and
`RemoveScriptCall`, and an event pass hands each due call to an
`ISessionScriptWorld` host, which runs `RunCall` and applies the effects. Since
ARC-WORLD-039 the AREA viewer pumps the queue ([host pump](../world/game-event-queue-runtime.md#host-pump-arc-world-039)):
its set admits call script in and remove script call ("S3-area-sound-calls", "S3-area-sound-calls-scheme" since ARC-SCRIPT-016),
`AreaScriptHost.Apply` hands the requests to the session in action order, and a due
call runs through `AreaConversationHost.RunCall` (a call that would start a
conversation is not run).

## Print line (ARC-SCRIPT-013, slice S6)

- **`ScrAdmissionSet.S6`** is S5 plus print line (action 24); `ScrRunOptions` accepts any subset of S6 and keeps S5 as
  its default, so existing hosts are unchanged.
- **Print line** returns `ScrEffects.Lines`, one `ScrPrintLine(Script, Line, Kind)` per action in order: the DLG line
  (operand 0) of the running attachment's script (the number the run executes, as the dialog action names it: 2188 while
  a mind-controlled NPC's attachment runs it, E6; the called script for a deferred call) and the second number
  (operand 1), both read as values. A run without an attachee
  (tile, sector, a call without one) prints nothing, as the original (ledger IS2).
- **`ScrPrintedLine.Read(document, line, alternate, names)`** builds the shown text from a loaded DLG as the original's
  NPC-line step does: a missing record shows one space; the text or (`alternate`, a critter triggerer that is not male)
  the alternate text, Windows-1252 with `@pcname@`/`@npcname@` substituted. A record with an action field, generated
  text (a `g:`, `m:` or `r:` prefix, or exactly `i:`, tested on the record text whichever field is shown), another token
  or an undecodable text is `Unsupported`: the
  original would run the action or generate the text, which is not modelled, so a caller refuses the run's effects. It
  carries the registry mark of 0x44B390 (partial). The session uses both for an item's insert-item script
  ([inventory runtime](../world/inventory-runtime.md#insert-item-script-arc-script-013)).
- **Item events (ARC-SCRIPT-041, the transfer half of slice S8).** The session runs the get, transfer, remove-item and
  insert-item points of a pickup, loot and negative `IN` through `RunObject` in the executable's order, each run reading the
  earlier runs' flag writes, and a gate's skip default leaves the item ([item events](../world/inventory-runtime.md#item-events-arc-script-041),
  ledger [IE1–IE7](../research/ledger/scripts.md#item-events-arc-script-041)). The admitted set, call depth 16 and the line
  budget are unchanged.

## Sound actions (ARC-SCRIPT-040, set S7)

- **`ScrAdmissionSet.S7`** is S6 plus play sound (82), play sound on (83) and play sound scheme (87); `ScrRunOptions`
  accepts any subset of S7. They return `ScrEffects.Sounds`, one `ScrSound(Kind, Id, Ambient, Object)` per action in
  order (checked in the 1.0.7.4 executable, [audio study](../research/audio-evidence.md) SN28):
  - **Play sound**: `Effect` with the id (a value operand): once, not positional (the original's plain play call,
    volume 127, centre).
  - **Play sound on**: `OnObject` with the id and the object: once, positional on the object's tile. The original passes
    an absent object's null handle to the sound call (undefined); here nothing plays and the run goes on.
  - **Play sound scheme**: `Scheme` with the music and ambient ids, the session's scheme request unchanged
    (`PlaySoundScheme`, [session sound](../world/session-sound-runtime.md)).
- **One applier for sounds, readings, fades and the end game** (ARC-SCRIPT-3561, slice 2b of epic #3523): `ScrEffectApplier.ApplySounds` and `ApplyShow` (Arcanum.World) keep these for the use host and the dialog host alike in one `ScrEffectOutputs` (the hosts' `TakeSounds`, `TakeReadings`, `TakeFades`, `TakeFadeClears`, `TakeEndGame` read it). The use host used to drop effect sounds and a fade's sound; it now keeps them and the viewer plays them (play sound on at the object's live cell). Read in the exe (0x447220, 0x4EECB0, 0x4EEE00, 0x4EE290, fade case 0x67, 0x460B80, 0x460530, evidence F1): no sound, reading, fade, queue-slide or end-game action looks at the trigger point, a PC triggerer, an open conversation or the attachee; a reading shows only when its viewer is the local PC. The session item host uses it since ARC-SCRIPT-3567 (slice 2g): its set admits play sound on, play sound scheme, the three readings, fade and end game beside play sound, which it admitted and dropped; the session cannot reference Arcanum.World, so `ItemScriptRuns.Commit` queues the effects of the committed runs that carry anything for the host (`GameSessionOwner.TakeItemScriptHandUps`, with the map of the move, at most 256, not saved) and the shown map's use host applies them through `ApplyItemHandUp` into its own outputs in the frame the move was made in (`AreaUseScriptHost.ApplyItemScriptHandUps`). Limits: the effects come after the whole move (a later run of the same move reads the clock before a fade's jump; #3529), a move whose effects are not taken before a save loses them (#3599), and those of a move made while no area is shown wait for the next shown map.
- **Item runs: ammunition, schemes, schematics, creations and sector toggles** (ARC-SCRIPT-3586, slice 2h of epic #3523): the item set also admits create object (52), toggle sector blocked (106), start schematic UI (129), use ammunition units (135) and set auto level scheme (139), handed up and applied by the same `ApplyItemHandUp` in the use host's order. A sector toggle is planned, so a later run (or a later move of the frame) toggles from it; a sector the session keys do not hold refuses the move. The creations of a move are checked together by the world host before anything applies (`ISessionItemWorldHost.CreationRefusal`, the use run's own check); without a shown map the move is refused. The sector toggles, creations and hero schemes that still wait for the host are counted by a further move of the same frame, and a creation that fails at apply time stops no toggle. A level-raising quest award that follows a set auto level scheme of the hero refuses the move, because the scheme is set after the commit. A later run of the same move does not see a created object, spent ammunition or a new scheme (#3529). A trap object destroy cannot occur: the attachee of an item run is an item. Left then: the other object-state kinds (built since, #3597), use item with skill and teleports (#3598), the thrown-item and slide hosts (#3587).
- **Item runs: the remaining object states** (ARC-SCRIPT-3597, slice 2j of epic #3523, ledger IV55): the item set admits every object-state action the use host applies; what the session plans nothing for is handed up beside the effects (`SessionItemScriptHandUp.ObjectStates`), checked before the commit and again at apply time by the shown map's use host (`ItemObjectStateRefusal`) and applied by `ApplyObjectStates` through `ApplyObjectState`. A run that would follow an unapplied request a script could read (any but set written start, toggle item inventory display and perform animation) refuses its move. Destroy of the item of an insert-item run is refused at run time, except for the item an NPC gets, which the move destroys itself (ARC-SCRIPT-2593, ledger IV73–IV75). Lines the item scripts of handed-up item actions print reach the message window (`TakeItemHandUpLines`). The census baseline fell from 331 to 321 refused contexts.
- **Item runs: use item with skill and teleports** (ARC-SCRIPT-3598, slice 2k of epic #3523): the item set also admits use item with skill (79), teleport (44) and fade and teleport (102). The runs are handed up; the shown map's use host checks the requests before the move commits, those still waiting counted (`ItemSkillUseRefusal`, `ItemTeleportRefusal`), and again at apply time, after the object states: the skill uses start as a use run's do, the hero's teleport is queued as the map transfer (`AreaScriptWorld.RequestHeroTeleport`, a pending one drops it) and an NPC's goes to the session's change-of-place slot. A move that teleports the hero and another object is refused, as a use or talk run is. A later run of the move is not held back: the original only records a teleport and moves the object at the next ping. The viewer takes a queued hero transfer when no window is open (#3603).
- **The use host's own item use takes the hero's teleport** (ARC-SCRIPT-3602, slice 2m of epic #3523): `AreaUseScriptHost.RunItemUse` (a written item's reading, the hero's item use, an NPC's) checks a hero teleport through `HeroTeleportRefusal` before anything applies and queues it through `RequestHeroTeleport` once the run applied (outcome `Teleport`; the callers queue nothing). The use goes on as the run's answer says. A refused transfer, or a host without the seams, leaves the run unapplied (`TeleportRefused`) and the use undone, for an NPC user too (`NpcItemUseGoesOn`).
- **A save applies the hand-ups first** (ARC-SCRIPT-3599, slice 2l of epic #3523): what an item move leaves for the host (`TakeItemScriptHandUps`, and the experience awards with their follower step, `TakeItemScriptAwards`) is in no save. Before F7, a save-window save and a bug report's save the viewer applies it by the frame's own steps (`AreaQuickSave.SettleHeldWork`, after the pending skill attempts), then generates the waiting inventories of created critters and asks again whether it may save (a handed-up teleport of the hero is a pending transfer, which refuses). `AreaQuickSave.Save` and `BugReportCapture.Save` refuse a session with `HasUnappliedItemRunEffects`, so no writer loses them; the save schema is unchanged. ARC-SCRIPT-3618 tests the viewer's order: a block of the native stage `script-critters` (`CheckSaveHandUps`) queues an item run's hand-up (a fade of 60 s) before each of F7, the save window's save and the bug report's capture and checks the saved clock holds the jump and nothing is left unapplied; without the viewer's apply step the save is refused and the stage fails. What the world host holds for a later frame is covered by the next bullet.
- **A save does the held work first** (ARC-SCRIPT-3613, slice 2x of epic #3523, [ledger HQ1–HQ3](../research/ledger/scripts.md#a-save-and-the-work-the-world-host-holds-arc-script-3613)): the same settle (`AreaQuickSave.SettleHeldWork`, at most 8 passes) generates the inventories of created critters, makes the NPC changes of place that wait (the Steamwoven queue and the session's slot, which the Original setting fills at once; a teleport's seconds advance the clocks as at the ping) and runs the tile scripts of creations and of those placements, as the next frame would. What is still left refuses the save with its reason: the barter data still loading (or a created critter of a map no longer shown), a change of place that cannot be made, a tile script waiting behind a conversation, or one that opened a conversation during the save. `AreaQuickSave.Save` and `BugReportCapture.Save` also refuse a session with an NPC's request in the slot. No save schema change. NOT READY: a waiting teleport is still dropped by a map change that comes first (#3720); the notices of ordinary movers behind a conversation, arrival notices and waiting homecomings are not covered (#3721), nor creation notices a host rebuild drops (#3722). ARC-SCRIPT-3721 (ledger HQ4–HQ6): the waiting homecoming requests are made and the arrival notices of a map just opened run in the same settle; the notice of an ordinary mover queued behind a conversation stays a limit (only a bug report saves then).
- **The slide host on the use host** (ARC-SCRIPT-3645, slice 2o of epic #3523, ledger IV71): `AreaSlideScripts.Run` given the shown map's use host runs the slide script through it (`AreaUseScriptHost.RunSlideScript`) and applies its effects as a use run's; without one, or when that host cannot dispatch, it applies the script stores to the session by `ScrEffectApplier.ApplyState`. The slides are queued either way.
- **The thrown-item host on the use host** (ARC-SCRIPT-3587, slice 2i of epic #3523, ledger IV70): the thrown item's hit and miss run is checked and applied by the shown map's use host (`AreaUseScriptHost.ApplyThrownRun`) through the same checks and the shared applier as a use run, and its set admits `ScrEffectApplier.HostEffectActions` (sounds, readings, fades, end game, creations, sector and generator toggles, ammunition, schemes, schematics, skill uses, teleports, lines, float lines, eye candies, every object-state action). `AreaThrownItemScripts` keeps the transform of the item and a follow or attack of the critter it made. The item's own local flags and counters are written back, it may destroy itself (without a destroy script), and a sound or eye candy on it has a place (ARC-SCRIPT-3646, [ledger TZ1, TZ4–TZ6](../research/ledger/scripts.md#limits-of-a-thrown-items-script-run-arc-script-3646)). Left (requests after its transform: ARC-SCRIPT-3657; script calls and change script: ARC-SCRIPT-3658, below): dialog (#3670), queries (#3526), other states of a lying item and its destroy point (#3659).
- **A thrown item's requests after its transform** (ARC-SCRIPT-3657, slice 2q of epic #3523, ledger TZ7–TZ10): the thrown host rebinds the run's attachee (`IScrHost.RebindsTransformedAttachee`, and `AnswersTransformedVicinity` for the vicinity around the made critter, which holds it). Object-state requests that name the made critter are bound to it and applied one by one in action order through `AreaUseScriptHost.ApplyMadeRequest` (one it cannot apply is left out and the run is stopped); the other families are split off (`ScrEffects.SplitByName`) and checked and applied after the run's own (`ApplyThrownTail`). A transform after the item destroyed itself still makes the critter; a transform of an item with a destroy script (#3659) and a second transform (#3668) refuse the run.
- **A thrown item's script calls and change script** (ARC-SCRIPT-3658, slice 2r of epic #3523, [ledger TZ11–TZ16](../research/ledger/scripts.md#limits-of-a-thrown-items-script-run-arc-script-3646)): the thrown set admits call script (7), call script ex (81) and change script (99). Its host reads the slot of any object (`AreaUseScriptHost.Slot` for others than the item) and, for the made critter, its prototype's element (`IScrHost.AnswersTransformedSlots` and `TransformedSlot`, from `AreaThrownItemWorld.CritterRow`; without it a call script ex of the made critter refuses the run). Slot writes of the item go where its own write-back goes; those of the made critter are taken off the run (`ScrEffects.TakeSlotWrites`) and kept once it exists. Left: dialog (#3670), queries a called script asks (#3526).
- **One applier for creations and world toggles** (ARC-SCRIPT-3562, slice 2c of epic #3523): `ScrEffectApplier.ApplyCreations` (with `AttachCreationData`) and `ApplyWorldChanges` apply create object (52), toggle sector blocked (106) and toggle monster generator (110) for the use host and, through it, the dialog host (`TalkStateRefusal` plans them, the talk set holds them while the shown map's use host answers). Read in the exe (0x447220 cases 0x34, 0x6A, 0x6E, evidence F1): none looks at the trigger point, the triggerer or a PC; each acts at once, in action order. Differences kept as strictness, not original behaviour: the run is refused whole when the near object has no place on the shown map or the session would refuse, a negative sector or an x beyond 26 bits is refused (the original packs it unchecked), and the effects apply after the run, not interleaved; in a talk run they apply before the fades and before the object requests (a transform included), in a use run after the fades (reconstruction slip: a later vicinity scan of the same run would find the new object in the original). The item host takes them since ARC-SCRIPT-3586; the thrown-item host since ARC-SCRIPT-3587; not yet moved: the slide host (#3645).
- **One path for object-state requests** (ARC-SCRIPT-3563, slice 2d of epic #3523): `AreaUseScriptHost.ApplyObjectState` applies one request as a use run does and `ScrEffectApplier.ApplyObjectStates` walks a run's requests in action order; the dialog host hands every request but a transform, the damage, heal, attack and cast kinds and give spell mastery to it (`TalkStateRefusal` plans them with the use run's `ObjectStateRefusal`), so the dialog no longer drops a kind silently. Destroy, kill and toggle state hold no case in either method: a plan per kind (`AreaUseScriptHostObjectChanges`) answers a refusal or one step, and the apply makes only the step the check allowed. The talk set (`TalkStateActions`) now holds toggle state (56), kill (58), set faction (134), destroy (68), stop attacking (109), walk and run (69, 74), heal fatigue and poison (76, 128), perform animation (62), steal (115), prone (93), stop spell (130), make follow (21), reactions (30, 31), standpoints (45, 46), lock and open toggles (53, 88), invulnerability (57) and rename (92) while the shown map's use host answers; the census baseline fell from 418 to 332 refused contexts. Left to #3597 (item host), #3645 (slide host; the thrown-item host moved in #3587) and #3526 (every host admits the latest set): the item-named actions, change art number and the extended standpoints in the dialog.
- **Sheet, ammunition, skill and trap effects** (ARC-SCRIPT-3565, slice 2f of epic #3523): `ScrEffectApplier.ApplyAmmo`, `ApplySchemes`, `ApplySchematics`, `ApplySkillUses` and `ApplyTrapDestroy` apply use ammunition units (135), set auto level scheme (139), start schematic UI (129), use item with skill (79) and the destroy of a trap object (E3) for the use host (every point) and the dialog host; both sets hold the four actions (a talk run holds 79 only while the shown map's use host answers), and both hosts hand schematic windows to the viewer (`TakeSchematics`). Read in the exe (0x447220, evidence F1): none of the four actions looks at the trigger point, the PC triggerer or a conversation. A trap object (object type 17) of the shown map whose script becomes 0 is destroyed (0x43CCA0: its destroy point first) instead of the writeback, for the run's own attachee and for a call-ex callee ([E3](../research/scr-event-dispatcher.md)). Limits kept: use item with skill only as SX3 builds it (#3578); the census baseline fell from 332 to 331 refused contexts. The item host takes ammunition, schemes and schematics since ARC-SCRIPT-3586 and use item with skill is #3598; the thrown-item host takes them since ARC-SCRIPT-3587, the slide host is #3645.
- **The AREA viewer** admits the three in its dialog set (`AreaScriptHost.Admission`, "S3-area-sound-calls", since ARC-SCRIPT-016 "S3-area-sound-calls-scheme"): `Apply` hands a
  scheme pair to the session (one the session drops, while sound is locked, or refuses, a negative id, changes nothing and
  stops nothing) and keeps the effect sounds for the viewer, which plays them on the next frame
  (`ViewerSoundScripts`: play sound through the effects channel at the plain volume, play sound on through the
  positional rules on the PC's tile or where the speaker stands now, a companion's live cell,
  [positional sound](../audio/positional-sound.md)). Like the flags, the scheme request and the queued sounds stay
  applied when a later step of `Apply` is refused (the original applies as it goes).
- The teleport and fade sound operands go to the host with the teleport request (set S4 below).
- Set numbers no longer follow the slice plan of the [event dispatcher research](../research/scr-event-dispatcher.md):
  S6 is print line and S7 the sound actions, not heartbeat and combat.

## Skill commands (ARC-SKILLS-009, set S11)

- ARC-SCRIPT-2752: the use host's set admits use item with skill (79); its hosts start the NPC source's goal 40 for pick locks (ledger [SX7](../research/ledger/skills.md#script-skill-commands-arc-skills-009)), and leave the run unapplied for any other request.

- **`ScrAdmissionSet.S11`** is S10 plus get skill (47) and use item with skill (79); `ScrRunOptions` accepts any subset of S11 (now
  the interpreter's widest set; the default stays S5). A set with 47 needs a host that implements `IScrSkillQueries`, checked before
  any event runs. Read in the retail 1.0.7.4 executable by two independent readers: ledger
  [SX1–SX6](../research/ledger/skills.md#script-skill-commands-arc-skills-009).
- **Get skill (47)**: the skill number (a value), the object, the store (operand 2, the only store outside operand 0; admission refuses
  a number literal there). The run stores `IScrSkillQueries.SkillLevel(object, skill)`: the effective level the original's level
  functions give (basic 0..11, tech 12..15 as tech index skill − 12), never the points or the training. A number outside 0..15 stores 0
  without asking the host; the host answers 0 for an object that is not a PC or an NPC (SX2). An absent object stops the run
  (`MissingObject`) as every object read does: the original reads its null handle through the object pool, whose result is undefined.
  The run goes on to the next line (SK1: no fall-through).
- **Use item with skill (79)**: source, item, target (objects), skill and modifier (values), as read. The run returns one
  `ScrSkillUse(Source, Item, Target, Skill, Modifier)` per action in `ScrEffects.SkillUses` and goes on; an absent target or source
  asks for nothing (SX3). The item may be absent. What the original does next is the host's and is not built: the source's
  use-item-with-skill goal (gate cost 4, no action points charged, no flags), which runs the shared skill check once with the modifier
  as the invocation modifier (counted twice, SC12 and the A2 switch) and the skill's handler (SX4).
- **The AREA viewer** admits get skill in its dialog set while the session has a hero (`AreaScriptHost.SkillAdmission`,
  "S3-area-sound-calls-scheme-schematic-reading-skill", through `RunAdmission`; without a hero a script that reads a skill is refused,
  not run on a made-up level). The PC's level is the session hero's. An NPC of the host's map whose map data the viewer reads (the
  combat host's fields, with `--hero`) takes the sheet the session saved for it (a levelled follower) or else that map data, under the
  effects and poison the session holds for it, else the map data's (ARC-COMBAT-5703; `GameSessionOwner.QueryNpcSkills(SessionNpcAdvancement, AdvancementModifiers)`); any other object is 0, including an
  NPC whose map data is not read (even with a saved sheet) and an object naming another map, as a deferred call's role can. Use item with
  skill is not admitted there: the [census](../research/scr-census.md) counts its 2 installed lines, none live, and `Apply` refuses a
  request.
- Installed scripts (opt-in census test): 17 use action 47, 2 action 79 (none live by the ARC-RES-045 census), 1 action 115; S11 admits 683 scripts whole, 2 more
  than S10. Action 115 (try to steal 100 coins, SX5) belongs to pick pocket (task S15) and is not admitted.

## Reading actions (ARC-UI-049, set S10)

- **`ScrAdmissionSet.S10`** is S9 plus show book (64), show picture (65) and show plaque (114); `ScrRunOptions` accepts any subset
  of S10 (the interpreter's widest set until ARC-SKILLS-009 widened it to S11; the default stays S5).
- **The actions** (ledger [WR15](../research/ledger/ui-audio.md#reading-window-arc-ui-049)): a value operand (the
  book's or plaque's first text line, the picture's art) and an object operand (the viewer). The run returns one
  `ScrReadingRequest(Kind, Number, Viewer)` per action in `ScrEffects.Readings`, in action order, and goes on to the next line; an
  absent viewer shows nothing. The
  original opens the reading window only for a player viewer, with no dead check; the host decides.
- **The AREA viewer** admits them in its dialog set (`AreaScriptHost.Admission`, "S3-area-sound-calls-scheme-schematic-reading") and
  in its use, tile and sector set (`AreaUseScriptHost.Admission`, "S4-area-use-reading-objects"); both keep the requests whose viewer is the
  PC and the viewer opens the [reading window](../world/reading-window-runtime.md#script-openers-scripting-wr15).
- Installed scripts (opt-in census): 10 use action 64, 3 action 65, 13 action 114; S10 admits 681 scripts whole, 24 more than S9.
  Action 94 (set a written item's first text line, 2 scripts) is not admitted.

## Start schematic UI (ARC-TECHNOLOGY-005, set S9)

- **`ScrAdmissionSet.S9`** is S8 plus start schematic UI (129); `ScrRunOptions` accepted any subset of S9 until ARC-UI-049 widened
  it to S10 (the default stays S5).
- **The action** (ledger [SW8](../research/ledger/technology.md#schematic-window-arc-technology-005)): its object
  operand names one object; the original opens the window with (PC, PC) for a PC, (NPC, its PC leader) for an NPC that has one,
  and nothing otherwise, but calls it through a callback slot the game never fills (TC2). The run returns one
  `ScrSchematicRequest(Object)` in `ScrEffects.Schematics` and goes on to the next line; an absent object names none. The host
  resolves it (TC2, both fixed).
- **The AREA viewer** admits 129 in its dialog set (`AreaScriptHost.Admission`, "S3-area-sound-calls-scheme-schematic", since ARC-UI-049 "…-reading"); `Apply`
  resolves each request (`AreaScriptHost.ResolveSchematic`): the PC opens the hero's window once nothing else owns input; an NPC
  with a PC leader (the original walks its leader chain to the first PC; the viewer's leader is the direct follow, the same while no
  NPC leads another) opens it with the NPC as crafter (ARC-TECHNOLOGY-006, ledger NC3); any other
  object opens nothing. It changes no session state ([schematic window](../world/schematic-window-runtime.md#script-action-129-sw8-tc2)).
- No installed script uses action 129.

## Set auto-level scheme (ARC-SCRIPT-016, set S8)

- **`ScrAdmissionSet.S8`** is S4 plus set auto-level scheme (139); `ScrRunOptions` accepts any subset of S9 since
  ARC-TECHNOLOGY-005 (the default stays S5). Its focus kinds stay the four single objects, so focus groups are not admitted.
- **The action** (ledger [OL30](../research/ledger/social.md#companion-orders-and-loyalty-arc-res-064)): its object
  operand is a list in the original (one object or a group, 0x44B4E0), and each object gets the number (a value operand, no range
  check) through the scheme setter (0x4A6D90), which writes a PC's or an NPC's scheme and ignores any other object. The run returns
  one `ScrSchemeRequest(Object, Scheme)` per object in `ScrEffects.Schemes`, in action order, and goes on to the next line; an
  absent object names none (the original's list then holds a null handle, which the setter ignores). The host decides what the
  object is. Nothing is bought at once: the scheme runs at the object's next level step
  ([advancement](../world/advancement-runtime.md), AL12).
- **Session**: `SetAutoLevelScheme(expected, SessionSchemeTarget.Hero | ForNpc(loaded), scheme)` stores it (registry 0x4A6D90,
  partial, F2). The session keeps schemes within 0..199 (its snapshot bound), so a number outside is refused where the original
  stores it and later buys nothing with it: a documented deviation no installed script reaches.
- **The AREA viewer** admits 139 in its dialog set (`AreaScriptHost.Admission`, since ARC-TECHNOLOGY-005 "S3-area-sound-calls-scheme-schematic", since ARC-UI-049 "…-reading"); `Apply` hands each
  request to the session in action order: the PC's own scheme, or an NPC's record with its map data (the host's `npcAdvancement`,
  which the viewer reads from the NPC's home-map fields with `--hero`); any other object is ignored, and a refused number or a PC
  without a hero changes nothing and stops nothing, as the original's run goes on; a change the session cannot take (the record
  budget, the revision) stops the later steps, as a refused call request does (`AreaScriptHost.SchemeRefusalStops`).
- **Installed original** (opt-in `ScrSchemeTests`, `DAT_ROOT`): one set-scheme action in all scripts, line 5 of the winning script
  2023 (on the triggerer, 101); S8 admits it from that line, and the next line (action 99) is the first refusal, so the script
  itself does not run yet.

## Teleports and guards (ARC-SCRIPT-014, set S4)

The dispatcher part of plan slice S4: what a use, tile or sector script asks for when it moves an object to a map, and the
conditions that guard the conditional map transitions of the [transition research](../research/world-transitions.md#conditions).
The viewer's use wiring is ARC-SCRIPT-015 ([guarded use transitions](../rendering/area-map-mode.md#guarded-use-transitions-arc-script-015):
map mode runs the use script of a guarded use site under "S4-area-use" (since ARC-UI-049 "S4-area-use-reading", plus the reading
actions), S4 without story state and the dialog action, and
the player's teleport becomes the transfer); tile and sector events since ARC-SCRIPT-017
([tile and sector scripts](../rendering/area-map-mode.md#tile-and-sector-scripts-arc-script-017)).

- **`ScrAdmissionSet.S4`** is S7 plus teleport (44) and fade-and-teleport (102), and the guard conditions PC quest state (6),
  holds an item named (17), is named (20), wields an item named (21) and has a reputation (33). `ScrRunOptions` accepts any
  subset of S4 (the default set stays S5). Focus stays one object (triggerer, attachee, extra object, player), so the
  guards over focus groups are not admitted yet.
- **Teleports.** `ScrEffects.Teleports` holds one `ScrTeleport(Object, CatalogueMap, X, Y, Fade)` per action, in order, and
  the run goes on to the next line (ledger [TR1, TR2](../research/ledger/world.md#map-transitions-arc-data-025)):
  the object from operand 0 (fade-and-teleport: 3), then the map as the script gives it, x and y as values;
  `RuntimeMap` is the map less 4,999 in 32 bits, as the original computes it. A fade-and-teleport also carries its seconds,
  sound and movie (`ScrTeleportFade`); the original skips it only in a network game. An absent object asks for nothing
  (the original would queue a teleport of no object; what its processing does with one is NOT_VERIFIED). The host owns the
  pending-teleport rule: the original keeps one pending teleport, a new request replaces it unless the pending one is the
  local PC's, which refuses the rest (TR4).
- **Guards** (ledger [SG1–SG6](../research/ledger/scripts.md#guard-conditions-arc-script-014)). A host whose set
  holds them implements `IScrObjectQueries`: the quest state of the object, whether it holds an item with that name number,
  its name number, whether it is mind-controlled, the name number of the item it wields in each location 1000..1008, and
  whether it has the reputation. The interpreter asks only for the object the condition names: quest state equals the
  value (6); holds the item (17); is named, unless mind-controlled (20); wields the item in any of the nine locations (21);
  has the reputation (33). A set with a guard and a host without the queries is a caller error: the dispatcher throws before
  any event runs, never a script refusal. A focus kind that holds one handle and holds none now (no attacker) is
  answered as the original answers it (`ScrNullHandle.Guard`, ledger [R6335-1](../research/ledger/ARC-SCRIPT-6335.md)): it holds and wields nothing, has no
  reputation, is named 400 only, and its quest state is the game's. Any other absent object stops the run (`MissingObject`).
- **Registry**: `ScrGuards.Holds` marks 0x4451B0 and `ScrGuards.Teleport` 0x447220, both partial (only these conditions
  and actions; the earlier slices' conditions and actions are not migrated to the registry yet).
- **Installed original** (opt-in `ScrTeleportTests`, `DAT_ROOT`): from line 0 set S7 admits 469 scripts and S4 774. Of the
  357 scripts with a teleport action, S7 admits 22 (none of their teleports is reached from line 0) and S4 294; with a host
  with no quests, items, names, wielded items, reputations or flags, those runs ask for 257 teleports.

## Object variables and calls (ARC-SCRIPT-018, set S12)

`ScrAdmissionSet.S12` is S11 (the skill commands, ARC-SKILLS-009) plus call script (7), assign object (15), get object
type (34) and the run's ten object variables as a focus kind (11), as the original runs them (ledger [OV1–OV4](../research/ledger/scripts.md#object-variables-and-calls-arc-script-018)).

- **Object variables** start empty in every run. Assign object writes the object operand 1 names (none for an absent one)
  into the triggerer, the attachee, the extra object or an object variable; any other focus kind is not written. The run's
  roles are its own copy, so a later action sees the new triggerer.
- **Get object type** writes the object's type into the number store of operand 1 through
  `IScrObjectQueries.ObjectType` (15 for a PC, 16 for an NPC, the type field of any other object); a set with it needs a
  host with the queries, checked before any event runs. A focus kind that holds one handle and holds none now (no attacker,
  no extra object, a variable never assigned) reads 0, a wall's type, and the run goes on; as the first object of following (18)
  it follows nobody (ledger [R6309-1 to R6309-3](../research/ledger/ARC-SCRIPT-6309.md)). The first of an empty list, or an object
  the host does not know, stops the run (`MissingObject`); a literal store is refused at admission.
- **Call script** runs the script of operand 0 at once from the line of operand 1, with operands 2 and 3 as triggerer and
  attachee, no extra object, the callee's own header flags and counters and fresh variables. It is admitted from that line
  with the caller's set when the call happens. Its effects join the caller's (one global-flag overlay, one list of
  requests), nothing it changes about itself is kept (its remove or change this script included), its return code is
  ignored and the caller goes on; a callee that stops on an absent object, an index or its line budget ends only itself.
  A missing callee runs nothing, and so do a trap script and a monster-generator attachee (the runner's gates E4, E5).
  A callee outside the set refuses the whole dispatch (`Refused`, the callee's refusal). A dialog action of a callee
  (ARC-SCRIPT-046, ledger X11) asks for its conversation as at the top (`Effects.Dialog`: the PC triggerer, the callee's
  attachee, the callee's number, line and node) and ends only the callee, so its caller goes on; the callee runs at its
  caller's attachment point (0x44B030 copies it), and before the conversation the attachee's slot of that point takes the
  callee's local flags and counters when they differ, its script number kept (`Effects.SlotWrites`, as call-ex keeps a
  slot). A second conversation in one dispatch is refused at its line (`ActionNotAdmitted`, a project limit; the original's
  dialog start for an open dialog is not read). A dialog action in a call-ex run stays refused (its store would write the
  slot the run itself changes). An unreadable callee ends the dispatch with `UnreadableScript`, and a nesting deeper than
  `ScrRunOptions.MaxCallDepth` (default 16, the original's bound is its stack; the deepest literal call chain in the installed scripts is 8, and four scripts are on call cycles; kept at 16 by the owner's decision of 2026-10-21, [rule modes](../world/rule-modes.md)) or more than `MaxCallDepth` ×
  `MaxExecutedLines` lines in the whole dispatch end it with `CallDepth`; both apply nothing. The result's trace is the
  top run's (empty for a refused callee, whose number the result names). The callee runs at the caller's point (0x44B030 copies it into the invocation, then the event runner 0x4449B0), so at the dialog point its attachee meets the dialog gates (E6: dead without the callee's death-speech flag or surrendered without its surrender-speech flag runs nothing, mind-controlled runs 2188; ARC-SCRIPT-2198; the hosts answer all three states for an NPC of the shown map, the session's danger record and spell flag 0x8000000 for the last two, ARC-SCRIPT-2464), and a dialog-point event may run call script. Only single objects are admitted, so a call runs once; the original runs one call per triggerer and
  attachee pair of two groups.
- **Transform of the attachee (ARC-SCRIPT-2440, ledger TI5b/TI5c)**: transform (40) adds its request as before; when the host says `IScrHost.RebindsTransformedAttachee` the interpreter also hands the later actions of the run (and the scripts it calls) the placeholder
  `ScrTransformedObject.Placeholder` (`transformed:N`) as the attachee, as the original writes the new handle into the run's own record. The host makes the object and rebinds the placeholder with `ScrEffects.Rebind` before it applies the later requests; the run's own writeback stays
  the old attachee's. A host that returns false (the default: the use, tile, thrown-item and other hosts) sees no change.
- **Registry**: `ScrInterpreter.Call` marks 0x44B030 (partial); the 15 and 34 cases are in the 0x447220 row.
- **Installed original** (opt-in `AreaUseScriptsOriginalTests`, a new game's state): map mode's tile scripts that run grow
  from 254 to 644 of 3,012, and a tile of `void-kerghans castle` (script 3070) teleports through a call; the 21 guarded use
  sites keep 9 running and 12 refused (they need loops, call-ex or other conditions).
- **Hosts**: the viewer's use, tile and sector set gains all three and the object variables ("S4-area-use-reading-objects");
  a call that ends the dispatch (an unreadable callee, the call bounds) counts there as a run refused before it started, so
  a tile's unconditional teleport still fires. Its dialog set stays without them ("S3-area-sound-calls-scheme-schematic-reading"):
  a callee there would need the dialog gates, assign object could change the dialog's NPC, which the conversation takes
  from the click, and the host answers no object queries. A dialog-point event with call script in its set is refused
  before it runs (`ArgumentException`).

## Story state and story actions (ARC-SCRIPT-019, set S13)

`ScrAdmissionSet.S13` is S12 plus set PC quest state (16), mark map location (49), set rumor (50), add reputation (72) and
remove reputation (73), as the original runs them (ledger [SS1–SS5](../research/ledger/scripts.md#story-state-and-story-actions-arc-script-019)).

- **Story state** is the session's number (`GameSessionOwner.QueryStoryState`, `RaiseStoryState`; snapshot schema 37): 0 at a
  new game, only ever raised. Get story state (42) reads it through the host, set story state (43) asks to raise it; the
  viewer's hosts apply the raise after the run.
- **Requests**: each action hands one `ScrStateRequest` per object to the host in action order (`ScrEffects.States`): the
  quest and state with the run's attachee as the giver (16, every object of operand 0), the area (49) and the rumor (50) for
  the first object of operand 1 (none for an absent one), the reputation (72, 73, every object of operand 0). Only single
  objects are admitted.
- **Hosts** (`AreaScriptStory.Apply`): the viewer's use, tile and sector set and its dialog set take them and apply each
  request for the PC through the session (`SetQuestState`, `DiscoverArea`, `LearnRumor`, `AddReputation`,
  `RemoveReputation`); a request for any other object is ignored, as the original's functions store nothing for it. A request
  the session refuses (a number outside its ranges, a quest state outside 0..6, where the original stores it unchecked)
  stops the later ones. A completed quest's experience award goes on as a dialog command's does: the dialog host queues it
  with its talk's awards, the use host hands it to the viewer, which levels the followers and shows the level-up messages.
  The quest giver's reaction change (ARC-SCRIPT-5099, ledger SQ17 step 3, IV18) is the use host's `QuestGiverReaction`, passed to
  `AreaScriptStory.Apply` as `questGiver` by the use host and the dialog script host: after a quest request changed the quest, an NPC attachee of
  the shown map is lifted to 41 (a quest now Accepted, when lower) or given 10 (now Completed), through the AI host's script reaction; any other
  attachee is left as it is. The alignment of a completion is the session's (ARC-SCRIPT-2956) and the sound the viewer's.
- **Registry**: `QueryStoryState` marks 0x445090 (full) and `RaiseStoryState` 0x4450A0 (partial: single player).
- **Installed original** (opt-in `AreaUseScriptsOriginalTests`, a new game's state): map mode's tile scripts that run grow
  from 644 to 684 of 3,012; the 21 guarded use sites keep 9 running and 12 refused.

## Item effects (ARC-SCRIPT-042, set S14)

`ScrAdmissionSet.S14` is S13 plus the conditions identified (47) and items being rewielded (50) and the actions add effect (77),
remove effect (78), call-ex (81), the magick-tech adjustment (91) and play script eye candy (120): the commands the installed wield-on
and wield-off scripts use (ledger [WE1–WE6](../research/ledger/scripts.md#wield-events-arc-script-042)). A host whose set holds 47, 50
or 91 implements `IScrItemQueries` (`ScrRunOptions.Validate` refuses one that does not).

- **Effect actions** hand one `ScrEffectRequest` per object of operand 0 to the host in action order (`ScrEffects.EffectChanges`):
  add with the effect and the cause as read, remove with the effect (the first entry of the number, whatever its cause).
- **Magick-tech adjustment** stores `(ratio × value + 50) / 100` into operand 3 (32-bit wrap, truncation toward zero, a counter
  keeps the low byte), the ratio `IScrItemQueries.PowerRatio(item, owner)` of operands 1 and 2; admission refuses a number literal
  as the store. An absent object or one the host does not know stops the run (`MissingObject`).
- **Play script eye candy** hands `ScrEyeCandy(number, object)` to the host (`ScrEffects.EyeCandies`); an absent object shows
  nothing. ARC-SCRIPT-1592: the dialog host and the use host keep the requests of the runs they applied (`TakeEyeCandies`, in action order,
  taken once) and the viewer plays them on the shown map every frame as overlay runs of the script list (`AreaEyeCandyHost.PlayScript`, ledger [VT9](../research/ledger/scripts.md)).
  ARC-SCRIPT-1828: **stop script eye candy** (124) hands `ScrEyeCandy(number, object, StopScript)` on, which the hosts keep in the same list in action order (`AreaScriptEyeCandy.Stop`) and the viewer takes off through `AreaEyeCandyHost.StopScript`: the first run of the entry on the object only, as the original's walk 0x4243E0 does (ledger [WE12a](../research/ledger/scripts.md)).
  ARC-SCRIPT-2041: the focus kind **every portal in the vicinity** (19; set **S60**, S59 plus the kind) is built by the interpreter for a loop for and a first-object read through `IScrPortalQueries.PortalsInVicinity`, with the scenery's cap (ledger [PV1–PV7](../research/ledger/scripts.md#the-portal-vicinity-focus-kind-arc-script-2041-the-loop-of-the-ground-rune-tile-scripts)); the interpreter ran at most S60 until ARC-SCRIPT-2319. The use host lists the shown map's portals within the window's reach; its use, placed, dying and combat-point sets admit the kind, the heartbeat set does not.
  ARC-SCRIPT-2322: the focus kinds **every container in the vicinity** (17) and **any container in the vicinity** (18; one list, type mask 4; set **S62**, S61 plus both) are built by the interpreter for a loop for, a first-object read and a condition's list through `IScrContainerQueries.ContainersInVicinity`, with the same cap (ledger [CV1–CV7](../research/ledger/scripts.md#the-container-vicinity-focus-kinds-arc-script-2322-every-and-any-container-in-the-vicinity)); the interpreter runs at most S62. The use host lists the shown map's containers within the window's reach; its use, placed, dying, combat-point and heartbeat sets admit both kinds; the session's item set does not.
  ARC-SCRIPT-2248: the use set also admits toggle state (56) of S16, which the heartbeat set held alone, so the placed, dying and combat-point sets do too (ledger [OT1–OT7](../research/ledger/scripts.md#toggle-state-in-the-use-set-arc-script-2248-the-ground-rune-tile-script-2221)): the ground rune tile script 2221 is admitted whole; the host toggles an NPC of the shown map and refuses any other object whole at plan time (#2324).
  ARC-SCRIPT-2319: the focus kinds **every one in the group** (13) and **anyone in the group** (14; set **S61**, S60 plus both kinds) are built by the interpreter for an operand list and a first-object read as the triggerer's direct followers (`IScrGroupQueries.FollowersOf`, cut at 100) and then the triggerer itself, no filter (ledger [GF1–GF8](../research/ledger/scripts.md#the-group-focus-kinds-arc-script-2319-everyone-and-anyone-in-the-group)); the interpreter ran at most S61 until ARC-SCRIPT-2326. The use host answers from the session's follower array; its use, placed, dying, combat-point and talk sets admit the kinds, the heartbeat set does not.
  ARC-SCRIPT-2326: **get armor** (action 32; set **S63**, S62 plus the action) stores the armour part of the first object's current art id (bits 20..23 of a critter art, bits 20..22 of a monster art, 0 for any other art; no armour class) into operand 1 through `IScrCritterFieldQueries.ArmorOf`; and the group kinds are admitted in slot 0 of the list conditions the interpreter tests object by object (`ScrAdmissionSet.ListConditions`: is undead 38, is animal 37 and the others, kind 14 "any", kind 13 "every", the triggerer last: a PC triggerer is never undead), ledger [AR1–AR7](../research/ledger/scripts.md#get-armor-and-the-group-in-list-conditions-arc-script-2326); the interpreter runs at most S63. The use host reads the PC's armour from the worn body armour's use art and an NPC's from its stored current art; since ARC-SCRIPT-2342 a session-dressed NPC's from its worn body armour's use art and a polymorphed critter's (hero or NPC) as 0 (ledger AR8).
  ARC-SCRIPT-2321: the focus kind **any scenery in the vicinity** (16; set **S64**, S63 plus the kind) is the list of kind 15 (one case in the exe builder 0x44B4E0), resolved by the interpreter for an object operand, a first-object read and a loop for through `IScrWorldQueries.SceneryInVicinity`; a condition reads it as "one is enough" (ledger [AS1–AS6](../research/ledger/scripts.md#the-any-scenery-focus-kind-arc-script-2321-the-tile-script-of-the-kna-tha-map-and-the-bust-script-1734)); the interpreter runs at most S64. The use, placed, dying, combat-point and heartbeat sets admit it where they admit kind 15.
- **Identified** counts `IScrItemQueries.IsIdentified` over operand 0's objects (one at most in the set): true when it is identified,
  false for none or an absent object; an object the host does not know stops the run. **Items being rewielded** is
  `IScrItemQueries.ItemsBeingRewielded`.
- **Call-ex** runs the attachment of operand 1's point of operand 0's object from operand 2's line with operand 3 as the triggerer and
  no extra object, as an event of its own (0x441980): no slot, script 0, a missing or trap script and a monster generator run nothing;
  the run shares the dispatch's effects, global overlay and bounds (call depth 16 and its line budget, ARC-SCRIPT-018), and its slot,
  when it changed, is reported in `ScrEffects.SlotWrites` in the order the runs ended; a later call-ex of the same slot reads it. The
  caller applies the slot writes and then the event's own `Writeback`, so the event's slot wins when both changed it, as the original's
  outer run writes its copy last (and only when it changed). Project limits: a use or dialog point (the trap spot and the dialog
  gates are not modelled for a nested run) and a dialog action in the callee refuse the
  dispatch; a trap object (type 17) whose script becomes 0 is destroyed (a destroy request of the run, ARC-SCRIPT-3565) and keeps no slot; a point outside 0..35 or the dialog-override slot ends it (`ScrStop.CallExPoint`, nothing applied); an absent object
  stops the caller's run. One installed call is run from the next line in Steamwoven: the helmet 8224's wield-off 30294 names line 6 of
  30293, one line before the removal loop (ARC-SCRIPT-4041, ledger [IV115](../research/ledger/scripts.md#the-helmet-8224s-unwield-leaves-its-effect-arc-script-4041), switch
  `ScrRuleProfile.HelmetUnwieldKeepsEffect`).
- **Hosts.** Only the session's item events run S14 commands (through `SessionItemScripts.Admission`, the
  [equipment's wield events](../world/equipment-runtime.md#wield-events-arc-script-042)); the viewer's use, tile, sector and dialog
  sets do not hold them. ARC-DEV-366: the item set also admits get stat (33, ledger [GS1](../research/ledger/scripts.md)), which the
  session answers for the hero from the effect list the move's earlier runs left (`IScrStatQueries` on the session's run host); a run that
  reads a stat after an effect change of its own that moves the stat, refuses the move
  (`ItemScriptUnsupported`; a stat the session does not hold fails its line instead since ARC-SCRIPT-4058, ledger [UQ4](../research/ledger/scripts.md#a-question-the-host-cannot-answer-fails-its-line-arc-script-4058)). ARC-SCRIPT-4009
  (ledger [IV83–IV85](../research/ledger/scripts.md#get-stat-and-effects-of-an-item-run-whose-triggerer-is-not-its-wearer-arc-script-4009)): get stat also answers another NPC of the move's map (the recipient of a give or sale, the old holder, an NPC that picks the item up) and 0 for a
  container or junk pile, and add and remove effect on such an NPC change its effect list with the move.

## World objects (ARC-WORLD-081, set S15)

`ScrAdmissionSet.S15` is S14 plus random (37), loop for (18), loop end (19) and create object (52), the focus kinds "current looped
object" (10) and "every scenery in vicinity" (15), and a counter operand with any index (`CounterIndexWraps`): the commands of the plant
generator 30285 that template sectors run (ledger [PG1–PG13](../research/ledger/scripts.md#template-sector-scripts-arc-res-073);
contract [template sector plants](../world/template-sector-plants-runtime.md)). A host whose set holds random, loop for or focus kind 15
implements `IScrWorldQueries` (`SceneryInVicinity`, `Random`); `ScrRunOptions.Validate` refuses one that does not, and the interpreter
ran at most S15 until S16 (below).

- **Random** stores a draw of `IScrWorldQueries.Random` between its two values (either order, both included) into operand 2; admission
  refuses a number literal there.
- **Loop for** fills the run's list once from its object operand, remembers the line after it and makes the first object the current
  looped object; an empty list goes on after the first later line with the "true" condition and a loop end as its true action
  (`ScrAdmission.AfterLoopEnd`, 0x44BC60), and without one past the end. **Loop end** steps to the next object and jumps back, or clears
  the loop after the last (the current looped object stays). A loop for inside a running loop and a loop end without one do nothing.
  Region admission takes a loop end's successors as the next line and the line after every loop for of the script.
- **Focus kind 15** is the host's list of scenery within `ScrWorld.VicinityReach` (10) tiles of the run's attachee on both axes (none
  without one), the first `ScrWorld.VicinityListCap` (100) of it under `ScrRuleProfile.VicinityListCapped` (Original, PG3); as a single
  object it names the list's first. Focus kind 10 names the current looped object (none before the run's first loop).
- **Create object** hands `ScrCreateRequest(prototype, near)` to the host (`ScrEffects.Creations`): the number as named (the host adds 20,
  PG8) and the first object of operand 1; an absent object asks for nothing.
- **Counters** read and write counter (index mod 4) for any index (PG6), the original's five-bit shift.
- **Hosts.** The viewer's use, tile and sector set "S4-area-use-reading-objects-story-world" (`AreaUseScriptHost.Admission`; tile and sector runs add the dialog action, `PlacedAdmission` "S4-area-placed-dialog", since ARC-SCRIPT-046) holds the
  S15 world commands (not S14's item commands); its host answers the vicinity from the shown map and draws from the session, and hands
  each creation to `GameSessionOwner.CreateGroundItem`, which applies the Steamwoven limit (`ScrRuleProfile.CreatedItemsUnbounded`,
  Original: none).

## Object state actions (ARC-WORLD-114, set S16)

`ScrAdmissionSet.S16` is S15 plus toggle state (56) and kill (58); the interpreter ran at most S16 until S17 (below). Both hand one
`ScrObjectStateRequest(change, object)` per object of their object operand to the host, in action order (`ScrEffects.ObjectStates`;
an absent single object asks for nothing): `ToggleOff` flips the object's "off" flag 0x2 through the object flag setters,
so its lights go off and on with it (ledger [PM2](../research/ledger/scripts.md#unchosen-pre-made-heroes-arc-world-114)); `Kill`
is a death with no killer (0x45D900, PM3). The run goes on after either. The installed users that matter now are the Crash Site
pre-made heroes' heartbeat scripts 1781..1792 ([character creation evidence](../research/character-creation-evidence.md#unchosen-pre-made-heroes-arc-world-114)).

- **Hosts.** The viewer's heartbeat set (at the time of this slice S2 with the single-object focus kinds plus 56 and 58;
  since ARC-SCRIPT-3892 [the event set](#the-use-hosts-event-set-arc-script-3892)) runs an NPC's first-heartbeat and heartbeat scripts from the AI host
  ([heartbeat scripts](../world/ai-host.md#heartbeat-scripts-arc-world-114)); its host applies a kill through the world's
  `AreaScriptWorld.Kill` and an NPC's toggle as the map change `obj.off`.
- **Rewritten will-KOS slot** (ARC-SCRIPT-3716, ledger TZ22, TZ23): a slot a run writes at an NPC's will-KOS point (22) is kept as
  map changes like the other kept points, and the will-KOS run reads it. A write at the heartbeat point of an NPC that loads no
  element there makes the element from zeros (scripts 2707 and 2706); a missing element of an NPC at any other point the host keeps is made the same way (#3626); another object type still leaves the run unapplied.

## Critter vicinity and the dialog point in call-ex (ARC-SCRIPT-047, set S17)

`ScrAdmissionSet.S17` is S16 plus the focus kinds everyone in the vicinity (8) and anyone in the vicinity (9); the interpreter runs
at most S17. Both name the list `IScrWorldQueries.CrittersInVicinity(centre)`: the PCs and NPCs whose tile is within
`ScrWorld.VicinityReach` (10) tiles of the attachee's on both axes, the attachee itself and dead critters included, destroyed or
switched-off ones left out, at most 100 (`VicinityListCapped` past that; ledger
[TG4](../research/ledger/scripts.md#script-triggers-arc-script-047)). An action names the whole list (loop for, or one request per
object), an optional single object takes its first object. `Check` refuses kinds 8 and 9 in a condition operand (`FocusKindNotAdmitted`);
the list rule of SG6 (every object, or any) is the interpreter's since S18 for the dead and switched-off conditions, which a set may
pair with the scenery list (15). The lists are in snapshot order (for 8 and 9 the NPC rows, then the PC); the original's order is read in ledger
[VL1–VL6](../research/ledger/scripts.md#vicinity-list-order-arc-script-2960) (ARC-SCRIPT-2960) and is not modelled yet (issues #2975, #2976).

In the run after a reply (`ScrRunOptions.AfterReply`, ARC-SCRIPT-6787) a loop that looks for the next speaker by name (`ScrNextSpeaker`) and does not have them in its list also asks
`IScrWorldQueries.FarSpeakers`: the hero's living followers on the shown map and, around such a follower, everyone in the hero's vicinity. The one with the name joins the list; under the Original rules
(`FarCompanionMissesHisWord`) nobody does ([R6787](../research/ledger/ARC-SCRIPT-6787.md)).

Call-ex (81) now runs the dialog point (9): it goes through the object entry as the original's 0x44B170 does, so the dialog gates of
0x4449B0 apply (TG5): a dead attachee whose script lacks file flag 0x8 or a surrendered one without 0x10 runs nothing (the action
goes on as a call that ran default), a mind-controlled one runs script 2188 in place of its slot's script, whose slot keeps the
held script number. A dialog action in such a callee is allowed: the callee's dialog store is the slot the call-ex writes back (X11),
so `ScrDialogStart` carries the callee, the line, the node and `Point = 9`; a host opens the talk and resumes that slot (TG8, TG10). A
dialog action at any other point carries that point. Call-ex of the use point (1) stays refused (a nested use's trap spot is not
modelled). A callee of the dialog point that reaches call script (7) is refused, as a dialog-point event's set may not hold
call script (the called script would run at the dialog point without the gates). The call-ex's writeback supersedes the callee's
dialog store of the same slot (one `SlotWrites` entry for the pair; an earlier call-ex of the slot keeps its own).

- **Hosts.** The viewer's heartbeat set "S2-area-heartbeat-state-kill-talk" (since ARC-SCRIPT-049 "S2-area-heartbeat-state-kill-talk-world", below and
  [heartbeat scripts](../world/ai-host.md#heartbeat-scripts-arc-world-114)) admits 8 and 9 with loop for, loop end, get object type,
  call-ex and dialog: that runs Virgil's opening heartbeat 1100 ([script trigger audit](../research/script-trigger-audit.md)). No
  other host's set holds the critter kinds.

## Heartbeat world questions (ARC-SCRIPT-049, set S18)

`ScrAdmissionSet.S18` is S17 plus the conditions obj is dead (22) and obj is switched off (27) and the actions distance between (71)
and set faction (134); the interpreter runs at most S18 (ledger [HW1–HW4](../research/ledger/scripts.md#heartbeat-world-questions-arc-script-049)).

- **Obj is dead, obj is switched off.** A host that admits them implements `IScrObjectStateQueries` (`IsDead`, `IsSwitchedOff`;
  the run options refuse a set with them for a host without it). Each tests the objects of operand 0 and holds by the list rule of SG6: at least one holds,
  and all of them or the focus kind is an "any" kind; an empty list (an absent single object) is false. Dead is the original's test
  0x45D8D0 (current hit points 0 or less), switched off the object flag 0x2. A null answer is an object the host does not know: the
  run stops (`MissingObject`). The critter list kinds stay refused in a condition operand; the scenery list (15) is the one list a
  set may test (the viewer's heartbeat set has none).
- **Distance between.** The first objects of operands 0 and 1, their tile distance (the larger of the two axis differences, 0x441AE0 →
  0x4B96F0) into operand 2, cut to 32 bits; a literal store is refused (`WriteToNumber`). The places come from
  `IScrWorldQueries.Location`; an absent object, or one without a place, stops the run (the original reads the null handle's
  location).
- **Set faction.** One `ScrObjectStateRequest` (`SetFaction`, the first object of operand 0, the faction as `Value`); an absent object
  asks nothing. The original (0x45D0C0) writes the faction field 0x124 of an NPC only; the host leaves any other object as it is.
- **Run order.** A toggle state (56) or kill (58) earlier in the same dispatch counts for a later dead or switched-off test of that
  object (the original flips the flag and kills at once): the interpreter keeps the toggles' parity and the killed objects of the
  dispatch over the host's answers.
- **Hosts.** The viewer's heartbeat set (since ARC-SCRIPT-049 "S2-area-heartbeat-state-kill-talk-world",
  [heartbeat scripts](../world/ai-host.md#heartbeat-scripts-arc-world-114)) admits the four with following (18), is named (20), has a
  reputation (33) and call script in (54). A heartbeat's call script in is queued; the call runs later under the talk host's set when it
  fires, and is refused there when that set does not admit the callee or no talk host is open on the map (the census counts the
  heartbeat, not its callee).

## Talk set (ARC-SCRIPT-050, set S19)

`ScrAdmissionSet.S19` is S18 (ARC-SCRIPT-049) plus float line (23) and get area (84); the interpreter runs at most S19. Slice 2 of the
[script trigger audit](../research/script-trigger-audit.md#6-fix-slices-prioritised); both actions read in the executable (ledger
[FL1–FL5, GA1–GA3, ML1](../research/ledger/scripts.md#talk-commands-arc-script-050)).

- **Float line** (operands: the DLG line, the objects). Its dialog PC is the first PC in the game-window rectangle around the run's
  **triggerer** (`IScrWorldQueries.CrittersInVicinity(triggerer)`, the first object the host's `IsPc` accepts); without a PC there nothing
  happens and no operand is read; without a triggerer nothing happens either (a project choice: the original's list read of a null
  handle was not traced). Otherwise each object of the object operand, in list order, gets one `ScrFloatLine`
  (the running script's number as for print line, the line, the object as the speaker, the PC) in `ScrEffects.Floats`. No attachee is
  needed. The host builds the text as print line does (`ScrPrintedLine.Read`, with the alternate text for a PC that is not male); the
  original runs the line's action field between the PC and the speaker and hands the text to the dialog interface's speech display
  (FL4, FL5).
- **Get area** (operands: the object, the store). `IScrAreaQueries.AreaOf(object)` stores the area of the **current map** from its
  map-list row (`MapListEntry.Area`, the row's optional `Area:` value read in the original's order after `Type:` and `WorldMap:`, ML1;
  `MapList.AreaOfRuntime`, an internal test seam, is 0x40FFE0), whatever the object's map; on the start map with area 0 the original takes the area at the
  object's location (GA3, GA4: the nearest area whose location's sector has the same non-zero town map as the object's sector,
  `WorldTravelGeometry.AreaAt`; ARC-DEV-178). The host answers null when it cannot place the object (the world-map data is still loading, or the
  object's sector is not among the sectors the viewer loaded) and then the get area line fails alone (ARC-SCRIPT-4058): the run goes on and the other lines' effects apply.
  An absent object stops the run (`MissingObject`) as at every single-object read; a literal store is refused (`WriteToNumber`).
- **Float line action string (ARC-SCRIPT-2965, [ledger FL4, FL6, FL7](../research/ledger/scripts.md#talk-commands-arc-script-050)).** The original runs the DLG
  record's action string for each floated object between the PC and that object, with no dialog open, before it builds the text. The dialog
  host plans each such line before anything of the run applies (`DialogConversation.PrepareNpcLine`: the conversation grammar, no port call) and
  runs the strings (`RunNpcLine`) after all the run's other effects and before its own slot write (their order among the run's actions is not kept, so a later action of the script cannot see a string's write and the string's `gf`, `gv`, `ss` writes win over the run's own): `lf`, `lc`, `gf`, `ru`, `qr`, `gv`/`pv`/`pf` and `ss`. An `lf` or
  `lc` only writes for a floated object that has a dialog-point (9) script (the original does nothing without one), straight into the object's
  dialog attachment; when the running script is that object's own dialog script and changed its working copy, the run's end store (the slot
  write) overwrites the bit, as the original's store of a changed copy does. Any other operation (reaction, quest, known area, items, gold,
  combat, join, expert teacher, companion, kill, windows), generated text (`g:`, `m:`, `r:`, a whole `i:`), a floated object that is no dialog
  speaker of the host, and every float line of the use host, leave the run unapplied whole (issue #3208). Installed: of the 612 float-line clauses (277
  scripts, 59 with a non-literal line) 24 of the 517 literal (script, line) pairs have a real action string (`lf`, `re`, `gf`/`gv`, `ru`, `qu`), 106 hold spaces only
  and 387 are empty; the attached ones with a real string are 1071 (lines 304, 363), 1116 (845), 1952 (1) and 2017 (1), all on the dialog point.
- **Print line and the action field.** A DLG action field that holds only separators (space, tab, `,`, `;`, `:`, `(`, `)`) has no
  operation, as the conversation grammar reads it, so `ScrPrintedLine.Read` shows such a line (of the floated lines whose field is not empty, 24 of the 29 on the 79 maps' attached scripts and 106 of the 130 installed hold one or two spaces). This is the grammar's admission policy, not a reading of the original's scanner. A real operation is
  still `Unsupported`.
- **Hosts.** The AREA viewer's dialog host (`AreaScriptHost`) runs the talk set "S3-area-talk-queries" (with a session hero
  "S3-area-talk-queries-skill"): its earlier set plus the guard conditions of S4 (PC quest state, holds an item named, is named, wields an
  item named, has a reputation), obj is dead and obj is switched off of S18, random (37), float line and get area, while its `QueryHost` gives the shown map's use host
  (`AreaUseScriptHost`) of the talk's map with the PC on it, built for the shown snapshot only, which answers them as for a use or heartbeat run (map mode wires it; a carried companion talks through the same host with the same set, ARC-SCRIPT-3530, [record resolver](../world/record-resolver.md#scripts-of-a-carried-companion-arc-script-3530)). `AreaScriptWorld.MapArea` gives the use host the shown map's map-list area and whether it is the start map.
  The dialog host applies a run's float lines first: a missing or unreadable DLG floats nothing (the original's load fails), a line
  with generated text leaves the whole run unapplied; the shown texts go to the viewer (`TakeFloats`), which floats
  them over the speaker in the floater field. A line with an action string runs it (ARC-SCRIPT-2965, below). Over the installed interiors the opt-in walk of `AreaMapConversationOriginalTests` pins its counts in
  [`AreaMapConversationOriginalTests.pins.txt`](../../tests/Arcanum.World.Tests/AreaMapConversationOriginalTests.pins.txt),
  which the test writes (ARC-DEV-3209; the runs it leaves unapplied come from its world having no critter, vitals, reaction or
  attack port, which map mode wires). The census admits 115 of the 180 dialog rows from line 0 (52 before).

## Tile-script actors (ARC-SCRIPT-052, set S20)

`ScrAdmissionSet.S20` is S19 (ARC-SCRIPT-050) plus destroy (68) and stop attacking (109); the interpreter ran at most S20 until ARC-DEV-100 (S21, below). Slice 8 of
the [script trigger audit](../research/script-trigger-audit.md#6-fix-slices-prioritised), its first group: call-ex (81), destroy and stop
attacking are the actions most refused tile scripts reach (ledger [TD1–TD3](../research/ledger/scripts.md#tile-script-actors-arc-script-052)).

- **Destroy, stop attacking.** One `ScrObjectStateRequest` (`Destroy`, `StopAttacking`) for the first object of operand 0, and the run
  goes on; an absent object asks nothing (a project choice: the original passes the null handle on without a test). The original's
  destroy (0x43CCA0, TD2) leaves an object already destroyed as it is, runs the object's destroy point (2) first and keeps it on a skip
  default, then takes it out of the world (object flag 0x1); stop attacking is 0x4AA4A0 (TD3), the session's `StopAttacking`.
- **Hosts.** The viewer's tile and sector set (`AreaUseScriptHost.PlacedAdmission`, "S4-area-placed-dialog-actor") adds call-ex, destroy
  and stop attacking to the dialog action. A tile that an NPC steps on runs his own dialog point through call-ex as a heartbeat does
  (ARC-SCRIPT-047): Virgil on the altar tiles (1328) runs his dialog script 1324 from line 14, which asks for node 250, and the viewer
  opens that talk. Its reply `l:` (record 251) ends the talk and opens the world map; the other two close it (ledger [VA1–VA5](../research/ledger/scripts.md#virgils-altar-talk-and-the-world-map-reply-l-arc-script-1358), ARC-SCRIPT-1358). Destroy acts on an NPC of the shown map: it is kept as the map change `obj.destroyed` (1), and the view no longer draws
  or reaches the NPC (`AreaObjectTargets.Gone`, the object lists, the AI host); one destroyed already, in its map data or by a script,
  changes nothing. A follower or waiting companion of the PC leaves the party with its destroy (ARC-SCRIPT-4119, [CC1–CC6](../research/ledger/scripts.md#destroy-of-the-heros-companion-arc-script-4119)). The PC and an NPC whose destroy point holds a script (the
  destroy event is audit slice 4) leave the run unapplied. Stop attacking acts on the PC (each of its followers) or an NPC of the shown
  map: the session's `StopAttacking` with the AI host's facts (`AreaScriptWorld.PeaceFacts`), the animation interrupt among them, made
  between the peace and the combat-mode exit, as an order's stop does; an NPC it reaches that fights the hero's side without
  reaction facts, or is in combat mode without combat-mode facts, leaves the run unapplied before anything applies (the session would
  refuse it). A destroy is not seen by later lines of the same run (a dead, switched-off or vicinity test still finds the NPC), and a run
  that asks for a talk with an NPC destroyed before or by it is left unapplied.
- **Installed original.** Of the 3,012 tile scripts of the 79 maps map mode opens, 829 run and 2,053 are refused (684 and 2,198 before); since ARC-DEV-100 (S21, below) 856 run and 2,026 are refused, and since ARC-DEV-157 (S22) 1,186 run and 1,696 are refused (ARC-DEV-166, 2026-11-07),
  each in a new game's state; the first refusals left are listed in the audit's slice 8.

## Script stores (ARC-DEV-100, set S21)

`ScrAdmissionSet.S21` is S20 plus the value kinds global variable (1), PC variable (5) and PC flag (6) (`ScrAdmissionSet.StoreValueKinds`); the
interpreter ran at most S21 until ARC-DEV-157 (S22, below). MIG8 slice 4 of GR29 (SA13, SA14): the session holds the stores since ARC-DEV-098, and this slice lets a run read and
write them (ledger [GV1–GV4](../research/ledger/scripts.md#script-stores-arc-dev-100)). A set that names a store kind needs a host that implements
`IScrStoreQueries` (checked before any event runs, like the other query ports).

- **Global variable (kind 1).** A 32-bit word, index 0..1999 (admission refuses an index outside it; the index is always the operand's literal,
  so the run's own `IndexOutOfRange` stop is only a guard), zero at a new game. A write keeps the whole value, unmasked (GV1). The host answers `GlobalVariable(index)`.
- **PC variable and flag (kinds 5, 6).** The operand packs a focus kind in its high 16 bits and the index in its low 16 (0..65535, GV3, GV4). The
  object is the first of that kind (an object variable always 0, the vicinity kinds the first object of their list); admission refuses a high
  half that is no focus kind (`UnknownFocusKind`, negative included) or one the set does not admit (`FocusKindNotAdmitted`). An object that is
  not a PC (`IScrHost.IsPc`) reads 0 and ignores a write; an absent object stops the run (`MissingObject`, the project's rule for OV3). The host
  answers `PcVariable(index)` and `PcFlag(index)` for its one PC; the session answers 0 and false without a hero. A flag write spills into its
  32-flag word under the Original setting exactly as a global flag's does (`GlobalFlagWriteSpills`, X10, GV4) and writes the value's low bit
  into the flag alone in Steamwoven.
- **Run and writeback.** The stores are one overlay of the dispatch (a called script shares its caller's, as for the flags): a read finds the
  run's own write first. `ScrEffects.GlobalVariables`, `PcVariables` and `PcFlags` carry each value the dispatch changed (a value equal to the
  store's is no change), ascending by index; `IsEmpty` counts them.
- **Application.** `GameSessionOwner.ApplyScriptStores(effects)` applies them in that order as versioned writes; a session without a hero ignores
  the PC's (SA14), and any other refusal stops the later ones and the host reports the run unapplied. The viewer's dialog host
  (`AreaScriptHost.Admission` and the sets built on it) and use host (`AreaUseScriptHost.Admission`, `PlacedAdmission`, `EventAdmission`)
  admit the three kinds, answer them from the session and apply them with the other effects; with them Dernholm castle's opening heartbeat
  1015, the one installed heartbeat whose first refusal was a global variable operand, is admitted.
- **Item events (ARC-DEV-152).** `SessionItemScripts.Admission` admits the three kinds too: the session's run host answers them, a
  later run of the same move reads the earlier runs' writes first (as the move's global flags), and the commit writes them into the
  stores with the move's one revision (a declined move keeps them, as its flags); a session without a hero drops the PC's (SA14).
- **DLG (ARC-DEV-152).** The dialog's own GV, PV and PF operations are the conversation grammar's, not the interpreter's (ledger
  [DG1–DG4](../research/ledger/scripts.md#dialog-script-stores-arc-dev-152), [conversation runtime](dialog-conversation-runtime.md)).
- **Per PC (ARC-DEV-265).** A PC's flags and variables are fields 272 and 273 of that PC object (SA14), so the interpreter keys a PC cell
  by its PC: `IScrStoreQueries.PcVariable(pc, index)` and `PcFlag(pc, index)` are asked only for an object the host's `IsPc` calls a PC,
  the run's overlay keeps each PC's cells apart, and `ScrEffects.PcVariables` and `PcFlags` carry the PC with each write
  (`ScrPcVariableWrite`, `ScrPcFlagWrite`, ordered by the PC and then the index, `ScrPcOrder`). The session holds the arrays of the hero
  alone (`SessionScriptLimits.IsHero`: the script object `pc` on any map); another PC, which only a network game has (FR-NET), reads 0 in
  the session's and the viewer's hosts and `ApplyScriptStores` and the item events drop its writes. The DLG operations act on the
  conversation's PC (DG1, DG3: the dialog state's first handle), the hero, and are unchanged. No schema change.

## Script stats (ARC-DEV-157, set S22)

`ScrAdmissionSet.S22` is S21 plus get stat (33); the interpreter runs at most S22. Bug B23 (tile script 30286 refused at action 33) and the largest
first refusal of the tile scripts in the [audit](../research/script-trigger-audit.md#6-fix-slices-prioritised) (608 rows). Ledger
[GS1–GS4](../research/ledger/scripts.md#script-stats-arc-dev-157). A set that holds the action needs a host that implements `IScrStatQueries`
(checked before any event runs, like the other query ports).

- **The command.** Operand 0 is the stat number (a value), operand 1 the object, operand 2 the store (admission refuses a literal number there,
  `WriteToNumber`). The stored value is the host's `EffectiveStat(obj, stat)`, the original's stat getter (GS1). Intelligence (4) above 4 stores 1
  when the host's `IsDumbByBackground(obj)` says the object's background is dumb (55, 74, 75; GS2); the interpreter asks it only then.
- **Not modelled.** A host that cannot answer (`EffectiveStat` null) fails the line alone (ARC-SCRIPT-4058), as
  get area on the start map does (GA3); a null handle has no stats and stores 0 (ledger [R6335-2](../research/ledger/ARC-SCRIPT-6335.md)), any other absent object stops the run (`MissingObject`, GS4).
- **The viewer.** `AreaUseScriptHost.Admission` (the use set, and the tile and sector set built on it) holds get stat and answers it for the PC
  only, from `GameSessionOwner.QueryHeroScriptStat` (strength to charisma 0..7, aptitude 16, level 17, alignment 19; GS3) and
  `QueryHeroDumbBackground`; an NPC, another stat and a session without a hero are not modelled and fail the line. The dialog host and the heartbeat set do not hold the action.
- **The vicinity loop (bug B20).** `AreaUseScriptHost.PlacedAdmission` (tile and sector scripts) also admits the focus kinds everyone (8) and
  anyone (9) in the vicinity of S17 in actions. The list is around the run's attachee and a tile or sector run has none, so it is empty (PG3) and a
  loop over it jumps past its loop end, as the original's; the use set keeps its S4/S15 kinds. A tile or sector script that uses kind 8 or 9 outside a loop, or inside a PC variable or flag operand, now reads no object (`MissingObject`) instead of being refused at admission, so the tile's unconditional teleport fallback no longer fires for such a script (PG3, GV3). With get stat and these kinds 45 installed scripts
  more are admitted whole from line 0 (1,244 of 2,399, were 1,199) as the tile and sector set.
- **Not done.** Script 2768 (Brego's ghost) is still refused: its loop body casts a spell on the looped object (action 61, cast spell on,
  0x448AB7, MT21 of the magic plan), which needs a host spell cast; it is the first refusal of 16 installed scripts under this set. Stats other than GS3's, an NPC's stats, and the
  dialog host's and heartbeat sets' use of get stat.



## Script reactions (ARC-DEV-178, set S23)

`ScrAdmissionSet.S23` is S22 plus get reaction (29); the interpreter ran at most S23 until S24 (below). Bug B19 (the town NPC talk of script 1817 stopped at
action 29). Ledger [GR1, GR2, GA4](../research/ledger/scripts.md#script-reactions-and-start-map-areas-arc-dev-178). A set that holds the action
needs a host that implements `IScrReactionQueries` (checked before any event runs).

- **The command.** Operand 0 and operand 1 are objects (their first), operand 2 the store (admission refuses a literal number there,
  `WriteToNumber`). The stored value is the host's `ReactionOf(npc, pc)`, the original's standard effective reaction of operand 0 toward operand 1
  (0x4C0CC0, R1: 0 while the PC is on the NPC's enemy list, 50 for a first object that is no NPC or a second that is no PC).
- **Not modelled.** A host that cannot answer (`ReactionOf` null) fails the line alone (ARC-SCRIPT-4058); an absent
  object stops the run (`MissingObject`).
- **The viewer.** Only the AREA dialog host (`AreaScriptHost.TalkAdmission` and `SkillTalkAdmission`) holds the action: it answers for one of its
  speakers toward the PC from the session's reaction query, the one the dialog's `re` condition reads, so a script and a reply see the same value.
  ARC-SCRIPT-2505: any other NPC of the shown map toward the PC (Kerghan's script 1105 line 57 loop) is the use host's `ReactionOf`, the AI host's standard reaction through
  `AreaScriptWorld.StandardReaction`, and a first object that is no NPC (the PC among them) gives 50. Any other pair is not modelled (the use, tile, sector and heartbeat sets do not hold the action).
- **Tests.** `ScrReactionTests` (the interpreter, a fake host), `AreaTalkQueryTests` (the viewer's host), `WorldTravelTests` (`NearestArea`,
  `AreaAt`), `AreaWorldMapTests` (the town maps of the shown sectors and of the area table).


## Town-map unfog (ARC-DEV-205, set S24)

`ScrAdmissionSet.S24` is S23 plus unfog town map (113); the interpreter runs at most S28 (ARC-DEV-236, S14e: S27 plus become prone 93, [GT187](../architecture/goal-table.md#the-s14d-read-of-the-executable)); S27 (ARC-DEV-234, S14c: S26 plus try to steal 100 coins 115, [GT164](../architecture/goal-table.md#the-s14-read-of-the-executable)); S26 (ARC-DEV-233, S14b: S25 plus perform animation 62 and heal fatigue 76, [GT155–GT182](../architecture/goal-table.md#the-s14b-read-of-the-executable); ARC-DEV-231, MIG13 S14a: S24 plus walk to 69 and run to 74, requests the AI host starts as goal 7 or 55, [GT154–GT167](../architecture/goal-table.md#the-s14-read-of-the-executable); the viewer's tile, sector and heartbeat sets). Bug B22 (the wreck's sector script 3036 was refused at
every entry of its sector). Ledger [UF1–UF4](../research/ledger/scripts.md#town-map-unfog-arc-dev-205).

- **The command.** Operand 0 is a number, the town map. A positive one is handed to the caller in `ScrEffects.TownMaps`, in action order, with no
  object (the original's town map is game-wide); 0 asks for nothing (0x4BEAB0 returns at once), nor does a negative number (no town map has
  one). The run goes on with the next line.
- **The session.** `GameSessionOwner.RevealTownMap` keeps the town map in the story section's `revealedTownMaps` (schema 71, upgrade step 70 → 71
  adds the empty list): 1..`SessionStoryLimits.LastTownMap` (4095), a revealed one NoChange, a number outside refused (`InvalidTownMap`).
  `IsTownMapRevealed` and `QueryRevealedTownMaps` (test seam) read it. The original keeps a bit per cell in a `.tmf` file of the save folder (PS25, UF3) and
  checks the number against `rules\townmap.mes` and the town map's `.tmi` file (UF2); the session keeps only the whole-map reveal and reads
  neither file.
- **The viewer.** The use set (`AreaUseScriptHost.Admission`) and through it the tile and sector set (`PlacedAdmission`) hold the action; the
  story step (`AreaScriptStory`) applies the town maps after the PC's story requests and skips a number above the session's range (the original
  skips a town map it holds no info for, UF2), so the run's other effects apply. The dialog and heartbeat sets do not hold it: the
  [census](../research/scr-census.md) counts it in two scripts (13 live lines), one a use script ([audit](../research/script-trigger-audit.md),
  first refusals of the use point) and one the sector script 3036 (bug B22).
- **Tests.** `ScrTownMapTests` (the interpreter), `TownMapStateTests` (the session, the snapshot and the upgrade step),
  `AreaUseScriptHostTests` (a sector script's reveal in the viewer).

## Story and time commands (ARC-SCRIPT-1165, set S34)

`ScrAdmissionSet.S34` is S33 plus six conditions and thirteen actions (`StoryConditions`, `StoryActions`); the interpreter runs at most S34
(`ScrRunOptions.Validate`). Ledger [SQ1–SQ14](../research/ledger/scripts.md#story-and-time-commands-arc-script-1165-e5-c); plan slice E5-c.

- **Conditions.** Daytime (1: the hour is 6 to 17), global quest state (7: the quest's game-wide state equals the value), obj has blessing (8) and obj has curse (9)
  (the PC's lists, the list rule of SG6), rumor known (40: the first object is a PC that learned the rumor) and rumor quelled (41: game-wide).
- **Clock actions** (96 day since startup, 97 current hour, 98 current minute, 105 hours since startup) store a number into operand 0 from
  `IScrStoryQueries.Time` (`ScrGameTime`); a host with no clock fails that line; a literal store is refused at admission.
- **Story actions** hand one `ScrStateRequest` each to the caller, in action order with the older story requests: set quest global state (17: only 4 or 6 are stored and a
  final state stays; the request is asked only when it changes the state as the run sees it), add and remove blessing and curse (25 to 28, per object of operand 1),
  quell rumor (51, the first object of operand 1), give quest XP (63, the first object of operand 0 and a quest experience level), grant one fate point (117) and set PC quest
  unbotched (119, per object of operand 0).
- **The run's own changes** to the game-wide quest states, the quelled and learned rumors and the PC's blessings and curses are read back by its later conditions (the
  original changes the game at once); a PC's quest state set with action 16 is not.
- **The host.** `IScrStoryQueries` (the clock, `GlobalQuestState`, `RumorKnown`, `RumorQuelled`, `HasBlessing`): `AreaUseScriptHost` and `AreaScriptHost` implement it over
  the session (`AreaScriptStoryQueries`) and hold the commands in all their sets (use, placed, heartbeat, dying, dialog and talk); `AreaScriptStory.Apply` gives the requests to the
  session (`SetGlobalQuestState`, `QuellRumor`, `AwardQuestExperience`, `GrantHeroFatePoint`, `UnbotchQuest`, `AddHeroBlessing`, `RemoveHeroBlessing`), for the PC only
  (a session without a hero or experience tables gives nothing for the PC-only ones and the run goes on); a blessing or curse needs the host's `BlessingEffects` rule, which the
  viewer sets from the module's tables (`BlessingEffectOf`), and without it the action is refused.
- **Limits.** The item-event host (wield on and off, hit) does not run these commands, so a blessing item's script stays refused there; the "received" message and the logbook
  mark of a blessing or curse and the sound of an unbotched quest are not shown; a quest or rumor number outside the session's ranges is refused (the original stores it unchecked)
  and stops the later requests, and reads as 0 or false in a condition.
- **Tests.** `ScrStoryTimeTests` (the interpreter), `StoryStateTests` (the session's two new writes and the snapshot rule), `AreaUseScriptHostTests` (the viewer host over a real
  session), `AreaStoryScriptAdmissionTests` (the sets and, with `DAT_ROOT`, the 96 installed scripts: S34 admits 52 whole).

## NPC state commands (ARC-SCRIPT-1163, set S36)

`ScrAdmissionSet.S36` is S35 plus nine actions (`NpcStateActions`); the interpreter runs at most S36. Ledger [NS1–NS8](../research/ledger/scripts.md#npc-state-commands-arc-script-1163-e5-a); plan slice E5-a.

- **Disband (22)**, **set and adjust reaction (30, 31)**, the **standpoints (45, 46; extended 140, 141 with a map)** and **change art number (59)** hand one `ScrObjectStateRequest` each to the caller in action order
  (`Disband`, `SetReaction`, `AdjustReaction`, `SetDayStandpoint`, `SetNightStandpoint`, `ChangeArtNumber`; the extended standpoints carry the catalogue map in `Map`; the standpoint's second word already has the original's
  sign extension OR-ed in). A disband also removes the leader as the run sees it, so its later following tests read false.
- **Change script (99)** changes the slot of an attachment point of any object: the run's own attachee and point set the run's own result (as change this script), any other slot keeps its flags and counters, takes the number and is
  kept in `ScrEffects.SlotWrites` and in the run's slot overlay (a later call-ex reads it). A point beyond 35 ends the dispatch (`CallExPoint`).
- **The host.** `AreaUseScriptHost` holds all nine since ARC-SCRIPT-1735 (eight until then) in its use, placed, heartbeat and dying sets (`NpcStateHostActions`): disband is the session's forced leave, the reactions go to `AreaScriptWorld.ScriptReaction`
  (the viewer wires `AreaAiHost.ScriptReaction`), the standpoints are the session's saved object fields (`SessionNpcStandpoint`) that the AI host's route facts prefer to the row's, the extended map is written by
  `GameSessionOwner.SetTeleportMap`. Change art number (ARC-SCRIPT-1735, ledger [AN1–AN9](../research/ledger/scripts.md#change-art-number-arc-script-1735-e5-a-tail)) writes the object's art id with frame 0 as the session's saved object field `obj.art` (`SessionObjectArt`, `GameSessionOwner.SetObjectArt`, `QueryObjectArt`, `QueryObjectArts`; no schema step) and only when an ART file of the module names the id (`AreaScriptWorld.ArtExists`); the viewer draws a scenery with the new art in place of its T0 body. A scenery of a loaded map and (ARC-SCRIPT-1779, ledger [AN10–AN12](../research/ledger/scripts.md#change-art-number-arc-script-1735-e5-a-tail), and ARC-SCRIPT-1826, [AD1](../research/ledger/scripts.md#change-art-number-arc-script-1735-e5-a-tail)) an item take a new art: an item with a loaded row, an item of another map's data carried here (its row read from the origin map the session names) and a made or script-created item (its prototype's art is the baseline; `made:n` keeps the `obj.art` record as a mobile object) (an item's number within its type's range, `ObjectArtNumber.ItemRange`; its ground and flight art only, the inventory art is another field and stays); the PC, a critter class, a destroyed object and an id with no file change nothing; a door or window and a container of the shown map take a new art too (ARC-SCRIPT-1778, ledger [AD1–AD5](../research/ledger/scripts.md#change-art-number-arc-script-1735-e5-a-tail): their open state is the frame of the art id, so the action also writes the session's frame 0 and the object is closed after it with its lock fields kept; the portal's frames and open frame are the new art's, `AreaPortals.Retarget`); a trap, unique NPC, a door or container that is not on the shown map, a starting-kit item, an item the session knows no origin or prototype of or an object with no loaded row refuses the run (`ArtPlan`); no installed run reaches a unique NPC (ARC-SCRIPT-1780, ledger AN16–AN17), so its body is not modelled.
- **Tests.** `ScrNpcStateTests` (the interpreter), `AreaNpcStateScriptTests` (the host over a real session), `AreaAiRouteTests` and `AreaAiHostScriptWalkTests` (the AI host's side), `TeleportMapStateTests` (the session's fields and
  their snapshot), `AreaNpcStateScriptAdmissionTests` (the sets and, with `DAT_ROOT`, the 270 installed scripts: S36 admits 208 whole).

## World-object commands (ARC-SCRIPT-1164, set S37)

`ScrAdmissionSet.S37` is S36 plus three conditions (`WorldObjectConditions`: obj is open 36, sector is blocked 45, monster generator disabled 46) and ten actions (`WorldObjectActions`: transfer item 41, set lock state 53, create item 66,
toggle open or closed 88, set written start 94, toggle sector blocked 106, toggle monster generator 110, touch art 123, destroy item named 126, toggle item inventory display 127); the interpreter runs at most S37. Ledger
[WO1–WO18](../research/ledger/scripts.md#world-object-commands-arc-script-1164-e5-b); plan slice E5-b, its tail ARC-SCRIPT-1279.

- **Object actions** hand one `ScrObjectStateRequest` each to the caller in action order (`CreateItem`, `TransferItem`, `SetLockState`, `ToggleOpenClosed`, `SetWrittenStart`, `DestroyItemNamed`, `ToggleItemInventoryDisplay`).
- **Sector and generator toggles** (106, 110) hand a `ScrWorldRequest` (`ScrWorldChange.SectorBlocked` or `GeneratorBlocked`) that carries the state the toggle ends in; **touch art (123)** reads its operand and hands nothing.
- **The run reads its own toggles back.** Conditions 36, 45 and 46 read the run's overlay first (the open state a toggle left, the sector list, the generator bits) and then the host through `IScrWorldObjectQueries`
  (`IsOpen`, `CanOpen`, `SectorBlocked`, `GeneratorBlocked`); a host without the interface refuses a run that holds them (`ScrRunOptions.Validate`).
- **The host.** `AreaUseScriptHost` holds the three conditions and all ten actions in its use, placed, heartbeat and dying sets (`WorldObjectHostActions`; ARC-SCRIPT-1164 held six of them, ARC-SCRIPT-1279 the other four). Lock state and the open toggle act on a portal or container of the shown map
  (`AreaScriptWorld.Openable` gives the lock identity, the T0 baseline and the ART facts): the lock bit through `SetOpenableLocked` (1 locks, 0 unlocks with the Lock event, any other value a plain flag clear), the toggle through the
  session's art frame. Create item goes through `CreateItemForHero` or `AddItemToNpc` with the viewer's insert check. The blocked sector list is the session's sector-scope map changes `map.blocked` (`SessionSectorBlock`,
  `GameSessionOwner.QuerySectorBlocked`, `SetSectorBlocked`; no schema step) and `AreaWorldMap.Passes` leaves a blocked sector out of the route; the generator toggle is `ToggleGeneratorBlock`.
- **The four item actions (ARC-SCRIPT-1279, ledger WO14–WO18).** Destroy item named (126) and transfer item (41) find the first item of the holder's list with the name (`GameSessionOwner.QueryNamedItem`, the finder 0x462480: the hero's kit, taken
  and made items, or an NPC's or container's list; any other object holds nothing) and destroy it through the one destroy path (`DestroyNamedItem`) or move it to the other holder (`TransferNamedItem`: NPC to hero is `TakeItemFromNpc`, container to hero
  `LootItem`, hero to NPC or container the gift of `GiveItemToNpc`). Set written start (94) and toggle item inventory display (127) write the session's item fields (`SetItemWrittenStart`, `ToggleItemDisplay`, `QueryItemFieldWrites`; saved in the
  inventory section as `itemFields`, schema 94) on the item row the operand names, and the reading window's facts take a written start over the prototype's (`AreaInventoryHost.WrittenFacts`). The host asks the session before anything applies
  (`QueryNamedItemDestroy`, `QueryNamedItemTransfer`) and leaves a run it cannot apply unapplied (the plan checks what the moves would refuse: scripts of the item and of the new holder, worn item spells, running spells, gold and keys, a container off the actor's map; a run naming one holder and item name twice is refused whole); the session's own budgets still decline a move as the original's room test does; limits in WO17.
- **Tests.** `ScrWorldObjectTests` (the interpreter), `AreaWorldObjectScriptTests` (the host over a real session), `SectorBlockedStateTests` (the session's list), `AreaWorldMapTests` (the route), `AreaWorldObjectScriptAdmissionTests`
  (the sets and, with `DAT_ROOT`, the 117 installed scripts: S37 admits 84 whole, the hosts' sets 39, 69, 35 and 77), `ScriptItemStateTests` (the session's finder, destroy, move and item fields with their snapshot).

## Get location and the Molochean agent's heartbeat (ARC-SCRIPT-1359, set S38)

`ScrAdmissionSet.S38` is S37 plus get location (95), which writes the first object's tile x and y into number operands 1 and 2 (32 bits each) through `IScrWorldQueries.Location`; an absent object or one without a place stops the run as distance
between (71) does, and a literal in operand 1 or 2 is refused. The interpreter runs at most S42 (S38 plus loop break and stop spell, see below). Ledger [GL1–GL2](../research/ledger/scripts.md#get-location-and-the-crash-site-molochean-agent-arc-script-1359). The
event set (`AreaUseScriptHost.EventAdmission`) holds it: with global flag 2323 set, the Crash Site agent's heartbeat 1717 sets the day and night standpoints, reads where it stands and runs to its tile (run to 74 is in the set since
ARC-DEV-231) through the AI host's goal start, so it is admitted whole. Tests: `ScrHeartbeatWorldTests` (the action and the set), `AreaHeartbeatScriptTests` (a 1717-shaped script over the host and, with `DAT_ROOT`, the installed agent).
Not built: the use, tile, sector and talk sets (tile script 2080 also uses 95).

## Loop break (ARC-SCRIPT-1166, set S40)

`ScrAdmissionSet.S40` is S38 plus loop break (20), which ends the run's running loop at once: it clears the list, leaves the current looped object as it is and jumps to the line after the loop end that the empty-list search finds (`ScrAdmission.AfterLoopEnd`, the original's 0x44BC60: from the line after the loop for, the first line whose condition is "true" and whose true action is loop end, so the line after it; without one, the line after the end, which ends the run). Without a running loop it does nothing and the run goes on with the next line (the original logs an error). A new loop for can start after a break. The region admission treats a break like a loop end: its successors are the next line and the line after the loop end of any loop for of the script. Ledger [PG15](../research/ledger/scripts.md). The use, placed (tile and sector), heartbeat and dying host sets hold it beside loop for and loop end; the dialog host runs no loops. Of the 22 installed scripts that carry a loop break, S40 admits 12 whole, the placed and dying sets 7 each, the heartbeat set 1 and the use set none (the others hold commands of other slices; `AreaLoopBreakScriptAdmissionTests`, with `DAT_ROOT`). Tests: `ScrWorldTests` (the interpreter and the region), `AreaUseScriptHostTests` (a sector script's loop over the vicinity ends at the first marker). Call script at (55) stays refused: it occurs once, on a line no run reaches.

## Stop spell on object (ARC-SCRIPT-1294, set S42)

`ScrAdmissionSet.S42` is S40 plus stop spell on object (130, the original's 0x4593F0 called from the action dispatcher at 0x44A895). Operand 0 is read as a value (the spell number) and operand 1 as the first object of its list; with an object the interpreter hands one `ScrObjectStateRequest` (`ScrObjectStateChange.StopSpell`, the object and the spell) to the caller in action order, without one nothing happens (the original tests the handle), and the run goes on with the next line either way: the answer of 0x4593F0 is dropped. Ledger [RM5–RM6](../research/ledger/spell-runs.md). The placed (tile and sector), heartbeat and dying host sets hold it beside the cast actions; the use click's set and the dialog host's sets do not (they hold no cast actions either). The host applies it for the PC (the run rules' `pc`) and for an object of the shown map through `AreaScriptWorld.ScriptStopSpell`, which the viewer wires to `AreaAiHost.ScriptStopSpell`; that calls the cast host's `SessionSpellCaster.StopSpellOnObject` (the first active run of the spell in slot order that holds the object as target, in its run list or in its summoned list, is interrupted through the run rules, [cast host](../world/spell-cast-host.md#remaining-components-the-spell-stop-and-the-focus-wipe-arc-magic-1146)); a run with the action and no viewer answer is left unapplied (`stop spell needs the AI host`). `AreaUseScriptHost.LastStopSpell` shows the last answer (test and smoke seam). Limits: an object of another map is left alone (the cast host holds the shown map's runs); the object's script name is the cast host's id for the PC, NPCs, session entities and sector objects (`sector:S:N`), and the host translates it for a mobile row with no session entity (scenery, a mobile portal or trap: `oid:` and the digest in the script host, `row:Mobile:N` in the cast host) through `SessionSpellCaster.CastIdOf` and `AreaSpellCastMap.CastIdOfScriptEntity` (ARC-SCRIPT-1576); the script host names no spell-created scenery (a created critter has one id in both hosts), so none is a target here; the interrupt's own effects are the run rules'. Four installed scripts carry the action (1054, 2789, 2792, 3022; the census of live roots reaches one of them): S42 admits 3 whole, the placed and dying sets 1 each and the heartbeat and use sets none (the others hold commands of other slices). Tests: `ScrStopSpellTests` (the interpreter and the sets), `AreaHeartbeatScriptTests` (the host over the viewer's answer), `AreaStopSpellScriptAdmissionTests` (the sets and, with `DAT_ROOT`, the installed script).

## Vitals commands and the food use script (ARC-SCRIPT-1481, set S43)

`ScrAdmissionSet.S43` is S42 plus get hit points (107), get fatigue points (108) and heal poison (128). The two reads store an object's current points into number operand 1 and its maximum into operand 2 through `IScrVitalQueries` (an object the host cannot
answer fails the line alone; an absent object stops the run; a literal in either store is refused); heal poison asks the host once per object of its operand (`ScrObjectStateChange.HealPoison`, the amount in `Value`). The interpreter
runs at most S43. Ledger [VT1–VT8](../research/ledger/scripts.md#vitals-commands-and-the-food-use-script-arc-script-1481).

The area use host (`AreaUseScriptHost.Admission`, with the placed and dying sets built on it) holds the three commands and heal hit points (75), heal fatigue (76), the magick-tech adjustment (91), play script eye candy (120) and destroy (68), so the food use script
30282 is admitted whole. The host answers the PC from the session's life and an NPC of the shown map from `AreaScriptWorld.Vitals`; get stat 24 reads the same poison level (0 to 1000). Heal poison and the hero's heal fatigue go through `AreaScriptWorld.ScriptHealLife`
(the viewer's `HealLifeByScript`: the session's heal with the fatigue and poison amounts); a negative heal poison amount raises the level by its size (ARC-SCRIPT-1593: the life step is asked with the negative amount, the viewer writes the level plus the amount through `GameSessionOwner.RaisePoisonLevel`). Destroy of the **item in use** (`RunItemUse`) takes the food out of the hero's list through the session's used-item
destruction; destroy of any other non-NPC object stays refused. `RunItemUse(…, target: entity)` makes that object (the PC, or an NPC of the shown map) the extra object (the use's target, ledger IU2); the viewer passes the use's target. Tests: `ScrVitalTests` (the interpreter and the sets),
`AreaVitalScriptTests` (the host over a session, an NPC's vitals, the self-destroying item and, with `DAT_ROOT`, the installed 30282 admitted and a whole hero leaving the potion alone). Under S43 the census (`--script-refusal-census --set S43`) admits 1,575 attached scripts
on 6,856 placed sites (S38: 1,558 on 6,113). An NPC of the shown map that eats runs the script since ARC-SCRIPT-1590 ([ledger VT10](../research/ledger/scripts.md)). Script eye candy is played by the viewer since ARC-SCRIPT-1592 ([ledger VT9](../research/ledger/scripts.md)). A food the session made or the starting kit holds (no object row) runs its prototype's use script since ARC-SCRIPT-1594 ([ledger VT8](../research/ledger/scripts.md)): the slot from `QueryItemScriptSlot`, the magick-tech ratio from the prototype's complexity (`AreaUseScriptHost.PrototypeComplexity`), a written slot kept through `GameSessionOwner.StoreItemScriptSlot`.

## Newspaper commands (ARC-SCRIPT-1764, set S59)

`ScrAdmissionSet.S59` is S58 plus queue newspaper (85) and float newspaper headline (86); the interpreter runs at most S59 (S60 since ARC-SCRIPT-2041, S61 since ARC-SCRIPT-2319, S62 since ARC-SCRIPT-2322, S63 since ARC-SCRIPT-2326, S64 since ARC-SCRIPT-2321, S65 since ARC-SCRIPT-2320: plus the focus kinds every follower and any follower, answered through `IScrGroupQueries` like the group kinds). Both hand `ScrNewspaperRequest` effects (`ScrEffects.Newspapers`, in action order) to the host and the run goes on.
Queue newspaper reads its two operands as numbers (the issue, and the front flag by its value, 0 or not) and the host writes the session's queue by the rule of `GameSessionOwner.QueueNewspaper` (the original's 0x4BF140, the same rule the dialog code `np` uses).
Float newspaper headline takes its object from operand slot **1** (census anomaly X9: the editor's signature puts it in slot 0, the interpreter reads slot 1 and never reads slot 0): the admission checks slot 1 as an object and leaves slot 0 alone, the interpreter requests the headline float over the object
(`OptionalObject`, a group's first), and nothing for an absent object. The host reads the head issue's headline (`WrittenTexts.Headline`, 0x56CCA0), punctuates it as the vendor's headline line does (`WrittenTexts.PunctuatedHeadline`: a stop unless it ends in `.`, `?` or `!`, then a space)
and floats it through its float list (`TakeFloats`, with the float line's `AreaScriptFloat`); an empty headline (no newspaper file, an issue with no message) floats nothing.

Hosts: the dialog host (`AreaScriptHost.Admission` and the three sets built on it) and the use host (`AreaUseScriptHost.Admission`, the placed set built on it, and `EventAdmission`) apply both through `AreaScriptNewspaper` (a queue request the session refuses for a limit stops the
later steps of the apply, like the other session requests). The item script host and the slide scripts stay outside (their sets are their own and no installed script of them holds a newspaper action; the thrown-item host's set does not hold the two actions either). Tests: `ScrNewspaperTests` (the interpreter and the admission, including the slot-1 reading),
`AreaScriptNewspaperTests` (the dialog host over a session and a content stack with a newspaper file) and `AreaUseScriptHostTests` (a tile script queues and floats). Ledger [NP9–NP12](../research/ledger/scripts.md#script-actions-queue-newspaper-and-float-newspaper-headline-arc-script-1764); census numbers in
[the refusal census](../research/script-refusal-census.md).

## The use host's event set (ARC-SCRIPT-3892)

Every NPC and object event point of the use-script host (heartbeats, new sector, will-KOS, taking damage, the combat points and an NPC's own drop, dying and the other
danger points, caught thief, destroy, BUST) and, since ARC-SCRIPT-3914, every player point (use, examine, unlock, catching thief, item use, tile, sector) runs under
`AreaUseScriptHost.Admission` (named `EventAdmission` until then): `ScrAdmissionSet.Latest`, transform object (40) included since ARC-SCRIPT-3915 (below). A conversation asked for by a use click, a
door's, a container's or a use component's script opens at the next safe point; examine, unlock, catching thief, item use, trap script and bed runs that ask for one are
left unapplied ([ledger TZ45–TZ49](../research/ledger/scripts.md#the-use-hosts-player-points-arc-script-3914)).
Since ARC-SCRIPT-3929 a run's kill (58) of the PC applies too, a death with no killer through the session's life step (installed tile script 2151; [ledger TZ76–TZ79](../research/ledger/scripts.md#a-script-kill-of-the-pc-arc-script-3929)).
The narrower per-point sets the sections above name (heartbeat, new sector, will-KOS, taking damage, combat point, caught thief, dying, destroy point, BUST) are history.
A run the host cannot apply, or one that asks to queue a slide outside a slide run, is left unapplied with the reason
([ledger TZ40–TZ44](../research/ledger/scripts.md#one-set-for-the-use-hosts-event-points-arc-script-3892)).

## The item-event host's set (ARC-SCRIPT-3893)

While the shown map's use host can answer for the move's map, the session's item-event runs admit `ScrAdmissionSet.Latest` (`SessionItemScripts.Admission`): the session
answers what the move plans and the use host the rest. Without it they keep `SessionItemScripts.OwnAdmission`, which the item-run sections above describe. An effect a
move cannot apply, and a question it cannot answer in the middle of the move, refuse the move whole ([ledger TZ67–TZ69](../research/ledger/scripts.md#the-item-event-host-at-the-interpreters-whole-set-arc-script-3893)).

## Transform object in a use-host run (ARC-SCRIPT-3915)

A run of the use-script host applies a transform (40) of an NPC of the shown map: the plan is the talk host's (`TransformRefusal`), a run that cannot make it (an
item other than the one in use, a second transform, a dialog action beside it) is left unapplied whole with the reason, and the later actions name the made critter. Its
object states are planned and applied in action order once it exists (`ScrEffectApplier.ApplyTransformingStates`), the other families that name it are applied after
the run's own, and the attachee's write-back is not kept
([ledger TZ50–TZ53](../research/ledger/scripts.md#a-transform-in-a-use-host-run-arc-script-3915)).

Since ARC-SCRIPT-3941 a created critter is transformed too, and a script's destroy (68) of one removes it from the session (`DestroyCreatedObject`) instead of writing a
map change. A created critter the session no longer holds reads as destroyed, and a taking-damage run that destroyed its victim cancels the damage step
(`TakingDamageStops`) ([ledger TZ54–TZ57](../research/ledger/scripts.md#a-transform-or-destroy-of-a-created-critter-arc-script-3941)).

Since ARC-SCRIPT-3942 the hero's generic item in use is transformed into a generic item (installed: 1198): the old item leaves the list and is destroyed
(`DestroyTransformedItem`), then the new one is inserted as a created item (weight and first free place, else the hero's tile)
([ledger TZ58–TZ61](../research/ledger/scripts.md#a-transform-of-the-item-in-use-arc-script-3942)).

## Per-line failure and the computed goto (ARC-SCRIPT-3527)

Slice 4 of epic [#3523](https://github.com/Simarglok/arcanum-steamwoven/issues/3523), [ledger SLL1–SLL6](../research/ledger/scripts.md#the-line-loop-per-line-failure-and-the-computed-goto-arc-script-3527).

- No dispatch is refused for a command. A clause outside the run's set fails its own line (a failed condition runs neither action); the run goes on with the next line, which on the last line is the end past it. `ScrRunResult.LineFailures` lists the failed clauses and `ScrRefusalRecord` records each (`LineFailed`) with script, line, point, command, host and reason.
- Goto reads its target like any number. −1 is the next line, −2 skip default and −3 run default (both clear an auto-removing script), −4 run default without clearing; any other line outside the script ends the run with skip default. The 1,000-line budget counts every executed line.
- A failed loop for (no loop running) goes on after its loop end, as over an empty list. A failed condition whose loop for is only its false action is not covered: no installed line has that shape (ARC-SCRIPT-4063, ledger [LLT1–LLT4](../research/ledger/scripts.md#the-tails-of-the-per-line-failure-loop-for-as-a-false-action-the-budget-end-arc-script-4063-arc-script-4083), which also names tile script 1779, whose own computed jump lands one line before its run-to lines: Steamwoven moves that one jump (ARC-SCRIPT-4083, switch `ScrRuleProfile.CreatureRunTileNeverRuns`), and in the Original setting the draw 0 ends on the line budget).
- Project limits that fail their line: call script ex at the use point, and a second conversation in one dispatch (the action still ends its run).
- A question the host cannot answer also fails its line (ARC-SCRIPT-4058, ledger [UQ1–UQ5](../research/ledger/scripts.md#a-question-the-host-cannot-answer-fails-its-line-arc-script-4058)): every question is asked before the clause emits a request, so the line keeps none.
- What still ends a dispatch with nothing applied: an unreadable callee, a call-ex point outside the script array, the call bounds.

| Host | A failed line |
| --- | --- |
| use, heartbeat, tile, sector, dying, new sector, combat point, destroy point, item use (use host) | the other lines' effects apply under the host's apply-time checks; one it cannot apply leaves the run unapplied |
| dialog and deferred calls | the same; a conversation the run asks for is opened |
| item events (session; without a world service its own narrower set) | the move commits with the other lines' effects; an effect a move cannot apply refuses the move whole |
| thrown item, slide scripts | the same as the use host |

## Combat readings (ARC-SCRIPT-3528, set S66)

`ScrAdmissionSet.S66` is S65 plus get weapon type (action 70), get scroll distance (90) and get armor coverage (111), [ledger MSC1–MSC7](../research/ledger/scripts.md#combat-readings-weapon-type-scroll-distance-armour-coverage-arc-script-3528).

- Get weapon type and get armor coverage store into operand 1 and ask the host through `IScrItemArtQueries`. Weapon type: 1 with nothing on the weapon location, else bits 6..9 of the weapon's use art; the use-script host answers the hero and an NPC of the shown map, and an item move refuses it. Armor coverage: -1 for no object, no item and no armour, else bits 14..16 of the inventory art (an item's own row, or a made or kit item's prototype).
- Get scroll distance stores the player's perception / 2 + 3 into operand 0 (0 without a player), through the stat question.
- Slide and thrown-item sets are unchanged; the dialog host's narrower sets (without the shown map's use host) do not hold them.
- Not built: the commands no installed run reaches ([ledger MSC8](../research/ledger/scripts.md#combat-readings-weapon-type-scroll-distance-armour-coverage-arc-script-3528)); gold and followers are [below](#gold-and-followers-arc-script-4067-set-s67), the item vicinity is [#2323](https://github.com/Simarglok/arcanum-steamwoven/issues/2323) (MSC12).

## Gold and followers (ARC-SCRIPT-4067, set S67)

`ScrAdmissionSet.S67` is S66 plus has gold (condition 2), has max followers (23), waiting for leader (52) and adjust gold (action 35), [ledger MSC9–MSC11, MSC13](../research/ledger/scripts.md#combat-readings-weapon-type-scroll-distance-armour-coverage-arc-script-3528).

- The host answers through `IScrGoldFollowerQueries`; the use-script host answers, and the dialog host asks it.
- Adjust gold is a state request of the run (`ScrStateKind.AdjustGold`) that the shared applier gives to `GameSessionOwner.TakeHeroGold`. Only the PC losing gold is modelled; a loss the gold does not cover asks nothing, and later has gold and adjust gold of the same run read what is left.
- The item-event set is the whole interpreter set without adjust gold; a move whose script asks has gold is refused.

## Checks

- `tests/Arcanum.Scripting.Tests/Scr/ScrDispatcherTests.cs`: every step of the
  decision order, every end of a run with and without auto-removal, remove and
  change, writeback only on change, fresh locals, trap object destruction, X7,
  X8 and X10 in both modes, the own-write overlay, story state, computed-index
  stops, tile and sector writeback per mode, per-line failure, invalid events and
  options, the trace, the profile.
- `tests/Arcanum.Session.Tests/RuleModeTests.cs`: `GameRules.Scripts` per mode.
- `tests/Arcanum.Scripting.Tests/Scr/ScrObjectStateTests.cs` (ARC-WORLD-114): toggle state and kill on the pre-made heroes' script
  shape (chosen: off, script removed, skip default; else kill, run default), each object of the operand in action order and none for an
  absent one, S16 admits both and S15 neither; `tests/Arcanum.World.Tests/AreaHeartbeatScriptTests.cs`: the viewer's heartbeat
  host (kill through the world, the off map change and the gone set, the removed slot, a second toggle back on, the refusals); opt-in,
  `DAT_ROOT`: the installed Crash Site's twelve scripts kill eleven and switch the chosen hero's NPC off.
- `tests/Arcanum.Scripting.Tests/Scr/ScrTeleportTests.cs` (ARC-SCRIPT-014): both teleport actions and their operand order,
  absent objects, request order, each guard true and false, the wield locations, the absent object of a guard, the set
  and host checks; opt-in, `DAT_ROOT`: the S7 and S4 counts and the teleport requests of the installed scripts.
- Opt-in, `DAT_ROOT` = the game folder, `ScrDispatcherRealDataTests`: every
  installed script dispatched on a synthetic NPC slot from line 0 in both
  modes, with the file's own number. S2 admits 148 of 2,399 (the 144 of S1 and
  four that remove or change themselves); 116 end on a return, 25 empty scripts
  on an unreadable line 0, the seven trap scripts (30000..30006) go to trap code
  without running, 2,251 are refused before running; both modes end every run
  the same way. Since ARC-SCRIPT-009 the dispatch admits the S3 region from
  line 0: 376 scripts run (160 end on a return, 184 on a dialog action, 25 on an
  unreadable line 0, the seven trap scripts go to trap code), 2,023 are refused;
  the whole-script S2 count stays 148.
- `tests/Arcanum.Scripting.Tests/Scr/ScrDialogueDispatchTests.cs` (ARC-SCRIPT-009):
  region admission (reached lines, both branches, the dead false action, two
  refusals, entry outside the script), Virgil-like entries and resumption, the
  dialog action for a PC and a non-PC, mind control, object roles and
  `MissingObject`, the S3 set.
- `tests/Arcanum.Scripting.Tests/Scr/ScrPrintLineTests.cs` (ARC-SCRIPT-013): print line refused below S6, its lines
  in order from an object event and a call, none without an attachee, options wider than S6 refused, and the printed
  text rules (missing line, alternate text, tokens, action field, generated text; ARC-SCRIPT-050: a separators-only action field).
- `tests/Arcanum.Scripting.Tests/Scr/ScrTalkCommandTests.cs` (ARC-SCRIPT-050): S19 over S18; float line over one object and over a list
  with the PC around the triggerer, nothing without a PC or a triggerer, an absent object floating nothing; get area storing the host's
  area, a host without an answer or an absent object stopping the run; sets with either action refused for a host that cannot answer,
  and a set wider than S19 refused. Viewer: `AreaTalkQueryTests` (the talk set through the use host, the floated text and the
  separators-only action field, get area 0 off the start map and stopping on it, a floated action field leaving the run unapplied, the
  set widening only for a use host of the talk's map); `MapTransitionsTests` (the map list's area, ML1); opt-in
  `AreaMapConversationOriginalTests.Every_dialog_npc_of_every_interior_starts_with_the_talk_queries` and `ScriptTriggerCensusTests`.
- `tests/Arcanum.Scripting.Tests/Scr/ScrStoreTests.cs` (ARC-DEV-100): global variables read from the host, overlaid, unmasked and handed back changed only;
  conditions over them; the hero's variable and flag by index through the player or the triggerer; a non-PC object reading 0 and ignoring a write; the
  flag spill under Original and the single flag under Steamwoven; an absent object stopping the run; a called script sharing the stores; S21 over S20,
  the host check and the focus kind of a PC operand in admission. Session: `ScriptStoreApplyTests` (the writes of a real run applied in order, a session
  without a hero ignoring the PC's). Viewer: `AreaScriptStoreTests` (a heartbeat writing and reading them through the use host, saved and loaded; opt-in:
  the installed heartbeat 1015 admitted).
- `tests/Arcanum.Scripting.Tests/Scr/ScrTileActorTests.cs` (ARC-SCRIPT-052): S20 over S19; destroy and stop attacking asking for the first
  object with the run going on, an absent object asking nothing, a tile's call-ex of the stepping NPC's dialog point asking for his talk.
  Viewer: `AreaUseScriptHostTests.A_tile_stops_the_npc_who_steps_on_it_attacking_and_destroys_him` (the session's stop and the host's
  part, the destroyed NPC gone, a second destroy changing nothing, the PC and an NPC with a destroy script refused); opt-in
  `AreaUseScriptsOriginalTests.Virgil_stepping_onto_the_altar_tile_asks_for_his_altar_conversation` and the tile census. Native:
  `./arcanum smoke pr --stages altar --sector 1452,1291` (Virgil joins, follows the PC across an altar tile, his talk opens at node 250 of
  DLG 1324 as a resumable dialog-point talk; the window holds his home and the altar).
- `tests/Arcanum.Scripting.Tests/Scr/ScrSoundTests.cs` (ARC-SCRIPT-040): the sound actions refused below S7, returned in
  action order with value operands read, an absent object playing nothing, a run with only sounds not empty. Opt-in
  `ScrAdmissionRealDataTests`: S6 admits 336 installed scripts whole, S7 342; the six more each have a sound action.
- `tests/Arcanum.Scripting.Tests/Scr/ScrSkillTests.cs` (ARC-SKILLS-009): get skill storing the host's levels, 0 outside 0..15 without
  asking, an absent object stopping the run, the store refused as a literal, the action refused below S11, a set with 47 refused for a
  host without skill queries; use item with skill handing its five operands on, nothing without a source or a target, the run going on.
  Opt-in `ScrAdmissionRealDataTests`: the installed uses of 47, 79 and 115 and the S11 count. Viewer:
  `AreaScriptHostTests.Get_skill_reads_the_heros_and_an_npcs_effective_levels`; session: `HeroSkillsTests` (the NPC skills from map data
  until the session saves a sheet).
- `tests/Arcanum.Scripting.Tests/Scr/ScrReadingTests.cs` (ARC-UI-049): the reading actions refused below S10, one request per action in
  order with the number and the viewer, an absent viewer showing nothing, the run going on, a run with only a request not empty; opt-in
  `ScrAdmissionRealDataTests`: the installed uses of 64, 65, 114 and 94 and the S10 count.
- `tests/Arcanum.Scripting.Tests/Scr/ScrSchematicTests.cs` (ARC-TECHNOLOGY-005): start schematic UI refused below S9 (without
  the S4 guards), one request per object, an absent object naming none, the run going on, a run with only a request not empty.
- `tests/Arcanum.Scripting.Tests/Scr/ScrSchemeTests.cs` (ARC-SCRIPT-016): set scheme refused below S8, one request per object in
  action order with a value operand, an absent object naming none, a focus group refused, a deferred call's requests; opt-in
  (`DAT_ROOT`): the one installed action and its admission. `tests/Arcanum.Session.Tests/AdvancementStateTests.cs`: the hero's and
  an NPC's scheme set without a purchase, run at the next level step, a scheme without a rule buying nothing, the refusals and the
  snapshot. `AreaScriptHostTests`: requests to an NPC record, a refused number and an unreadable object ignored.
- `tests/Arcanum.World.Tests/AreaScriptHostTests.cs`: the viewer host's
  slot over the session keys, writeback and baseline clearing, refusals in
  `Apply`, invalid stored keys, scripts and dialogs found by number once, the
  NPC-node check. `AreaConversationTests` (opt-in original): Virgil's talk runs
  lines 0..4 to node 1, resumption at line 5 returns, a resumption at line 16 is
  refused, following picks line 6 → node 385. ARC-SCRIPT-040: a scheme request reaches the session, effect sounds are
  taken once, a speaker is found by its object; the opt-in map conversation census finds no first talk (line 0, no
  follower, no resumption) that reaches a sound action yet.
- `tests/Arcanum.World.Tests/AreaUseScriptHostTests.cs` (ARC-SCRIPT-015): the use-script host over invented
  content: a held item and a quest guarding a teleport, names, holds and wielded items from rows and holders, a
  mind-controlled object, the use slot written back and a self-removing script, refusals that change nothing.
  `AreaMapTransfersTests`: which guarded use sites are scripted, the script's outcomes and teleport as the transfer.
  Opt-in `AreaUseScriptsOriginalTests`: the guarded door of `tulla interior` and the census of 21 guarded use sites.
- `tests/Arcanum.Scripting.Tests/Scr/ScrObjectVariableTests.cs` (ARC-SCRIPT-018): object variables, types and role writes,
  unset variables, admission of stores and indexes, the host check, and call script (header, start line, shared flags,
  effects, no writeback, the caller going on, a missing, a refused and a too deep callee).
  ARC-SCRIPT-017: tile and sector scripts run for the PC with their slot on the sector, per rule mode; the transfers run
  them on entry (tile, then sector) and drop a teleport while one is pending; opt-in: the exit tiles of `iron clan hq` and
  the census of 3,012 tile and 20 sector scripts.

## Not ready

- The session holds the global variables (2000) and the hero's flags and variables since ARC-DEV-098 (schema 67, `scripts` section), and the viewer's dialog and
  use hosts read and write them since ARC-DEV-100 (set S21); item events and the DLG conditions and actions over PC flags and variables do not
  ([script stores](#script-stores-arc-dev-100-set-s21)). The story-state number is the session's since ARC-SCRIPT-019.
- Tile and sector writebacks name no location; the caller applies them to the
  tile or sector it dispatched.
- The AREA viewer's talk, resumption and deferred calls run the dispatcher (its set "S3-area-sound-calls-scheme-schematic-reading-story": S3,
  plus the sound actions, call script in / remove script call, set auto-level scheme, start schematic UI, the reading actions and the story
  actions; with a session hero also get skill, ARC-SKILLS-009); since ARC-SCRIPT-015 map mode's use
  clicks on guarded use sites run it under "S4-area-use-reading-objects-story" (since ARC-WORLD-081 "S4-area-use-reading-objects-story-world"), and since ARC-SCRIPT-017 the tile and sector scripts the player
  enters, and since ARC-SCRIPT-020 the use script of a written item the PC reads (`AreaUseScriptHost.RunItemUse`: attachment point 1,
  the PC as the user, no target, the item's inventory row; skip default stops the reading; a teleport of the hero is queued as the map transfer since ARC-SCRIPT-3602); since ARC-WORLD-114
  an NPC's first-heartbeat and heartbeat scripts from the AI host (set "S2-area-heartbeat-state-kill", since ARC-SCRIPT-047
  "S2-area-heartbeat-state-kill-talk", since ARC-SCRIPT-049 "S2-area-heartbeat-state-kill-talk-world"); combat is a later slice. Which points the original fires and which have no host here: the
  [script trigger audit](../research/script-trigger-audit.md).
- Not in any admitted set yet: focus groups other than the vicinity's scenery and critters (conditions over a list kind in neither), reactions (loop break since ARC-SCRIPT-1166, stop spell since ARC-SCRIPT-1294) and most other world
  actions; create object makes items only (ARC-WORLD-081).
  Admitted since S4: teleport and fade-and-teleport (S4), set auto-level scheme (S8), start schematic UI (S9), the reading
  actions (S10), the skill commands (S11), call script, assign object and get object type (S12), set PC quest state, mark map
  location, set rumor and add or remove reputation (S13), the item-effect commands and call-ex (S14, the session's item events only), random,
  loop for and loop end over the vicinity's scenery and create object (S15, ARC-WORLD-081), toggle state and kill (S16, ARC-WORLD-114;
  the viewer applies them to an NPC of the shown map only), the critter vicinity and call-ex of the dialog point (S17, ARC-SCRIPT-047),
  obj is dead, obj is switched off, distance between and set faction (S18, ARC-SCRIPT-049; the viewer's heartbeat set and talks),
  float line and get area (S19, ARC-SCRIPT-050; the viewer's talks only, a floated line's action string run for the operations of ARC-SCRIPT-2965, get area on the start map
  with area 0 by the object's location since ARC-DEV-178), get reaction (S23, ARC-DEV-178, below), unfog town map (S24, ARC-DEV-205, below; the town-map window and its per-cell fog not modelled), destroy and stop attacking (S20, ARC-SCRIPT-052; the viewer's tile and sector set, a destroy of the PC, a
  follower or an NPC with a destroy script not modelled).
- Trigger points no host runs, with the census of the installed attachments (ARC-SCRIPT-2825; the [slot census](../research/scr-census.md) over every sector, mobile and prototype, not the shown windows; [conditions TQ11, TQ16, TQ21, TQ25](../research/script-trigger-conditions.md)): unlock (3, a portal's or container's open attempt before the lock test) has 1 attachment (a door of the main map, script 1151) and **runs since ARC-SCRIPT-2860** (`AreaUseScriptHost.RunUnlock` under the use set, which admits 1151 whole; asked by the door goals' attempts, the hero's use, the planners' step tests per walker and the loot window's open, [ledger UL1–UL3](../research/ledger/scripts.md#unlock-point-3-arc-script-2860); answer 0 refuses with `AreaPortalUse.ScriptRefused` / `AreaContainerOpenOutcome.UnlockScriptRefused`; a run that did not finish keeps the old `ScriptGuarded` / `UnlockScriptUnsupported`; gating is the T0 flag, a script a map change gave a portal at run time is not asked); buy object (17, the sale check on every price with the PC as seller) has **0** attachments, so it is not modelled and nothing is lost; leader killing (20, each follower of the killer's PC leader when an NPC dies) has 1 (script 1014 of an NPC of the main map) and **runs since ARC-SCRIPT-2859** (`AreaUseScriptHost.RunLeaderKilling` under the dying set, asked by the session's `LeaderKillingScript` after the kill award (and the attack paths' kill log; the session has no kill alignment step, and a spell or trap kill writes no kill log), [ledger LK1–LK3](../research/ledger/scripts.md#leader-killing-point-20-arc-script-2859)); caught thief (33, the victim as triggerer before point 11 at a failed steal or plant) has 10 slots (3 scripts: 2931, 2840, 2839, on NPC thieves of the main map) and now runs for an NPC thief's noticed failed pick pocket (`AreaUseScriptHost.RunCaughtThief`, ARC-SCRIPT-2858, closes [#2858](https://github.com/Simarglok/arcanum-steamwoven/issues/2858): under the dying set, which admits all three whole, the answer ignored); the PC thief has no script. The viewer's own census (`ScriptTriggerCensusTests`) counts only the shown windows of the 79 maps, so it sees none of the three on the main map; recount with the probe's `--script-census` before relying on these numbers.
- The viewer's dialog host models only the dialog slot of the map's speakers;
  generators, traps, death, surrender, mind control and the jilted flag answer
  "no", and the generic greeting is a floated line. Its use-script host (ARC-SCRIPT-015) models the use slot of any
  row of the shown map, mind control from the row's spell flags and the jilted flag from the session; generators and
  traps answer "no" there too.
- The six cast actions (48, 61, 118, 121, 122, 136; set S29, ARC-DEV-241) hand one cast request each to the host (the target, the caster or none, the spell, the free 0x2 and unresistable 0x4 flags) and the run goes on. The area script host
  applies it to a target that is an NPC of the shown map or the PC, through the AI host's script cast (the cast host's script entry point; an NPC caster plays its casting goal; ARC-DEV-244: a cast whose caster is the PC plays the hero's casting goal in the viewer, queued under a playing cast as a click's is and silent when the invocation check refuses it).
  ARC-SCRIPT-1168: the dialog host's talk sets hold the six cast actions too (only while the shown map's use host answers) and hand each cast request, in action order, to the use host's same path (`AreaUseScriptHost.ApplyScriptCast`), so a
  talk script's cast (the PC or the speaker as caster, the PC or an NPC of the shown map as target) starts the goal as the dialog opens; a world with no AI host refuses the run whole before anything applies (ledger [CA1–CA5](../research/ledger/scripts.md#cast-actions-in-the-dialog-host-arc-script-1168-e4-g-rest)).
- Damage (60), apply unresistable damage (138) and heal hit points (75) (set S30, ARC-DEV-243) hand one request per object of their operand (amount, damage type 0..4, the unresistable flag) to the host and the run goes on. The area script host applies them to the PC and
  to an NPC of the shown map through the cast host's damage step (no attacker; resistance unless 138; no armour, difficulty or critical step) and the session's heal (no resurrection, no get-up); any other object is left as it is (not ready).
  ARC-SCRIPT-1563: the dialog host admits the three actions too (its talk set, while the shown map's use host answers) and hands them, in action order, to the use host's same path (`AreaUseScriptHost.ApplyScriptDamage` and `ApplyScriptHeal`), so a ARC-SCRIPT-1598: a lethal damage of the same run ends the talk silently (the start test is asked again after the run's effects) and the speaker's slot write is placed before any effect applies (ledger [CP7](../research/ledger/combat.md#poison-sources-arc-res-1329)).
  talk's poison script (the installed 1059) and a deferred call's damage apply before the dialog opens; a world that cannot apply them refuses the run whole (ledger [CP6](../research/ledger/combat.md#combat-point-scripts-arc-script-1483)).
- The spell conditions obj has body spell (14), obj is influenced by spell (35), knows spell (48) and mastered spell college (49), and the action give spell mastery in college (112) (set S31, ARC-MAGIC-029, MT21a, ledger
  [SC1–SC6](../research/ledger/scripts.md#spell-conditions-and-the-spell-mastery-action-arc-magic-029-mt21a)): the conditions ask the host through `IScrSpellQueries` (the spell flags word, whether a spell run influences the object, whether the object
  knows the spell, the college it mastered) and take the list rule of SG6 over the operand's objects; condition 14 tests the four body bits 0x3C of the spell flags, 48 and 35 take the spell of operand 1 as read, 49 compares the mastered college with
  operand 1 (−1 matches no mastery). The action hands the first object of operand 0 and the college as read to the host as one `GiveSpellMastery` request and the run goes on; the host's rule (a PC or NPC with no mastery and five ranks) decides. A host
  that implements none of these keeps running S30. ARC-MAGIC-030 (MT21b, ledger [SC7–SC9](../research/ledger/scripts.md#spell-conditions-and-the-spell-mastery-action-arc-magic-029-mt21a)): the use host answers them (spell flags of the row and the session's written flags, the session's spell runs, the hero's or an NPC's spell book) and writes the mastery through the session (own branch of the request chains; the PC and an NPC of the shown map), its use, placed, heartbeat and dying sets and the talk host's query sets hold the five commands; the body-of-element bits are written by no spell component yet. 46 installed scripts use one of the five; only a few are admitted whole, the rest stop on other commands first.
- Use ammunition units (135; set S32, ARC-MAGIC-041, ledger [TI8, TI11](../research/ledger/technology.md)): operand 0 is the count and operand 1 the object; the run hands one `ScrAmmoUse` (the object, the count, ammunition type 2 = power cells) to the host and goes on, as the original ignores the unit use's answer (0x4658E0). A count of 0, a negative count and an absent object ask for nothing. The area script host spends the cells through the session (`SpendAmmo`) before it applies the run's deferred calls; no cell, and an object the session holds no ammunition for, spend nothing and the run goes on. Only the powered shield's script (29016, line 4) uses it.
- Deferred item calls (ARC-SCRIPT-1482, ledger [PZ11](../research/ledger/combat.md#poison-sources-arc-res-1329)): `AreaScriptHost.CallAdmission` also holds the magick-tech adjustment (91, the host's `PowerRatio` is a worn item's ratio for the PC found by its entity, any other item or owner stops the run), play script eye candy (120) and, since ARC-SCRIPT-1586, get hit points and get fatigue points (107, 108: the host's `HitPoints` and `FatiguePoints` answer the PC from the session's life and an NPC through the shown map's use host, anything else fails the asking line); the damage (60, 138) and heal (75) of the wield-on poison scripts come from the talk set (ARC-SCRIPT-1563). The wield-on poisoning items' scripts use them (poison sources S8).
- Fade (103; set S35, ARC-SCRIPT-1241, [movies study](../research/bink-movies.md) MV5): four number operands, seconds, sound, movie and the flag that picks how the screen comes back. The run hands one `ScrFade` with the operands as read to the host and goes on (the original plays the movie inside the action and goes on after it). The dialog host and the use host apply it (`AreaScriptFades`): the game clock jumps by seconds × 1000 ms when the seconds are above 0 (0x45C200, the next ping sees the jump, TL26), then a movie number other than 0 goes to the viewer with the sound operand as its audio track (when above 0; 0 is the default track, `AreaScriptFade`, `TakeFades`) and, with no movie, a sound above 0 plays as an effect sound (dialog host only; a use click plays none). The screen's fade out and in and the flag's later fade-in are not drawn (the viewer cuts to the movie and back; the flag is carried, not used). The whole action is skipped in a network host game; a single-player host is never one. Which installed scripts reach it (2862, 2863 and 3061 need end-game slides, 132, first; Kerghan's dialog 1105 needs change script, 99; the two small scripts 1093 and 1109 are called by dialog scripts through call script, which the dialog host leaves out): [movies study](../research/bink-movies.md) section 7.
- Use item with skill (79) starts the goal only for an NPC of the shown map picking a portal's lock (SX3, SX4; use and dialog hosts, no installed script reaches the rest, SX8, #3578). Try to steal 100 coins (115) waits for pick pocket (task S15).
- X2 (an uninitialised attachee type without attachee) is reachable only through
  call-script and is left to the slice that admits calls.

## Nested triggered scripts (ARC-SCRIPT-3529)

First part of slice 6 of epic [#3523](https://github.com/Simarglok/arcanum-steamwoven/issues/3523), [ledger NSC1–NSC9](../research/ledger/scripts.md#scripts-fired-inside-a-running-script-arc-script-3529).

- The original runs a script raised by an action at once, inside the action, with run state of its own; its only re-entry flag among the triggers is the taking-damage one.
- `ScrNestingPolicy` (one per shown map's use host) holds every nesting rule of the host's triggered scripts: the taking-damage flag; no destroy or unlock script of an object inside itself, and a bound of 16 nested scripts over all points (project limits). A refused trigger runs nothing: a damage goes on, a death goes on, a destroy keeps its object.
- **NOT READY:** the hosts apply a run's effects after the run, and the interpreter's overlay sets stand in for the immediate writes; the exceptions are the use host's adjust reaction and the dialog and deferred-call hosts' fade and make follow, below.

## An effect applied inside its action (ARC-SCRIPT-4090)

Ledger [IAR1–IAR6](../research/ledger/scripts.md#an-effect-applied-inside-its-action-on-the-use-host-arc-script-4090).

- `ScrRunOptions.ApplyAtAction`: the interpreter offers an adjust reaction (31) to the host as its line runs. What the host applies is not among the run's effects; what it declines is collected as before. A request that would pass an earlier collected one (an object state naming the NPC; an effect change, adjust stat, blessing or curse of the PC) is not offered.
- The use host sets it on its object-point runs, so a later get reaction of the run reads the change (installed: the dying script 2866 through 1961). Item runs and the examine probe do not set it; the heartbeat, new-sector, tile, sector and slide runs set it with the make follow and fade (ARC-SCRIPT-4093); the dialog and deferred-call runs set it for make follow only (below).
- A half-applied run: a change applied at its action stays whatever the rest of the run comes to; the collected effects keep their rule (left unapplied whole when the host refuses one).
- **NOT READY:** every other effect is applied after the run. No installed use-host object-point run sees the difference (IAR4), so it is not built.

## The order of item and thrown-item runs (ARC-SCRIPT-4091)

Ledger [IHR1–IHR5](../research/ledger/scripts.md#the-order-of-item-and-thrown-item-runs-arc-script-4091).

- The item and thrown-item hosts keep their collected path: `ScrRunOptions.ApplyAtAction` is not set there, since no installed item script holds an adjust reaction, and the session's item move applies nothing before its commit.
- After a pending damage or a scenery's off toggle, a later run of the move or of the frame is made when it asked nothing about shared state; it was refused with its whole move before (installed: item 6050's wield-off 30077, item 6054's insert-item 1239). Every other request a script could read still holds a later run back.
- **NOT READY:** those requests still land after the later runs; a later run that asks about shared state is refused; the other two refusals of ARC-SCRIPT-3597 and the thrown transform order (TZ10) are reached by no installed script and stay.

## The dialog and deferred-call hosts (ARC-SCRIPT-4092)

Ledger [IAD1–IAD4](../research/ledger/scripts.md#effects-applied-inside-their-action-by-the-dialog-and-deferred-call-hosts-arc-script-4092).

- `ScrRunOptions.ApplyFadeAtAction` offers a fade (103) and `ApplyAtAction` also offers a make follow (21) as the line runs. Neither is offered when it would pass an earlier collected request (IAD3).
- The talk and deferred-call runs set both: a call script in after a fade counts from the jumped clock (installed: 1098, 1875), and a follower loop after a make follow holds the new follower (1116).
- **NOT READY:** every other effect is applied after the run, in the host's family order. No installed dialog or deferred-call run sees the difference (IAD2), so it is not built. What applied at its line stays when the run is later refused.

## The tile, sector, heartbeat, new-sector and slide runs (ARC-SCRIPT-4093)

Ledger [IAT1–IAT33](../research/ledger/scripts.md#effect-order-in-the-tile-sector-heartbeat-new-sector-and-slide-runs-arc-script-4093).

- No installed run of these hosts has a later line that sees an effect of an earlier one applied late (a static read, not pinned, within the bounds of IAT3 and IAT4), so the reach check built nothing; the owner ordered the slice anyway (2026-12-09), which offers these runs an adjust reaction, a make follow and a fade at their line (`AreaUseScriptHost.ImmediateRun`, IAT7), as the dialog and deferred-call runs.
- The engine asserts its frame thread: `ScrEngineThread` is bound by the viewer, and every dispatcher entry throws from another thread (IAT10).
- A kill, a toggle state and a destroy apply at their line when nothing was collected before them (IAT11); the interpreter's `Killed` and `Toggled` sets are not written for them.
- A create object, create item, transfer item, destroy item named, set lock state and toggle open or closed apply at their line under the same guard (IAT12); the interpreter's `OpenStates` is not written for the toggle.
- A global or PC flag, a variable, the story state, a quest, rumor, reputation, blessing, curse and gold request, and the slot of another object's point a change script or a call script ex callee wrote apply at their line (IAT13); the interpreter's `Flags`, `GlobalVariables`, `PcVariables`, `PcFlags`, `GlobalQuests`, `Quelled`, `Learned`, `Blessings`, `GoldChanges`, `Slots` and `SlotWrites` are not written for them. What applied at its line stays when the run is later refused.
- A damage (60), unresistable damage (138), heal hit points, heal fatigue, heal poison, attack, add effect and remove effect apply at their line under the same guard (IAT14), by the paths the finish uses (`ApplyObjectState`, `ScrEffectApplier.ApplyEffectChanges`); the deaths, break scripts and AI notices a damage raises therefore run before the next line, as the original's (CP6). Neither keeps an interpreter overlay set.
- An adjust stat (89: the PC's alignment, an NPC's base alignment) applies at its line under the guard of IAT13 (IAT15), through `ScrEffectApplier.ApplyState` with `AdjustNpcStat`; a later read of the stat is the host's, and the interpreter's `AdjustedStats` is written only for one left collected.
- Dialog and dialog call runs of the dialog host (`AreaScriptHost.RunOptions`) apply the same groups at their line through the shown map's use host (IAT16); a run refused after something applied stores its own slot. Cast, give spell mastery, transform, teleports and the dialog action stay collected.
- The plain object points of the use host (use, trap use, examine, catching and caught thief, will KOS, leader sleeping, danger, combat pass, leader killing, unlock, raise) run as immediate runs too (IAT17, `ObjectImmediateRun`); the nesting points (dying, bust, destroy point, taking damage, hit and the other combat points) do too (IAT18); item use of the use host (`RunItemUse`) does too (IAT19), and so does the hero's thrown item (IAT20, `BeginThrownRun`: lines before its transform apply at their line, the transform and what follows are the thrown host's); the narrow slide host applies its script stores, its only effect group, at their line too (IAT21, `AreaSlideScripts.RunNarrow`); the session-level item host applies at its line for its examine run (IAT22, `ISessionItemScriptHost.BeginImmediateRun`, `ItemScriptRuns.AtLine`) and still plans every run of a move except the hero's equip, take-off and rewield (IAT23: the move is applied first, then its scripts run at their line), the original finishing the move before its scripts run; so do the hero's gives, sales, takes, pickups, NPC pickups, drops and grid moves (IAT24, the gate first, the move, then wield off, remove item and insert item at their lines, a refused move keeping the gate's effects); the throws, created-item, pile, gold and critical moves and the removal runs of destroys wait for the same order (#4397).
- **NOT READY:** every other effect of these runs (stop attacking, cast spell and the rest) is applied after the run, with the interpreter's overlay sets standing in (IAT8, #4094); the overlay sets of the story groups stay in the code for the other hosts and for a write the use host leaves collected.

## Stack budget of nested runs (ARC-SCRIPT-4475)

A nested run keeps its frames on the calling thread's stack, so the depth bounds (`MaxCallDepth` 16, `ScrNestingPolicy.MaxDepth` 16) only help while 16 levels fit the stack. Measured on the owner's Mac (arm64, .NET 8, `DOTNET_JitDisasm` frame sizes and stack addresses at each `IScrHost.Script` lookup of a self-calling script):

| Path, per nested level | Before | After (Debug / Release) |
| --- | --- | --- |
| Call script or call script ex (`Run` → `Action` → `Call` → `Run`) | 34.7 KB Debug, 28.2 KB Release | 2.7 KB / 2.1 KB |
| Host-nested triggered script (`RunUse` → `RunObject` → `Execute` → `Run` → `Action` → at-line apply → host → next `RunObject`) | about 29 KB Debug, 25 KB Release (sum of the frame sizes of the traced methods) | unchanged: `Action` stays on the path (about 25 KB Debug, 24 KB Release of it) |

`ScrInterpreter.Action` dominates: its many cases merge into one frame of about 25 KB (Debug) or 24 KB (Release), against 8 KB / 4 KB for `Run` (before its result building moved into `Finish`) and 0.8 KB / 0.2 KB for `Call`. The cause of the #4461 overflow was 16 levels × 34.7 KB = 555 KB on the Debug test host's thread. Two changes:

- Call script and call script ex no longer run inside `Action`: `Run` hands them to the small `CallAction`, and the run's result is built by `Finish`, so a call level costs about 2-3 KB (16 levels about 43 KB in Debug).
- `ScrStackBudget.HasRoom` (`RuntimeHelpers.TryEnsureSufficientExecutionStack`, about 128 KB left) is checked with the depth bound by `Call`, `CallEx` and `ScrNestingPolicy.Check`; a thread whose stack is too small for the chain refuses the next level as the depth bound does (`CallDepth`, `DepthBound`) instead of overflowing. This covers the host-nested path, where 16 levels take about 450 KB, on any stack. Nothing is refused on a normal stack: the depth limit and the set of refused scripts are unchanged.

The game's frame thread is Godot's main thread (a large stack, not measured here); the tests run on a 512 KB thread, and for the budget at a point where that thread has about 64 KB of room left (`ScrObjectVariableTests`: a smaller thread is no sure bound, because Linux may give it the larger stack of an ended one, ARC-DEV-5845). `ScrNestingPolicyTests` uses a 192 KB thread, the only small one of its test project.
