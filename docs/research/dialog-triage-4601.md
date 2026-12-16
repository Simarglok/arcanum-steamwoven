# ARC-SCRIPT-4601 dialog triage: bank guard reply, herbalist click, Gladys and Archibald

Evidence record for the owner's Ctrl+B reports of 2026-12-13 (#4578, #4581, #4589), read together on one
diagnostic pass. Identifier-only: script, record, response, flag and cell numbers; no original text, no
screenshots, no saves (the reports, their logs and saves stay in the main checkout's ignored
`artifacts/packages/macos/reports/`). Production fixes are not part of this task: each confirmed cause has a
handoff below.

## Inputs, build and limits

| | |
| --- | --- |
| Reports | `2026-12-13_11-32-40` (bank guard), `2026-12-13_11-49-25` (herbalist), `2026-12-13_12-28-09` (Gladys, and `12-27-20`, not needed) |
| Build of the reports | Steamwoven alpha, main `a03c5fac95` (2026-12-12), Steamwoven rules, map `arcanum1-024-fixed` |
| Triage checkout | main `d38495c6c` (every cause below is still present there) |
| Data | retail 1.0.7.4 installed game (`DAT_ROOT`), read-only |
| Probe | `tests/Arcanum.TerrainViewer.Tests/DialogTriage4601RealDataTests.cs` (opt-in `RealData`; needs `DAT_ROOT` and `ARC_REPORT_ROOT`) |

Replay method: the quest kit (`QuestWorld`, [headless quest scenarios](../workflow/quest-scenarios.md)) opens the
map window at the report's hero cell and loads the report's `slot0000.json` through the real quick load (a
temporary copy; the session's world and module ids and the clock profile source ids are rewritten to the kit's
invented ones, nothing else is changed). The kit has no screen pick: it replays dialog start, can-speak, reply
offers and replies, not mouse positions. Original behaviour is read from the executable exports in
`research-private/` (function addresses below); the evidence level of each reading is F1 (one reading of the
decompiled export, no oracle run).

```sh
DAT_ROOT=/Applications/Arcanum ARC_REPORT_ROOT=<main checkout>/artifacts/packages/macos/reports \
  ./arcanum run --kind dotnet -- dotnet test tests/Arcanum.TerrainViewer.Tests \
  --filter "FullyQualifiedName~DialogTriage4601RealDataTests" -v q --nologo --logger "console;verbosity=minimal"
# the control with the quest item: PROBE_ITEM=1 in front of DAT_ROOT; text dumps: ARC_TRIAGE_OUT=<file>, PROBE_IDS=1934,1006
```

## Map: source issue to classification

| Source | First failing stage | Classification | Confidence | Canonical fix issue |
| --- | --- | --- | --- | --- |
| #4578 bank guard reply 1 | reply offer: look-ahead into node 11 stops at record 15 (`ru -4180`), the reply is shown blocked | independent cause, reconstruction slip | high (code, replay and executable agree) | #4578 itself, narrowed below (no duplicate found) |
| #4581 herbalist click | click pick: the herbalist is a generator-made critter that is not a speaker, so the click is no talk | independent cause, reconstruction slip | high for the cause, medium that this is every click of the report (the screen pick is not replayable) | #4626 (new) |
| #4589 Gladys and Archibald | none: the refusal is the original's busy answer; the quest item is given by Archibald behind a persuasion gate the report's hero does not pass | original behaviour | high | none ([item 2801](#item-2801-arc-script-4589)) |

The three share no cause. A shared symptom (a dialog that "does not work") is the only link; the timings
(07:32, 07:49, 08:26 UTC) are one play session. #4369 (effects ordering of dialog runs) is not implicated: no
trace shows an effect applied out of order, so it was not re-checked.

## #4578: bank guard (dialog and script 1934), reply 1 before the robbery

Trace (replay, report `11-32-40`, direct dialog request at script 1934): the first offer is response 2
(record 2, `re 41, lf1 0`, goes to node 11). The conversation looks one step ahead (`PlanStep`,
`DialogConversation.cs`, the "one level of pure look-ahead" comment): node 11 holds the reply group of records
12 to 21, and record 15 holds `tr3 1, tr3 -1, ru-4180`. Our grammar throws `UnsupportedOperation` for a rumor
operand outside 1000..2999 (`DialogConversationGrammar.cs`, the `RU`/`RQ` case), so the plan of node 11 fails
and the reply is blocked with `TargetUnsupported`, source record 15, Condition field, operation ordinal 2 (the
third operation). The log line is `ARC-UI-2791 dialog reply 1 cannot run (... record 15 Condition op 2)`; it
appears at each of the two talks of the report. In 1934, 19 Player conditions read rumor 4180, and the three
sibling replies of the same groups read rumors 2178, 2179 and 2181 (in range, working). Nothing in the installed
dialogs records a rumor outside 1000..2999 (census in the probe; the scripts were not searched), so no dialog state makes 4180 known.

