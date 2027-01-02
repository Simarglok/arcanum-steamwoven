# Walking, running and window jumps (ARC-WORLD-020, ARC-WORLD-021)

Status: delivered in the Terrain Viewer `area` mode. Rules come from the
[locomotion research](../research/locomotion-evidence.md) (ARC-RES-047); this note
states what the project implements and what it leaves out.

## Model

- A step is a walk or a run. The gait is a property of the step, chosen by the host
  when the step is admitted; the [grid movement runtime](grid-movement-runtime.md)
  does not change (its `MovementAction` stays Idle/Walk and every step keeps one frozen
  duration).
- `GaitTiming` (viewer Core, `ActorGait.cs`) gives the exact duration of one step per
  gait and direction: frames per cycle × frame time ÷ tiles per cycle, where the frame
  rate follows Speed (research L6; Speed 8 gives the middle value as in the original,
  anomaly LA1) and the tiles per cycle are the ART's frame offsets projected on the step
  (L7). The fixed diagnostic human at Speed 8: walk 29/53 s (547 ms) per axis step and
  58/75 s (773 ms) per diagonal step, run 25/149 s (168 ms) and 4/17 s (235 ms). This is
  a per-tile average, not per-frame parity (research U1).
- `AreaGridSession` takes `Timing` and a `Gait` callback. With timing, each permit uses
  the gait's duration and names it in its provenance (`GAIT_RUN` / `GAIT_WALK`);
  without timing every step keeps the fixed duration as before.
  `DiagnosticGridActor.Configure` gives a session its timing only when the caller passes
  no explicit duration, so tests with literal durations keep them.
- The presentation draws the run ART for a step whose permit says `GAIT_RUN`
  (`ActorDiagnosticAction.Run`), the walk ART otherwise; the action clock restarts when
  the drawn action changes and stays continuous otherwise. Run reuses the walk facing
  table (groups `[0,7,6,5,4,5,6,7]`), not independently verified. An HD pack without run
  frames draws those frames Legacy (the HD fallback).
- The AREA view loads `ActorDiagnosticProfile.HumanFixedArea`: the HumanFixed idle and
  walk resources plus the run ART (animation 6, resource1 ordinal 2671, 8 × 10 frames,
  20 fps; numeric metadata commitment `39f2a93d…`), 105 keys, 889,656 RGBA bytes (150 keys with the
  ARC-WORLD-021 vault, below); the
  AREA publication refuses a profile without the run or vault resource. The stride constants are
  checked against the installed ART's frame offsets (opt-in test). The WORLD diagnostic
  and its closed RENDER-006 human validation keep the 55-key `HumanFixed`.
