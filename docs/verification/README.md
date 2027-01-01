# Function verification

Status: **Implemented bounded component**, ARC-DEV-008. Steamwoven keeps one registry of the retail 1.0.7.4 functions
it implements, marks the implementing methods in code, keeps the receipts of the function oracle, and refuses any
reference to the source reconstruction it no longer uses ([plan](../research/original-oracle-research.md#plan)). Root
tests in `tests/Arcanum.Session.Tests/Verification` keep all four consistent.

The numbers from before the code split (finding code, frame time, smoke) are not about functions; they are in
[baselines before the code split](split-baselines.md).

## Registry

[`functions.csv`](functions.csv), one row per executable address, sorted by address:

| Column | Content |
| --- | --- |
| `address` | `0x` and upper-case hex, as in the executable |
| `name` | Steamwoven's own name for the function: plain lower-case words, never a reconstruction's identifier |
| `domain` | the area (experience, combat, ...) |
| `status` | `full`, `partial`, `not implemented` or `out of scope` |
| `reason` | what is left out and why; required unless the status is `full` |
| `level` | evidence level F0–F4 of the [original executable check](../research/original-executable-check.md#evidence-levels-for-a-function-f0f4) |
| `evidence` | repository path (optionally with an anchor) of the evidence: for F1/F2 the ledger section in its area file (`docs/research/ledger/<area>.md#<section>`) or the task's own ledger file (`docs/research/ledger/<task code>.md`; ARC-DEV-040 moved the rows that named the ledger index's anchors there) or the research study that holds the readings (audio, technology), the receipt for F3, the contract or research document whose claims the code follows for F0 |
| `method` | the implementing method (`Namespace.Type.Method`) of a `full` or `partial` row; empty otherwise |

The registry covers the experience functions of ARC-WORLD-030 (three full at F3 by the oracle; progress since its XP3
switch, ARC-WORLD-033: a known difference keeps a row from `full` until it is implemented), the skill rules of
ARC-SKILLS-001 (the basic level and the basic training setter partial at F3 by the oracle, the others F2), the audio rows (ARC-DATA-040,
F2, [audio study](../research/audio-evidence.md), marking methods of `Arcanum.Data`, which declares its own attribute; `Arcanum.Scripting`
does the same since ARC-SCRIPT-013),
the rows other tasks added, and since ARC-DEV-009 and ARC-DEV-010 the original functions the Simulation, Session and Data code implements and names (F2 where
the [ledger](../research/original-verification-ledger.md) has two readings, F0 where the function was not read in the
executable). Since ARC-DEV-025 no implemented row is at F0: the twelve that were F0 have been read by two readers
([ledger IF1–IF12](../research/ledger/data.md#implemented-functions-arc-dev-025)). Since 2026-10-20
(owner decision, ARC-DEV-030) a new implemented row starts at F1 or higher: the implementing task reads the function in
the exports of the executable (or the executable itself) first. A host method that
only calls the registered rule carries no mark (one method per address). Other domains add their rows when they are migrated.

## OriginalFunction attribute

`[OriginalFunction(address, OriginalFunctionScope.Full | Partial)]` (`Arcanum.Simulation.OriginalFunctionAttribute`) marks
the method that implements a function; a method that implements two functions carries two marks (one method per
address). An assembly that cannot reference `Arcanum.Simulation` declares its own attribute
of the same name and shape. The root test loads `Arcanum.Data`, `Arcanum.Simulation`, `Arcanum.Scripting` and
`Arcanum.Session`, and reads the tracked C# sources under `src/`, `tools/` and `experiments/` for marks in other assemblies.
It fails when a marked method has no row, a different scope or method name, a mark lies in an assembly it does not load,
or a `full` or `partial` row has no marked method.

## Oracle receipts

`./arcanum oracle` ([function oracle](../workflow/toolchain.md#function-oracle)) has each `OriginalExe` test write
`receipts/<ADDR>.json`: function, name, method, seed, inputs, mutants planted and caught, unexpected differences, the
other rule mode's differences (Steamwoven progress: only on XP3 inputs) with their counts, result, executable SHA-256, the method's IL hash and the build configuration.
The IL hash is a SHA-256 of the IL of the method and of every method of the same assembly it reaches (callees, accessors,
lambdas, local functions and state machines), with every metadata token replaced by the name it refers to and the
ordinals of compiler-generated names dropped (`tests/Shared/MethodIlHash.cs`): it changes with that code and not with
unrelated members; a static field read brings in its type's initializer. Virtual and interface calls reach only the
declaration, not the implementations behind it. Methods of other assemblies (the runtime) are named, not hashed, and a runtime or SDK change that
renames them invalidates every receipt. The root test
fails when an F3 row has no passing receipt or when the method's IL hash differs from its receipt: a changed function
needs a new oracle run and its receipt committed. A receipt from another build configuration leaves the test
inconclusive (root checks build Debug, like `./arcanum oracle`).

## Function census

ARC-RES-106 (V0 of the [function audit plan](../research/function-audit-plan.md#5-recommendation)),
[`census.csv`](census.csv): the denominator of the audit, one row per function start found in the code section of the pinned
1.0.7.4 executable, addresses and tags only (no bytes, listings or names). Made by `tools/research/exe_census.py`, which
reads the player's own `Arcanum.exe` with `llvm-objdump`, streams the disassembly and stores none of it:

```sh
python3 -B tools/research/exe_census.py --self-test                    # synthetic checks, no game file
python3 -B tools/research/exe_census.py --exe "$DAT_ROOT/Arcanum.exe"   # rewrites census.csv; refuses another file
```

| Column | Content |
| --- | --- |
| `address`, `size` | start in upper-case hex; bytes up to the next start |
| `range` | the start's 64 KiB block (`0x4B` = 0x4B0000..0x4BFFFF) |
| `source` | how the start was found, joined with `+`: `call` (a direct call lands on it), `ptr` (a dword in `.data`/`.rdata` or a code immediate holds its address and the previous instruction ends a block), `pro` (`push ebp; mov ebp, esp` after a block end), `reg` (the registry names it), `seed` (entry point, WinMain, loop roots) |
| `callers` | call and unconditional-jump sites in other functions that go straight to it (a count of sites, not of distinct callers; its own recursion is left out) |
| `calls_out` | distinct other functions it calls or jumps to directly |
| `address_taken` | `y` when a data dword (4-aligned, in `.data` or `.rdata`) or an operand of the code holds a value equal to its address, so it may be reached through a table, callback or event; plain numeric constants in the code range count too, so this is an upper bound |
| `registered` | `y` when [`functions.csv`](functions.csv) has a row |
| `cited` | number of Markdown documents under `docs/` that cite the address as `0xNNNNNN`; this README and the audit plan are left out, since they describe the census itself |
| `reach` | by direct calls only: `registered` (reached from a registry function), `loop` (from a game-loop root: the in-game loop, module ping, engine ping, the six per-frame slots, [TL1/TL3/TL5/TL6](../architecture/original-time-loop.md)), `both`, `none` |

Counts of the run on 2026-11-11 (retail 1.0.7.4, SHA-256 `9bd80511…3678d52`):

| | Functions |
| --- | --- |
| In the census | 5,815 (the Ghidra trial of 2026-10-17 found 5,551) |
| Registered (rows of `functions.csv`) | 872 of the registry's 872; 868 of them are also found by the scan on its own |
| Cited in a document, not registered | 2,656 (the plan's 2,078 counted call targets only) |
| `reach` registered / loop / both / none | 724 / 79 / 2,840 / 2,172 |
| `address_taken` | 1,185 |
| `reach` none and `address_taken` y | 1,034 (reachable only through a table, callback or event: V1 treats them as roots) |
| `reach` none, not `address_taken`, not registered | 1,138 (no direct route from a registry function or a loop root; V1 sorts the cited ones first, 1,024 of the `none` rows are cited) |
| Direct callers: 100 or more / size 16 bytes or less | 49 / 581 (helpers and thunks) |

What the numbers do not say:

- **Reach is direct-call reach.** Time events, goal handlers, window and script callbacks, and the 62-module table are
  called through pointers, so most of the game's per-frame work shows as `none` or `address_taken`. `reach` marks what is
  known to be live, not what is dead; a `none` row is never evidence that nothing runs it.
- **The start list is a scan, not an analysis.** A leaf function that no direct call, data pointer or frame prologue points
  at is missing (4 of the 871 registry rows were found only because the registry names them). Jump tables and the byte
  index tables behind them (210 ranges) are cut out of the code before the scan, and a direct call target that is not on a
  decoded instruction boundary would be dropped and reported (none in this run). A `size` runs to the next start, so it
  includes any table inside the function. The largest unit, 0x468930, is the one giant switch function the
  [prototype extraction study](../research/prototype-extraction.md) describes (357 returns, a table inside it); it is one row.
- **1,844 cited addresses are not starts**: call sites, mid-function labels and loop heads (for example 0x41F048). They
  stay in the documents; the census lists functions only.
- **The code section includes the C runtime and library code** (the part from about 0x580000 on); the census does not
  separate it, `range` and the callers' counts do. DirectX, Miles and Bink are imports and not in the list.

## Function triage

V1 of the [function audit plan](../research/function-audit-plan.md#5-recommendation) gives every census function that the registry lacked one state, slice by slice (address bands). Slices A to F cover the bands 0x400000-0x4FFFFF with a census row, H1 and H2 the bands 0x500000-0x59FFFF, G and I the export functions the census lacks; each row gives the counts of its own ledger section on the day it merged (a later task may have changed a state in the registry, which holds the current one). The states: **not relevant** with a reason class (recorded in the slice's ledger section only), **read and implemented** (a registry row, `full` or `partial`, and an `[OriginalFunction]` mark in code), **read, not implemented** (a `not implemented` row) and **not yet read** (an F0 row). Read functions start at F1; F2 only where an existing document holds two independent readings.

| Slice | Band | Functions triaged | Ledger section |
| --- | --- | --- | --- |
| A (ARC-RES-117) | 0x400000-0x41FFFF | 402 added: 37 implemented, 68 not implemented, 297 not relevant | [census-triage-a](../research/ledger/census-triage-a.md) |
| B (ARC-RES-118) | 0x420000-0x43FFFF | 364 added (94 of the band's 458 starts had rows): 39 implemented (2 full, 37 partial), 169 not implemented, 156 not relevant, none not yet read | [census-triage-b](../research/ledger/census-triage-b.md) |
| C (ARC-RES-108) | 0x440000-0x45FFFF | 389 added (0x452830 and 0x45A060 got their rows from other PRs): 95 implemented, 68 not implemented, 226 not relevant | [census-triage-0x44-0x45](../research/ledger/census-triage-0x44-0x45.md) |
| D (ARC-RES-110) | 0x460000-0x46FFFF and 0x490000-0x4AFFFF | 381 rows: 22 implemented (1 full, 21 partial), 168 not implemented (88 of them the deferred network game), 191 not relevant, none not yet read | [census-triage-d](../research/ledger/census-triage-d.md) |
| E (ARC-RES-109) | 0x4B0000-0x4CFFFF | 474 added (211 of the band's 685 starts had rows): 145 implemented (12 got a row and a mark, 133 are implemented in several methods or in a host with no mark yet), 2 not implemented, 78 not yet read (F0), 249 not relevant | [function-audit-4b-4c](../research/ledger/function-audit-4b-4c.md) |
| F (ARC-RES-111) | 0x4D0000-0x4FFFFF | 855 of the band's 922 starts triaged (67 had rows): 633 registry rows added (3 implemented, 167 not implemented, 463 not yet read, F0) and 222 not relevant; the state of every address is in [`triage/band-4d-4f.csv`](triage/band-4d-4f.csv) | [census-triage-4d-4f](../research/ledger/census-triage-4d-4f.md) |
| H1 (ARC-RES-119) | 0x500000-0x54FFFF | 933 added (50 of the band's 983 had rows): 17 implemented, 225 not implemented, 691 not relevant | [census-triage-h1](../research/ledger/census-triage-h1.md) |
| H2 (ARC-RES-120) | 0x550000-0x59FFFF | 1,143 added (93 had rows): 41 implemented, 152 not implemented, 950 not relevant | [census-triage-h2](../research/ledger/census-triage-h2.md) |
| G and I (ARC-RES-121) | the export functions that are not census starts: G = 0x470000-0x49FFFF and the other 0x400000-0x4FFFFF, I = 0x500000-0x59FFFF | 1,042 read: 1,011 not relevant, 31 with a rule state (18 `not implemented` rows and 13 implemented rows with marks, ARC-DEV-389) | [census-triage-gi](../research/ledger/census-triage-gi.md), [`triage/groups-g-i.csv`](triage/groups-g-i.csv) |

**Groups G and I (wave 3).** The slices above took the census rows of an address band. The Ghidra text export of ARC-DEV-377 and ARC-DEV-379 lists 6,717 functions with a C file and 139 thunks where the census lists 5,815, so wave 3 gives a state to the 1,042 export functions that are not census starts: **group G** is every such function in 0x470000-0x49FFFF (the census has no row of 0x47 and 0x48 and 30 of 0x49: the giant prototype fill switch, split into case blocks) and every other such function in 0x400000-0x4FFFFF; **group I** is every such function in 0x500000-0x59FFFF. The 44 census starts that have no C file (43 thunks, one inside another function) are a finding of the ledger section, not a group. The reading was docs-only, so its record is the [CSV](triage/groups-g-i.csv) (state, class, callers and pointer holders per address) and the ledger section; the 1,011 not relevant functions stay there and have no registry row. ARC-DEV-389 then gave the 31 functions with a rule state their registry rows (18 `not implemented`, 13 `full` or `partial` with an `[OriginalFunction]` mark); `FunctionRegistryTests` keeps the CSV, the registry and the marks equal.

## Partial rows by risk

V2 of the [function audit plan](../research/function-audit-plan.md#5-recommendation) ranks a domain's `partial` rows by the state they
write, how often the game reaches them and whether a smoke stage exercises them, then reads the top of the list a second time and
compares it with the code. Each domain slice keeps its ranking in `triage/v2-<domain>.csv` (columns `address`, `name`, `score`, `writes`,
`reach`, `smoke`, `slice`, `row`; score = 2 × writes + reach + smoke) and its readings in a ledger section; a difference that writes
other state than the original becomes an issue.

| Slice | Rows | Ranking | Ledger section |
| --- | --- | --- | --- |
| Items 1 (ARC-RES-1104) | 83 ranked, 17 read: 6 from F1 to F2, reasons made exact, gaps #1283 (no-drop on transfers), #1284 (NPC re-wield flag) and #1288 (NPC look-for bits after a drop) | [`triage/v2-items.csv`](triage/v2-items.csv) | [partial-rows-by-risk](../research/ledger/items.md#partial-rows-by-risk-arc-res-1104) |
| Items 2 (ARC-RES-1104) | the other 66 read: 20 from F1 to F2, reasons made exact, gaps #1299 (body decay's destroyed items), #1300 (restock delay, owner decision), #1301 (a broken generate-once container) and #1306 (items sold into a broken container) | [`triage/v2-items.csv`](triage/v2-items.csv) (slice 2) | [partial-rows-by-risk-items-slice-2](../research/ledger/items.md#partial-rows-by-risk-items-slice-2-arc-res-1104) |
| AI 1 (ARC-RES-1104) | 92 ranked, the 21 scored 6 read: 11 from F1 to F2, reasons made exact, gaps #1312 (a waiting companion's death), #1313 (wander goals), #1314 (route state not saved, closed by ARC-AI-1314), #1315 (please move before an attack), #1316 (one change-of-place slot, owner decision) and #1317 (destroyed critters in the enemy list) | [`triage/v2-ai.csv`](triage/v2-ai.csv) | [partial-rows-by-risk-ai-slice-1](../research/ledger/npc-ai.md#partial-rows-by-risk-ai-slice-1-arc-res-1104) |
| AI 2 (ARC-RES-1104) | the other 71 read: 19 from F1 to F2, 42 reasons made exact, gaps #1512 (back-off never moves), #1513 (set no-flee), #1514 (witness flight), #1515 to #1517 (the attack event: own follower, stray missile, concealment), #1518 and #1519 (sneaking and observer state in sight and hearing), #1520 (sight line origin), #1521 (reaction tail), #1522 (spell peace), #1523 (follow interrupt), #1524 (pick locks count), #1525 (bed occupant), #1526 (generator copy) #1527 (follower comment lines), #1530 (enter and exit combat hooks) and #1531 (catch-up of an unheld companion) | [`triage/v2-ai.csv`](triage/v2-ai.csv) (slice 2) | [partial-rows-by-risk-ai-slice-2](../research/ledger/npc-ai.md#partial-rows-by-risk-ai-slice-2-arc-res-1104) |
| Combat 1 (ARC-RES-1104) | 64 ranked, the 16 scored 6 or more read: 6 from F1 to F2, reasons made exact, gaps #1717 (an NPC's thrown weapon flies and runs the throw script), #1719 (the weapon's hit and miss scripts at a projectile's ends), #1720 (the hero's auto-switch wield after a weapon breaks) and #1725 (a missed shot is not stopped by a closed portal) | [`triage/v2-combat.csv`](triage/v2-combat.csv) | [partial-rows-by-risk-combat-slice-1](../research/ledger/combat.md#partial-rows-by-risk-combat-slice-1-arc-res-1104) |
| Combat 2 (ARC-RES-1728) | the other 48 read twice (six fresh agents on the exports, then compared with the code): 23 from F1 to F2, all 48 reasons made exact, 22 gaps VCG5 to VCG26 (21 new issues #1927 to #1938, #1940, #1941 and #1943 to #1949, and #1323 extended) (the resting event's leader chain, the pool refusal for session flags, backstab never called, a missed shot's alert and weapon loudness, the AC switch, the attack art, the flight line restart, an NPC's line-of-fire offset, the combat mode exit gate's threat scan, hero click and mouse input differences) and #1323 extended, plus #1950 (preview display) and #1951 (stale comments) | [`triage/v2-combat.csv`](triage/v2-combat.csv) | [partial-rows-by-risk-combat-slice-2](../research/ledger/combat.md#partial-rows-by-risk-combat-slice-2-arc-res-1104) |
| Goals and time 1 (ARC-RES-5387) | 64 ranked (39 goals, 25 time), 18 read (12 goals, 6 time): 6 from F1 to F2, reasons made exact, gaps #5393 (the run flag of a retargeted hero walk), #5394 (the credit of a knockback's collision damage) and #5395 (the run step counter in combat mode) | [`triage/v2-goals.csv`](triage/v2-goals.csv), [`triage/v2-time.csv`](triage/v2-time.csv) | [partial-rows-by-risk-goals-and-time-slice-1](../research/ledger/npc-ai.md#partial-rows-by-risk-goals-and-time-slice-1-arc-res-5387) |
| Goals and time 2 (ARC-RES-5396) | the 17 scored 5 read (11 goals, 6 time): 5 from F1 to F2, reasons made exact, gaps #5400 (a rest step's due events fire before its heal) and #5401 (an NPC's turn skips the rotate starter's gates) | [`triage/v2-goals.csv`](triage/v2-goals.csv), [`triage/v2-time.csv`](triage/v2-time.csv) (slice 2) | [partial-rows-by-risk-goals-and-time-slice-2](../research/ledger/npc-ai.md#partial-rows-by-risk-goals-and-time-slice-2-arc-res-5396) |
| Goals and time 3 (ARC-RES-5399) | the 20 scored 4 and 3 with the highest rank left read (13 goals, 7 time): 8 from F1 to F2, reasons made exact, gaps #5427 (the Fast Turn Based mode), #5428 (an NPC's action turn tests the wrong flag word for stoned) and #5430 (the sheet's plus and minus repeat while held) | [`triage/v2-goals.csv`](triage/v2-goals.csv), [`triage/v2-time.csv`](triage/v2-time.csv) (slice 3) | [partial-rows-by-risk-goals-and-time-slice-3](../research/ledger/npc-ai.md#partial-rows-by-risk-goals-and-time-slice-3-arc-res-5399) |
| Goals and time 4 (ARC-RES-5425) | the last 9 read (3 goals, 6 time): 4 from F1 to F2, reasons made exact, gaps in #5434 (the rest's fade covers only the game view, and the hours pass before it is dark); both domains done | [`triage/v2-goals.csv`](triage/v2-goals.csv), [`triage/v2-time.csv`](triage/v2-time.csv) (slice 4) | [partial-rows-by-risk-goals-and-time-slice-4](../research/ledger/npc-ai.md#partial-rows-by-risk-goals-and-time-slice-4-arc-res-5425) |
| Characters 1 (ARC-RES-6848) | 86 ranked (characters, character, character creation, advancement, experience, effects, life, fate) in five slices, 20 compared (14 read again, 6 held by two earlier readings): 7 from F1 to F2, reasons made exact, gaps #6849 (a new character starts wounded), #6850 (clothes beside the background's armour), #6851 (the background's items not identified) and #6852 (a fire on the hero and the difficulty, not reached) | [`triage/v2-characters.csv`](triage/v2-characters.csv) | [ARC-RES-6848](../research/ledger/ARC-RES-6848.md) |
| Characters 2 (ARC-RES-6854) | the 20 of slice 2 compared (17 read again, 3 held by two earlier readings): 5 from F1 to F2, reasons made exact, two functions found to be the network's alone (0x55F5F0, 0x4EA3C0), gap #6856 (a raise does not end the spell runs on the body) | [`triage/v2-characters.csv`](triage/v2-characters.csv) (slice 2) | [ARC-RES-6854](../research/ledger/ARC-RES-6854.md) |
| Characters 3 (ARC-RES-6858) | the 17 of slice 3 compared (14 read again, 3 held by two earlier readings): 7 from F1 to F2, reasons made exact (six named parts as missing that are built), gap #6861 (the backgrounds 62 to 68 reach the sheet but not the fight, the life maxima and the skills) | [`triage/v2-characters.csv`](triage/v2-characters.csv) (slice 3) | [ARC-RES-6858](../research/ledger/ARC-RES-6858.md) |
| Characters 4 and 5 (ARC-RES-6863) | the last 29 compared (18 of slice 4, 11 of slice 5; 23 read again, 6 held by two earlier readings): 17 from F1 to F2, reasons made exact, gaps #6865 (the sheet's resistances leave out a companion's armour), #6866 (the sheet's age leaves out the race), #6867 (an NPC's sheet without its name) and #6868 (the open does not interrupt the NPC); the domains done | [`triage/v2-characters.csv`](triage/v2-characters.csv) (slices 4, 5) | [ARC-RES-6863](../research/ledger/ARC-RES-6863.md) |
| Party 1 (ARC-RES-6887) | 45 ranked (party, reaction, reputation) in three slices, 20 compared (8 read again, 12 held by two earlier readings): 8 from F1 to F2, reasons made exact, gaps #6896 (a dead companion still counts in the party), #6897 (Familiar can be cast only once), #6898 (followers of followers left out by seven readers) and #6901 (a party spell takes a waiting or dead companion), all built since | [`triage/v2-party.csv`](triage/v2-party.csv) | [ARC-RES-6887](../research/ledger/ARC-RES-6887.md) |
| Party 2 (ARC-RES-6888) | the 13 of slice 2 (party, reaction, reputation) compared (2 read again, 11 held by two earlier readings): 2 from F1 to F2, reasons made exact, gaps #6891 (an unconscious hero's key and menu orders are obeyed), #6892 (the portrait menu on another's turn), #6893 (the inventory of a fighting follower opens), #6894 (a reply to an NPC that can no longer speak), #6895 (the hero does not say a key's or the menu's order) and #6900 (an NPC in a talk says lines to others), all built since | [`triage/v2-party.csv`](triage/v2-party.csv) (slice 2) | [ARC-RES-6888](../research/ledger/ARC-RES-6888.md) |
| Party 3 (ARC-RES-6889) | the 12 of slice 3 of party, reaction and reputation compared (4 read again, 8 held by two earlier readings): 4 from F1 to F2, reasons made exact, gap #6890 (a refusal line under an NPC leader is said to the hero), built since | [`triage/v2-party.csv`](triage/v2-party.csv) (slice 3) | [ARC-RES-6889](../research/ledger/ARC-RES-6889.md) |
| Dialogue 1 (ARC-RES-6938) | 68 ranked (dialogue, quests, rumors) in four slices, 20 compared (8 read again and 2 given their missing second reading, 10 held by two earlier readings): 8 from F1 to F2, reasons made exact, gaps #6943, #6944, #6945 and #6946 | [`triage/v2-dialogue.csv`](triage/v2-dialogue.csv) | [ARC-RES-6938](../research/ledger/ARC-RES-6938.md) |
| Dialogue 2 (ARC-RES-6939) | the 17 of slice 2 of dialogue, quests and rumors compared (13 read again, 4 held by two earlier readings): 13 from F1 to F2, reasons made exact, gaps #6947 (a half-ogre dulled by its race speaks the lines of a clever NPC) and #6948 (a talk stays open when its NPC is destroyed) | [`triage/v2-dialogue.csv`](triage/v2-dialogue.csv) (slice 2) | [ARC-RES-6939](../research/ledger/ARC-RES-6939.md) |
| Dialogue 3 (ARC-RES-6940) | the 16 of slice 3 of dialogue, quests and rumors compared (12 read again, 4 held by two earlier readings): 12 from F1 to F2, reasons made exact, no gap | [`triage/v2-dialogue.csv`](triage/v2-dialogue.csv) (slice 3) | [ARC-RES-6940](../research/ledger/ARC-RES-6940.md) |
| Dialogue 4 (ARC-RES-6954) | the 15 of slice 4 of dialogue, quests and rumors compared (8 read again, 7 held by two earlier readings): 8 from F1 to F2, reasons made exact, gap #6958 (the generic greeting takes a companion's follower for a stranger, built since) | [`triage/v2-dialogue.csv`](triage/v2-dialogue.csv) (slice 4) | [ARC-RES-6954](../research/ledger/ARC-RES-6954.md) |
| Travel 1 (ARC-RES-6964) | 73 ranked (travel, maps, navigation, locks) in four slices by topic, 20 compared (11 read again, 9 held by two earlier readings): 11 from F1 to F2, reasons made exact (three named parts as missing that are built), gaps #6991 (a walk into a town does not discover it), #6992 (the mark of the area told last goes out at any journey's first step), #6993 (Congeal Time goes to another map and leaves its victims slowed), #6994 (an encounter near a town lands the party in the town, Steamwoven alone), these four built since, #6995 (a sneaking critter without prowling training does not keep to the dark) and #6996 (the home of an encounter creature moved off a blocked tile, built since) | [`triage/v2-travel.csv`](triage/v2-travel.csv) | [ARC-RES-6964](../research/ledger/ARC-RES-6964.md) |
| Travel 2 (ARC-RES-6965) | the 20 of slice 2 of travel, maps, navigation and locks compared (10 read again, 10 held by two earlier readings): 9 from F1 to F2, reasons made exact, gaps #6971 (nobody slips on ice), #6972 (a sneaking runner's action points) and #6973 (the attack on a door stops one tile short) | [`triage/v2-travel.csv`](triage/v2-travel.csv) (slice 2) | [ARC-RES-6965](../research/ledger/ARC-RES-6965.md) |
| Travel 3 (ARC-RES-6966) | the 17 of slice 3 of travel, maps, navigation and locks compared (13 read again, 4 held by two earlier readings): 13 from F1 to F2, reasons made exact, gaps #6968 (the Teleportation spell lands by the middle of the area's sector, built since), #6969 (the Travel button does not stop a journey, built since) and #6970 (the points of a kept route cannot be taken back in a town, built since) | [`triage/v2-travel.csv`](triage/v2-travel.csv) (slice 3) | [ARC-RES-6966](../research/ledger/ARC-RES-6966.md) |
| Travel 4 (ARC-RES-6967) | the 16 of slice 4 of travel, maps, navigation and locks compared (10 read again, 6 held by two earlier readings): 10 from F1 to F2, reasons made exact, no gap | [`triage/v2-travel.csv`](triage/v2-travel.csv) (slice 4) | [ARC-RES-6967](../research/ledger/ARC-RES-6967.md) |

## Address-named methods

ARC-DEV-1106 (V4 of the [function audit plan](../research/function-audit-plan.md#5-recommendation)). A method that names an
executable function in its XML `<summary>` but carries no `OriginalFunction` mark is invisible to the mark and row tests above, so
the root test `FunctionRegistryTests.EveryAddressNamedMethodIsMarkedExemptOrPending` finds those methods and requires each to be in
one of three states:

| State | Where it is written | Meaning |
| --- | --- | --- |
| **marked** | `[OriginalFunction(address, scope)]` on the method, with its registry row | the method implements the function; the tests above check the pairing |
| **exempt** | a row with `state` `exempt` in [`address-methods.csv`](address-methods.csv) and a class: `host` (the method only calls a marked rule or hosts it; one method per address, the mark stays on the rule) or `reference` (the summary cites the address as evidence or context and the method implements none of that function) | the missing mark is deliberate |
| **pending** | a row with `state` `pending` and no class | a known gap: nobody has yet read the method against the function; the V1 and V2 slices turn it into marked or exempt |

How the test reads the code: it reads the tracked `.cs` files under `src/`, `tools/` and `experiments/`, takes each method (a
declaration with a return type, a parameter list and a body that follows the doc comment and its attributes; types, constructors,
properties, fields and interface or abstract declarations are left out) and looks in its `<summary>` for `0x` and six hex digits
that are a function start in [`census.csv`](census.csv) (an address that is not a census start, such as a mid-function label or a
global, does not count). A row names a method by project (the name of the `.csproj` above the file, so the client is
`Arcanum.TerrainViewer`; a folder of linked sources goes by its own name) and member, never by file. The `type` column is empty while
one type of the project has such an unmarked method; where two or more have it, each gets its row with its type (`Outer.Inner` for a
nested one). So moving a file, splitting a class into files or moving a method to another class of the project needs no edit, unless
the row names the type; a move to another project does. A row may keep its type after the other types lost the method. The cost: a
method that leaves one type while another type of the project gets an unmarked one of the same name reads as a move, and the row (or
the script call-site name) passes to it; the PR that does both checks the row by hand. A member name with overloads is one row, also across the files of a class, and counts as marked only when every one is. Plain `//` comments and preprocessor lines between the doc comment and the declaration are skipped; an attribute may share the declaration's line. It fails when

- an unmarked method naming a census function has no row (mark it and add its registry row, or add an `exempt` row with its class);
- a row names a member that is marked now, no longer names a census function in its summary or no longer exists (remove the row);
- a row without a type meets two types with such a method, or stands beside a row that names a type (write one row for each type);
- the file is malformed (header `project,member,type,state,class`, rows sorted by project, member and type, no double row);
- the number of `pending` rows is not exactly `PendingCeiling` in the test. The constant only goes down, with the row that closes: a new method is marked or
  exempt, never pending. The first run (2026-11-12, 744 rows) recorded every unmarked method as pending, because telling a host
  from an unread implementation needs a reading of the function; V1 and V2 close the rows, and the PR that turns a row into marked
  or exempt removes or edits it and lowers the ceiling.

A new `.cs` file is read from the moment it is tracked (`git add`), like the mark scan above.

## Script call sites

[`script-call-sites.csv`](script-call-sites.csv) (ARC-RES-4148): one row per call site of the original's script entry, interpreter
and thin wrappers, with the Steamwoven method that runs the point (`project#Method>call`, `;`-separated, or
`project/Type#Method>call` where two types of the project have the same method with the same call; project and type as in the section above), its status (`built`,
`partial`, `missing`, `unreachable`), the issues of a gap and a short note; fields hold no commas. The readings are the
[ledger section](../research/ledger/scripts.md#script-call-site-census-arc-res-4148). `ScriptCallSiteCensusTests` fails when a
named method no longer makes its call (a counterpart without `>call` pins only that the method exists) or two types answer to a name without a type, or one of the dispatch
calls the test lists (the host entry names, `ScrDispatcher.Run*`, `Run(SessionScriptPoint.*`, `host.Run(row`) sits in a method no
row names; a dispatch under a new name is not seen, so a new host entry is added to the test's list. A call is credited to the
method that lexically encloses it, so a lambda counts under the method that wires it. A change that adds, moves or removes a
script run updates the row in the same PR.

## Rule-mode switches

Every boolean switch of a profile composed in `GameRules` needs a row with a ledger ID (letters and a number) in the
[rule-mode registry](../world/rule-modes.md#registry), and every row there a switch in code.

## Reconstruction references

Since ARC-DEV-023 no tracked text file may name the reconstruction (owner decision 2026-10-18): its repository name,
its pinned commit, its two-letter abbreviation (also as an identifier prefix) or a Markdown reference label made of it.
The root test reads every tracked file except lock files and binary files and lists each offending line. The only
exception is the original DLG action opcode spelled with the same two letters, which the
[dialog study](../research/dialog-evidence.md) counts. Facts that were never read in the executable cite the function's
address at level F0; their provenance is in git history. Until ARC-DEV-023 a per-area baseline only kept the count from
growing (ARC-DEV-008 to ARC-DEV-020).