Original: the condition (`ru`, case 17 of 0x4150D0) negates the operand and asks "rumor known" (0x4C58D0) for the
dialog PC. There is no 1000..2999 test. The rumor store is a sparse per-object array (PC field 0x109), the read
is presence-checked (0x4E76C0, 0x4E7740, 0x4E5CE0), and an index that is not set reads 0, so the read never
leaves the array. `ru -4180` is therefore true for every hero who has not learned rumor 4180, which is every
hero, and the reply is offered. The `tr3 1, tr3 -1` part means training in skill 3 exactly 1 (0x4C60C0, 0x4167C0),
which our grammar already handles for the siblings. Verdict: reconstruction slip (our range guard is stricter
than the original), F1.

The earlier ledger row RU4 and `docs/scripting/dialog-conversation-runtime.md` call this "damaged data" and keep
it outside the subset; the reading above shows the original accepts it, so those two statements need the fix PR to
change. Retained negative test: `ru n` for an out-of-range n must stay false (never known) and `ru -n` true.

Handoff (reuse #4578): bounded fix in `Arcanum.Scripting` (`DialogConversationGrammar.cs` `RU`/`RQ` Player
conditions outside the session's range read as never known and never quelled-by-default, to be confirmed by a
short reading of 0x4C5650 for `rq`), regression: a synthetic dialog test with `ru -4180` and `ru 4180`, the opt-in
real-data assert `Bank_guard_1934_reply_1_before_the_robbery` flipped to "offered", and the node-11 reply group of
1934 offered in full. Also correct the "damaged data" sentences in the two docs and RU4. Components:
Arcanum.Scripting (+ docs). Dependencies: none. The `ru` action side (the original stores out-of-range numbers,
we refuse them) is not needed by an installed dialog and stays out.

## #4581: herbalist (dialog 2816, last conversation 1823)

Identity: the town herbalist is the critter `oid:critter:2` made at 07:48:56 by the map generator (log
`ARC-WORLD-1157 generator-made entity=oid:critter:2 ... slot=14`, cell 90215,84107), a copy of the generator's
template NPC, which carries dialog script 2816. The save holds it as a created critter (summoner = the template
row). The template row itself (also dialog 2816) stands on the same cell, is destroyed in the session (can-speak
answer 5, facts `Destroyed`) and is what the conversation host lists as the speaker.

Stage separation (log of `11-49-25`, replay):

1. Ground pick: clicks at local cells (102,74) to (104,75) are ordinary ground clicks (`route click ... accepted=True`).
   The hero stood on (102,74) (world 90216,84107), the herbalist on the adjacent cell (world 90215,84107).
2. Talk dispatch: `SpeakerAtScreen` takes the picked object's `AreaObjectKey` and looks it up among
   `AreaConversationHost.Speakers`, which `FindSpeakers` builds from the map's own rows only. A created critter has
   no row key, so no speaker is found, no `talk-click` is logged, and the last press is `press stage=Unhandled
   button=Left` (07:49:23); the walk goal follows. In the replay `Speakers` holds no entry for `oid:critter:2`.
3. Script start: never reached. Controls: every talk of the same log that did start (scripts 1280, 1140, 1817, 1823)
   is a map-row NPC; the 1823 talk at 07:49:07 to 07:49:11 is a different NPC (cell 90225,84094 in the replay) and closed
   normally (`script resumed ... ScriptEnded`). No `1040` start is in the retained 120 s window of any of the three
   reports, so that comparison is bounded out; the successful starts above are the control.

Original: the talk click (0x54ED30, reached from the click handler 0x54DE50 and the pick 0x552050) decides from the
target's type and fields (player-state flags, critter type, hit points, combat), never from where the object
came from; the dialog start (0x412FD0) asks only the can-speak test (0x4AD800). The generator spawn (0x4BA910 via
0x4EF920, 0x43CC30, 0x4421A0) duplicates the template with all its fields, so the copy keeps script 2816 and is a
normal talk target. Verdict: reconstruction slip, F1.