- Companions: a follower's run after its leader has one gait to its end ([follow rules](companion-follow-runtime.md#follow-rules-arcanumsimulationparty)) and
  steps at that gait's duration; it steps with its own body's stride
  ([below](#the-bodys-own-stride-arc-world-5468)).

## Controls (research L1–L4)

| Input | Effect |
| --- | --- |
| Palette **Always Run on/off** | The original's Always Run option; saved as the `always run` line (0 or 1) of the one settings file `user://arcanum.cfg` ([settings file](../rendering/terrain-viewer.md#the-one-settings-file-arc-ui-1130); `ALWAYS_RUN_TEST_PATH` names a settings file for tests; automated runs save nothing). |
| **Num Lock** (fresh press) | Flips the always-run lock used while the option is off (the original reads the Num Lock state; the viewer starts it off). |
| LMB on the ground | Walks, or runs when always-run is in effect (option on, or option off and Num Lock on). |
| **Ctrl**+LMB on the ground | Runs once with the option off; walks once with the option on. On macOS a physical Ctrl+click arrives as a right press with Ctrl held and is taken as Ctrl+LMB. |
| LMB on an object (talk, use, pick up, loot) | The approach always runs (the original's behaviour, LA3). |
| An item from the item cursor on an object out of reach | Runs, as a click on an object ([R6718-1](../research/ledger/ARC-WORLD-6718.md)). |
| A theft, a lock, a healing kit on somebody else | Runs or walks by the option, Num Lock and Ctrl, as a click on the ground. |
| A trap device on a tile | Steamwoven: as a click on the ground. Original: walks (`TileUseWalks`). |
| Gamepad stick | Walks, or runs when always-run is in effect (no Ctrl). Since ARC-DEV-147 (MIG13 S10c), in an AREA session with a hero host, a held walk of the goal table (see [the goal table](../architecture/goal-table.md#the-s10c-read-of-the-executable)): a tile eight cells ahead, asked again every 250 ms and when the stick turns, the gait read again at each ask; [round small obstacles](#the-held-stick-arc-gpad-6790). |
| Gamepad stick while the [gamepad interface](../input/controller-schemes.md#the-sticks-in-the-world-arc-gpad-6596) is chosen | The stick chooses the gait itself, whatever Always Run and Num Lock say (`WalkRequest.Runs`), and a new choice is asked at once. Unlike a walk click it also slows a run under way: the run loses its run flag and its goal 4 becomes goal 3 at the same node (`GoalRun.Slowed`), because goal 4 sets the flag again at each new plan. Load, prowling and fatigue decide after that as for a click; under the Original rules an overloaded hero therefore runs from the stick's second ask on, as from a second run click (`OverloadedRunnerRunsOn`). |

The gait is set when a route or approach starts ([the gamepad's stick](#the-stick-within-a-tile-arc-gpad-7024) alone changes a step under way); clicking the same goal again with
another modifier changes it for the next steps (the original also updates the running
goal). The controls act only in `area`: in `world-diagnostic` Num Lock stays a
reserved key and the palette row says it is unavailable. The HUD and the palette show
the option, the Num Lock state, what the next click does and the current gait. Mac
keyboards have no Num Lock key; the palette option works everywhere.

## Window jump (ARC-WORLD-021)

- Data: on whole-map step evidence ([ARC-WORLD-018](area-step-assessment.md#whole-maps-arc-world-018))
  a cardinal step across a window wall piece (10, 13, 14, 17–19) is Open with reason
  `WINDOW_JUMP` and `AreaStepAssessment.WindowJump` naming the window, unless the
  window portal on that edge or anything else decides it (research W1–W3). Diagonal
  steps across a window stay blocked. A window portal that blocks (jammed, held,
  always locked) or is Unknown still decides; `WindowJump` names the window on those
  results too, so the companion overlay, which can open a step whose only gap is a
  moved record, keeps it a jump. Pinned profiles (the Crash Site exterior and cave)
  keep the Legacy rule: an opening piece stays Unknown.
- Route: `AreaRouteSource.ExtraCost` charges 50 for a window step; the straight attempt
  never takes it (research W7).
- Viewer: a window step takes the vault time, 9 frames × 125 ms = 9/8 s (the ART rate,
  no Speed scaling), whatever the gait, and its permit says `GAIT_VAULT`; the actor
  draws the vault ART (animation 13, resource1 ordinal 2677, 8 × 9 frames, 8 fps,
  commitment `e4f5ddec…`), played once over the step. `HumanFixedArea` (renamed from
  `HumanFixedRun`) now has 150 keys, 1,259,440 RGBA bytes (195 keys, 1,705,144 bytes with the ARC-COMBAT-005 attack). The anchor moves linearly
  across the step and the cell commits 125 ms after its start, at the vault's action frame (ARC-AI-5777, [R5777-3](../research/ledger/ARC-AI-5777.md)); the next step resumes the gait; two vaults in a row each play from the
  first frame. A follower's and an NPC's window step takes the time of its own vault ART and is
  drawn with it. A body whose art jumps none (a unique NPC, an animal; `WindowJumpRules.MayJump`) meets a window as a wall in its
  plan and its steps (`AreaOccupancy.WindowsBlock`).
- Under Original the jump costs no action points, passes a trap on the far tile, and ends the whole walk when it is the
  last step of the stored path (8 steps at most); Steamwoven treats it as any step. Whoever is paralysed or stoned in the
  middle stands on the tile it is on, in both ([R6352](../research/ledger/ARC-AI-6352.md)).
- Where to see it: map mode ([ARC-RENDER-017](../rendering/area-map-mode.md)), for
  example `./arcanum map "fal'kins maze"` or `"vendigroth underground"`: the two complete
  interiors with window-jump steps reachable from their starts (22 directed steps). The
  Crash Site exterior and cave have none (the windows near the start are jammed,
  research D3–D4). The window portal's lock follows the portal's door rule, which since
  ARC-RES-049 lets a locked window through only for a step leaving a building as the
  original's traversal and jump goal both see it (research W3, ledger LV1–LV5); the
  recount left the start-map census and the 22 interior steps unchanged.

## Not implemented

Fatigue and encumbrance are not modelled, so running is never refused (L5) and costs
nothing; turn-based AP and the combat-mode fatigue counter (L9) wait for the combat
round. No Shift-click flag. Parity NOT_VERIFIED.

Since ARC-UI-039 the timing is the hero's body's ([hero body](../rendering/actor-visual-contract.md#hero-body-arc-ui-039)):
its walk and run strides, and 4 more frames per second for a dwarf or halfling body (ledger HB2, 0x437990 asks the art id's body).

## Pace by Speed (ARC-WORLD-5458)

The pause between two frames of a walk, a run or a stealth walk follows the walker's effective Speed, for the hero, the companions
and the NPCs alike (0x42EE90 and 0x437990, ledger [WP1 to WP7](../research/ledger/world.md#walking-pace-by-speed-arc-world-5458)). A frame covers the same way at any pace.

- `WalkPaces` (Arcanum.World) reads the pace: the effective Speed with haste, slowing, the overload effects 158, crippled legs and
  Tempus Fugit in it; the shrunk spell flag, which doubles the pause after its limits; the four elemental body flags, which play the ART's
  own rate. `GaitTiming.Paced` gives the body's timing at it, built once per pace.
- The pace is read when a tile step is admitted (`AreaGridSession.Pace`, `AreaAiHost.BeginStep`), so a frame without a new step reads nothing.
- The drawn frames take the pause of the step under way (`GaitTiming.FrameMs`, `AreaAiMover.FrameMs`), so they stay in step with the slide,
  and a step at another pace goes on from the frame shown.

| Speed | walk frame, ms | run frame, ms | stealth frame, ms | ten tiles walking, s | ten tiles running, s |
| --- | --- | --- | --- | --- | --- |
| 1 | 142 | 111 | 250 | 13.4 | 3.7 |
| 8 | 58 | 50 | 100 | 5.5 | 1.7 |
| 20 | 40 | 38 | 71 | 3.8 | 1.3 |
| 30 and more | 33 | 33 | 62 | 3.1 | 1.1 |

(The human's stride along an axis; a diagonal tile takes 1.41 times as long.)

**Bounded.** A changed Speed shows at the next tile step: the original recomputes the pause at the end of the present frame after a change
that refreshes it, and only at the next path after Tempus Fugit, crippled legs or a body flag (WP6). Turn-based steps cost the same action points. The headless quest kit's hero keeps its fixed step.

## The body's own stride (ARC-WORLD-5468)

An NPC, a companion and a created critter step with the ARTs of their own body, as the hero does (0x43F7F0 adds each new frame's own offset to the body, whoever walks and whether or not it is seen):

- `AreaCritterArtFiles.Timing` gives the timing from the strides of the walk, run and stealth ART of the art id the body has now (`AreaNpcWornArt.Now`) with the weapon and shield it shows, so an NPC that
  walks after the shown map window left it keeps its own time ([#6307](https://github.com/Simarglok/arcanum-steamwoven/issues/6307)). Of each file only the header and the frame table are read, once. A
  critter art of body 1 or 2 has its 4 frames a second more. A body without a run or stealth ART takes the stride of its walk at the gait's own rate, as it is drawn.
- It is asked at each step (`AreaAiSharedPorts.BodyTiming`, `AreaCompanionGroup.TimingOf`), so other armour, another shown weapon or a polymorph counts from the next tile. The
  step under way keeps its duration, and the grid keeps the timing it was admitted with for the drawing.
- An ART that does not read keeps the human timing; an ART without a stride keeps the human's stride for its gait. The original walks such a body on the spot and it never
  arrives: of the installed walk ARTs these are the unique NPC bodies `ghmst`, `Kr1uw` and `Kr3uw`.
- The body's ARTs are read up to 4 MiB (`AreaArtArchives.MaxArtBytes`, ARC-WORLD-5520), for the move, attack, fallen and created critter loads alike; a larger one is a typed
  refusal (the timing, which reads no pictures, does not need it). 15 installed body ARTs are over 1 MiB, the largest 2,007,483 bytes (`SHMuw`, standing), and 112 placed critters have one of their 7 bodies
  (`LargeBodyArtCensusRealDataTests`, opt-in).

| Installed body, Speed 8 | walk, part of the human's time a tile | run |
| --- | --- | --- |
| human, elf | 1.00 | 1.00 |
| dwarf, gnome, halfling (Magnus) | 1.26 | 1.25 |
| the same bodies as unique NPC arts (no 4 frames) | 1.56 | 1.53 |
| `rat` | 0.47 | within a third |
| `air` | 0.45 | the walk's stride |
| `bun` | 0.59 | 1.66 |
| `pig` | 1.71 | 2.82 |
| `spq` | 2.18 | 3.43 |
| `chk` | 2.83 | 7.98 |

(The other bodies beyond a third: `AreaBodyStrideTests.InstalledWalkArtsAndTheirTileTimesAgainstTheHumans`, opt-in.)

A stealth walk is drawn from the file that times it: the ART of the weapon and shield the body shows ([#6340](https://github.com/Simarglok/arcanum-steamwoven/issues/6340), `AreaBodyMoves.Showing`), empty hands out of combat mode and
the wielded weapon in it ([when both hold](../research/ledger/ARC-RENDER-6340.md)).

**Bounded.** The original looks for the bare stealth ART of a body only (0x41CE60): when it exists and the one of the shown weapon does not, it draws its "bad art" picture. Here the ART without the shield, then the bare one is drawn and timed.

## Checks

- `ActorGaitTests.AWindowStepIsAVaultWithItsOwnTimeArtAndRouteCost` (synthetic
  whole-map window: vault permit and drawn action, the next step's gait, route cost and
  the blocked diagonal); `RoutePlannerTests.AWindowStepEndsTheStraightAttemptAndCostsFiftyInTheSearch`;
  `AreaWholeMapStepTests` (Data rule, window with a portal or blocked destination on
  the same step; opt-in census: 22 directed window-jump steps in 2 interiors);
  `ActorGaitTests.TheCompanionOverlayKeepsTheWindowJump`, `AVaultRightAfterAVaultPlaysFromItsFirstFrame`.
- Map-mode native smoke: `ARC-WORLD-021 native-smoke vault PASS` after the map stage (the
  first Open window step reachable from the spawn; the stick steps across, the permit is
  the vault, the vault ART is drawn mid-jump, the actor lands on the far side;
  `ARC_AREA_VAULT_CAPTURE=PATH.png`); observed on `fal'kins maze` (735,474)→(735,473) and
  `vendigroth underground` (2074,2021)→(2073,2021). A map without one prints
  `native-smoke vault NO-WINDOW`.
- `ActorGaitTests` (frame rate by Speed, exact durations, run resource only in the AREA
  profile, run permits and the drawn run action, fixed duration without timing) and
  `AreaCompanionTests.AFarCompanionRunsAndANearOneWalksWithGaitTiming`.
- Viewer self-test, stage `AreaGrid`: case `gait` (a plain click walks, Ctrl runs, also in the
  macOS right-press form, Num Lock's key makes a plain click run, and with the palette's Always
  Run on a plain click runs and Ctrl walks). An object approach: `HeroRequestsTests`.
- `ActorGaitTests.StridesAreTheFrameOffsetSumsOfTheInstalledArt` (RealData, opt-in
  `ARC_AREA_ORIGINAL=1`, `ARC_AREA_RESOURCE1`).
- Native smoke on the installed original: `ARC-WORLD-020 native-smoke run PASS` (Ctrl
  click runs 9 steps in 1.578 s with the run ART drawn, a plain click walks back in
  5.151 s, Num Lock makes a plain click run; `ARC_AREA_RUN_CAPTURE=PATH.png`).

## The held stick (ARC-GPAD-6790)

A stick pushed once and held walks the hero until it is let go. The original has no stick, and its held left button walks
a straight line only, so all of this is Steamwoven's own, for the stick alone and the same in both rule modes (decision of
the coordinator, 2026-12-30). The walk of the mouse and its held button are as they were.

- **Round an obstacle** (`HeldWay`). While the step ahead is free the hero goes straight. When it is shut he takes the
  shortest way of at most 8 steps past the obstacle, each at most 90 degrees off the stick, and then goes straight again.
  Past it means two cells further on, with the next step free. Without such a way he slides along by 45 degrees (a wall
  under a slanted stick), or stands (a wall he pushes at squarely, a corner). No step loses ground, so he enters no cell
  twice; after a step straight aside he keeps to that side until he won ground, and waits if somebody shuts it. A step aside crosses no window and no closed door and enters no known trap and no fire.
- **A door.** He goes round no closed door: with one on the pushed edge, or on either edge of a diagonal push, he stays.
  A pad's stick opens it (`StickDoorPush`, [the stick at a door](../input/controller-schemes.md#the-stick-at-a-door-arc-gpad-6789)): that rule is asked before the look, and no way he looks for leads beyond a shut door.
  A look runs no unlock script (`AreaPortals.Seen`): a closed door that has one counts as shut; only the step he takes asks it.
- **When it asks** (`HeldStickWalk`): at a push, a turn or a change of the gait, every 250 ms, at each cell where the way
  turns, and, while he stands, 100 ms after the last look when a step is free. So a walk that a refused step, a script or
  a window ended starts again by itself.
- **No forced tile.** Under the Original rules a retargeted walk goes one more tile straight on
  (`RetargetWalksOneMoreTile`), and one off its tile's centre begins along the facing. The stick's walk does neither
  outside a round: that tile may be the bush he turns aside from. The mouse's walk does, as before.
- **In a round** he goes straight and only the clock asks, since every new way costs a step's points.
- **The gate of the world's input.** After a break the game makes (the map's window moved, a window closed, another
  program was in front) the buttons, keys and triggers must rest for two frames, a stick need not
  (`InputStateReducer.Quarantine`).

### The stick within a tile (ARC-GPAD-7024)

A stick on its way to the edge passes the walk's part for some frames, and a step keeps the time it was admitted with, so a full push walked one whole tile first (547 or 773 ms at Speed 8). Now the gait
the stick chooses holds from the frame it is chosen in. Only for a stick that chooses the gait itself (`WalkRequest.Runs`), outside a round, the same in both rule modes; the original has no stick.

- **The step under way** goes the rest of its way at the new pace (`MovementRuntime.Repace`, `HeroAdapter.PaceStep`), from walk to run and back. It is the same step: its cells, its entry half way, and everything asked when it
  began (the charge, the traps, the occupants, doors, scripts) stay, and nobody is asked twice. So a tile begun as a walk and ended as a run counts as a walked one for fatigue in combat mode, and the other way round.
- **The body** stays where it is (its place is kept to 1/4096 of a tile), and the ART of the other gait goes on from the same part of its cycle (`AnimationTimeline.GoOnFrom`).
- **The table's walk** waits for the end of the step; that wait moves with it (`GameSessionOwner.PaceGoalStep`), also for a step that is given and not begun. Without this he would stand after the quickened tile. The body's
  step and its pace are not saved; the hero's run is, with the time it comes due, as before, and plans again after a load.
- **Which push runs** (`PadGait`): still from 0.8 on, and a walk again below 0.7. A stick that moves outward from rest without a stop and faster than 3 whole pushes a second runs from 0.7 on. A run
  is kept while the stick moves inward so fast: it is most likely let go, and the last tile is then not walked. So an ease from a run to a walk takes effect when the stick rests: when its push has not
  changed for more than 25 ms, since a game that draws faster than the pad reports sees some pushes twice.
- **Not changed:** a stealth walk, a window jump, a step in a round, a step of the mouse's walk, a companion or an NPC. A change of Speed still shows at the next tile.

No recording of a real pad is in the repository. With the deadzone as delivered a push of 1 to 6 frames at 30, 60 and 120 frames a second runs within 100 ms of its first frame past the deadzone; the slowest, 200 ms from rest to
the edge, needs exactly that. Checks: `StickPaceTests`, `RepaceTests`, `PadGaitTests`, the stage `stick-walk`.

### The line of the stick (ARC-GPAD-7025)

The option **Stick Walks** on the page Gamepad (`stick way` in `arcanum.cfg`: 0 *8 directions*, 1 *Any angle*; two more values [glide](#the-body-that-glides-arc-gpad-7026)) is off until the owner has compared both. On, the hero goes where the stick points: the cells stay the rules' own, and
he mixes the steps of the two directions beside the stick, as a line is drawn on a raster. For the gamepad's stick with the gamepad interface only, outside a round, the same in both rule modes; the original has no stick. The walk of the mouse, of
the keys, of the NPCs, a round and the save know nothing of it.

- **The angle is the screen's.** A tile is 80 points wide and 40 high, so the slanted steps lie at 27 degrees. With the option off a stick at 45 degrees walks along them, 18 degrees beside where it points.
- **Each step** (`StickCourse`) is the one after which the way really gone lies nearer to the line, measured in points across it, so the different lengths of the steps count. On free ground he is never more than 22 points (half of
  what the two steps lie apart) beside the line: at most 5 degrees after ten tiles. What an obstacle put him aside counts as no more than that, so at most one step makes up for it. A new push, and a turn into another pair of directions, begin a new line.
- **Straight.** Within 4 degrees of one of the eight directions he goes straight, and one that goes straight leaves it beyond 5, the most the criterion allows. Chosen by a count over all 360 angles in `StickCourseTests`, without a recording of a real thumb.
- **Which way he faces** (`DiagnosticGridActor.KeepFacing`): the nearer of the two directions, on every step, and he stands so when the stick is let go; only a stick 5 degrees past the middle between them turns him, which a thumb that trembles by
  3 degrees does not. It is the one rotation the rules, the save and the target of the pad read. After two steps in a row that an obstacle forced on him he faces his steps, and so along a wall. The first step after the stick is let go may still be drawn with the kept facing, also when a click gave it, and the tile straight on that Original takes before a turn goes along it.
- **Obstacles.** Where the line's step is shut he takes the other one of the two; neither leads into a known trap, a fire, a window or a closed door, since he points at none of the two. Where both are shut he looks for [his way](#the-held-stick-arc-gpad-6790)
  from the direction he faces; before a known trap or a fire he stands then, and a window he faces he jumps. Only a stick straight at a trap leads into it, as with the option off. The push at a door and the walk through an open one go by that direction too.

He stands in the middle of a tile, unless his body [glides](#the-body-that-glides-arc-gpad-7026). Checks: `StickCourseTests`, `StickPaceTests`, the stage `stick-walk` (with `ARC_STICK_COURSE_CAPTURE=PREFIX` it saves the pictures).

### The body that glides (ARC-GPAD-7026)

The two gliding values of the option **Stick Walks** (`stick glide` in `arcanum.cfg`: 0 or 1; off until the owner has compared both) draw the hero's body apart from his cell (`HeroGlide`). Only for the gamepad's stick with the
gamepad interface, outside combat mode and a round, the same in both rule modes; the original has no stick. The mouse's walk, companions, NPCs and foes stay in the middle of their tiles.

- **One source.** `DiagnosticGridActor` adds the offset to its three readers of the picture: `Placement` (body, shadow, ring, hover and click test, light, sorting), `DrawnOffset` (texts over the head) and `FootAnchor` (camera). The rules read the
  cell: reach, sight, doors, traps, points, scripts. The light a check reads leaves the offset out (`WithoutGlide`), and the save holds the cell only, so after a load he stands in the middle.
- **Let go** the step ends at once (`AreaGridSession.StopHere`): on the cell he leaves before the half of the way, on the one he enters from there on. A step onto a tile with a trap, a script or a jump point, or into
  another sector, is finished: those run when a step begins, so one given up would run them again. The body runs out within 120 ms, 14 points at most, and
  stays inside that tile. Ice asks as on arrival; the jump through a window is finished too. The keyboard walks him to the middle of a tile as before.
- **The next push** goes on from there: the part of the way that lies behind him already is taken off the step's time (`GoAhead`), the rest is made up for while he walks, never by a way back.
- **Under way** the body follows the stick's line, not the middles of the tiles: with a steady stick and "Any, gliding" it has no turn at all, with one that is turned at most 22 degrees in a sixtieth of a second. Along the line it still goes faster and
  slower, up to 2 times, because a step to the side covers 80 points in the time of 40 up or down.
- **Beside a shut cell** (a wall, a closed door, a body, a window) he stands at most 0.2 tiles off the middle on that side, else 0.48, looked at ten times a second. Under way his foot never enters a shut cell: it slides along its edge.
- **To the middle** within 120 ms, without a step, a point or a wait: when a fight begins or he talks, uses, attacks, casts or falls.

Checks: `HeroGlideTests` (the numbers above), the stage `stick-walk`; with `ARC_STICK_GLIDE_CAPTURE=PREFIX` it saves pictures and the way.

### An order while the stick is held (ARC-INPUT-6847)

The last thing the player asked of the hero wins (decision of the coordinator, 2026-12-31; the original has no stick, and both rule modes do the same).

- **What takes him from the stick.** A click or a touch on the ground, on a thing or on somebody, a button of the pad that sends him
  to its target, a throw, a skill or a thing used on something he has to act on himself, and the stop (a right click). The stick's walk, or its use of a door, ends as a run
  of its own (`HeroAdapter.EndSteering`), so the walk to the click finds its way round obstacles and has the gait of a click; a step
  that began is ended first. In a round the press is therefore not turned away because of the stick's walk. A press that sends him nowhere
  (with Shift on the ground, one the world does not take, the Alt pull) changes nothing, nor does what is done at once from where he is
  (a disarm, a thing used in reach) or a cast: it holds the stick only while it plays.
- **The stick is silent** after that (`StickSilence`) until it was let go and is pushed again by at least 0.2 of its way, or until it is turned
  by 45 degrees or more from where it was at the order while it is pushed at least half way. 45 degrees are one of the eight
  directions: a thumb that shakes on the border between two of them is no turn, and every such turn is another direction. The two pushes keep
  out the angles of a stick on its way back to the middle, and one that swings past the middle or trembles there.
- **Letting it go** ends only a walk of its own. A window, a talk, a fall or a change of the map in between does not wake a silent stick, but one let go under
  a window was let go. An order given in a window silences the stick that is pushed at that moment.
- **The other way round** the stick wins too: pushed while a mouse button is held, it takes him from the walk of the button, whose repeats end until the next press.

### When a held stick does not go on

A stick still held does not carry over, as before, after:

- a page, a question, a talk or the slots of the gamepad interface, which use the stick themselves (`ViewerPad.Sticks`);
- the start of the hero's turn, where the stick moves the marker;
- a pad that was connected, lost or taken in hand, a change of the input settings, a reset or reload of the scene;
- anything else held with it: a button or a trigger held through the break must be let go, the stick not.

After a load, a change of the map and a window of the Original controls it goes on.

Checks: `HeldWayTests`, `HeldStickWalkTests`, `HeldStickRestTests`, `StickSilenceTests`, `HeroRequestsTests`, the cases `stick-takeover`,
`click-before-stick-release`, `stick-after-click` and `stick-over-held-button` of the self-test's area grid, the stage `stick-walk`; with `ARC_STICK_WAYS=N` the
stage holds the stick over long ways and names every stand of more than 0.3 s.
