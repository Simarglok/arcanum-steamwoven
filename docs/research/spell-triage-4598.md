# ARC-MAGIC-4598 triage: the player's spell 60 at Virgil (#4582) and Virgil's own heal (#4583)

Evidence record for the owner's Ctrl+B reports of 2026-12-13 11:50:30, 11:51:41 and 11:54:34, read together on one
diagnostic pass. Identifier-only: entity digests, spell, row and parameter numbers; no original text, saves or
screenshots (the reports stay in the main checkout's ignored `artifacts/packages/macos/reports/`). Production fixes
are not part of this task.

## Inputs, build and limits

| | |
| --- | --- |
| Reports | `2026-12-13_11-50-30`, `2026-12-13_11-51-41`, `2026-12-13_11-54-34` (each: the last 120 s of log and a save taken at the report key) |
| Build of the reports | Steamwoven alpha, main `a03c5fac95`, Steamwoven rules, map `arcanum1-024-fixed` (runtime map 1), real time, not in combat mode |
| Triage checkout | main `c62839b46` (after #4617, #4594, #4161, #4626) |
| Data | retail 1.0.7.4 installed game (`DAT_ROOT`), read-only |
| Probe | `tests/Arcanum.TerrainViewer.Tests/SpellTriage4598RealDataTests.cs` (opt-in `RealData`; needs `DAT_ROOT` and `ARC_REPORT_ROOT`) |

Replay method: as in [the 4600 triage](dialog-triage-4600.md): the quest kit loads each report's `slot0000.json`
through the real quick load (invented world, module and clock ids) at the hero's cell of the report, starts the
AI host and runs 60 frames. The kit's own cast host has no companions and its AI scene no cast host, so the probe
builds the shown window's cast map **as the viewer composes it** (`TerrainViewerSpellCast.SpellCasterNow`: companions
placed on their live cells, visitors = the companions whose home runtime map is another one) and a second AI host
over the kit's scene with that cast host. The counterfactual is the same cast map with Virgil's row joined as a
visitor. The probe asks the hosts' decisions (pick, area test, list build, heal step); it replays no mouse input and
does not play the cast.

```sh
DAT_ROOT=/Applications/Arcanum ARC_REPORT_ROOT=<main checkout>/artifacts/packages/macos/reports \
  ./arcanum run --kind dotnet -- dotnet test tests/Arcanum.TerrainViewer.Tests \
  --filter "FullyQualifiedName~SpellTriage4598RealDataTests" -v q --nologo --logger "console;verbosity=minimal"
```

Result on the triage checkout: 3 of 3 pass (they assert today's behaviour and the counterfactual).

**Fixed since (ARC-MAGIC-4644):** the cast map joins every companion of the group whose row the shown window does not
hold (`AreaCompanionGroup.CastVisitors`). The probe now asserts the joined answers, with the old composition as its
control; its tests are `The_players_spell_60_finds_Virgil_in_every_report`,
`Healthy_control_tells_the_lost_target_from_the_expected_refusal` and `Virgils_own_heal_step_chooses_spell_60`. The
text below records the state at triage.

## Map: source issue to classification

| Source | Repro | First divergent decision | Classification | Confidence | Canonical fix issue |
| --- | --- | --- | --- | --- | --- |
| #4582 the hero's spell 60 refuses Virgil | `The_players_spell_60_loses_Virgil_in_every_report`, `Healthy_control_tells_the_lost_target_from_the_expected_refusal` | the shown window's cast map has no object for Virgil (`AreaSpellCastMap.Object`/`IdOf` null): a **lost target**, not an expected refusal | shared cause, reconstruction slip (cast-map composition) | high (log, three saves and replay agree; the counterfactual passes) | #4644 (new) |
| #4583 wounded Virgil does not heal himself | `Virgils_own_heal_step_misses_his_spell_book` | the same cast map finds no spell book for Virgil (`SessionSpellCaster.Book` null), so his light-heal list has no spells and the heal step does nothing | shared cause with #4582, reconstruction slip; the original heals here | high for the cause; the potion use is observed in the log (below) | #4644 (same) |

**Both failures consume the same missing fact**: Virgil's map row is not among the shown window's rows and he is not
joined as a visitor, so every question the cast map answers by his entity (object, cast id, critter, spell book)
answers null. The player path reads the object; the AI path reads the book (and would then read the object in its
BEGIN test). They diverge only in which null they meet first. The shared timing of the reports is not the proof;
the replay of each path is.

## Identity: the saved damage on the runtime actor (AC1)

| Report | Virgil's `hpDamage` in the save | HP on the replay | Hero's damage |
| --- | --- | --- | --- |
| 11-50-30 | 14 | 22 of 36 (61 %) | 2 |
| 11-51-41 | 19 | | |
| 11-54-34 | 2 (11 of the 17 points by the potion, below) | | |

In all three saves Virgil is the only follower (`party.followers`, entity `oid:bd0cff30…`, not waiting), his
`npc.*` state is on map 1, and the companion group holds his row: mobile row 2907 of the main map (T0 cell
92959,82594, the Crash Site). The log's pick `16:2907` is that row's key (type 16, source index 2907). The shown
window (hero at 90249,84090) does not hold row 2907, and his home runtime map is the shown one (1), so the viewer's
visitor rule (another runtime map) leaves him out. The log line `ARC-DEV-079 visitor body … home=1` shows the
viewer drawing him as a visitor body all the same. With his row joined, the cast map's object is Virgil with the
saved damage (14, 19, 2) and `PcLeader = pc`.

## #4582: the player's pick

The first report's log has 18 `target-refused spell=60 reason=0x0` lines between 07:50:21 and 07:50:29 (three
cursor openings, `mask=0x200480100044`, the record's BEGIN area: object, critter, damaged, not dead, not mechanical,
not invulnerable). The `ARC-INPUT-1356` line before each says what the pointer was over:

| Clicks | Pick | Pointer | Meaning |
| --- | --- | --- | --- |
| 1st, 2nd (07:50:21.9, 22.2) | none | Virgil walking 7 and 2 cells away, no pixel under the pointer (`alpha=-1`) | no-pick: the click missed him |
| 6th (07:50:23.9) | none | on his cell, transparent pixel (`alpha=0`) | no-pick: the click missed his body |
| the other 15 | `16:2907` | on Virgil, opaque pixel (`alpha=255`) | a positive pick of Virgil |

The second report's window holds the same 18 lines and 20 more after 07:50:30: 19 with reason 0 (10 picks of
`16:2907`, 9 no-picks: 7 with nothing near the pointer, 2 on a transparent pixel of Virgil) and one
`reason=0x100000` at 07:50:50 (itself a no-pick, the tile under the pointer), which follows a self-cast healing the
hero to full ("already fully healed"): the expected refusal of a whole target. The hero's six casts of spell 60 in that window all target `pc` and start. The
third report has 4 more picks at 07:54:10-11, reason 0. A whole target gives reason `0x100000` ("not damaged",
spell.mes 606, which the cursor shows); reason 0 with a positive pick means the test failed on something other than
health.