Pick hit test (ARC-SCRIPT-4626, F1, exports only): 0x4F28A0 temporarily flags click-through (object flag 0x800)
on the player, the party and some followers, then picks. Its screen walk 0x43D9F0 and tile fallback 0x4407C0 walk
each sector's per-tile object lists and skip by object type, flags (0x800, destroyed, off) and pixel transparency;
nothing asks where an object came from (the dynamic flag 0x2000 that 0x442260 sets on run-time objects is not read
by the pick). The generator copy (0x43CC30, 0x4421A0, 0x442260) is linked into the same sector list by 0x4F1210.
A created critter is therefore picked like a map object. Not read in full: the target filter 0x4F2D20 (its flag and
type tests only) and the list insert 0x4F1210; run-time confirmation would be the oracle on 0x43D9F0.

Limit of this evidence: the screen pick is not replayable headless; "the click lands on her visible body" is read
from the report (hero cell, camera, roof cut-away in the screenshot) and from the absence of a talk, not from a
replayed pixel. Adjacent ground clicks are the control for stage 1 and behave as ground clicks.

Fix (ARC-SCRIPT-4626): the conversation host lists a created critter that holds a dialog script as a speaker
(`AreaConversationHost.AdmitCreated`), so the click, the talk goal and can-speak treat it as any NPC; a critter the
session destroyed is refused (answer 5). The opt-in assert `Herbalist_house_speakers_and_talk_dispatch` now expects
the speaker and an open dialog 2816. Limit: the screen pick itself stays unreplayed headless (the owner's click check
is #4581).

Carried created speakers (ARC-SCRIPT-4634): the reachability census `CreatedCritterDialogCensusRealDataTests` (opt-in, ids
and counts only) finds 27 monster generators, 8 of them with a dialog script (7 dialogs, the herbalist's 2816 among
them), one script-created prototype with a dialog (seven create-object actions name their prototype by a variable and are
not resolved) and no summon with a prototype number that has one (the four summons drawn from a list are not resolved);
none of those dialogs joins (`jo`) or reaches
make follow, and the one script of a created critter that does (2201, a generator copy without a dialog) makes it follow
a named NPC, not the PC. A created speaker follows the party through the hero's mind control (spell flag 0x8000000: the
forced join under the caster), and then changes map with it. Before the fix its local flags and counters were already
read on the new map (they are identity-routed object fields of an `oid:` entity), but every record under its entity
stayed counted, listed and saved under the old map, and the reads that name a map (the follow mark, the written art,
any per-map key under the entity) did not find them on the new map. The original keeps these fields on the object and moves the object whole (OM9, OM10,
SA1-SA7, FM1); the session now carries every record under a travelling created critter's entity to the destination in
the same step as the move, inside the step's budget check (`GameSessionOwner.CarryCreatedCritterRecords`): one value
per key on the destination, the step's own last edit of the key first (read before repeated values are dropped), else
the critter's row. A created critter is one object in one place: a value written under its entity lands on the map it
stands on and a removal removes its one row, whatever map the caller names (`GameSessionOwner.CreatedCritterEditMap`;
redirected, not refused, since the original never asks for a map; every budget check and commit reads that one placed
batch; only keys of a created critter the session holds are placed, and a batch without one passes unchanged without
allocating), so its rows are on one map; the destination's row, else the lowest map's, is only the
fallback for rows kept on several maps before this rule. No save schema step: the records keep their shape and only name
another map.

## #4589: Gladys (1006) and Archibald (1007)

State of the report `12-28-09`: quest 1003 Accepted; global flags 2618, 2619, 2620 set and 1001, 2621, 2622
clear; the hero does not hold item 2801.

Refusal: the five `can-speak answer=3` counts of the watchdog are the original's "busy" answer. In the window
that the log keeps (08:26:53.163) the talk goal asked 0x424070 to interrupt Archibald's run, the interrupt was
refused (a priority-3 run), the dialog did not open, and the retry about 1.1 s later at 08:26:54.256 opened node
100. This is the rule already built and verified as ARC-UI-2030 / ARC-AI-1677 (CanSpeakRules `Busy`); the
interrupt stays when a later refusal comes, which is why the retry succeeds. The replay shows a close followed by a
new start leaves Gladys's offer unchanged (no unintended state change from the retry). The earlier four refusals are
older than the retained log window. Classification: original behaviour (the answer) and not a quest cause.

Missing options (replay, bounded reply trees, every path replayed over a fresh load):

