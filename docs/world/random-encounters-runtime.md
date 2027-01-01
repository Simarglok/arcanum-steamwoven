# Random encounters runtime

Status: **Implemented bounded component (Simulation rules, Session event and state, World host, viewer hook).** Work item ARC-WORLD-1159 (issue #1159, plan E2-c), 2026-11-12. While the game clock runs, a Random Encounters event comes due every 300 to 700 game minutes. If the hero is on the outdoor start map and in no named area, it rolls for an encounter at the place of the party: the hero's tile, or the world-map marker while the party travels with the map open. A fired roll makes created critters on two rings next to that place, closes the open world map (a journey lands where the marker stood) or the open rest window, and keeps the world map's opener closed for four real seconds. Saved state: the use count of each table row that fired (schema 97, section `encounters`); the pending event is in the `events` section.

Requirements: [FR-TRAVEL-003](../requirements/world-travel-runtime.md#fr-travel-003) (a random encounter depends on the route, area and time), [FR-TRAVEL-004](../requirements/world-travel-runtime.md#fr-travel-004) (sleep, the rest window's chance).

Every rule was read in the retail 1.0.7.4 `Arcanum.exe` ([ledger PO13–PO19](../research/ledger/npc-ai.md#random-encounters-built-arc-world-1159), level F1); the built rows are EN1–EN5 in the same section. No original data, text or art is stored: the tables are read from the player's `rules/wmap_rnd.mes` at run time (the module copy wins over the base one), and the tests use invented tables.

## Layers

| Layer | Holds |
| --- | --- |
| `Arcanum.Simulation.Travel` | `EncounterTables.Parse` (the three charts and the tables, the loader's quirks), `EncounterRules` (region lookup, terrain value, table index, eligibility, `Roll` over an injected draw, `Spot`) |
| `Arcanum.Session` | The event kind `encounter.random`, `GameSessionOwner.FireRandomEncounter` (re-arm, roll, create critters, count the row), `SessionEncounterState` (schema 97), notices for the host (`TakeEncounterNotices`) |
| `Arcanum.World` | `AreaEncounterHost` (tables and the place of the roll, asked at each firing), `AreaWorldMap.ReadEncounterTables`, `AreaStartMapAreas.InTownMapSector`, `AreaEventWorld` forwarding |
| `Arcanum.Data` | `WorldAreas.TerrainWordAt`: the terrain word of a sector of the start map's grid |
| Viewer | `TerrainViewerAreaEncounters` (the place, the notices, closing the windows, the lock), stage `encounters` |

## The roll, in the original's order of draws

1. The event re-arms itself (a draw of 300..700 minutes) before anything else.
2. The host names the place or none. None (not the start map, or the hero stands in a named area) ends the firing.
3. With tables loaded: the chance is the frequency chart's value at the place (default 5), times 5 while the rest window is open; a draw of 1..100 above it ends the roll.
4. The power chart's value (default 2; 0 ends the roll). A place in a sector with a town map ends it. The terrain value of the sector's terrain word (both types must have a value) ends it when 0.
5. The table: the override chart's value when it is not -1, else night + 2 × (power + 3 × terrain value) − 8 (night is the game hour before 6 or from 18). Outside the loaded tables ends the roll.
6. Eligible rows (hero level in range, global flag set, use count below the cap): none ends the roll. One draw of 1..sum of weights picks a row; its use count rises by one.
7. Group sizes (a draw only when a group's minimum differs from its maximum); a total of 0 ends the roll.
8. A draw of 1..100 below 51 puts the groups west of the place, else north of it; each creature stands on its ring spot (the first of a group one tile on, later ones in rings of three). A blocked spot is searched again from the hero's tile with six steps (during a journey: [below](#blocked-tiles-and-facing)); a creature still blocked or on a critter's tile is destroyed. Each creature left turns toward the place of the roll. The first creature of every group after the first stands on the first group's first tile, so it is lost (the original's quirk, kept).

**Prototype lookup (ARC-WORLD-4603).** Each group stores a signed 32-bit
basic number. Zero ends the slots before the size draw. On a fired roll,
`EncounterRules.Roll` resolves one file ID per active slot, even when the
raw ID exists. The retail 1.0.7.4 exports show 0x559260 → 0x559550 →
0x4685A0 → 0x468860, adding decimal 20 at 0x468867 before 0x4E6540
builds the type-1 ID. Session creation and hosting use the result directly.
Scripts already convert their own operands (PG8). Saved creations retain
their recorded IDs. For malformed input we refuse negative and overflowing
numbers and IDs beyond the session limit, counting those creatures as lost.
This guard avoids retail's unchecked arithmetic.

The creatures are the session's created critters (`oid:critter:n`) with no encounter flag, hosted by the AI host and given their goods by the viewer's creation path. The AI makes them hostile or not as their prototypes say.

## Blocked tiles and facing

ARC-WORLD-5778, [ledger R5778-1 to R5778-3](../research/ledger/ARC-WORLD-5778.md).

- **Facing.** A made creature is turned from the tile it ends on toward the place of the roll: the hero's tile, or the marker of a journey, where the party lands. The facing is its recorded place (`npc.pos`), so the AI host stands it so and a save keeps it.
- **Blocked tiles.** The shown window answers for its own tiles; any other tile of the start map is read from its sector (`SectorTileBlocks`, held by `AreaStartMapTiles`): the block mask, the facade bit, the tile name's flags. During a journey the marker is mostly far outside the window, so every tile is read this way. The first read opens the shared content stack (up to about 0.2 s in a roll that ends the journey and loads the landing anyway); a sector then takes about a millisecond.
- **Another critter's tile** ([ledger R6361-1, R6361-2](../research/ledger/ARC-WORLD-6361.md)). The shown window's map answers for its own tiles; for any other tile the session's residency does, which holds every mobile object of the start map with the session's changes: a moved critter counts where it was left, a dead one counts, a destroyed, switched-off or departed one does not. Without an open residency only the window's critters are seen. One sector of a journey has such a critter within reach of a roll: (1545, 656) (`AreaEncounterCrittersTests`).
- **The search during a journey** (rule-mode switch `EncounterSearchStartsAtHero`). Original starts at the hero's tile, which is the one the party left: the creature stands there and not at the encounter. Steamwoven starts at the marker, over the tiles alone, and ends beside the party.
- **The home of a moved creature** (rule-mode switch `MovedEncounterCreatureKeepsBlockedHome`, [ledger R6996-1](../research/ledger/ARC-WORLD-6996.md)). Original records the blocked tile as its day and night standpoint (`npc.standpoint.day`, `npc.standpoint.night`, saved), so the AI's forced standpoint step puts it back there. Steamwoven records nothing: its row's standpoints, the tile it was moved to, hold.
- **Where it is met.** The marker stands on sector centres. Of the sectors a journey may cross and a roll may fire in, 17 authored ones have a blocked ring spot of 1,569,032; no terrain template has one (`AreaEncounterTilesTests`).

## Closing the windows (viewer)

For a fired roll: an open world map closes; during a journey `AreaWorldMap.StopForEncounter` ends it where the marker stood, near a town too (the critters stand round the marker; a journey that has just arrived keeps its landing, [ledger R6994-2](../research/ledger/ARC-WORLD-6994.md)) and its opener (`W`, the bar button) is refused with message 602 for 4,000 real milliseconds; else an open rest window closes (0x57B450). The tick that ends a journey stops at once, as the landing replaced the map's lighting driver. The original's hook closes the map inside the event; the viewer acts on the notice after its frame, and one long frame (up to 250 ms of real time) holds several travel steps of 62 ms, so while a fired roll waits for the host `AreaWorldMap.Step` moves nothing (ARC-DEV-3736; before it the party could land up to three steps past the marker).

## Limits (NOT READY)

- The arming is at the first event pass of a host with tables, not at a new game's start; a save from before holds no event and arms at its first pass.
- The `-norandom` switch is not read.
- A roll on another map, or with the hero in a named area, only re-arms.

## Marker town map (ARC-WORLD-4604)

The [regional audit](encounter-regions.md#direct-route-control) found a reconstruction slip.
The hero area check still requires a matching area. After chance and power,
0x558ED5–0x558EEA checks the marker's own 64×64 sector via 0x4CFC50 and
0x4BE380. Any nonzero town ID blocks before terrain, even one sector short
of an anchor. A failed sector lookup returns zero.

At load, the viewer reads each authored start-map sector once through
`WorldCatalog.ReadSector` under the catalog file and decode limits.
It keeps the anchor IDs and a set of other sectors with nonzero IDs.
Missing or refused files contribute zero. Shown state wins, including zero.
No file reads or map scans occur in the roll. With no shown sectors,
`AreaEncounterRealDataTests` checks that (79136,105568) blocks and
(79200,105504) passes this gate on the installed module.

## Verification

`EncounterTablesTests`, `EncounterRulesTests` (Simulation), `EncounterStateTests` (Session: the chain, the roll, the critters, the counts, the save and the schema step), `AreaWorldMapTests` (the town-map sector test, the tables on the data), a census and installed row replays under `RealData` (`AreaEncounterRealDataTests`), and the native stage `encounters` (a native smoke run has no encounters for any other stage: a roll would close the windows and end the journeys they observe, and the chain's draws would move the seeded stream they count on) (`./arcanum smoke pr --stages encounters`): a forced roll makes critters that the AI host holds, closes the rest window, closes the world map and locks its opener for 4 s, and ends a journey in a landing at the marker.

The opt-in `AreaEncounterRealDataTests` replays installed tables at the
[recorded markers](encounter-regions.md#five-checks-that-passed) with
controlled rolls. It forces the selected basic numbers and sizes through a
session event on an open synthetic sector, checks field 22 against the
description catalogue and verifies AI admission. Row 53600 gives Black
Bear 28419, 53700 Kite Scout 27356, 53802 four Wolves 28339. For 53801,
one Black Bear 28419 and three Black Bear Cubs 28423 yield the bear and
two hosted cubs after the shared first spot collision. The recorded
one-cub roll lost its only cub. This check does not replay the whole journey.

## Shrouded Hills encounter replay (ARC-WORLD-4584)

**Corrected by [ARC-WORLD-4602](encounter-regions.md).** The region,
table 37 and row 53700 agree with retail. The two level 35 creatures in
this Steamwoven save are a **reconstruction slip**. The encounter supplies
basic number 27336. Retail adds 20 and selects level 3 Kite Scout 27356.
The following replay describes the observed build through the draw and
its incorrect use of the basic number as a file ID.

### What the report establishes

Ctrl+B 2026-12-13_12-09-42, build `a03c5fac95`, map 1. After misses at
(89632,85280) and (89248,86048), the log at 08:09:31.854 UTC records a non-rest
roll at (88864,86816), table 37, row 53700, two made, none lost. The landing
ten milliseconds later has the same coordinates. The save has hero level 8,
one use of this row and two creations (critter 4 and 5) at game time
863104191 ms, also the re-arm event's origin. That gives hour 23 by
`ClockCalendar.TryDerive`. Both are prototype 27336 at (88864,86811) and
(88865,86811), the north pair from `EncounterRules.Spot`.

The save also contains four later creations of prototype 27337 (6–9).
The ARC-WORLD-081 log places each near 4 or 5. They are separate from the two
made by this roll. To check base levels, open the same game stack with
`AreaContentRoot.Discover` and `ContentStack.OpenShared`, read each number with
`ContentPrototypes.Open` and `PrototypeRecords.Read` in a local World test,
and inspect field 38, element 17, first word. The results are 35 for 27336
and 15 for 27337. These are prototype levels, without battle modifiers.
The later scripts and combat difficulty are outside this selection check.

### Reproduce with local inputs

1. Call `AreaWorldMap.LoadData` with the installed Arcanum module archive.
   At the marker above, `WorldTravelGeometry.Sector` gives (1388,1356).
   With empty shown sectors, `AreaStartMapAreas.AreaAt` coalesced to zero
   gives no named area and `InTownMapSector` is false. This checks the landing
   cell using the area table. The pre-landing hero tile and shown sectors
   were not recovered. The live hook checks the hero tile separately from
   the travel marker (PO15, PO19).
2. Use the loaded `Encounters` and `EncounterRules.RegionValue`. The first
   matching frequency and power circles are centred at (88128,78848), radius
   9600, giving 4 percent and power 1. No override applies. Read the sector
   with `Sectors.TerrainWordAt` and decode with `TerrainWord`. Types 4 and 4
   give value 7. PO16–PO17 therefore give 1 + 2 × (1 + 3 × 7) − 8 = 37.
3. Call `EncounterRules.Roll` with that marker, types 4 and 4, town and rest
   false, hour 23, level 8, flags false and prior uses zero. The last two
   are replay defaults. None of the four eligible rows requires a flag or
   limits uses. As in 0x559150, `RunRandomEncounter` supplies the hero's
   level, with no follower or party average. Row 53700 accepts 0 through 15.
   At 0x559010 the pick is strictly below the weight. With total 120 and
   first weight 50, picks 1–49 select this row. The size range is 1–2.
4. Feed `IEncounterRolls` the inclusive draws below in order. Both matching
   sequences now fire row 53700, size two, basic 27336 → file 27356, north. The other
   rows in this comparison are synthetic boundary checks.

| Hero level | Chance, pick, size if variable, side | Observed |
| --- | --- | --- |
| 8 | 1, 31, 2, 87 | 53700 |
| 8 | 1, 40, 2, 77 | 53700 |
| 15 | 1, 49, 2, 51 | 53700 |
| 8 | 1, 50, 51 | 53701, fixed size one |
| 16 | 1 | No eligible row |

The exact draw position is **ambiguous**. The saved deadline 893824191 ms
minus the re-arm origin gives 512 minutes. To repeat the inference locally,
construct `SeededRandom` with the save's hexadecimal seed at each prior draw
count from 0 through 15250 (15255 saved draws minus five). Using `TryNext`,
require 512 in 300–700 before testing chance in 1–100 (at most 4), pick in
1–120 (below 50), size in 1–2 (two) and side in 1–100. Discard runs exceeding
the saved count. Only counts 9333 and 14682 match, respectively the first
and second sequences above. Both also predict north. The log gives no
pre-roll counter to distinguish them. Neither sequence is a recorded trace.