Replay (each of the three saves): `IdOf(16:2907)` is null, so the screen pick's object has no cast id;
`Object(Virgil)` is null, so the area test (`TestTarget`) and the pick (`PickTarget`) answer `(false, 0)`, as logged.
The hero's own test through the same host passes when he is wounded and gives `0x100000` when he is whole, so the
self-cast that "works" goes through the same test with an object it can find. Traced through eligibility, HP,
targeting and cost: the click stops at targeting (no object); eligibility, HP and the cost are never reached.

Healthy control (Virgil's damage cleared in the copy): the viewer's map still answers `(false, 0)` (the lost
target does not depend on his health); the joined map answers `(false, 0x100000)`, the expected refusal. With the
wounded Virgil the joined map's pick finds him and passes.

The original's targeting for spell 60 has no non-party bit (the mask above), so a follower is a valid target there;
the area test and the pick are already implemented from the exports (`SpellTargetRules.Test` 0x4F2D20,
`SpellUiRules.Pick` 0x4F28A0). Nothing here needed a new executable read.

## #4583: Virgil's own heal step

One AI decision cycle of Virgil on the first save (the heal step 0x4A8940 with the helper 0x4A8AA0, ledger
[SP1, SP2](ledger/npc-ai.md)), with the viewer's cast host and with Virgil joined:

| Fact | Value |
| --- | --- |
| combat mode, danger state | off, none: combat argument 1 (parameter 14, 20, is read only in combat mode) |
| wait | not set to wait |
| HP, fatigue, poison | 61 %, 30 of 30 (100 %), 0 |
| heal skill tool (generic item with the healing flag) | none |
| spell book | **viewer's map: none**; joined: white necromancy rank 2 (spell 60 known) |
| magick points (list build needs above 0) | 2 |
| light-heal list | **viewer's map: empty**; joined: holds spell 60 |
| heal step | **viewer's map: Virgil reaches the light rung (61 % < 90 % out of danger) with an empty list: nothing**; joined: chooses spell 60 at Virgil |
| BEGIN test of spell 60 at himself (the NPC invocation check, the #2655 path) | viewer's map: fails (no caster object); joined: passes (he is damaged) |

There is no cooldown in the heal step: it runs at every AI pass of the NPC. The original's rule (SP1, SP2, F0 by two
readers) heals out of combat when the target is below 90 % HP, so with spell 60 known Virgil heals himself in the
original; our heal step decides the same once the book is found. The test the AI cast meets after the choice is the
same area test as the player's: #2655 settled that this BEGIN test refuses only whole targets; here it is the
missing object, not the target's health, that would refuse.

The potion (observed in the third report's log, not replayed): the list build's item half reads the NPC's items
through the combat host (`AreaAiHost.Item`, `Inventory`), not the cast map's book, so a healing potion is listed and
used at once (0x462CC0) although the spell half is empty. The log shows it: at 07:54:29.621 the owner gives Virgil a
Heal Lesser Wounds potion through the follower barter (`ARC-UI-050 barter sell … Heal Lesser Wounds`), 10 ms later
`ARC-DEV-243 script-heal-hp victim=<Virgil> amount=11` and `ARC-SCRIPT-1590 item-use npc=<Virgil>` (the AI host's
item-use script line) follow; a second potion given at 07:54:30.8 is not used. That fits a damage of 13 at the first give: 13 − 11 = 2,
the save's value, is 34 of 36 HP (94 %), above the 90 % light rung out of danger, so the heal step stops. Virgil
never casts in any of the three windows.

The potion explains 11 of the 17 points between the second save (19) and the third (2); the other 6 came before
the give (the arithmetic above). Where they came from is **unresolved**: the third log covers only 07:52:34 to 07:54:34, the 53 s between the second report and that
window are unlogged, and game time runs from 10:44 to 12:07 between the two saves. The one heal line in the window,
`ARC-WORLD-1160 sleep step … healed=2` at 07:54:06, does not name the critter. Natural recovery or a rest are the
candidates; nothing points to a spell. It does not bear on either cause.

A third symptom of the same gap is in that log: at 07:54:29.633 the potion's eye candy is dropped,
`ARC-SCRIPT-1592 script-eye-candy dropped number=35 object=<Virgil> (no cell to draw on)`. The viewer's eye-candy
cell (`EyeCandyCell`, `tools/terrain-viewer/Godot/TerrainViewerEyeCandy.cs`) reads the cast map's `Row`, which has
no row for Virgil.

## Handoffs

| Cause | Issue | Fix, components, regression | Dependencies |
| --- | --- | --- | --- |
| A companion from another window of the same runtime map is missing from the cast map (object, cast id, critter, book) | #4644 (new) | the viewer's cast map joins every group companion whose row is not among the shown window's rows; `tools/terrain-viewer` (and `Arcanum.World` if the composition moves to a shared helper); synthetic cast-map test, the flipped opt-in asserts of `SpellTriage4598RealDataTests`, and the eye candy of an item or spell on such a companion drawn (not `no cell to draw on`) | none |

The fix reaches beyond healing: while the gap stands, no spell can target such a companion and the companion casts
no spell at all (every spell list's spell half is empty). No source issue is closed by this PR; #4582 and #4583 are
proposed as duplicates of #4644 once the coordinator has moved their repros there. Unresolved: neither source issue; only the
origin of 6 of the 17 recovered points between the second and third saves (above), which needs a longer log of
that interval and is not needed for either fix.