| NPC | Offer at the report state | Reason |
| --- | --- | --- |
| 1006 root | response 163 (to node 70) and the exit 169 | node 160 replies 161, 162, 164 need quest 1003 other states; 165 needs item 2801; 166 needs flag 2619 clear; 167 (flag 2619 set, no item, local flag 15 clear) is not offered |
| 1006 after 163 | the exit only (response 79) | reply 71 (`lf0 0`, node 80) is gone once Gladys's local flag 0 is set by an earlier talk |
| 1007 root | 101, 109; then 111; then the exits 122 and 123 | every path ends; no reply is blocked |
| control: item 2801 given | 1006 root offers 165 and 169; 165 then 101, then 260 or 261, and both finish the line | the positive `in 2801` actions and the quest 1003 writes run |

Every replied path in both dialogs is complete and no reply is blocked at the report state, so no branch is
missing from our offer; the next quest step needs item 2801 in the hero's inventory. This triage first read that no
installed dialog gives it. That was wrong: a negative `in` action is the hand-over **to** the PC (DAC5, INS4), so
Archibald's `in -2801` replies give the item ([below](#item-2801-arc-script-4589)). #4369 is not implicated (no
effect ordering is in the trace).

### Item 2801 (ARC-SCRIPT-4589)

Probe `tests/Arcanum.TerrainViewer.Tests/ItemSource4589RealDataTests.cs` (opt-in `RealData`: `DAT_ROOT`, the replay
also `ARC_REPORT_ROOT`; `ARC_ITEM_SOURCE_OUT` names a file for the rows):

```sh
DAT_ROOT=/Applications/Arcanum ARC_REPORT_ROOT=<main checkout>/artifacts/packages/macos/reports \
  ./arcanum run --kind dotnet -- dotnet test tests/Arcanum.TerrainViewer.Tests \
  --filter "FullyQualifiedName~ItemSource4589RealDataTests" -v q --nologo --logger "console;verbosity=minimal"
```

Census of retail 1.0.7.4 (every prototype, every map's sector files and mobiles, the terrain templates, 2399
scripts; the probe fails on any sector, mobile, prototype or script it cannot read):

| Source | Result |
| --- | --- |
| Prototype named 2801 | none, so no create item, create object, transform, inventory source, shop or loot line can make it |
| Placed object named 2801 | one: type 7, prototype 8074 with a name override, on `arcanum1-024-fixed`, held by the NPC with dialog script 1007 (Archibald) |
| Script rename to 2801, transfer or destroy of item 2801 | none (no computed rename operand) |

Route, from the report save: reply 101 (node 110), reply 111 (node 120), then reply 121 with condition `ps4`
(persuasion, skill 11, level 4 or more; DS1-DS5 read at 0x4150D0), then 21, 33 and 42, whose action is
`in -2801, gf1001 1`. The report's hero has persuasion level 0 (no point spent, no unspent points at level 8), so
node 120 offers only 122 (`ps-3`) and 123, which end the talk, lower the reaction by 5 and set no quest flag: the
talk can be repeated after the hero raises persuasion. In a copy of the save with one persuasion point (level 4) the replay
offers 121, runs the six replies (101, 111, 121, 21, 33, 42) and the hero holds item 2801 (rows of the probe: `101>111` against
`101>111>121>21>33>42`). Every other reply that gives it (51, 52, 171, and 102 behind the flag only reply 179 sets)
lies behind node 40 or 170. The script opens this dialog at line 1 or 100: no reply path from line 1 reaches node
40 in that conversation, and every path from 100 to 40 passes through reply 121. The item is also in Archibald's
inventory, so the game's ordinary theft or looting applies to it; neither was replayed.

Busy refusal and retry (AC2): in the report state Archibald is put on a priority-3 run (a perform-animation run),
the can-speak test answers 3, the run ends by itself and the retry answers 0 and opens node 100 (offer 101, 109); the
saved flags, story, reactions, script state, inventory, equipment, objects, hero and experience are equal before and
after the refusal, and after the retry they equal those of a control that opens the dialog with no refusal before
(opening writes the NPC's reaction record).

Verdict: **original behaviour**, the reply set and the persuasion gate are the dialog's own; the port's offer and
hand-over work. No defect to file. Level: F1 for the gate (export reading), data census and headless replay; no run of
the original executable.

## Handoffs

| Cause | Issue | Status |
| --- | --- | --- |
| `ru` operand outside 1000..2999 blocks the reply (#4578) | #4578 (reused) | fixed by ARC-SCRIPT-4578 (`ru`/`rq` conditions outside 1000..2999 read never known/quelled) |
| Created NPCs with a dialog script are not talk targets (#4581) | #4626 (new, filed with this PR) | `status:ready` |
| Item 2801 source (#4589) | none | found by ARC-SCRIPT-4589: original behaviour, no defect |

No source issue is closed by this PR.
