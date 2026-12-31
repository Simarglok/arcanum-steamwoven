# Real-time combat runtime

Status: **Implemented bounded component**, ARC-COMBAT-004 (2026-10-17). Slice 4 of the
[combat core research](../research/combat-core-evidence.md#proposed-implementation-slices-project-policy-not-accepted)
(ARC-RES-030, C1–C5): the per-critter combat mode with its toggle, exit gate and turn-based switch, the attack
animation's cadence in real time (rate from Speed and weapon, pause from weapon speed, the action-frame hit, the pistol,
rifle and bow repeat shot), the auto-attack repeat, and the fatigue charge of running in combat mode. The rules are pure
functions in `Arcanum.Simulation.Combat.RealTimeCombatRules`; combat mode is a domain of the
[game session](game-session-runtime.md) (snapshot schema 15, now 16); the AREA viewer toggles it with the original R key, and a
right click leaves it (ARC-COMBAT-022).
Requirements: [FR-COMBAT-001](../requirements/combat-magic-tech.md#fr-combat-001) (mode and switching),
[FR-COMBAT-012](../requirements/combat-magic-tech.md#fr-combat-012) (the auto-attack part) and
[FR-RUNTIME-003](../requirements/world-travel-runtime.md#fr-runtime-003) (the attack's action frame runs its hit once). The hero's attack in the viewer is
[ARC-COMBAT-005](hero-attack-runtime.md); AI and NPC fights are not part of it ([Not ready](#not-ready)).

## Evidence

- The original's functions, read first: the combat functions (toggle, exit gate, turn-based switch, auto-attack
  setting, the combat init 0x4B1D50), the animation functions (attack begin and update, the Speed-scaled rate, the frame
  pause, the attack and attempt-attack goal tables and their runner, the auto-attack check, the run step), weapon speed,
  the fatigue write, the in-game combat-mode key, and the dialog, sleep, world-map and teleport paths that leave combat
  mode.
- The retail 1.0.7.4 `Arcanum.exe` (SHA-256 `9bd80511…78d52`), read statically by two independent readers per the
  [original executable check](../research/original-executable-check.md); the rows RT1–RT13 are in the
  [verification ledger](../research/ledger/combat.md#real-time-combat-arc-combat-004). The original does
  what that first reading describes except in three places: the `auto attack` default is "1" (RT6), Speed 8 gives the
  middle rate (LA1, RT10) and the attack start clears invisibility for an attacker that is not the local PC (RT8). None
  is a bug of the original, so there is no rule-mode switch. The game view's right release (ARC-COMBAT-022) is in
  [Right release](../research/ledger/combat.md#right-release-arc-combat-022) (RR1–RR5, two readers, no anomaly).

## Rules (`RealTimeCombatRules`)

| Rule | Value |
| --- | --- |
| Toggle | a dead critter skips every refusal; else stoned and paralysed refuse, stunned refuses leaving, inactive (unconscious, stunned, paralysed, stoned) refuses entering, an NPC in its concealed animation refuses (`ToggleRefusal`) |
| Right release | the game view's mouse right release for the local PC (ledger [RR1–RR5](../research/ledger/combat.md#right-release-arc-combat-022)): nothing for an inactive PC or one lying knocked down; in combat mode the toggle (so leaving through the exit gate) when the PC runs no animation or its first one is a fidget; out of combat mode the end of a concealed PC's concealment when it runs no animation; never entering (`RightRelease`) |
| Exit gate | out of combat mode or not active: open; attempting an attack: closed; an active, fighting NPC in the vicinity with the critter or one of its followers as combat focus: closed (`CanExitCombatMode`) |
| Attack rate | ART rate for a non-critter ART, a body-of-element spell or a weapon slot without an entry; else (middle, low, high) per slot: attack unarmed/sword 15/7/23, dagger/bow 10/6/14, axe/mace/two-handed 14/8/20, pistol 8/3/12, rifle 6/3/10, staff 12/8/16; low attack unarmed 13/8/18, dagger/bow/staff 10/6/14, sword 14/8/20, axe/mace 11/7/15, pistol/rifle 6/3/10, two-handed 13/9/17; Speed < 8 `low + Speed·(middle − low)/8`, 8 the middle, < 30 `middle + Speed·(high − middle)/30`, else high; no dwarf or halfling offset (`AttackFramesPerSecond`) |
| Frame pause | `clamp(1000 / rate, 30, 800)`, then `− 10 × (weapon speed − 10)` and clamped to 30..800 again; weapon speed is `TurnBasedRules.WeaponSpeed` (10 unarmed) (`AttackFramePauseMs`) |
| Playback | the start shows frame 0 and marks the action for action frame 0; updates follow at once and then one pause apart: a stoned, paralysed or stunned attacker or a shown last frame ends it; the frame before the action frame marks the action; the update that shows the action frame runs the hit once (the host first checks range and line of fire, else `Abort`); frame `f ≥ 1` appears at `(f − 1) × pause`, the end one pause after the last frame (`Begin`, `Update`, `Schedule`). An action frame past the last frame (RT13, ARC-COMBAT-5606) hits on the last frame in Steamwoven and never in the Original setting, where the paid swing plays to its end (`AttackClip.Of`, `AiAttackSwing.NoHit`) |
| Repeat shot | in real time, a pistol or rifle two frames after the action frame, or a bow on it, goes back three frames and turns to the target while it has ammunition, the attacker is a PC or an NPC not backing off and the target is valid: another hit every four pauses. Node 4 of the attempt attack goal, for the hero, companions and NPCs (`FireOn`, `FiresOn`; [R6797](../research/ledger/ARC-COMBAT-6797.md)); a frame of the test that is the last frame ends the swing instead |
| Auto attack | the goal starts again on the same target 5 ms after it ended for a PC in combat mode with the `auto attack` setting, no round, a target neither destroyed, off, dead nor busted, no stop flag, no non-lethal flag and no boomerang in flight (`Repeats`, `RepeatDelayMs`); the setting's original default is on (`AutoAttackDefault`), turn-based off |
| Attack sound | a critter's attack start rolls 1..4 and plays its attacking sound on 1 (`AttackSoundSides`; a draw a host must make for seeded parity) |
| Run charge | every fifth run step in combat mode (×4 fatigue-limiting, then ÷4 at least 1 draining) adds 1 fatigue damage to the hero, a companion or an NPC; the count starts again with each planned segment of at most 8 tiles, a retarget counts one step more and carries it on (ARC-COMBAT-5395); a runner without fatigue walks (`RunChargePeriod`, `RunStep`, `RunSegmentTiles`, `LifeRules.ChargeFatigue`). The count is not saved |

Project guard: a repeat shot that would go before frame 0 (a bow with action frame below 3, a gun with action frame 0)
does not happen; the original would set an out-of-range frame.

## Session API (`GameSessionOwner`)

| Entry | Contract |
| --- | --- |
| `QueryCombatMode(combatant)`, `QueryCombatModes()` (test seam) | The hero's flag (false without a hero) and the NPCs in combat mode. |
| `SetCombatMode(expected, combatant, active, context)` | The source's activate/deactivate: NoChange when already so, else the toggle; a rule refusal is NoChange with `SessionCombatModeRefusal`. An NPC needs `context.Facts` (its stoned and paralysed traits are read from them); `context.Concealed` is its concealed animation. The hero entering with `context.TurnBased` starts a round through `context.World` (its own revision first) and holds its turn ([the entry](turn-based-round-runtime.md), ARC-COMBAT-3833); a start the rules refuse (`CombatUnavailable`) leaves the hero in combat mode with no round, as the original; any other refusal of the round call changes nothing. Leaving with `TurnBased` ends the round. |
| `ToggleHeroCombatMode(expected, context, exit)` | The R key: a dead hero `HeroDead`; in combat mode the exit gate (`UnderAttack`) then leaving; else entering. Needs a hero. |
| `LeaveHeroCombatMode(expected, context, exit)` | Before a dialog, sleep or the world map: NoChange out of combat mode, `UnderAttack` through the gate (the caller does not start), else the deactivation (a stunned hero stays and the caller goes ahead, as the source). |
| `QueryCanExitCombatMode(exit)` | The gate for the hero: `exit.AttemptingAttack` and `exit.Threats` (focus, active, fighting); a focus on the hero or a following companion (not a waiting one) counts. |
| `SwitchTurnBased(expected, current, requested, world, interruptible)` | The setting's callback: `Store` says whether the host keeps the new value; with the hero in combat mode the round starts or ends. |
| `ChargeCombatRun(expected, target)` | One run charge for a critter in combat mode (`CombatModeInactive` otherwise): fatigue damage + 1 through the life domain, which schedules the fatigue recovery and ends a subturn on a knockout. |

A death through the life domain leaves combat mode (the source's death notice), in the same revision; the hero's death in
combat mode during a round also ends the round, as the source's toggle does for the PC with turn-based on.

## Snapshot schema 15

`combatMode` follows `combat`:

```json
"combat":null,"combatMode":{"hero":true,"critters":["oid:bandit","oid:wolf"]},"events":{...}
```

`critters` are in ordinal order, unique, at most 4096. Decoding refuses misordered or repeated entities (`NotCanonical`),
wrong types, missing and unknown fields; restore refuses a hero flag without a hero (`InvalidCombatMode`).

**Migration decision: none.** Schemas 1..14 are `UnsupportedSchema`; a schema-14 quick save loads as "written by an
incompatible version" and the next F7 overwrites it. No host kept combat mode before.

## Viewer (AREA)

- R (the original Ready/Unready key) toggles the hero's combat mode, in real time or (ARC-COMBAT-020) turn-based; the status line shows
  `combat mode: ON (real time)` or `off` with the hero's fatigue. Without `--hero` it says combat mode needs a hero.
- ARC-COMBAT-022: a right click in the world (its release, under the world press's guards, on the hero's own subturn in a
  round) leaves combat mode for a hero that stands (not walking, attacking or casting) and is active and not knocked down;
  under attack it is refused, for the key R, the Combat button and the release alike, with line 24 of `mes\intgame.mes` in the message
  window (type 6: no sound, not stored, 0x54EBF0; the pad tells the line beside its prompts instead); it never enters
  combat mode. Out of combat mode it ends the idle hero's prowling. A right press that was a macOS
  Ctrl+click (on every platform a Ctrl+right press, ARC-WORLD-020), an open target cursor (a spell, a skill, an item, lockpicks or a follower's
  order, which the release closes, [R6910](../research/ledger/ARC-UI-6910.md)), a follower's open menu and a window that took the press take the release instead. One on the bar or a portrait does the same as over the world, without the turn below ([R6917](../research/ledger/ARC-UI-6917.md)). After the release (ARC-DEV-145,
  RR5) the hero's walk, its approach to talk, use, loot or pick up and its attack are interrupted at level 3 (a casting hero refuses it and
  nothing below happens), and the hero turns toward the tile under the pointer (the rotate goal, 30 ms a 45-degree step; a turn the hero
  already shows is not started). Native smoke: the turn-based stage (`./arcanum smoke pr --stages turn-based
  --hero human-male`), lines `ARC-COMBAT-022 right-release action=…` before its PASS line.
- A dialog start leaves combat mode first and does not start while the hero is under attack; a map change (the cave
  transfer) leaves combat mode, as the source's teleport.
- Running in combat mode charges one fatigue at every fifth run step of a planned segment (8 tiles); a hero out of fatigue walks. Native smoke:
  `ARC-COMBAT-004 native-smoke combat-mode PASS` (exterior with `--hero`, after the run stage).

## Not ready

- The hero's attack is the next slice, ARC-COMBAT-005 ([hero attack runtime](hero-attack-runtime.md)): the combat-mode
  click on a living NPC, the attack cursor and ART, damage, death and loot, played by these rules.
- AI: NPC combat mode, combat focus and fighting (the viewer passes the AI host's threats to the exit gate in the R key, the right
  release, the dialog start (ARC-COMBAT-1935) and the world map's opener (ARC-UI-1940), so their refusal under attack happens there), the attacked NPC's AI pass, NPC attacks.
- The right release's tail (RR5) is modelled: the interrupt at priority 3 and the turn toward the pointer (ARC-DEV-145), and between
  them the idle restart (a held fidget in combat mode outside a round), over which the facing is written at once instead of goal 53
  (ARC-COMBAT-4100, [ATB35](../research/ledger/npc-ai.md#held-fidget-runs-arc-combat-4061)); since ARC-DEV-146 the hero's walk (goals 3 and 4) and its turn (goal 53) are runs of the goal table, so the interrupt is the table's level-3 interrupt of the hero's runs.
- The turn-based setting in the viewer (Space) and its round came with ARC-COMBAT-020
  ([viewer host](turn-based-round-runtime.md#viewer-host-arc-combat-020)); the event pump (ARC-WORLD-039) recovers the fatigue
  spent running as the clock flows. Outside a round an unconscious hero still moves (movement does not read life yet).
- The viewer leaves combat mode before its own dialog-start checks (the source checks the speaker first); a dialog that
  then fails to start leaves the hero out of combat mode.
- Encumbrance, fatigue-limiting and fatigue-draining heroes, the stunned-animation activation (a no-op for an inactive
  critter), combat music, the arms-away art, the combat toggle effect, invisibility, multiplayer branches.
- Original-runtime parity of the cadence: NOT_VERIFIED (static reading only).

## Tests

`tests/Arcanum.Simulation.Tests/Combat/RealTimeCombatRulesTests.cs` (toggle and gate tables, the right release, rate tables for every slot
and both animations, pause clamps, the playback plan, repeat shots, the repeat check, the run charge),
`LifeRulesTests.AFatigueChargeAddsToTheDamageWhateverTheImmunities` and
`tests/Arcanum.Session.Tests/CombatModeTests.cs` (toggle refusals, death, NPC facts, exit gate with followers, the
turn-based round start and end, the setting switch, run charges, schema 15 round trip and refusals); synthetic only.
