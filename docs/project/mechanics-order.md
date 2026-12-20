# Mechanics backlog: order by foundation layers

Status: **Work order for the mechanics backlog**, work item ARC-DEV-4828 ([#4828](https://github.com/Simarglok/arcanum-steamwoven/issues/4828)),
2026-12-18. Docs-only: no code changed, no checks run except `tools/docs_check.py`. The owner decided on 2026-12-18 that the
mechanics backlog is worked from the foundations up, not from the visible symptoms first. This document orders the open issues of
that backlog. The same order is on the issues themselves, as the labels `layer:1-world` .. `layer:6-on-top` and as GitHub
"blocked by" relations.

**Scope.** The open sub-issues of the epics [#3535](https://github.com/Simarglok/arcanum-steamwoven/issues/3535) (one live world),
[#4048](https://github.com/Simarglok/arcanum-steamwoven/issues/4048) (characters and skills),
[#3531](https://github.com/Simarglok/arcanum-steamwoven/issues/3531) (NPC AI and party),
[#4147](https://github.com/Simarglok/arcanum-steamwoven/issues/4147) (scripts with the original's effects),
[#3534](https://github.com/Simarglok/arcanum-steamwoven/issues/3534) (items and economy),
[#3532](https://github.com/Simarglok/arcanum-steamwoven/issues/3532) (combat),
[#3533](https://github.com/Simarglok/arcanum-steamwoven/issues/3533) (spells) and
[#4049](https://github.com/Simarglok/arcanum-steamwoven/issues/4049) (walking). On 2026-12-18 they had 157 open issues: 155 are
ordered here and 2 were closed as already done. The script engine tails of
[#4210](https://github.com/Simarglok/arcanum-steamwoven/issues/4210), the parked cases of
[#4718](https://github.com/Simarglok/arcanum-steamwoven/issues/4718) and issues labelled `status:in-progress` are outside the scope.

**Method.** Every issue body was read. Each issue was checked against `origin/main` (`3031d48db`) for "already done", at grep
level and by reading the code it names. A relation is set only where one issue changes the model, data or host that another builds
on, so that the second cannot be done right before the first. Two issues that only touch the same files get no relation. They are
kept apart by the lane rules below.

## The six layers

1. **One live world.** Objects stay whole objects across maps and main-map windows, no visitor model is left, and saves keep them.
2. **Character values.** Stats, get-stat adjustments, backgrounds, cached templates and effect lists.
3. **AI host lifecycle.** Host rebuild and retirement, group membership and enemy lists.
4. **Script run order.** Run sets, message order, and the order of executors around script points, map arrival included.
5. **Item move core.** Destroy point callers, the remove-item and insert-item scripts on gold and ammunition, stacks and refused
   new piles.
6. **Built on top.** Combat, spells, barter, interface behaviour, and tests and censuses that change no behaviour.

A lower layer comes first. Inside a layer the tables give the work order. An issue whose "blocked by" relation is still open is
skipped until the blocker closes, and the lane takes its next issue instead.

## Lanes

Three worker lanes follow this order. By default a lane takes these epics:

- **A, combat and AI:** #3532, #3531 and #3533.
- **B, items and economy:** #3534 and the item side of #4147.
- **C, world and characters:** #3535, #4048, #4049 and the arrival side of #4147.

A lane takes its own issues from the lowest layer up. Some issues are moved off their epic's lane so that two lanes do not edit the
same files at once:

- **Layer 2 runs in lane C only.** Its fixes share one NPC effective-stat reader in `Arcanum.Session` (`SessionCritterCombat`
  `StatContext` in `GameSessionAttack.cs`, `GameSessionNpcWieldScripts.cs`, `GameSessionNpcBestAtLine.cs`, `AreaCreatedCritters.cs`).
  #2746 (spells) and #1323 (spells) are therefore in lane C. While layer 2 runs, lane A leaves the stat and life-trait code of
  `GameSessionAttack.cs` alone. Lane A is then on layer 3 in `AreaAiHost.cs`, so the two do not meet.
- **Layer 3 runs in lane A only** (`AreaAiHost*.cs`, `AreaAiHostSlot.cs`, `src/Arcanum.Godot/TerrainViewerAi.cs`). For the same
  files, lane A also takes three layer-1 issues of #3535 and #4147 (#4281, #3720, #3721), before its layer-3 issues.
- **Layer 5 runs in lane B only** (`GameSessionObjectLifecycle.cs`, `GameSessionJunkPiles.cs`, `GameSessionPileInsertScript.cs`,
  `GameSessionAmmo.cs`, `GameSessionNpcInventory.cs`, `GameSessionNpcTransfer.cs`, `GameSessionDestroyDrop.cs`, `GameSessionBarter.cs`,
  `GameSessionRestock.cs`). #2906 (AI), #1834 and #2948 (spells), #2606 (combat), and #2583 and #2974 (world) are therefore in
  lane B.
- **The run's line list** (`FinishRun` in `GameSessionItemScripts.cs` and in `AreaUseScripts.cs`) is edited by lane B only (#4362,
  #3972).
- **Map transfer** (`TerrainViewerAreaMapTransfer.cs`, `TerrainViewerTeleportUnderMenu.cs`) belongs to lane C (#3240, #2850,
  #3632, #3631, #3633, #3642). The one exception is #3721 in lane A. It comes early in lane A, before lane C reaches its
  layer-4 issues.
- **Window inventory reading** (`src/Arcanum.Data/Inventory/AreaInventory.cs`, `AreaBuilder.cs`, `AreaMapPlans.cs`) belongs to
  lane C (#2098, #3761, #4019).
- **The conversation host** (`AreaConversation.cs`) belongs to lane C (#4271, #1642, #2008, #2555).
- **NPC pickup:** #4013 (items) sits in lane A after #4024, in the same NPC pickup code.
- **`AreaUseScripts.cs`** is shared by issues of all three lanes. A lane does not start an issue whose named files another lane's
  running issue edits. It takes its next issue instead.

Each lane checks first whether an installed script or the installed data reaches an issue (owner rule 2026-12-02). A case that
nothing reaches is recorded and parked under #4718, as [the last section](#suspected-unreachable) lists.

**First issues per lane:** A: #4281, #3720, #3721 (then #4135, #4136). B: #4362, #4286, #3972 once #4362 has merged (then #2088,
#2759). C: #2145, #4151, #4140.

**Counts:** layer 1: 13, layer 2: 6, layer 3: 5, layer 4: 10, layer 5: 23, layer 6: 98 issues. Lane A: 71, lane B: 49,
lane C: 35.

## Layer 1: one live world

The original keeps one object per NPC, item and body. A follower carried to another map is written whole into that map and
treated like any other object there ([followers across maps](../research/follower-map-transfer.md), ARC-RES-076). The slices
V1-V6 built one record resolver for this, but several hosts still answer "an object of another map or of another main-map window"
from the shown map's own rows or from a prototype:

- the combat host's item rows (#4151);
- ground items and dead bodies of a window companion (#4140);
- the dialog bubble's cell (#2241);
- the dialog guards' compare by reference (#4271);
- the transform of a carried companion (#2541);
- the script teleport of a follower who leads followers (#4281).

Work held for a later frame (#3720, #3721) is lost across a map change or a save. Every layer above reads objects through these
hosts: character values read the NPC's rows, AI targets and enemy lists ask whether an object exists, scripts name objects by
identity, and item moves need the holder's real list. A fix on an upper layer made first would repeat the same narrowing inside
itself. #2145 was first because its exe reading of whether another map's objects stay live also decided case 2 of #1369; it is answered (ledger NLD9, NLD10, PR #4847) and #2145 itself is parked in #4718.
#4186 (Virgil's items vanish) is a symptom whose cause is not known yet. Its reproduction is run after #4151 and #4140 and
starts from what they changed. #2098, #3761 and #4019 are refusals of the window reader in `Arcanum.Data` and close the layer.

Lane A, in work order:

| # | Issue | Short title | Blocked by |
| --- | --- | --- | --- |
| 1 | [#4281](https://github.com/Simarglok/arcanum-steamwoven/issues/4281) | A script's teleport of a follower with followers of its own is refused | none |
| 2 | [#3720](https://github.com/Simarglok/arcanum-steamwoven/issues/3720) | An NPC's waiting script teleport is dropped when the hero's map changes first | none |
| 3 | [#3721](https://github.com/Simarglok/arcanum-steamwoven/issues/3721) | Mover and arrival tile notices and homecoming requests are not covered by saves | none |

Lane C, in work order:

| # | Issue | Short title | Blocked by |
| --- | --- | --- | --- |
| 1 | [#2145](https://github.com/Simarglok/arcanum-steamwoven/issues/2145) | Leader of another map: are NPC objects live across maps in the original | none |
| 2 | [#4151](https://github.com/Simarglok/arcanum-steamwoven/issues/4151) | Items of a companion from another main-map window are read from their prototypes | none |
| 3 | [#4140](https://github.com/Simarglok/arcanum-steamwoven/issues/4140) | A dropped item and the body of a companion of another main-map window are not drawn or click... | none |
| 4 | [#2241](https://github.com/Simarglok/arcanum-steamwoven/issues/2241) | Dialog bubble over a carried companion of another map draws nothing (visitor model) | none |
| 5 | [#4271](https://github.com/Simarglok/arcanum-steamwoven/issues/4271) | A dialog guard misses a carried companion body named by two maps | none |
| 6 | [#2541](https://github.com/Simarglok/arcanum-steamwoven/issues/2541) | Transform (script action 40) of a follower of the PC that is a carried companion of another map | none |
| 7 | [#4186](https://github.com/Simarglok/arcanum-steamwoven/issues/4186) | Items given to Virgil vanish on a map change and come back elsewhere | none |
| 8 | [#2098](https://github.com/Simarglok/arcanum-steamwoven/issues/2098) | Window plan: held items without a location, and unit tests for the plan's held-item counting | none |
| 9 | [#3761](https://github.com/Simarglok/arcanum-steamwoven/issues/3761) | AREA inventory view refuses two installed windows with a parented ground item (done: ARC-DATA-3761, all 241 main-map windows build) | none |
| 10 | [#4019](https://github.com/Simarglok/arcanum-steamwoven/issues/4019) | AREA inventory view refuses an installed main-map window with InventoryFlagMismatch | none |

## Layer 2: character values

An NPC's effective stat is one value in the original: the stat getter (0x4B0490) adds the effect list, the sector's aptitude
adjustment and, for the PC, the background. In Steamwoven every reader builds its own context:

- the combat values passed a sector adjustment of 0 (#3975, now the sector of the NPC's place through `GameSessionOwner.NpcSectorAptitude`);
- the best-items chooser read the stored stats without the effect list (#4045, now built under the list);
- a summon copies the summoner's base alignment, not its effective one (#2746);
- the undead bit was read from the data flags when the life row was built (#1323, now laid over by the session's written critter flags);
- companion facts are captured once (#1642);
- the PC backgrounds 66-68 are missing (#4006).

AI decisions, combat rolls, spell eligibility and item choices above all read these values. #3975 and #4045 both change the NPC
stat code in `Arcanum.Session`, so they run one after the other in lane C.

Lane C, in work order:

| # | Issue | Short title | Blocked by |
| --- | --- | --- | --- |
| 1 | [#3975](https://github.com/Simarglok/arcanum-steamwoven/issues/3975) | An NPC's aptitude leaves out the adjustment of its sector outside get stat | none |
| 2 | [#4045](https://github.com/Simarglok/arcanum-steamwoven/issues/4045) | An NPC's best-items choice reads none of the NPC's effect list | none |
| 3 | [#2746](https://github.com/Simarglok/arcanum-steamwoven/issues/2746) | Summon alignment copy: an NPC summoner's effective alignment (effects included) is copied by... | none |
| 4 | [#1323](https://github.com/Simarglok/arcanum-steamwoven/issues/1323) | Combat and life readers of a spell-written undead bit (#1142 tail) | none |
| 5 | [#4006](https://github.com/Simarglok/arcanum-steamwoven/issues/4006) | Backgrounds 66, 67 and 68 do not change the PC's strength, dexterity, intelligence and willp... | none |
| 6 | [#1642](https://github.com/Simarglok/arcanum-steamwoven/issues/1642) | Companion template and visitor facts keep the level and alignment captured once, ignoring la... | none |

## Layer 3: AI host lifecycle

The AI host holds every run on the shown map. Today a change of the viewer's companion group retires the host and drops every run
(#4135). A hero follower outside the group reads as dead to other NPCs (#4136). A rebuild drops the created critters' tile notices
(#3722). The host's existence test misses forgotten, other-map and viewer-removed objects (#1369). The intermittent fault in `FireAiTick` (#3148) has no confirmed lifecycle cause and sits early in layer 6. The AI behaviour issues of layer 6 (pickups, door goals,
spread-out, follower skills, spell casts) assume a host that keeps its runs and knows which objects exist. #1423 and #3722 build
directly on #4135.

Lane A, in work order:

| # | Issue | Short title | Blocked by |
| --- | --- | --- | --- |
| 1 | [#4135](https://github.com/Simarglok/arcanum-steamwoven/issues/4135) | A companion entering the viewer's group retires the AI host, dropping every run | none |
| 2 | [#4136](https://github.com/Simarglok/arcanum-steamwoven/issues/4136) | A hero follower outside the viewer's group reads as dead to the other NPCs' AI | none |
| 3 | [#3722](https://github.com/Simarglok/arcanum-steamwoven/issues/3722) | An AI host rebuild drops the tile notices of created critters | [#4135](https://github.com/Simarglok/arcanum-steamwoven/issues/4135) |
| 4 | [#1369](https://github.com/Simarglok/arcanum-steamwoven/issues/1369) | Enemy-list purge: host existence test misses forgotten, other-map and viewer-removed objects | none (#2145 answered, parked in #4718) |
| 5 | [#2542](https://github.com/Simarglok/arcanum-steamwoven/issues/2542) | Destroyed NPC: flee-from field (0xE6) and followers of a destroyed leader (leader field 0x11... | none |

## Layer 4: script run order

Several runs of one trigger apply and print in an order, script points sit at fixed places around the executors, and a map arrival
runs the Teleported events, the sector light and sound and the sector script in an order. This layer settles those orders:

- the run's ordered line list (#4362) and the message order on it (#3972);
- the unwear executor before point 25 (#4286);
- the miss script after the sound and the AI reaction (#4259);
- the nesting of points 15 and 16 (#2852);
- the arrival order (#2987, #2989 and #2970 are readings that feed #2850), and a held talk against a journey's map change (#3240).

The item moves of layer 5 run their remove-item and insert-item scripts inside these run sets, so the order is settled before them.

Lane A, in work order:

| # | Issue | Short title | Blocked by |
| --- | --- | --- | --- |
| 1 | [#4259](https://github.com/Simarglok/arcanum-steamwoven/issues/4259) | Weapon miss script runs before the miss sound and AI reaction; the original runs it after | none |
| 2 | [#2852](https://github.com/Simarglok/arcanum-steamwoven/issues/2852) | Point 15/16 scripts: one slot check per AI pass, shared nesting bound | none |

Lane B, in work order:

| # | Issue | Short title | Blocked by |
| --- | --- | --- | --- |
| 1 | [#4362](https://github.com/Simarglok/arcanum-steamwoven/issues/4362) | Print order: remove-item and insert-item lines of effects applied at their line come after t... | none |
| 2 | [#3972](https://github.com/Simarglok/arcanum-steamwoven/issues/3972) | Message order: a blessing and a level-up in the same frame may post out of script order | [#4362](https://github.com/Simarglok/arcanum-steamwoven/issues/4362) |
| 3 | [#4286](https://github.com/Simarglok/arcanum-steamwoven/issues/4286) | Drops of a worn item and the wear swap run the unwear executor after points 25/28 (0x467860) | none |

Lane C, in work order:

| # | Issue | Short title | Blocked by |
| --- | --- | --- | --- |
| 1 | [#2987](https://github.com/Simarglok/arcanum-steamwoven/issues/2987) | Read what a pending Teleported event does across a save, and the entry precheck 0x4BCB70 | none |
| 2 | [#2989](https://github.com/Simarglok/arcanum-steamwoven/issues/2989) | Do the PC's new-game placement or a pre-made character give it followers? | none |
| 3 | [#2970](https://github.com/Simarglok/arcanum-steamwoven/issues/2970) | Oracle check: run-time order of Teleported events of the PC and its followers on another-map... | none |
| 4 | [#2850](https://github.com/Simarglok/arcanum-steamwoven/issues/2850) | Sector light and sound schemes at the hero's arrival, and sector script at new-game placement | [#2987](https://github.com/Simarglok/arcanum-steamwoven/issues/2987), [#2989](https://github.com/Simarglok/arcanum-steamwoven/issues/2989) |
| 5 | [#3240](https://github.com/Simarglok/arcanum-steamwoven/issues/3240) | A call's talk held behind a world-map journey is lost when the journey's map change applies... | none |

## Layer 5: item move core

Every item move and destroy runs the item's scripts:

- the destroy point at all the callers of the object destroy 0x43CCA0 (#2759);
- the remove-item script on an emptied gold or ammunition pile, and where it sits in the run set (#3256, #3255, #3257, #3258);
- the re-checks of a merge after scripts ran (#3228);
- the refused new pile or created item left on the ground (#3232, #3233, #3239, #3993);
- the summoned critter's inventory walk at its end (#1834, #2948, then #2583 and #2974);
- the old-save made items (#4047).

#2088 is first: its exe reading decides whether two NPCs can share one gold stack, which the gold-pile issues build on. Barter,
throws, loot, shops and NPC pickups (layer 6) all move items through this core.

Lane B, in work order:

| # | Issue | Short title | Blocked by |
| --- | --- | --- | --- |
| 1 | [#2088](https://github.com/Simarglok/arcanum-steamwoven/issues/2088) | Read in the original how a critter's gold handle that names another critter's gold stack is... | none |
| 2 | [#2759](https://github.com/Simarglok/arcanum-steamwoven/issues/2759) | Item destroy point (2): the other 0x43CCA0 callers of items (use-up, merge, decay, junk diss... | none |
| 3 | [#2906](https://github.com/Simarglok/arcanum-steamwoven/issues/2906) | AI spend: a refused remove-item script (28) leaves the NPC's scroll with its run sources alr... | none |
| 4 | [#2537](https://github.com/Simarglok/arcanum-steamwoven/issues/2537) | NPC item use script: clear spell-run sources of an item the script destroys, and test the vi... | none |
| 5 | [#4077](https://github.com/Simarglok/arcanum-steamwoven/issues/4077) | Script destroy of a lying or thrown item: no durability-budget pre-check | none |
| 6 | [#2534](https://github.com/Simarglok/arcanum-steamwoven/issues/2534) | Container script destroy: regeneration fallback without the generation world, no-cell contai... | none |
| 7 | [#3256](https://github.com/Simarglok/arcanum-steamwoven/issues/3256) | Gold/ammo move that makes a new destination pile: run the source's remove-item script (28) a... | none |
| 8 | [#3255](https://github.com/Simarglok/arcanum-steamwoven/issues/3255) | Script take-gold action (0x447220 line 324): identify the action and run 28 for the pile it... | [#3256](https://github.com/Simarglok/arcanum-steamwoven/issues/3256) |
| 9 | [#2882](https://github.com/Simarglok/arcanum-steamwoven/issues/2882) | Insert-item script (21) for NPC-to-NPC pick-pocket gold and the dialog's follower payment | none |
| 10 | [#3258](https://github.com/Simarglok/arcanum-steamwoven/issues/3258) | Hero shot and throw: a refused last-ammunition spend (remove-item script 28 not applicable)... | none |
| 11 | [#3257](https://github.com/Simarglok/arcanum-steamwoven/issues/3257) | Tests: SpendAmmo callers (shot, NPC shot and throw, critical miss, cell payment, script ammu... | [#3258](https://github.com/Simarglok/arcanum-steamwoven/issues/3258) |
| 12 | [#3228](https://github.com/Simarglok/arcanum-steamwoven/issues/3228) | Ammunition stack merge: re-check overflow and ammo-record budget after the incoming object's... | none |
| 13 | [#3229](https://github.com/Simarglok/arcanum-steamwoven/issues/3229) | Crafted ammunition units joining a stack (AddAmmoUnits): establish from the exe whether the... | none |
| 14 | [#3232](https://github.com/Simarglok/arcanum-steamwoven/issues/3232) | Hero's refused new ammunition stack lies on the hero's tile instead of refusing the move | none |
| 15 | [#3233](https://github.com/Simarglok/arcanum-steamwoven/issues/3233) | Refused created item of the script create-item action (AddItemToNpc) and restock plan: read... | none |
| 16 | [#3239](https://github.com/Simarglok/arcanum-steamwoven/issues/3239) | Barter open: a merchant without a pile gets one ground object per container pile, not one me... | none |
| 17 | [#3993](https://github.com/Simarglok/arcanum-steamwoven/issues/3993) | An overloaded hero's first gold pile is not refused for weight | none |
| 18 | [#2606](https://github.com/Simarglok/arcanum-steamwoven/issues/2606) | Throw give-back: split stack (ammunition, gold) with a throw script and an insert-item scrip... | none |
| 19 | [#4047](https://github.com/Simarglok/arcanum-steamwoven/issues/4047) | Saves from before ARC-SCRIPT-4040: made items recorded with no weight or complexity read 0 | none |
| 20 | [#1834](https://github.com/Simarglok/arcanum-steamwoven/issues/1834) | E1-f follow-up: mark the summoned creature's carried items (spell flag 0x4000, item flag 0x20) | none |
| 21 | [#2948](https://github.com/Simarglok/arcanum-steamwoven/issues/2948) | Created critter with spell flag 0x4000 (summon): its end runs the full inventory walk 0x4638... | [#1834](https://github.com/Simarglok/arcanum-steamwoven/issues/1834) |
| 22 | [#2583](https://github.com/Simarglok/arcanum-steamwoven/issues/2583) | Created critter destroy: a refused drop (budget, tile) keeps a summon from expiring; settle... | [#2948](https://github.com/Simarglok/arcanum-steamwoven/issues/2948) |
| 23 | [#2974](https://github.com/Simarglok/arcanum-steamwoven/issues/2974) | Encounter creature destroy refused by a remove-item script (28) leaves it standing: no retry | [#2948](https://github.com/Simarglok/arcanum-steamwoven/issues/2948) |

## Layer 6: built on top

Combat, spells, AI behaviour, barter and other interface behaviour, item-specific scripts, and the tests, smokes and censuses that
change no behaviour. These issues build on layers 1-5 and are worked after them in each lane. Inside a lane, behaviour comes first,
then readings and censuses, then tests and smoke steps. #4162 (a retargeted NPC walk replans) is the first in lane A because every
AI walk depends on it. #4355 (the elven ruins smoke failure on main) is the first in lane C because it blocks the complete smoke.

Lane A, in work order:

| # | Issue | Short title | Blocked by |
| --- | --- | --- | --- |
| 1 | [#4162](https://github.com/Simarglok/arcanum-steamwoven/issues/4162) | A retargeted NPC walk finishes its old segment before it plans again | none |
| 2 | [#3148](https://github.com/Simarglok/arcanum-steamwoven/issues/3148) | Smoke ai-cast-pass: intermittent NullReferenceException in GameSessionOwner.FireAiTick (defa... | none |
| 3 | [#2196](https://github.com/Simarglok/arcanum-steamwoven/issues/2196) | Combat: after EX15 the Original setting's blocker immediate AI pass (0x4B52FC) and the redir... | none |
| 4 | [#2725](https://github.com/Simarglok/arcanum-steamwoven/issues/2725) | Stray strike of a flight whose thrower died (critical miss self-hit kill): NpcAttack runs fo... | none |
| 5 | [#1933](https://github.com/Simarglok/arcanum-steamwoven/issues/1933) | Combat: a flight line restart does not move the destination as the original does (0x42F6A0) | none |
| 6 | [#2184](https://github.com/Simarglok/arcanum-steamwoven/issues/2184) | Boomerang turn: the original's turning tick keeps stepping outward into the next tile (lefto... | none |
| 7 | [#2013](https://github.com/Simarglok/arcanum-steamwoven/issues/2013) | NPC's thrown item is not the weapon of its flying hit's own hit effect (0x4377C0) | none |
| 8 | [#2738](https://github.com/Simarglok/arcanum-steamwoven/issues/2738) | Weapon eye candy leftovers 2: looping entry sound, static entry quirk, NPC begin gates, type... | none |
| 9 | [#2407](https://github.com/Simarglok/arcanum-steamwoven/issues/2407) | Oracle check of two off-flag throw paths: PC item-cursor tile throw, NPC default-throws weap... | none |
| 10 | [#2547](https://github.com/Simarglok/arcanum-steamwoven/issues/2547) | Hero throw of a spare of the wielded prototype: spares that are not kit items (taken or made... | none |
| 11 | [#2548](https://github.com/Simarglok/arcanum-steamwoven/issues/2548) | Hero throw of a spare: weapon wear and critical-miss weapon steps read the wielded weapon st... | none |
| 12 | [#2560](https://github.com/Simarglok/arcanum-steamwoven/issues/2560) | Hero click start: a refused level-3 interrupt applies the click's flags to the main run (0x5... | none |
| 13 | [#2545](https://github.com/Simarglok/arcanum-steamwoven/issues/2545) | Hero click on an attacker: follower portrait release and the ClickFacts request port do not... | none |
| 14 | [#2633](https://github.com/Simarglok/arcanum-steamwoven/issues/2633) | Hero attack walk ended by NoWalkStep: the Shift 'target not in reach' notice is lost (tail o... | none |
| 15 | [#2863](https://github.com/Simarglok/arcanum-steamwoven/issues/2863) | Shift use/loot/pickup out of reach in a round: end the participant's round turn, closed door... | none |
| 16 | [#2710](https://github.com/Simarglok/arcanum-steamwoven/issues/2710) | Attack dispatcher ammunition refusal: play the weapon's out-of-ammunition sound for the ordi... | none |
| 17 | [#2721](https://github.com/Simarglok/arcanum-steamwoven/issues/2721) | Combat: an NPC whose wielded weapon names no attack ART file swings bare-handed (the origina... | none |
| 18 | [#2800](https://github.com/Simarglok/arcanum-steamwoven/issues/2800) | Check companion attack animation for spear and ranged weapons (left from #2769) | none |
| 19 | [#1683](https://github.com/Simarglok/arcanum-steamwoven/issues/1683) | Hero ranged critical-miss self-hit: taunt kind 0 at the projectile strike (0x4B2870) | none |
| 20 | [#1691](https://github.com/Simarglok/arcanum-steamwoven/issues/1691) | Script attack (36): an item as the attacker, and a carried follower through the real AI host | none |
| 21 | [#2874](https://github.com/Simarglok/arcanum-steamwoven/issues/2874) | Kill log (0x4F5330) for spell and trap kills | none |
| 22 | [#3984](https://github.com/Simarglok/arcanum-steamwoven/issues/3984) | A raised critter keeps its pool of blood | none |
| 23 | [#3987](https://github.com/Simarglok/arcanum-steamwoven/issues/3987) | Use of a trigger object charges no action points in a turn-based round | none |
| 24 | [#2605](https://github.com/Simarglok/arcanum-steamwoven/issues/2605) | NPC throw: insert-item script of the give-back when a throw script refuses (0x4617F0) | [#2606](https://github.com/Simarglok/arcanum-steamwoven/issues/2606) (L5, lane B) |
| 25 | [#2624](https://github.com/Simarglok/arcanum-steamwoven/issues/2624) | AI skill attempt (0x4C7160): pick pocket plant, item and ammo variants, and the thief's caug... | none |
| 26 | [#2869](https://github.com/Simarglok/arcanum-steamwoven/issues/2869) | Pass the attempt's item as the extra object to points 33 and 11 of an NPC pick pocket | [#2624](https://github.com/Simarglok/arcanum-steamwoven/issues/2624) |
| 27 | [#2666](https://github.com/Simarglok/arcanum-steamwoven/issues/2666) | Exe check of 0x4C7160 spot trap and dodge: operand signs and the null-target read of 0x4BBDD0 | none |
| 28 | [#2751](https://github.com/Simarglok/arcanum-steamwoven/issues/2751) | Follower lock pick: lockpicks with charges, a magical flag or no-ranged-use go to the item-u... | none |
| 29 | [#2888](https://github.com/Simarglok/arcanum-steamwoven/issues/2888) | Portal step test: skip the unlock script and block for walkers that cannot handle portals | none |
| 30 | [#4170](https://github.com/Simarglok/arcanum-steamwoven/issues/4170) | Hero's door click ignores the leaving-a-building case of the open attempt | none |
| 31 | [#4171](https://github.com/Simarglok/arcanum-steamwoven/issues/4171) | A free NPC's own key does not open an always locked door | none |
| 32 | [#1351](https://github.com/Simarglok/arcanum-steamwoven/issues/1351) | Step apart from the follow request's in-range branch and the leaderless routine's end (0x436... | none |
| 33 | [#1492](https://github.com/Simarglok/arcanum-steamwoven/issues/1492) | WAIT bit edges: timer of a free NPC that joins, unforced leave whose unwait is refused | none |
| 34 | [#2543](https://github.com/Simarglok/arcanum-steamwoven/issues/2543) | Hero-led follow check and unforced leave: read the mind-control controller record (the roste... | none |
| 35 | [#1421](https://github.com/Simarglok/arcanum-steamwoven/issues/1421) | Spread-out order of the viewer starts goal 69 | none |
| 36 | [#1423](https://github.com/Simarglok/arcanum-steamwoven/issues/1423) | Spread-out starter: queued-goal branch and a follower joined on this map | [#4135](https://github.com/Simarglok/arcanum-steamwoven/issues/4135) (L3, lane A) |
| 37 | [#2959](https://github.com/Simarglok/arcanum-steamwoven/issues/2959) | Tile scripts of followers: wait-flag rule, followers of followers, same-map teleport and the... | none |
| 38 | [#4024](https://github.com/Simarglok/arcanum-steamwoven/issues/4024) | An NPC does not make the original's 1 in 100 pickup of any item (0x4AC380) | none |
| 39 | [#4013](https://github.com/Simarglok/arcanum-steamwoven/issues/4013) | An NPC's take out of a junk pile runs a map row's get script and skips its remove-item script | [#4024](https://github.com/Simarglok/arcanum-steamwoven/issues/4024) |
| 40 | [#1713](https://github.com/Simarglok/arcanum-steamwoven/issues/1713) | NPC pickup: does the original's search re-target an item whose get script answered skip defa... | none |
| 41 | [#1715](https://github.com/Simarglok/arcanum-steamwoven/issues/1715) | NPC pickup scripts: run the item scripts with the NPC as the wearer-style target (effects, s... | none |
| 42 | [#4037](https://github.com/Simarglok/arcanum-steamwoven/issues/4037) | An NPC's auto-level rewield leaves a map-worn light item's saved light | none |
| 43 | [#4179](https://github.com/Simarglok/arcanum-steamwoven/issues/4179) | A follower's best-items wield refused for lack of a wielder is silent and drops the re-wield... | none |
| 44 | [#1175](https://github.com/Simarglok/arcanum-steamwoven/issues/1175) | MA-8 remainder: Trait/Polymorph limits (record 222) | none |
| 45 | [#1191](https://github.com/Simarglok/arcanum-steamwoven/issues/1191) | Spell-run ending remainders: summon death (MT17), worn-store recharge event, carried-run tic... | none |
| 46 | [#2556](https://github.com/Simarglok/arcanum-steamwoven/issues/2556) | Spell on an inventory item: items of a session-made junk pile are not targets (the pile is n... | none |
| 47 | [#2675](https://github.com/Simarglok/arcanum-steamwoven/issues/2675) | Ai-cast-pass: an NPC's summoned creature kills the hero inside the pair, so the hero's cast... | none |
| 48 | [#2656](https://github.com/Simarglok/arcanum-steamwoven/issues/2656) | Ai-cast-pass triage: 23 spells where the NPC's cast and the hero's differ in component event... | [#2675](https://github.com/Simarglok/arcanum-steamwoven/issues/2675) |
| 49 | [#2657](https://github.com/Simarglok/arcanum-steamwoven/issues/2657) | Ai-cast-pass: the Resurrect list's spells (64, 190) are not run, no dead ally within eight c... | none |
| 50 | [#2706](https://github.com/Simarglok/arcanum-steamwoven/issues/2706) | Ai-cast-pass: observe Offensive 142 and 39 at an in-range, non-animal NPC foe, and read the... | none |
| 51 | [#3627](https://github.com/Simarglok/arcanum-steamwoven/issues/3627) | Single dying item event in Steamwoven once a record uses Parent_Dying | none |
| 52 | [#2009](https://github.com/Simarglok/arcanum-steamwoven/issues/2009) | Tests for the poison tick blood: NPC path, zero-damage tick, lethal tick | none |
| 53 | [#3028](https://github.com/Simarglok/arcanum-steamwoven/issues/3028) | NPC grenade stray strike (ARC-SCRIPT-2724) test gaps: heavy weapon keeps Generic == false; g... | none |
| 54 | [#2743](https://github.com/Simarglok/arcanum-steamwoven/issues/2743) | Tests for the shooter offset of NPC throw, redirect and cast line-of-fire paths (ARC-COMBAT-... | none |
| 55 | [#1607](https://github.com/Simarglok/arcanum-steamwoven/issues/1607) | Back-off: tests for retarget in place, range reached and gate refusal (ARC-AI-1512 review gaps) | none |
| 56 | [#2629](https://github.com/Simarglok/arcanum-steamwoven/issues/2629) | Smoke: a closed door stops a missed shot flying free (viewer wiring of #1725) | none |
| 57 | [#2558](https://github.com/Simarglok/arcanum-steamwoven/issues/2558) | Companion-click smoke: a menu choice with a missing follower_ui.mes message sends no order | none |
| 58 | [#2113](https://github.com/Simarglok/arcanum-steamwoven/issues/2113) | Guard witnesses: smoke stage with the shouted line bubble and a composite image | none |
| 59 | [#1444](https://github.com/Simarglok/arcanum-steamwoven/issues/1444) | Wander goals 65/66: read the path-failure branches of the nodes again | none |
| 60 | [#1350](https://github.com/Simarglok/arcanum-steamwoven/issues/1350) | Census NPC rows with flag 0x200 (standpoint latch / WAYPOINTS_BED) in the installed data | none |
| 61 | [#1443](https://github.com/Simarglok/arcanum-steamwoven/issues/1443) | Census of real-data wandering NPCs (flags 0x1000/0x2000) for the wander goals | none |

Lane B, in work order:

| # | Issue | Short title | Blocked by |
| --- | --- | --- | --- |
| 1 | [#3994](https://github.com/Simarglok/arcanum-steamwoven/issues/3994) | A created item a script gives an NPC that refuses it shows no floating text | none |
| 2 | [#3995](https://github.com/Simarglok/arcanum-steamwoven/issues/3995) | A refused item transfer to the hero shows the viewer's wording, or nothing, instead of the o... | none |
| 3 | [#3218](https://github.com/Simarglok/arcanum-steamwoven/issues/3218) | Hero-recipient created-object scripts: barter sale probe for the first gold pile, trap devic... | none |
| 4 | [#4076](https://github.com/Simarglok/arcanum-steamwoven/issues/4076) | Crafted item keeps no location field: a vicinity scan centred on it is empty | none |
| 5 | [#2420](https://github.com/Simarglok/arcanum-steamwoven/issues/2420) | Item set (point 21): toggle state of a looped scenery (script 1239) refuses the whole move | none |
| 6 | [#1897](https://github.com/Simarglok/arcanum-steamwoven/issues/1897) | Change art number (a59): remaining item cases (kit items, NPC-list items carried across maps... | none |
| 7 | [#3284](https://github.com/Simarglok/arcanum-steamwoven/issues/3284) | Shop-open regeneration: item scripts that need the shown map's use host (NPC names, world co... | none |
| 8 | [#2570](https://github.com/Simarglok/arcanum-steamwoven/issues/2570) | Merchant doll sale: item spells, art and light of the NPC wear and cross-run flags (tail of... | none |
| 9 | [#2571](https://github.com/Simarglok/arcanum-steamwoven/issues/2571) | Barter grid sale into an NPC: the weight and grid room test of 0x466510 instead of the diagn... | none |
| 10 | [#3343](https://github.com/Simarglok/arcanum-steamwoven/issues/3343) | Barter asks no quantity: the original asks it in both directions | none |
| 11 | [#2211](https://github.com/Simarglok/arcanum-steamwoven/issues/2211) | Barter smoke: allowed worn-item bet through the pointer, worn+container guard | none |
| 12 | [#4184](https://github.com/Simarglok/arcanum-steamwoven/issues/4184) | A merchant's barter opened from a dialog holds the merchant as AI partner; the original hold... | none |
| 13 | [#3234](https://github.com/Simarglok/arcanum-steamwoven/issues/3234) | Test the shop bet lines' @npcname@ (recognized merchant description) end to end | none |
| 14 | [#1907](https://github.com/Simarglok/arcanum-steamwoven/issues/1907) | Item identify and repair windows: a press on the coin pile (or another item outside the mode... | none |
| 15 | [#4191](https://github.com/Simarglok/arcanum-steamwoven/issues/4191) | Unidentified cursed items (Hexed Dagger) show as ordinary items | none |
| 16 | [#4190](https://github.com/Simarglok/arcanum-steamwoven/issues/4190) | Traps of Bessie Toone's mine (ground and chests) may not be placed | none |
| 17 | [#4260](https://github.com/Simarglok/arcanum-steamwoven/issues/4260) | Looting an empty body opens an empty window (original: a message and no window) | none |
| 18 | [#3787](https://github.com/Simarglok/arcanum-steamwoven/issues/3787) | Item 6050: its wield-off slot removes nothing, effect 222 stays and stacks with every wear (... | none |
| 19 | [#2988](https://github.com/Simarglok/arcanum-steamwoven/issues/2988) | Generator mark gate for the other script hosts (item, scripted-object, thrown-item hosts) | none |
| 20 | [#3281](https://github.com/Simarglok/arcanum-steamwoven/issues/3281) | Remove-item scripts of two items of one pile destroy: plan as one run set so the later run r... | none |
| 21 | [#3282](https://github.com/Simarglok/arcanum-steamwoven/issues/3282) | Tests: a junk pile's own loot (key, merged stack, whole stack or gold) runs the item's remov... | none |
| 22 | [#2907](https://github.com/Simarglok/arcanum-steamwoven/issues/2907) | Tests: AreaUseScripts used-item destroy lines of the remove-item script (28) and the viewer'... | none |
| 23 | [#1591](https://github.com/Simarglok/arcanum-steamwoven/issues/1591) | Smoke stage: the hero eats a 30282 food (heal, fatigue, poison, item gone) | none |

Lane C, in work order:

| # | Issue | Short title | Blocked by |
| --- | --- | --- | --- |
| 1 | [#4355](https://github.com/Simarglok/arcanum-steamwoven/issues/4355) | Elven ruins map smoke fails in the resources stage (AREA_RESOURCES_UNPLANNED_BODY) on main | none |
| 2 | [#3632](https://github.com/Simarglok/arcanum-steamwoven/issues/3632) | Same-map hero teleport leaves combat mode; the original leaves it only on a change of map | none |
| 3 | [#3631](https://github.com/Simarglok/arcanum-steamwoven/issues/3631) | NPC teleported alone to another map closes the windows it is a party of | none |
| 4 | [#3633](https://github.com/Simarglok/arcanum-steamwoven/issues/3633) | Close windows of a script teleport after the request and the fade-out; read the world map cl... | none |
| 5 | [#3642](https://github.com/Simarglok/arcanum-steamwoven/issues/3642) | Screens kept over a script teleport: failed destination publish and the retaken preview's fo... | none |
| 6 | [#2611](https://github.com/Simarglok/arcanum-steamwoven/issues/2611) | Rest step follower tree: test the walk order with two direct followers, a waiting follower u... | none |
| 7 | [#2021](https://github.com/Simarglok/arcanum-steamwoven/issues/2021) | Looping script eye candy sound is lost across a map change or load | none |
| 8 | [#2956](https://github.com/Simarglok/arcanum-steamwoven/issues/2956) | Quest side effects in scripts: alignment for a quest, the quest giver's reaction change and... | none |
| 9 | [#2837](https://github.com/Simarglok/arcanum-steamwoven/issues/2837) | Census of installed examine scripts with side effects (script-trigger audit TQ2) | none |
| 10 | [#2008](https://github.com/Simarglok/arcanum-steamwoven/issues/2008) | Healer talk of a companion: an AreaConversationHost-level test for a follower speaker | none |
| 11 | [#2555](https://github.com/Simarglok/arcanum-steamwoven/issues/2555) | Follower line voice: host-level test of the voice and listener gender, and the gender of a l... | none |
| 12 | [#2565](https://github.com/Simarglok/arcanum-steamwoven/issues/2565) | Smoke: observe the drawn stealth walk (hero and follower step with the stealth ART) and the... | none |
| 13 | [#2632](https://github.com/Simarglok/arcanum-steamwoven/issues/2632) | Census: which installed monster species have a stealth walk ART (animation 3) for a monster-... | none |
| 14 | [#3753](https://github.com/Simarglok/arcanum-steamwoven/issues/3753) | World-map encounter hold: state the host's duty in the summary and the registry row | none |

## Blocked-by relations

Each row is a GitHub "blocked by" relation on the first issue. The graph has no cycle (checked after the relations were set).

| Issue | Blocked by | Reason |
| --- | --- | --- |
| [#3722](https://github.com/Simarglok/arcanum-steamwoven/issues/3722) | [#4135](https://github.com/Simarglok/arcanum-steamwoven/issues/4135) | #4135 decides which companion-group changes still rebuild the AI host; #3722 keeps notices across exactly that rebuild |
| [#1423](https://github.com/Simarglok/arcanum-steamwoven/issues/1423) | [#4135](https://github.com/Simarglok/arcanum-steamwoven/issues/4135) | part 2 needs the host to admit a follower who joins after it was built, which #4135 builds instead of a host rebuild |
| [#3972](https://github.com/Simarglok/arcanum-steamwoven/issues/3972) | [#4362](https://github.com/Simarglok/arcanum-steamwoven/issues/4362) | #4362 makes one ordered list of a run's lines; the blessing/level-up message order is fixed on that list |
| [#3255](https://github.com/Simarglok/arcanum-steamwoven/issues/3255) | [#3256](https://github.com/Simarglok/arcanum-steamwoven/issues/3256) | the take-gold action runs 21 then 28 on the emptied pile through RunPileInserts, whose run-set split #3256 changes |
| [#3257](https://github.com/Simarglok/arcanum-steamwoven/issues/3257) | [#3258](https://github.com/Simarglok/arcanum-steamwoven/issues/3258) | #3258 adds the spend preflight to the hero shot and throw; the per-caller SpendAmmo tests pin the result after it |
| [#2605](https://github.com/Simarglok/arcanum-steamwoven/issues/2605) | [#2606](https://github.com/Simarglok/arcanum-steamwoven/issues/2606) | the NPC give-back's insert-item script runs on the give-back transfer (0x4617F0 -> 0x461810) that #2606 reads and builds |
| [#2656](https://github.com/Simarglok/arcanum-steamwoven/issues/2656) | [#2675](https://github.com/Simarglok/arcanum-steamwoven/issues/2675) | while an NPC's summoned creature kills the hero inside a pair, the Summon rows of the triage are not comparable |
| [#2583](https://github.com/Simarglok/arcanum-steamwoven/issues/2583) | [#2948](https://github.com/Simarglok/arcanum-steamwoven/issues/2948) | #2948 replaces the summon end's drop with the full inventory walk; the refused-drop policy is settled on that walk |
| [#2974](https://github.com/Simarglok/arcanum-steamwoven/issues/2974) | [#2948](https://github.com/Simarglok/arcanum-steamwoven/issues/2948) | the encounter-creature destroy refusal by a 28 sits in the same created-critter destroy walk #2948 rewrites |
| [#2850](https://github.com/Simarglok/arcanum-steamwoven/issues/2850) | [#2987](https://github.com/Simarglok/arcanum-steamwoven/issues/2987) | whether a pending Teleported event replays at a load decides #2850's 'a load does not run the sector script' |
| [#2850](https://github.com/Simarglok/arcanum-steamwoven/issues/2850) | [#2989](https://github.com/Simarglok/arcanum-steamwoven/issues/2989) | if a new-game party exists, #2850 must also run the followers' sector entry at the new-game placement |
| [#4013](https://github.com/Simarglok/arcanum-steamwoven/issues/4013) | [#4024](https://github.com/Simarglok/arcanum-steamwoven/issues/4024) | a reachability order, not a model change: PR #4025 found no built NPC pickup reaches the junk-pile take, and the owner rule builds reached cases first; #4024 builds the 1 in 100 pickup that reaches it |
| [#2869](https://github.com/Simarglok/arcanum-steamwoven/issues/2869) | [#2624](https://github.com/Simarglok/arcanum-steamwoven/issues/2624) | Kept (set before this pass): the attempt's item exists only in the plant, item and ammo variants #2624 builds (gold has no object) |
| [#2948](https://github.com/Simarglok/arcanum-steamwoven/issues/2948) | [#1834](https://github.com/Simarglok/arcanum-steamwoven/issues/1834) | Kept (set before this pass): the summon's end destroys the items the summon marked; #1834 writes that mark |

Removed:

- [#4045](https://github.com/Simarglok/arcanum-steamwoven/issues/4045) is no longer blocked by [#3975](https://github.com/Simarglok/arcanum-steamwoven/issues/3975): set by this pass and removed after review: #4045's chooser misses the effect list, #3975 the sector adjustment of other readers; they share no model change, only the NPC stat code, so they run one after the other in lane C.
- [#2882](https://github.com/Simarglok/arcanum-steamwoven/issues/2882) is no longer blocked by [#2624](https://github.com/Simarglok/arcanum-steamwoven/issues/2624): the NPC gold steal already exists (GameSessionNpcPickPocket.cs:140); #2882 only threads the script host into it, and the dialog payment already passes one (SessionDialogGoldPort.cs:83).

## Closures and comments

Closed as already done on `origin/main`:

- [#3394](https://github.com/Simarglok/arcanum-steamwoven/issues/3394) (combat host holder cache and the seed generation): commit
  `c9fd2bbdb` (ARC-SCRIPT-4121, PR #4131). `AreaCombatHost.DropStaleHolders` stamps `QueryInventorySeedGeneration()`.
- [#2967](https://github.com/Simarglok/arcanum-steamwoven/issues/2967) (the kill alignment step after the award): commit `36b526cee`
  (ARC-COMBAT-2873). `RecordDamageExperience` and the attack paths run `RunKillAlignment` before the leader-killing loop. This PR
  corrects the stale sentence in TQ25 of [script-trigger-conditions.md](../research/script-trigger-conditions.md).

No duplicates were found. Issues with close titles (#2537 and #2906, #2547 and #2548, #3994 and #3995, #2098 and #2088) cover
different paths.

Left open with a comment:

- #3281: the behaviour was built by ARC-SCRIPT-4627; only its test is open, so it is on layer 6.
- #2241: its blocker, the visitor model, is gone; the carried companion already had a cell on the shown map, so ARC-UI-2241 only pinned it in the follower-home smoke.
- #1191: its summon-death blocker is merged.
- #3642: its blocker #3630 is merged.
- #2088: its blocker #2036 is closed.
- #2882: its relation to #2624 was removed.

The `status:*` labels were not changed. The owner decides whether `status:blocked` comes off #2241, #1191 and #2882.

Not closed, although an earlier check rated it done: #4013. PR #4025 recorded that no built NPC pickup reaches its case, and the
issue stays open on purpose behind #4024.

## Suspected unreachable

The issue bodies or the code suggest that no installed script or data reaches these cases. This is suspected only; each lane checks
reachability as the first step of the issue and parks a confirmed case under #4718:

- **No installed script or record is known:** #1713 (no installed get script), #3218 (no scripted gold prototype), #3627 (no record
  uses `Parent_Dying`), #4271, and #2869 (no known point-11 script reads the extra object). (#1642 was checked: no installed spell writes level or
  alignment by TraitIdx, but installed scripts write an NPC's alignment by adjust stat, so it was built, ledger RM3e.)
- **Only a future script would show the order:** #4286 (two placed armour objects, and neither script reads what its spell changes)
  and #3256 (needs a scripted emptied source and a scripted new pile together).
- **No built case gives a party member an attack run on the party:** #2545 (the portrait release and the request port need one; ledger VCG21 names the open edges).
- **Tiny reach:** #2583 and #2974 (only an item with flag 0x400000 that the hero gave the critter).
- **Reachability not checked yet, by their own text:** #3720, #3722, #3972, #4037, #4076 and #4259.
- **A refusal needs a get script that skips the default, which no installed object has (ledger IV91), so only the insert-check
  refusals stay reachable:** #3228 and #3239.
