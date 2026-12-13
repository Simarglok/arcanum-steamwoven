# Encounter regions from the Crash Site to Dernholm

ARC-WORLD-4602 · FR-TRAVEL-003 · 2026-12-13 · Evidence only

**The five table choices fit the geography. The creature identities do not.**
[The earlier replay](random-encounters-runtime.md#shrouded-hills-encounter-replay-arc-world-4584)
correctly reproduced the draw. Retail adds 20 to the basic creature number
before looking up a prototype. Steamwoven used it directly. This turns a
Black Bear into a Slime Demon and a Kite Scout into a Slaver Araya.
[#4603](https://github.com/Simarglok/arcanum-steamwoven/issues/4603) corrected
that reconstruction slip for new encounters. The build column and route odds
below describe the earlier build. See the [installed row checks](random-encounters-runtime.md#verification). The [remote town fix](https://github.com/Simarglok/arcanum-steamwoven/issues/4604)
also closes the extra roll opportunity near arrival. Neither finding requires changing weights.

## Recorded journey

Local map 1 log, build `a03c5fac95`, Steamwoven rules, Ctrl+B 12:09:42.
Travel code and encounter paths checked against `0453818c9`. For each
ARC-UI-048 start count ARC-WORLD-1159 notices to the landing. Split at
successful ARC-WORLD-011 loads, including loads between interrupted legs.
Each recorded step here advanced one game hour.

- From the Crash Site vicinity, 9 and 12 steps out and back, then 31 to
  area 66 and 21 back to 67. From pixel (549,1302), **A** interrupted
  step 7 of 42 toward (590,1318). Load slot 30, then 42 toward (589,1316)
  reached Shrouded Hills. The same first check missed on this attempt.
- After local play, a three-step return to town and movement to (90051,84227),
  slot 38 starts at pixel (593,1316). The accepted waypoints (618,1368)
  and (765,1650) planned 334 steps. **B** stopped step 40. Reload 38,
  take (605,1344) and (665,1433) instead, **C** stopped step 27 of 117.
  Rejected clicks added no waypoints. Load 39 (B aftermath), then 38 again.
- Now 40 to (88800,86816), 55 to (86752,90336), then **D** at 51 of
  86 toward pixel (688,1497). Quicksave after D. **E** at 50 of 58
  toward (694,1520). Restore that quicksave and take 45, 50, 43 and 50
  steps via (84320,96480), (82400,99680), (80672,102432) to Dernholm
  (79163,105618). Slot 40 retains only D in the use counts.

### Five checks that passed

Sector is tile shifted right six on each axis. Marker pixel is
(2000 − sector X, sector Y), with tile centre 64 × sector + 32
(0x566CC0, 0x560F90, 0x561800). All five were non-rest, rearmed,
with no override and no nonzero town metadata at the marker. Words
are hexadecimal. Every pair of terrain types is (4,4), giving 7.
The check count includes the fire, within its interrupted leg only.

| Fire | Marker | Sector | Word | Check | Level / hour | Chance / power | Table / row | Made / lost |
| --- | --- | --- | --- | ---: | --- | --- | --- | --- |
| A | 92448,83360 | 1444,1302 | 2101 | 1 | 5 / ~14 | 4% / 1 | 36 / 53600 | 1 / 0 |
| B | 88864,86816 | 1388,1356 | 2103 | 5 | 8 / 23 | 4% / 1 | 37 / 53700 | 2 / 0 |
| C | 89312,85984 | 1395,1343 | 2101 | 4 | 8 / ~10 | 4% / 1 | 36 / 53600 | 1 / 0 |
| D | 85088,93600 | 1329,1462 | 2103 | 5 | 8 / 09 | 5% / 2 | 38 / 53802 | 4 / 0 |
| E | 83872,96800 | 1310,1512 | 2102 | 5 | 8 / ~11 | 5% / 2 | 38 / 53801 | 1 / 1 |

B and D use creation times 863104191 and 1244802991 ms, respectively.
Other hours use floor(game ms / 3600000) modulo 24 after adding steps
to slot 30 (373849656 ms), slot 38 (719019063 ms) or D. Intervening
clock time is unknown. Day/night agrees independently with the table.
Levels and flags carried forward from saves are assumptions where unsaved.
30 and 38 both set 2626 and clear 2094. Their pending deadlines were
396458368 and 722126511 ms. Neither is a fresh departure draw.

The hero area gate precedes the marker test (0x5595B0, 0x4CB6A0,
`AreaEncounterSites.At`). Candidate hero tiles are (92891,83341) for A,
(90051,84227) for B/C and the preceding landings for D/E. Their sectors
have zero or absent town metadata. A fire proves the live gate passed.
Shown sectors, exact hero state immediately before each landing, sector
diffs and the random stream at each check were not captured. A missing
sector in the project area query coalesces to area zero.

## Independent retail and mount checks

Retail 1.0.7.4 static export readings, [PO13–19](../research/ledger/npc-ai.md#random-encounters-built-arc-world-1159)
and [PG8](../research/ledger/scripts.md), compared with a local native
read of the configured stack. No retail battle or executable run.

1. **Mount and numbering agree.** Of the two `rules/wmap_rnd.mes`
   candidates, ModulePatch wins at ModuleLoaded (SHA-256 prefix
   `18adbe4500d5b883`), ahead of ModuleArchive (`d1e6a1d5e1020a8f`).
   The base template is another key. Map 1 terrain.tdf comes from
   ModuleArchive. At 0x5581E0, 54 plus line 49999's 2 gives 56
   zero-based tables. Start at 50000 + 100 × table. Read ordered groups
   First through Fifth at 0x558D40, stopping at a missing key.
2. **Region agrees at the overlap.** Chart bases 10000/20000/30000
   have 23/19/2 entries. At 0x558B80, 0x558D00, 0x558D20 and 0x558F30
   sort by increasing signed radius, take the first inclusive Chebyshev
   match (0x4B96F0). A–C match lines 10001/20001 centred on
   (88128,78848), radius 9600. B also matches 10016/20016 centred
   on (95680,96128), same radius and chance but power 3.
   Distances 7968 and 9312 both qualify. Replaying the 24-byte record
   sort at 0x58A548 (middle pivot, short partitions of at most eight
   use first-maximum extraction at 0x58A69C) gives power offsets
   9,7,8,14,13,17,6,4,2,12,11,1,5,3,0,15,16,10,18.
   Thus 1 precedes 16 even though retail lacks the project's stable
   ordering. D/E miss both charts and use defaults.
3. **Roll agrees here.** 0x558DE0 requires 1–100 ≤ chance, then
   nonzero power, night before 06 or from 18, no town and valid
   terrain. 0x4E8DC0/0x4E8DD0 read bits 15–11 then 10–6.
   0x558FB0/0x5589E0 index 0x5C79C4 in type order 0–18 with values
   1,3,0,2,7,6,9,2,6,0,4,2,8,5,0,0,0,0,0. Both must be nonzero,
   base wins. Without an override, 0x559010 gives
   night + 2 × (power + 3 × terrain) − 8. Power 1 and terrain 7
   give 36 by day and 37 by night. Power 2 gives 38/39.
4. **Lookup diverges.** 0x559260 → 0x559550 → 0x4685A0 →
   0x468860 adds decimal 20 at 0x468867 before 0x4E6540 builds
   the type-1 ID, 0x4E50E0 resolves it and 0x43CBA0 creates it.
   No raw-first fallback or name search. All 80 distinct parsed basic
   numbers resolve with +20, only 72 directly. In the audited build,
   `EncounterRules.Roll` forwarded the basic numbers unchanged and
   `RunRandomEncounter` used them as file IDs. Prototype sources are pre-module. The
   relevant files resolve in DataDirectory. Read field 22 against
   description.mes (BaseArchive 2), field 38 element 17 for base level.
   Easy gates the table and hero eligibility. It never bounds NPC level.

## Row mix

At level 8, flag 2626 on, 2094 off, zero prior uses. No caps here.
0x559150 checks inclusive hero stat 17 and flags. 0x5591B0 sums eligible
weights. Because the pick starts at 1 and uses strict less-than with
last-row fallback, the first row loses one pick and the last gains one.
0x559200 draws only variable sizes. The last two columns follow group
order. The build column uses the basic numbers as IDs.

| Row | Hero levels | Weight → picks / total | Basic number × rolled size | Retail file and creature | Build creature |
| --- | --- | --- | --- | --- | --- |
| 53600 | 0–10 | 50 → 49/165 | 28399 ×1 | 28419 Black Bear | Slime Demon |
| 53601 | 0–10 | 20 → 20/165 | 27336 ×1–2 | 27356 Kite Scout | Slaver Araya |
| 53602 | 0–10 | 60 → 60/165 | 28339 ×1–2 | 28359 Ailing Wolf | Wolf |
| 53603 | 0–10 | 5 → 5/165 | 28339 ×1–2 + 28319 ×1 | 28359 Ailing Wolf + 28339 Wolf | Wolf + missing |
| 53605 | 6–20, 2626 | 30 → 31/165 | 17315 ×1 + 17316 ×1–3 | 17335 Ruffian + 17336 Cloaked Figure | two Orc Shopkeeper types |
| 53700 | 0–15 | 50 → 49/120 | 27336 ×1–2 | 27356 Kite Scout | Slaver Araya |
| 53701 | 0–15 | 5 → 5/120 | 27340 ×1 | 27360 Kite Berserker | Human Villager |
| 53702 | 0–15 | 60 → 60/120 | 28339 ×1–2 + 28319 ×1 | 28359 Ailing Wolf + 28339 Wolf | Wolf + missing |
| 53703 | 0–15 | 5 → 6/120 | 28319 ×2–4 | 28339 Wolf | missing |
| 53800 | 0–25 | 50 → 49/165 | 28330 ×1 | 28350 Grizzly Bear | Air Elemental |
| 53801 | 0–25 | 50 → 50/165 | 28399 ×1 + 28403 ×1–3 | 28419 Black Bear + 28423 Black Bear Cub | Slime Demon + Evil Tempest |
| 53802 | 0–25 | 60 → 60/165 | 28319 ×2–4 | 28339 Wolf | missing |
| 53803 | 0–25 | 5 → 6/165 | 28319 ×1–4 + 28340 ×1–2 | 28339 Wolf + 28360 Timber Wolf | missing + Spider |

At A's level 5, 53604 (0–5, weight 30, solo 17315) replaces 53605.
Also behind 2626 are 53606/7 (15–45) and 53608/9 (46–50), weights
5/10 per pair. Flag 2094 would admit 53610/11 at 0–32000 with weights
5/10. Turning off 2626 alone makes the level 8 total 135 and the
last eligible row 53603 gets six picks.

- The Molochean Hand link is field 31 on 17335, scripts 3010/3011
  (MHand loop/dialog). This is a random group. The placed Crash Site
  agent and bridge agent scripts 1714/1704 are separate. The group
  label does not establish the outcome of dialogue or combat.
- B made two level 35 Slaver Arayas instead of level 3 Kite Scouts.
  The four later level 15 Araya Slaves are separate script creations
  near those two (heartbeat 30098 attached, log operand 27317,
  saved 27337). No literal Void jellyfish description was found among
  the eligible groups. The Araya identification follows the records,
  not an assumption about the player's visual nickname.
- D saved four 28319 objects. ARC-DEV-359 reports PrototypeMissing
  for critters 4–7. E's second group lost one, consistent with the
  shared first spot when numbering restarts per group (PO18).
  A made count does not guarantee hosting. No 53800 fire appears here.

## Direct-route control

A counterfactual with matched hourly steps, no reloads. Use the first
town-free sector after leaving Crash Site on the 43-step area 2 → 1
route, (92832,82720), then 41 steps to Shrouded Hills (90226,84176).
Resume immediately from its recorded exit (90051,84227), 334 steps
directly to area 5 (79163,105618). Exclude local movement and combat
time. The exact town anchors return areas 2 and 1, which would suppress
checks if the hero stayed there. Keep the hero at the exit during each
leg, on map 1, no rest, no sector changes. Level and flags as above.

| Leg and step | Types | Frequency | Power | Day / night table before town gate |
| --- | --- | --- | --- | --- |
| First 1–38 | 4,4 | 4% | 1 | 36/37 |
| First 39–41 | 0,4 | 4% | 1 | 0/1 |
| Second 1 | 2,0 | 4% | 1 | terrain stops |
| Second 2 | 0,4 | 4% | 1 | 0/1 |
| Second 3–65 | 4,4 | 4% | 1 | 36/37, overlap 36–65 |
| Second 66–116 | 4,4 | 4% | 3 | 40/41 |
| Second 117–211 | 4,4 then 4,0 on 211 | 5% | 2 | 38/39 |
| Second 212–334 | 0,0 | 5% | 2 | 2/3 |

**Town discrepancy in the earlier build (corrected by ARC-WORLD-4604).** At 0x558ED5 via 0x4CFC50 and 0x4BE380 any nonzero
sector town word at +0x4640 blocks. With no remote sectors shown,
`InTownMapSector` only knows area anchors. First 39/40 have town 3
and second 333 has town 6 despite the build returning false. In
particular (79136,105568) in sector (1236,1649) is one sector short of
the anchor. Even the recorded final approach checked this marker
(log line 51254, chance missed). The control applies that difference.
On terminal steps 41 and 334 the travel flag clears before the event
pass, so use the exit hero tile instead (9,4 and 0,2, both stop).
The recorded 40-step arrival at (88800,86816) similarly logged NoTerrain
at (90051,84227). The reference column changes the town and ID lookups
on this same timeline. It is not a measurement of retail trip duration.

**Clock and denominator.** Arm at departure, then rearm before testing
each event (34, 0x5595B0/0x559640). With a 3600000 ms jump per step,
a uniform integer 300–700 minute delay falls due after 5–12 steps
with counts 1,60,60,60,60,60,60,40 out of 401. Schedule from the
processing time (`firing.NowMs`), carrying through the stop. Ignore
sub-hour drift, event backlog, other RNG consumers and interruptions.
Resume the planned path immediately after a fire. Uncapped rows and
fixed flags make the resulting independent-draw model enumerable.
For example, on a valid table 37 check, 53700 is 49/120 conditional
on reaching the table and 4% × 49/120 = 1.6333% per due check.
Two Scouts specifically halve that again before placement.

**Probability of at least one selection per trip**, rounded percentages.
Each column counts groups before placement, including secondary groups.
A trip can contribute to several columns. Both departures have 41.9995
expected due events. Expected fires are 1.8973 reference and 1.9120 build.

| Lookup | Start | Any fire | Bear family | MHand | Air Elemental | Slaver Araya | 53700 |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Reference | 08 | 85.63 | 27.00 | 4.43 | 0 | 0 | 7.89 |
| Reference | 20 | 85.63 | 26.58 | 3.84 | 0 | 0 | 9.41 |
| Build | 08 | 85.85 | 6.13 | 0 | 10.16 | 17.38 | 7.89 |
| Build | 20 | 85.85 | 5.79 | 0 | 10.29 | 18.48 | 9.41 |

Beyond the detailed rows, 50003 is also the 17315/16 group. Retail
54000–02 contain Golden, Grizzly and Black Bears respectively. Build
54001 has Air Elementals and 53900 has Slaver Arayas. The build's
remaining bear picks are Grizzly Bear Cub 28421 in 50101 and 50303.
No inference about general difficulty or a player's encounter history
follows from these two departures.

### Reproduce

Use a private native worktree with the same mounted installation.
Keep the log and saves local. Set L to the log, S to its map save
directory. Inspect only journey markers and saved numeric inputs.

```sh
rg -n '^ARC-(UI-048 (world map open|waypoint|travel start|landing)|WORLD-011 quick-load |WORLD-1159 encounter)' "$L" > journey.txt
for n in 30 38 39 40; do
  jq -c '[.actor,.clock.timestampMs,.hero.level,.encounters,
    (.flags.entries[]|select(.flag==2626 or .flag==2094)),
    (.events.pending[]|select(.kind=="encounter.random")),
    (.objects.created[]|select(.kind==2)|[.prototype,.createdMs])]' "$S/slot00$n.json"
done
```

For a local World test, use the configured module archive as input. Use
`AreaWorldMap.LoadData` and the same `AreaContentRoot.Discover` plan
with `ContentStack.OpenShared`. Resolve the chart key, parse both reads
with `MesFile.Parse`, compare the winner with `data.Encounters` and
apply the address rules above to its raw message numbers. For each group
call `PrototypeRecords.Read(ContentPrototypes.Open(stack).Read, n, out var record)`
for both IDs and use `ObjectDescriptionCatalog.Load(stack).Catalog.Find`
on the description field. For the route, use the following loop per leg
with the endpoints above. Compare `WorldCatalog.ReadSector` metadata
word zero with `AreaStartMapAreas.InTownMapSector(data, [], location)`.

```csharp
var j = new WorldJourney(new WorldRoute(), data.TravelAreas, data.Width,
    WorldTravelGeometry.Pixel(start, data.Width));
var rules = TravelRuleProfile.Steamwoven;
if (j.AddWaypoint(WorldTravelGeometry.Pixel(end, data.Width),
    _ => true, data.Passes, rules) != TravelWaypointRefusal.None)
    throw new InvalidOperationException();
for (int i = 1; ; i++)
{
    var step = j.Step(_ => true, rules);
    var location = WorldTravelGeometry.Location(j.Pixel, data.Width);
    var sector = WorldTravelGeometry.Sector(location);
    var word = data.Sectors.TerrainWordAt(sector.X, sector.Y);
    Console.WriteLine($"{i} {location} {word:X4} {step.GameMs}");
    if (step.Landing != null) break;
}
```

Run the local test through `./arcanum run --kind dotnet -- dotnet test`
with the World test project and a test-name filter. To repeat the exact
enumeration independently of private inputs, save this block as
`odds.py` and run `python3 -B odds.py`. The output gives reference (True) or build (False), hour, mean checks,
mean fires, any fire %, then the percentages for each group set in order.
Each vector is in eligible
line order. Index 4 of table 36 is 53605, index 2 of table 0 is 50003.
The recurrence retains probability mass at each rearm only while the
target has not occurred. The empty target keeps every path for means.
There is no sampling error within these assumptions.

```python
from fractions import Fraction as F
# Day table first. Count picks, not nominal weights.
picks = {0:[79,30,51], 1:[49,10,21], 2:[49,50,16], 3:[49,20,30,21],
         36:[49,20,60,5,31], 37:[49,5,60,6], 38:[49,50,60,6],
         39:[49,50,60,6], 40:[49,50,50,20,20,21], 41:[49,50,50,21]}
def trip(start, retail, target=None):
    # target is a set of (table, eligible index) pairs. None means any.
    q = [F(1)] + [F(0)]*375
    hits = checks = expected = F(0)
    for t in range(1,376):
        due = sum(q[t-i]*F(n,401) for i,n in enumerate(
            [1,60,60,60,60,60,60,40],5) if i<=t)
        checks += due
        b = t-41
        if t in (41,42,375) or retail and t in (39,40,374):
            q[t] = due
            continue
        day = (36 if t<=38 else 0 if t<=43 else 36 if b<=65
               else 40 if b<=116 else 38 if b<=211 else 2)
        table = day + int(not 6 <= (start+t)%24 < 18)
        w = picks[table]
        rate = F(4 if b<=116 else 5,100)
        selected = sum(n for j,n in enumerate(w)
                       if target is None or (table,j) in target)
        hit = due*rate*F(selected,sum(w))
        hits += hit
        q[t] = due-hit
        expected += due*rate
    return hits,checks,expected

for retail in (True,False):
    groups = ([{(36,0),(38,0),(38,1),(40,0),(40,1),(40,2)},
               {(36,4),(0,2)}, {(37,0)}] if retail else
              [{(1,1),(3,3)}, {(38,0),(40,1)}, {(36,1),(37,0),(39,0)}, {(37,0)}])
    for h in (8,20):
        _,checks,fires = trip(h,retail,set())
        print(retail,h,round(float(checks),5),round(float(fires),5),
              *[round(float(trip(h,retail,g)[0]*100),5) for g in [None]+groups])
```
