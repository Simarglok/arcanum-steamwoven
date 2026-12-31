# Crash Site day/night ambient and cave lighting (ARC-RENDER-010, ARC-RENDER-012)

Status: **implemented bounded component** for the `area` diagnostic
viewer. It applies the hourly ambient scheme of the loaded area to drawn terrain,
bodies and the controlled actor by their indoor/outdoor channel (ART types without
an ambient channel stay unlit), driven by the
[WORLD-004 clock](../world/game-clock-runtime.md). It covers the ambient part of
[FR-LIGHT-003..007](../requirements/lighting-time.md); it is not a light graph,
scheduler, save system or original visual-parity claim.

Source analysis follows the [RES-018 contract](../world/time-lighting-contract.md)
(a source reading of the original's lighting and TIG functions, evidence level F0
unless the verification ledger lists them). The code is independently written. No original colour values, rule text or pixels are committed;
tests and logs use counts, scheme ids and SHA-256 digests only.

## What it does

| Requirement | Implemented subset | Not implemented / NOT_VERIFIED |
| --- | --- | --- |
| FR-LIGHT-003 hourly scheme | `LightSchemeParser` reads a scheme MES: 24 hour keys, six integers 0..255 per row in **outdoor RGB, indoor RGB** order, scheme id → `rules/<name>.mes` through `rules/lighting schemes.mes`. Every lighting MES file is read with the original grammar (`MesFile`, ARC-DATA-027): text outside braces is ignored (also a `//` comment, so a brace inside one starts a field), while a lone CR, a text over 1,999 bytes, a brace inside a field and a duplicate number are refused (`MesGrammar` / `LimitExceeded`; before, a lone CR counted as white space and texts up to 4,096 bytes were read). | The pinned Crash Site profiles still read the module archive only; the whole-map viewer reads through the content stack ([sources](#sources-and-load-phases-arc-data-027)). |
| FR-LIGHT-004 empty hours | Strict project policy from RES-018: all 24 keys present, hours 0 and 23 explicit (the shipped default scheme file states the same rule), each interior empty run filled per channel as `left + distance * trunc((right-left)/span)` from its own bracketing anchors. Missing key, edge gap, wrong channel count or range fail with a typed `LightingFailure`. | the source-read (F0) mutable running-colour behaviour for several separated gaps and reload is deliberately not reproduced. |
| FR-LIGHT-005 hourly application | `AmbientLightingState.Apply(hour, sector)` selects the pair for the whole game hour; the selection and its revision change only when the hour or the resolved scheme changes. The viewer re-applies after every clock change, so a resumed/jumped clock shows the current hour at once. | No relative 3,600,000 ms callback scheduler; no minute blending (none exists in the source either). |
| FR-LIGHT-006 indoor/outdoor surfaces | Per drawn ART type, following the original's palette callback (0x4DE0B0; portals and walls read in the exports, F1, the rest F0): tile/facade take **indoor** when their type bit is 0 (tile bit 8, facade bit 25) and **outdoor** otherwise; wall, critter, portal, scenery, container, roof, monster and unique NPC take outdoor; items only in ground disposition; interface, misc, light and eye-candy are unlit. The controlled actor is a critter (outdoor); its tile is the grid session's committed cell, which changes half way along a step as the original's location does (ARC-DEV-203, ledger HL1), not the floor of its position. The shader multiplies each item by its channel colour / 255. | Roof/roof-fade modes (no roofs in this core), local light blending, TIG palette/BPP rounding parity. |
| FR-LIGHT-007 map default and sector scheme | Map default from `maps/<dir>/mapinfo.txt` `LightScheme` (one positive value, no guessed fallback) via `rules/maplist.mes`; each **core** sector's scheme word at metadata +8, re-read from the module and bound to the snapshot's entry identity and payload SHA-256. Word 0 is the map-default sentinel. The active sector is the one holding the actor's committed cell; a change re-selects at the same hour. | All nine original core sectors use the sentinel, so a visible sector switch is proven synthetically only. Context sectors, other maps and map transitions are out of scope. |

Clock (ARC-WORLD-010): the driver reads and advances the clock of the viewer's one
[game session](../world/game-session-runtime.md), never a clock of its own. The session
is created per load generation whenever area lighting is loaded (with or without the
cave), with the clock profile of the module's `rules/gameinit.mes` (year key 4, hour
key 5, payload digest bound into the profile; `AreaAmbientDriver.ClockProfile`). Each
frame `AreaAmbientDriver.Tick` admits host time through
[`GameTimeFlow`](../world/game-clock-runtime.md#host-time-flow-arc-world-010) (8× the
admitted interval, so one game hour per 7.5 real minutes) and holds a `Menu` pause
while the Esc menu is open (the diagnostic palette and a dialog do not pause it, ARC-DEV-126), releasing only a Menu pause it holds
(a Menu pause already on the session when the driver binds, as after a restore, counts
as held; User or TurnBased pauses are left alone); resume has no catch-up. Time keeps
flowing while the window is unfocused or minimised: only the Esc menu (and a save or load list) pauses it; no other window does (ARC-DEV-126, MIG12 S7), except for the pad interface ([its pause](../input/controller-schemes.md#pause-holds-and-sticks-arc-gpad-1375)). **Game time +1 hour** is an explicit wait (`ExplicitWait`) that also
works during that pause. After every clock change that crosses an hour, and after a
sector change, the selection is re-applied and recorded in the session
(`RecordLighting`), so a session capture carries the time and the scheme selected for
it (FR-LIGHT-012). The record is the selection, also in the cave (drawn unlit) and with
the diagnostic lighting toggle off; in the cave the exterior sector last selected stays
for the flow and the wait alike. Automated runs (self-test, native smoke) get no live flow; they drive
the same tick with literal host times. The F7/F8 quick-save slot
([ARC-WORLD-011](terrain-viewer.md#quick-save-and-quick-load-arc-world-011)) saves and
loads this clock and the applied scheme; on a quick load the driver rebinds to the
loaded session. Sleep/rest UI, turn-based combat, a scheduler and a save list are not
implemented; the 8× rate is a source reading not checked in the executable (F0), NOT_VERIFIED.

On the selected original module (opt-in real-data test): map 5000, map default
scheme 1, all nine core sector words 0, scheme 1 payload SHA-256
`ede40699a2e250d37b3748d255f7535561633c0bd8ec3de6229a157bedf07a0d` with 9
explicit hours and distinct indoor/outdoor channels, startup 1885 / 15:00
(`e098286005ba4c4a16701cd6cbcf74eca2bc8937d9f45c7d9ef6331000c7d670`). These are
the same identities as the RES-018/RES-020 research receipts.

## API

Namespace `Arcanum.Data.Lighting` (Godot-free):

- `AmbientColor`, `AmbientPair(Outdoor, Indoor)`, `LightSchemeTable` (24 detached read-only hours, explicit-hour flags, payload digest).
- `LightSchemeParser.TryParse(id, payload, out table)` → `LightingFailure`.
- `AreaLightingReader.Read(stack, snapshot)` (ARC-DATA-027) reads every file through the content stack ([sources](#sources-and-load-phases-arc-data-027)); its module archive must be the snapshot's. `AreaLightingReader.Read(module, snapshot)` is the pinned profiles' module-only read. Both → `AreaLightingReadResult(Failure, Source)`. ARC-DATA-035: through the stack, a window's generated core sector takes its scheme word from its terrain template (named by `AreaSnapshot.Window`, bound to the sector's payload digest; the module-only read refuses it, as pinned profiles generate none). Only a strictly published snapshot is accepted, and every core sector entry must live under the map directory whose `mapinfo.txt` supplies the default. Caps: 1 MiB per rule payload, 8,192 MES records, 256 core sectors (a whole interior map, ARC-RENDER-017; was 64), 32 schemes. For the module-only read the caller passes the module archive the snapshot was built from and re-verifies the module file afterwards (the viewer does).
- `AreaLightingSource`: module digest, map default, raw core sector words, referenced schemes, startup declaration; validating public constructor for synthetic inputs; `TryResolveScheme(sector)`.
- `AmbientLightingState.Apply(hour, sector, out changed)`.

Viewer Core (`src/Arcanum.World/Lighting/AreaAmbient.cs`): `AreaAmbientPolicy`
(channel per ART id and per plan command), `AreaLightingPlan` (attached to
`AreaLoadResult.Lighting`), and `AreaAmbientDriver` (clock owner + state; `AdvanceHours`,
`Apply(sector)`, `Enabled`). Structural fixtures without lighting draw unlit.

## Sources and load phases (ARC-DATA-027)

The universal readers take each file from the sources the original reads it from, which
depends on when it reads it (`ContentLoadPhase`, checked in the 1.0.7.4 executable,
[ledger "Load phases"](../research/ledger/data.md#load-phases-arc-data-027)):

| File | Read by the original | Sources |
| --- | --- | --- |
| `rules/gameinit.mes` | at module load (module init, 0x4B9C30) | stack winner |
| `rules/maplist.mes` | at module load (map list load, 0x4125C0) | stack winner |
| `rules/lighting schemes.mes` | at module load (light scheme module load, 0x4A7C90) | stack winner |
| `rules/<scheme>.mes` | when the scheme is set (light scheme set, 0x4A7DD0) | stack winner |
| `maps/<dir>/mapinfo.txt` | when the map opens (map extension load, 0x4115D0) | stack winner |
| core sector files | with the map | the stack's winner of `maps/<dir>/<id>.sec`, which must be the module-archive member the snapshot read: none, or a member of another name, is `MapDirectoryMismatch` (as the module-only read), an override from another source or a changed member `SectorIdentityMismatch` |
| `art/light/light.mes` | at game start (light name init 0x4ED1E0, from Name's init) | first base source: a module copy is never read |
| `art/light/<name>.art` | when the light is drawn | stack winner |

The stack read requires the stack's module archive to be the snapshot's: its length is checked against the
snapshot's module identity and each sector is bound by member identity and payload digest, while the rule files are the
stack's own. The map viewer ([map mode](area-map-mode.md)) builds both from one stack and uses these readers; the pinned Crash Site
exterior and cave keep the module-archive and `arcanum2.dat` reads. On the installed
original both give the same result on all 80 interiors (opt-in
`LightingStackRealDataTests`): 78 lit with stationary lights and 2 not in the map list
(`MapNotCatalogued`). A sector older than the metadata section (version below 0xAA0003) reads scheme 0, the map default
(ARC-RENDER-4653). Since ARC-DATA-039 the two interiors that were unlit for an animated light ART and for
the no-shadow bit 0x40 are lit too (an animated ART draws its frame 0 until its animation is implemented, V7c of
[lights on all maps](#open-reads-f0)). Largest values against the caps: 79/256 core sectors, 3/32 schemes,
207/512 stationary lights, 9/32 light frames (ARC-DATA-029 raised the lights from 256 for 1.5 times
headroom, ARC-DATA-039 the frames from 16 for the object lights; [limits census](../world/limits-census.md)).

### Object lights (ARC-DATA-039)

`ObjectLightReader` (Godot-free, `Arcanum.Data.Lighting`) reads the object lights of a strict snapshot as the original
builds them at sector load ([ledger LT1, LT4](../research/ledger/world.md#lights-on-all-maps-arc-res-069)):

- For every core object with a location that is not in an inventory: the primary light of slots 12–14 (flags, ART,
  colour packed r << 16 | g << 8 | b) when its ART is not −1, and each overlay slot 0..3 of the arrays 15–17 whose
  ART is not −1, at the object's tile and offsets.
- The saved flag words may carry the original's runtime bits (animating 0x4, changed 0x80, the primary and
  overlay-slot markers), which are dropped. 0x20 (no animation) and 0x40 (no shadow) are kept as data.
- Each light records whether its object is switched off, whether it is nocturnal scenery and whether the tile under it
  is an outdoor tile (the ART flag of 0x5038C0: bit 8 of a tile, bit 25 of a facade). `BuiltAtLoad(light, hour)` is the
  original's load rule: nocturnal scenery on an outdoor tile only at night (hours 18..5). `FlagsAtLoad(light, hour)`
  gives a built light's flags: a nocturnal light is switched on with its object, which clears its saved OFF bit (LT13).
- The light ART frames come from the same table and phases as the stationary lights. An object light's frame is its
  saved animation frame.
- Fail-closed: an unknown flag bit, an ART that is not a light (type 9, rotation and low bits 0), a frame past the ART's
  last, an overlay array element outside slots 0..3 or of other than one word, and more than 8,192 lights per snapshot
  (project policy) are typed failures. All light ART frames of one read are capped at 64 MiB of RGBA.

On the installed original (opt-in `ObjectLightRealDataTests`), all 80 interiors and two main-map windows (the Crash Site,
Shrouded Hills) read without a failure: 6,809 object lights, at most 5,083 in one map (k'na tha), 109 of them nocturnal. The cap was checked on windows of
radius 1 only. Map mode draws them since ARC-RENDER-030 (below).

### Object lights in map mode (ARC-RENDER-030)

Map mode (whole maps and main-map windows) draws the object lights with the stationary lights; the pinned Crash Site
exterior and cave keep their stationary lights only.

- **At load** the viewer reads the object lights and builds two lightings: the night form (every object light) and,
  when a map has nocturnal scenery on outdoor tiles, the day form without it
  (`AreaStationaryLightSource.WithObjectLights`, ledger LT4/LT5). A built nocturnal light is switched on with its
  object (its saved OFF cleared, `FlagsAtLoad`); every other object light keeps its saved flags, so a saved OFF stays off.
- **Each hour** `AreaLocalLighting.AtHour` picks the form (day = hours 6..17), so the nocturnal lights go on at 18:00
  and off at 6:00 with the lattice the hour change rebuilds. The original's refresh slips A1 and A2 are not emulated:
  every nocturnal light switches (owner decision 2026-10-21, [rule modes](../world/rule-modes.md)). A broken scenery
  waiting for its respawn (scenery flag 0x400, which the refresh skips, LT5) keeps its lights off at every hour until it is back, and a destroyed one has none
  (ARC-RENDER-6293, [ledger R6293-1 to R6293-4](../research/ledger/ARC-RENDER-6293.md)).
- **The scenery itself** (the glow of a street lamp) goes and comes with its light (ARC-RENDER-5759, [ledger R5759-1 to R5759-5](../research/ledger/ARC-RENDER-5759.md)):
  `NightScenery` names it and `AreaObjectTargets.Gone` holds it while it is off, so it is then neither drawn, pointed at, met by a shot nor in the way. The area data keep the body of one stored off.
  The state is derived from the clock and never saved; the sets are read again when the day begins or ends (`GameSessionOwner.ObjectStandingStamp`), not per frame. A broken one stays away until its respawn; in the Original setting
  a load of its sector by night (or indoors) brings it and its light back earlier (ARC-RENDER-6292, [ledger R6292-1 to R6292-4](../research/ledger/ARC-RENDER-6292.md)).
  Limit: on a map without combat targets (its inventory seed refused) a night scenery that is off is not drawn or picked, but the few that block a step still do.
- **Drawing** is the stationary lights' composition: OFF gives nothing, DARK (the shade under trees and buildings, most
  object lights) subtracts. An object light shows its saved ART frame. Object lights that cannot be read, or whose
  frames or lattice exceed the caps, leave the map lit by its stationary lights alone (`objects=` on the load line,
  `AreaLightingPlan.ObjectLightsFailure`).
- **Scale.** Point samples look only at the lights whose rectangle meets a 256-pixel bucket, and each light adds into
  the lattice nodes its rectangle covers (the same sums as node by node, tested); the lattice cap is 2^22 nodes.
  K'na tha (5,083 object lights) builds its lighting in about 1 s at load; the Crash Site window holds 42. The shade
  lights are outdoor-tinted, so every hour change rebuilds the lattice and the body colours: about 100 ms on k'na tha,
  16 ms on caladon-castle main floor (`ViewMs` in the smoke), once per game hour.
- **Native smoke** (map stage): `ARC-RENDER-030 native-smoke object lights PASS` observes terrain pixels near object
  lights that are on and meet no stationary light (k'na tha, caladon-castle main floor, elven ruins and the Crash Site
  window: 3 of 3 each); it skips a map without such a light and fails when its object lights could not be read.

### Carried light of the hero (ARC-DEV-335, V7d first part)

The hero's worn light is drawn in map and area mode (bug B50, a worn lantern gave no light). The light is the critter's own light of the
original ([EQ12](../research/ledger/items.md#equipment-arc-world-028), [LT12](../research/ledger/world.md#lights-on-all-maps-arc-res-069)):
the largest of the worn items' light sizes, each shrinking with its effective power ratio
(`GameSessionOwner.QueryHeroLight`, the rule of `EquipmentRules.Light`), drawn as light ART 1 frame 0 with one colour per size (extra large
244, 255, 255; large 255, 214, 172; medium 236, 138, 85; small 167, 88, 58; `CarriedLightRules`), flags 0, never dark.

- **The layer.** The carried light is not part of the map's cached lighting: a carried light of a critter moves every step, so the
  view built per hour is left as it is and `AreaLocalLighting.WithCarried` makes a cheap view of the same lighting with the carried
  lights (the sector's lights first, then the carried ones; the order between the kinds is not read, NOT_VERIFIED). Bodies and the hero
  take it at draw time (`AddCarried`, the same anchor and wall rule as a sector light), and the terrain takes a second, small lattice of
  the carried lights alone (`CarriedLattice`), which the shader adds to the map's lattice before it composes a node.
- **Where it stands.** The hero's cell and pixel offsets at each submission (the original moves a critter's lights with it, LT10), so
  it follows a step; the viewer gives the canvas a source that reads the hero's placement, and re-sets it when the worn light, the shown
  map's lighting or the lighting toggle changes (`TickCarriedLight`): wear, take-off and the item's effective power act at once.
- **Maps.** Every lit map of the map mode and the exterior and cave of the Crash Site; a map drawn unlit stays unlit. The ART frame is read
  with the map's other light ART (`AreaLightingPlan.CarriedFrame`; `CarriedLightFailure` says why it is missing).
- **Native smoke** (named stage `worn-light`, with `--hero`): `ARC-DEV-335 native-smoke worn-light PASS` wears the wielded item with a large
  light, sees one carried light in the canvas and the hero lit by it, reads a terrain pixel back against the merged lattices, moves
  the hero and sees the light move (its textures sized for the moved lattice and kept while they hold it, a second pixel read back there,
  ARC-RENDER-3427), and sees it gone with the lighting off and with the item off. It moves the clock to a night hour when
  the ambient is too bright (it does not put it back).
- **Critters' lights (ARC-DEV-353, V7d second part).** A critter's light is its saved primary light, which the original writes from the
  critter's worn items (EQ12, LT12) and moves with the critter (LT10); the sector load builds it at the critter's T0 place. The object light
  reader still reads it (`ObjectLight.Critter`, object type 16), but the sector's fixed lights leave it out (`WithObjectLights`; `ObjectLightCount`
  counts fixed object lights only) and `AreaLocalLighting.CritterLights` holds it with its frames. The viewer carries it with the critter in
  the same layer as the hero's light: at the critter's T0 place until the AI host's mover (`AreaAiMovers.Poses`) or the companion
  group (`AreaCompanionGroup.Poses`) stands it elsewhere, then at that pose (`AreaCritterLights.Place`: the pose's cell, the screen offsets
  that put the light the pose's shift away from where it was built, before any walk frame changes the drawn body's rectangle). A
  companion standing on another map takes its light with it (the home map's light is not drawn for a body that is not drawn). Only the lights
  within reach of the view (its rectangle widened by the largest light frame) are built each submission, so a map's far lights stay out of the
  carried lattice. A dead or fallen critter keeps its light where it lies (ARC-RENDER-5795: the kill 0x45DA20 moves no item of a critter that no spell summoned and calls none of the light setters for the victim). A critter's light
  keeps its saved flags and frame (a dark light subtracts, on terrain through the carried lattice's darker sums too); the carried lights are
  not posed by the animation clock, so a critter light whose ART has several frames shows its saved frame (as the hero's ART 1 frame 0).
  A critter light whose saved frame is not in its ART is refused at load like a fixed object light (the map keeps its other lights).
  **Native smoke** (named stage `critter-light`, AI on, a lit map where an NPC carries a light): the NPC's light is in the canvas and not among
  the fixed lights, a terrain pixel near it reads back against the merged lattices, and when the mover stands the NPC on another cell the light
  stands there. It skips a map without such an NPC.
- **An NPC whose worn items the session recalculated (ARC-MAGIC-1561, ledger RM3d).** The saved light of a critter stands until the session recalculates its worn items: its
  best-items wield after a regeneration or the AI gate's re-wield (the NPC's worn record) or a magick or tech point write (TraitIdx stat 22 or 23, the rewield 0x465530). The light is then the largest size of the worn items'
  light flags, each shrunk by its power ratio against the NPC's aptitude (`AreaRestockHost.NpcLight`, `EquipmentRules.Light`), drawn like the hero's: light ART 1 frame 0, the size's colour, flags 0
  (`CarriedLightRules`), at the NPC's place with the NPC's pose. It replaces the saved primary light and is read again when the session changes (`TerrainViewerApp.NpcCarriedLights`, part of the
  carried-light key); a size of none removes the light (the torch left the NPC). It applies only when an item with light flags is worn now, was worn at load or was put on by the session since (ARC-RENDER-6242, below), so an NPC that never wore one keeps its saved light.
  The size is derived when the worn items or the two points changed (ARC-RENDER-5731, `GameSessionOwner.QueryNpcWearStamp`), with the aptitude then, as the original stores it at the event; a map change or a load derives it
  again. The stage `critter-light` writes a magick point of the NPC and sees its light still at its place.
- **An NPC that wore and lost a light item (ARC-RENDER-6242, [ledger R6242](../research/ledger/ARC-RENDER-6242.md)).** It is dark from then on, also one with a light of its own: the recalculation wrote over it. The session notes the
  NPC when it dresses it in an item with light flags (`GameSessionOwner.QueryNpcWoreLight`, saved as `inventory.npcWornLight`, schema 116). `QuestScenarioDominatedLightRealDataTests` hands an NPC of prototype 27337 two lamps of the installed data and takes them back.
- **A companion on another map (ARC-RENDER-5731).** The light belongs to the object (0x467E80 takes only the holder and the item), so a companion carried to a map of another number, or to another window of its own, is asked
  too (`AreaCompanionGroup.WithCarried`). Its worn items are read from the attached map that lists it, the shown map's first (`GameSessionOwner.QueryNpcHolder`), and the light stands on its body, never on its home cell.
  The stage `follower-home` hands the visitor a light item of the installed data, walks with it and takes the item back (`visitor-light`): the carried light is not bound again and no worn item is read while it walks.
- **The dead and the undressed away from home (ARC-RENDER-5795).** The body of a companion that died away from its home map is in neither the AI scene nor the group; it is asked by the list attached for its loot
  (`AreaInventoryHost.FallenStands`), and its light stands where the body lies, with the body's recorded pixel offset, until the item is looted or the body decays. The saved primary light of a visitor whose worn items the session never
  recalculated comes from its own row (`ObjectLightReader.CritterPrimary`, `AreaCritterLights.Visitors`) and stands on its body, alive or dead. Census of the installed data: 57 placed NPCs have a saved light and none of them can be
  joined by a dialog; such an NPC follows the hero to another map under Dominate Will (the original takes it along with its spell run and its light, RM3d; `QuestScenarioDominatedLightRealDataTests` casts the spell on one and takes it through a real exit). A light whose ART the shown map did not load is left out (ART 1, the carried lights' own, is always there).
  The stage `follower-home` kills the visitor with a lamp in its hand and loots it (`fallen-light`); the saved light has headless checks only.
- **A critter the session made (ARC-RENDER-5857, [ledger R5857](../research/ledger/ARC-RENDER-5857.md)).** The original builds the light in the create call itself, from the prototype's fields (a generator's copy: its template's), so a created critter is lit from its creation. No map plan
  lists it: its light comes from its own row (`ObjectLightReader.CritterPrimary`), for the created critters the AI host runs that are neither destroyed nor switched off (`AreaAiHost.CreatedLit`), and stands by the mover's pose, dead or alive; one in the
  party is lit as a companion. A recalculated light replaces it as any NPC's. In the installed data the scripts 30098 and 30121 and one monster generator make such critters; no summon and no random encounter does (an encounter row's basic number 27336 is file
  27356, which has no light). The stage `critter-light` makes one, kills it and destroys it (`created-critter-light`; `ARC_CREATED_LIGHT_CAPTURE`, a path prefix, saves a view).
- **A creature whose first cell is outside the window (ARC-RENDER-6805, [ledger R6805](../research/ledger/ARC-RENDER-6805.md)).** The window's plan holds the lights of the rows of its nine sectors. A creature of the rows around them that has a body here (`AreaOutsideBodies`) or
  is led by the hero is lit from its own row, as a created one, and a wisp among them glows (`AreaOutsideLights`); one that stays outside gives neither, its recalculated light included. The stage `outside-light` walks one of each into a window and loads
  (`ARC_OUTSIDE_LIGHT_CAPTURE`, a path prefix, saves views).
- **A creature that is gone (ARC-RENDER-6816, [ledger R6816](../research/ledger/ARC-RENDER-6816.md)).** The lights of a creature of the window's own rows go out when it is destroyed or switched off in play or moved to another map, and come back when it is
  switched on (`AreaDarkCreatures`, `AreaObjectTargets.CreatureLightOut`); only the creatures that have a light are asked, and only when what decides who stands was written, so the map's lights are not bound again. One that its map data stores switched off
  shines under the Original rules only (`SceneRuleProfile.SavedOffCreatureShines`). `ARC_OUTSIDE_LIGHT_CAPTURE` saves its place under both.
- **Not drawn yet:** shadows; the NPC's light after the other callers of the recalculation (a barter, give or loot that moves a worn light item).

### Live light of a lit eye candy (ARC-MAGIC-1229, FR-LIGHT-011, ledger IW2–IW6)

Illuminate (spell 65) keeps a live light on its target while the maintained spell holds: its looping eye candy entry has light art 1 in colour
(226, 60, 236), and the original's add takes the first free of the target's four overlay light slots, writes the light there when the run begins
and writes the slot back as no light when the run ends ([IW2–IW5](../research/ledger/spell-runs.md#small-executable-reads-illuminate-unseen-force-on-objects-disarm-arc-res-1109)).

- **Where it lives.** Not among the map's object lights and not saved: `AreaEyeCandyHost.Lights` answers one light for each begun, not ended eye candy run
  whose entry has a light (the owner, the slot, the light art number, the colour); a lit add on an owner whose four slots are taken (its own record's overlay
  lights, `AreaLocalLighting.OverlaySlotMask`, and the lights shown before) refuses, so a critter with all four in use gets no eye candy at all (IW2).
- **How it is drawn and sampled.** The carried-light source of the viewer (`CarriedLightSource`) adds the glow next to the hero's and the critters' lights:
  `AreaEyeCandyLights.ToLight` makes the sector light (light ART class 9 of the entry's number, frame 0, flags 0x20 "no light animation", the entry's colour),
  and the owner's place is the hero's placement with its offsets, a map critter's cell with the shift of its pose (the same `AreaCritterLights.Stand` as the critter's own
  light, LT10) or a created critter's cell. The canvas draws it with the other carried lights and `AreaCellLightLevel` (FR-LIGHT-011) reads the same source, so the
  darkness term rises while the spell holds and returns when its run ends. The source is handed to the canvas again when the number of glows changes
  (`TickCarriedLight`).
- **Wisp glow (ARC-RENDER-2064, FR-LIGHT-013).** The glowing-orb creature (art species 24, `wowuwxaa.art`, a 40x40 glow disc with a white core) exists in four palettes, prototypes 28471 (violet, "Love Lights"),
  28472 (amber, "Will-o-the-Wisp"), 28473 (cyan, "Volar's Wisp") and 28474 (red, "Death Lantern"); none holds a light (the original lights nothing round a wisp). `AreaWispGlows.Table` keys a presentation glow by
  the prototype (the disc's own saturated tone, radius 130 px, strength 0.9, lift 20 px), so every wisp on every map has it. It is **not** part of the Legacy carried lattice and not a saved light: only the relit look
  (`AreaRelight`, which is on exactly when HD is on, ARC-RENDER-2076, ARC-UI-2174) gets it, as extra lights appended to the carried lights of the relit upload (`TerrainViewerApp.WispRelitLights`, `TerrainCanvas.SetAreaRelitExtra`), in the same
  32-light list with the view-culling rule. A wisp's light stands at its row's T0 cell and offsets, and at the pose of the AI host's mover or the companion group once it moved (`AreaWispGlows.Place` over
  `AreaCritterLights.Stand`, LT10); a dead or gone critter (read from the AI host; with no host built the row stays as the map has it) and a companion on another map have none; the rows are those of the window's own sectors and those of the creatures from outside it (below), as for the critters' lights. Legacy (HD off) is pixel-identical (smoke check: Legacy with the glow on and off differs by 0 pixels).
  `ARC_RELIGHT_WISPS=off` and `ARC_RELIGHT_WISP_STRENGTH` (a factor, default 1) are tuning switches. Not ready: a wisp made at run time has no map row and no glow.
- **After a load (ARC-MAGIC-1280).** The original writes the live light back into the object's fields at the save (LT11) and the sector load builds it again (LT4);
  Steamwoven saves the overlay runs ([saved runs](../architecture/saved-runs.md#overlay-runs-arc-magic-1280): the goals section holds the maintained Illuminate's looping eye candy
  with its tag, the spell run is saved as before), so a loaded game shows the glow again with no second cast: the overlay host of the loaded session is built by the first step of a
  restored run, and `AreaEyeCandyHost.AdoptRestored` gives each lit run its first free overlay slot of its owner again, so the four-slot rule holds from the first frame.
- **Not ready.** The object's own scale (the eye candy parts
  ignore it too); a light art number whose frame the map's lighting did not load (counted and logged once; number 1 is always there).
- **Native smoke** (named stage `eye-light`, `--hero`, a lit map with a living NPC): Illuminate cast on the hero and on the nearest living NPC gives one
  light (art 1, 226 60 236, an overlay slot), the canvas holds one carried light more, the level at the target's cell rises at night, and the forced END takes
  all of it away again; then (ARC-MAGIC-1280) Illuminate held on the hero and the NPC is saved by F7 and loaded by F8, and the same lights, the canvas count and the darkness level are there with no second cast, and the forced END after the load takes them away.

### Animated lights (ARC-RENDER-031)

A light whose ART has more than one frame animates in map mode, stationary and object lights alike, unless it carries
0x20 or was saved while animating (0x4; the reader turns a saved 0x4 into 0x20, ledger LT6, LT7).

- **Pose.** `StationaryLightField.PosesAt(ms)` gives each animated light's pose after `ms` of animation time: one step
  every ⌊1000 / frames per second⌋ ms, to the next frame (wrapping) and by that frame's offset step, from the light's
  saved frame and offsets. `Point` and `Lattice` take the poses, so a posed light is drawn and sampled where it stands
  now, in source order with the others.
- **Time.** The viewer's light animation time starts at 0 whenever a map's lighting binds (a load, a transfer, a quick
  load), as the original starts a light's animation when it enters its sector list, and runs with real time unless the
  session clock is paused (the Esc menu); the original's animation clock rate is F0. A nocturnal light switched on at
  18:00 takes its phase from that time, where the original would start it at its insertion (F0). Each frame the viewer compares the poses
  (`AreaLocalLighting.AnimationKey`) and pushes a new view only when one changed; a map without animated lights does no
  work. Automated runs drive the time themselves.
- **Cost.** A changed pose rebuilds the whole lattice and every body colour of the map, so it is cheap only on maps with
  few lights; the installed module has one animated light, on void (228 lights, 10 to 15 ms per view). An ART whose
  frame steps do not sum to zero would walk the light away over time; the lattice cap is checked at load for frame 0.
  ARC-RENDER-3126 measures it: with `ARC_PERF_PROBE=1` the viewer prints the pushes per second, the canvas's view rebuilds they cause (where the lattice cost falls) and the fps
  ([timing probe](../workflow/toolchain.md#timing-probe-and-the-perf-stages-arc-dev-367)); `ARC_LIGHT_ANIM=0` stops the pushes (diagnostic only).
- **Native smoke** (map stage): `ARC-RENDER-031 native-smoke light animation PASS` sets three animation times one
  step apart on void: frames 0, 1, 2 at 5 per second, the lattice changes at each step, and at the second and third a
  terrain pixel inside the posed light, where the pose changes the colour, reads back as the posed lattice predicts. It
  skips a map without an animated light that is on.

## Viewer controls

Following the [ARC-INPUT-001 route](../input/diagnostic-palette.md), diagnostics
live in the diagnostic palette (Ctrl+Shift+F9 / gamepad Start), never on original
game keys. In `area` the palette has **Game time +1 hour** (a one-hour wait) and
**Ambient lighting on/off** (off shows unlit source pixels) plus a lighting status
line. The HUD shows the game time, DAY/NIGHT (`[06:00,18:00)`), whether time flows
(`time flows 8x`) or is paused (`PAUSED (the menu is open)`), the scheme id and
whether it came from the map default. Without loaded lighting (other WORLD modes)
both actions report "unavailable". No launch argument or key binding was added.

## Verification

- `tests/Arcanum.Data.Tests/Lighting/LightingTests.cs`: literal grammar, gap,
  edge, malformed, map-default, sentinel/override resolution, discrete hourly
  selection and reader fail-closed cases over a synthetic module; opt-in
  `RealData` test with the identities above (`ARC_AREA_*` inputs).
- `tests/Arcanum.World.Tests/AreaAmbientTests.cs`: ART-type channels,
  plan coverage, session-clock bootstrap/wait/day roll-over and sector change, 8×
  flow to the hour boundary with the scheme switch, Menu pause without catch-up and
  wait during it, a foreign clock profile refused, and capture → restore of time and
  applied scheme.
- Godot self-test `AssertAreaLightingAsync`: the production compositor with
  literal hand-computed pixels for outdoor, indoor, unlit, neutral and cleared
  ambient, and rejection of a command without a channel.
- `--native-smoke` in `area`: the existing source-pixel gates run with
  lighting **off**, then a lighting phase checks lit terrain (candidates spread
  across the chart) and body pixels
  against `source × ambient / 255` (±2) at 15:00, 21:00, 06:00 and 12:00 on the
  original data. A lit sample counts only where the tint changes the source by more
  than the tolerance; an hour whose channel is near white (every component ≥ 240)
  and shows no such pixel is logged as near-neutral for that group, any darker hour
  must be observed, and the phase fails unless both terrain and bodies were
  observed tinted at least once. All sampled original terrain may be outdoor, so
  the indoor channel is proven by the synthetic self-test only.
  `ARC_AREA_LIGHTING_CAPTURE=<dir>` additionally saves one
  screenshot per checked hour (local evidence only, never committed).
- `--native-smoke` clock phase (ARC-WORLD-010), after the transition phase: the
  production tick at literal host times flows to the next hour boundary in exactly
  ⌈remaining/2,000⌉ frames of 250 ms and the recorded scheme follows; the open
  palette and an open dialog each hold the clock for 400 frames and resume with no
  catch-up; the palette's +1 hour waits during the pause; a capture is encoded,
  decoded and restored into a separate owner with the same time and applied scheme.
  It prints `ARC-WORLD-010 native-smoke clock PASS`.

Original night appearance, TIG multiply rounding, palette/BPP behaviour and
gameplay effects of darkness remain NOT_VERIFIED. Stationary sector lights are
covered below (ARC-RENDER-012); object/carried lights (FR-LIGHT-009), luminance
checks (FR-LIGHT-011, [below](#light-level-for-checks-arc-world-1149)) and a save list (FR-LIFECYCLE) are separate work; the
session snapshot carries the clock and the applied scheme, saved by the ARC-WORLD-011 quick-save slot.

## Light level for checks (ARC-WORLD-1149)

Status: **implemented bounded component** (FR-LIGHT-011, partial in the viewer). The light-aware checks of the original read the grey level
of the light at an object or a location ([ledger LL1–LL4](../research/ledger/world.md#light-level-for-checks-arc-world-1149)). Steamwoven's
level of a world cell is `LightLuminance.Gray` (Data: the sum of three channel table entries, weights 0.30 red, 0.59 green, 0.11 blue of 255,
truncated per channel, so white reads 254) over `AreaLocalLighting.LightLevel` (World: the colour of `Point` for the cell, i.e. the tile's indoor
or outdoor ambient of the game hour plus the sector lights as posed and, on a view made with them, the lights the creatures carry). The viewer
(`AreaCellLightLevel`) asks it with the hour pair of the ambient driver and the hero's carried light, never the lighting toggle's neutral pair,
so switching the lighting view off does not change a roll; on a map without lighting it answers full light (255), as before.

Fed into: the hero's melee, ranged and thrown attack on an NPC (`SessionAttack.TargetLight`, `SessionHeroThrow.StruckLight`, the light at the
struck NPC's cell), the combat panel's hit chance (`QueryHeroAttackChance(…, targetLight)`), the lockpicking of a portal and the
spot roll of a trap object (`AreaTraps`, the trap's cell). A door or window is read at the point it is lit from (`PortalLightLevel`,
[ledger R6392-1](../research/ledger/ARC-WORLD-6392.md)), not at its own tile. A target's carried light lights its own cell, so a torch-bearing NPC is easier to hit.
Not modelled: NPC attacks on the hero and companions (full light on the target), container picks and trap disarming (the viewer has no host for either), seeing checks and the AI's
awareness read; the object colour rules of 0x442520 (pinned and fixed-colour objects, a mover's pixel offsets) and the display-depth
quantisation of the channels (NOT_VERIFIED). Tests: `LightLuminanceTests` (Data), `AttackChanceStateTests` (Session),
`AreaLocalLightingTests` (viewer tests).

## Cave ambient and stationary sector lights (ARC-RENDER-012)

Status: **implemented bounded component** for the same viewer. Every loaded map
(the exterior and the [ARC-WORLD-009 cave](terrain-viewer.md#crash-site-cave-and-return-arc-world-009))
now carries its own ambient source and its stationary sector lights, so the cave is
no longer drawn unlit. It covers the stationary part of FR-LIGHT-008, the
surface rule of FR-LIGHT-006 for lit bodies and walls, and the time behaviour of
stationary lights in FR-LIGHT-010. Source analysis follows the same RES-018
lineage (a source reading, F0 unless the ledger lists it, of the light read
(0x4DDD20), light rectangle (0x4DE290, 0x4DE390), light render (0x4DE900) and
light helpers (0x4D89E0, 0x4DA360, 0x4DC210), the sector light list load
(0x4F72C0, ledger Wilderness A1), the isometric tile draw and the TIG colour and
ART code); independently written.

| Requirement | Implemented subset | Not implemented / NOT_VERIFIED |
| --- | --- | --- |
| FR-LIGHT-007 per map | The cave reads its own map default (`maps/<cave dir>/mapinfo.txt`) and sector word through the ARC-RENDER-010 reader. A transfer, or a quick load onto the other map, rebinds the ambient driver to that map's source on the **same** session clock (the source must share the clock profile), so time is shared, the scheme follows the map and the session records the cave's scheme. | No fade; the hour is whatever the clock says on arrival. |
| FR-LIGHT-008 stationary lights | `StationaryLightReader` decodes the 12 raw words the strict snapshot retained per core sector: owner word 0 only (object lights refused), the raw location as the absolute world cell **inside its own sector** (an adopted project policy, NOT_VERIFIED: the decompiled sector-relative rebuild is marked TODO in the source and is not taken literally; a location outside the record's own sector is refused), signed screen offset, flags OFF/DARK/INDOOR/OUTDOOR and NO_SHADOW 0x40 (ARC-DATA-039; other bits refused), a plain light ART id (type 9, frame/rotation/flags 0) and the colour stored **r,b,g**. Tint, palette and padding words are bound through a record digest, not interpreted. The ART number resolves through `art/light/light.mes` in the terrain resource (Resource2); a one-group light ART of up to 32 frames is admitted (ARC-DATA-039; frame 0 is drawn, the others are kept with the ART's rate and per-frame offset steps). Pixels equal to palette index 0's colour (the ART colour key) contribute nothing. | Animating lights (V7c), drawing object/overlay/carried lights (FR-LIGHT-009; read since ARC-DATA-039, drawn from V7b), DIF/save overrides, neighbour-sector emitters of other maps. |
| Composition | `StationaryLightField`: a light covers its frame rectangle anchored like a body (tile + offset + (40,20) − hotspot). A contribution is the frame pixel, multiplied by the tint (`c·t/255`, truncated) unless the tint is white; INDOOR/OUTDOOR take the tint from the hour's pair (INDOOR first); OFF contributes nothing. **Terrain:** lighter and darker sums at the 40×20 screen lattice, each node composed as `max(min(ambient + lighter, 255) − darker, 0)` over the tile's own channel, interpolated bilinearly between the four surrounding nodes in the area shader (the source LERPs each 40×20 tile quadrant between its corner nodes). **Bodies:** the source's object colour, the ambient of the tile class under the body's cell plus the lights at its anchor, added or (DARK) subtracted in source order. **Doors and windows** (ARC-RENDER-6385): the same at the middle of the tile edge they stand in, on the own tile for the far edges (rotations 0, 1, 6, 7) and on the tile beyond the edge for the near ones (2 to 5), without the object's offsets ([ledger R6385-1 to R6385-4](../research/ledger/ARC-RENDER-6385.md)). **Walls:** the base line sampled at the sprite's two ends from lights on the wall's front side only (by tile coordinate), tile-class ambient for rotations 0/6 and outdoor for 2/4, drawn as a horizontal two-colour gradient (the source's hardware path). The actor is coloured like a body at its current placement. ART channels that ARC-RENDER-010 leaves unlit stay unlit. | TIG integer LERP and rounding (the shader interpolates floats), the software per-column wall array, the decompiled wall base-line shift (followed literally, NOT_VERIFIED), roof modes, shadows, light animation, original visual parity. |
| FR-LIGHT-010 stationary lights and time | Stationary sector lights are not time-gated in the source (the renderer checks only OFF). The lattice and body colours are recomposed at every hour change over the new ambient; INDOOR/OUTDOOR-flagged lights change colour with the hour (synthetic only: the four cave lights have flags 0). | Nocturnal scenery gating and object-light refresh belong to the object lights ([above](#object-lights-in-map-mode-arc-render-030)). |

Rule change for bodies: ARC-RENDER-010 tinted every lit body by its ART channel.
The body colour now uses the **tile class under the body** (the source's object
colour); for bodies on outdoor tiles with outdoor-type ART the two rules agree. On
the original data all 514 placed exterior core objects stand on outdoor-class cells
(all 36,864 exterior core terrain ids are outdoor class), so the exterior is
unchanged; in the cave all 177 placed objects stand on indoor-class cells.

On the original data (opt-in tests and native smoke): exterior map 5000 has **no**
stationary lights in its nine core sectors; cave map 5078 uses map-default scheme
**2** and has **4** stationary lights in sector 2080374816, flags 0. Three use
light ART 5 (`disk5x5`, 450×225, hotspot 225,112) and one ART 2 (`disk3x3`,
233×117, hotspot 115,57), both static; `light.mes` SHA-256
`a6c9f3df3ecdf6b7b6c522138f6c64376e3236c6d2ea4f7eae08aabd1f15606c`. Record 0's
digest equals the RES-018 receipt `11ad9c3e…`. The lit lattice is 28×29 nodes.
No colour values or pixels are committed.

API: `Arcanum.Data.Lighting.StationaryLight`, `StationaryLightFrame`,
`AreaStationaryLightSource` (`Create` for synthetic fixtures),
`StationaryLightReader` (`Read(stack, snapshot)` through the content stack, `Read(artResource, snapshot)` for the pinned profiles, `TryDecode`; caps 512 lights, 16 frames, 1024 px
frame side, ±16384 offset), `StationaryLightField` (`Point`, `Lattice`,
`TerrainPixel` reference, `Compose`); viewer Core `AreaLocalLighting` (tile
channels, body/wall/actor colours, `View`) attached as `AreaLightingPlan.Local`;
`AreaAmbientDriver.Rebind`. The area shader gains a light mode (constant, wall
gradient, terrain lattice); items without local light keep the constant ambient
and send no per-camera uniform.

Verification: `tests/Arcanum.Data.Tests/Lighting/StationaryLightTests.cs`
(literal wires, refusal cases, field arithmetic, reader over a synthetic DAT/ART,
opt-in `RealData` cave test); `tests/Arcanum.World.Tests/AreaLocalLightingTests.cs`
(body/wall/actor rules, view, driver rebind); Godot self-test
`AssertAreaLocalLightingAsync` (literal lattice and gradient pixels through the
production compositor); `--native-smoke` in `area` with
`--area-cave-mobile`: after the transfer into the cave, map-default scheme 2 is
applied, terrain near lights and a lit body and a lit wall read back as
`source × composed light / 255` (±2) at pixels where the lights change the colour
beyond the plain ambient, at two hours, with the lattice unchanged between them
(`ARC-RENDER-012 native-smoke cave lighting PASS`).

## Relit look (experiment, ARC-RES-1978)

A switchable, off-by-default presentation experiment: with `ARC_RELIGHT` set (`add`, `night`, `delight`) the area item shaders add a
normal-mapped diffuse term for the map's stationary lights and the carried lights, with the normal derived per sprite pixel from its
luminance. With it off nothing in this document changes (the `relight` smoke stage compares Legacy captures byte for byte). It reads
the same light sources as the lattice above, changes no luminance a check reads and adds no input or launch argument. Findings, numbers
and the recommendation: [relighting experiment](../research/relighting-experiment.md). ARC-RES-2007 added the culling rule of the relit light list (of the carried and map lights the ones whose disk meets the
shown view, the 32 nearest the view's centre are uploaded; `AreaRelight.SetView`) and the night-city captures of Tarant and Ashbury (stage `relight` with `ARC_RELIGHT_SCENE=city`). ARC-RES-2000 added the walk-cycle flicker check, frame times at 1, 5 and 20 lights over three window sizes (a stand-in for the Steam Deck) and the comparison with Godot's own `PointLight2D` (stage `relight` with `ARC_RELIGHT_SCENE=cycle`; `AreaRelight.OnlyExtra` lights exactly the smoke's own lights during it and is false everywhere else).

## Relit look (ARC-RENDER-2060)

The best variant of the experiment is a part of the one **HD** option (ARC-UI-2174: HD Off/On is the interface art, fonts and this lighting together; ARC-RENDER-2076 folded the separate HD lighting row, the `relit look` line of ARC-RENDER-2060, into it; an old `relit look`
line of `arcanum.cfg` is ignored and left alone). It is in force exactly while the visual profile is HD (`SyncRelitLook` follows the profile every frame: HD
Off, by the H key too, puts the look out of force and the draw is Legacy byte for byte; [HD lines](terrain-viewer.md)). In force it is the night-weighted mode (`NightAdd`) with the numbers of `RelitTuning.Shipped` ([below](#relit-look-numbers-by-surface-and-light-source-arc-render-2208); up to ARC-RENDER-2208 one strength of 1.6)
(`ARC_RELIGHT_LOOK_STRENGTH`, a factor on all of them, 1 by default, is for tuning by eye): terrain, scenery, bodies and the hero take a normal derived per pixel from the sprite's
luminance and the dynamic point-light term, weighted by how dark the item's own ambient is, so daylight stays Legacy and a dark scene takes the full term. The ambient the weight reads leaves out the carried lights (ARC-RENDER-2298: the shader
uniform `relight_weight`, from the body's colour before `AddCarried` and the hero's colour without the carried view), because the relit term takes those lights from its own list: a light's carrier
then counts as dark like the ground round it, not as already lit by its own torch (the weight, and so the term, was zero on the carrier before). Where terrain is drawn as chunks, a terrain texel's neighbourhood is the composed ground, across the borders of the 512 px chunks and of the
light-channel layers of a mixed chunk (ARC-RENDER-3438): each chunk and layer texture is padded and holds the ground it does not draw at alpha 0 (ARC-RENDER-3451;
the program is told by `relight_apron`, so no sprite reads the colour under its transparent texels). The chunks and layers give, byte for byte, the relit pixels of the same ground as one
texture (the seam check of the owner self-test, zoom 1 and the first decimated level; on the player's own maps `./arcanum smoke map MAP --stages relight --hero human-male --env ARC_RELIGHT_SCENE=seams --env ARC_RELIGHT_CAPTURE=/absolute/dir`, ARC-UI-6762). Where terrain is drawn per command (a plan that admits no chunks, or textures over the cap) the
neighbourhood is still the tile frame, and an HD pack terrain chunk, which has no apron, is flat at its own edge (dormant: no world frames are packed); the channel layers of a mixed chunk share its one HD texture (ARC-RENDER-3452), so they add no edge of their own. A companion body drawn from another map's plan (the moving-body path) takes the weight of the same body without the carried lights when the view has any (ARC-RENDER-4188; before it kept no weight, so its own light counted as already lit), The hero's carried light and the map's
lights are one list with the view-culling rule above (32 nearest the view's centre). The environment's `ARC_RELIGHT` modes stay as a developer override (when set they win over the look and use
the factor `ARC_RELIGHT_STRENGTH`, 1 by default). No gameplay luminance, clock or RNG is read or changed (FR-LIGHT-009 and FR-LIGHT-011 untouched).

*HD frames.* An N-times HD frame has N times the texels over the same drawn size, so its luminance steps are 1/N as big: the relit program gets the item's scale (`relight_scale`, the item's `HdScale`)
and multiplies the Sobel gain by it, and the silhouette bevel reads its alpha N texels away, so the look matches the 1x look (the Godot-free twin check: `experiments/relight-lab` test
`An_n_times_smooth_redraw_with_the_gain_times_n_bends_the_normal_like_the_original`; the bevel's N-texel alpha taps: the twin's `BevelStride`, ARC-RENDER-2063, test
`An_n_times_copy_with_the_bevel_stride_n_bends_the_silhouette_like_the_original_and_stride_one_does_not`). By the owner decision of 2026-11-15 the HD option covers the interface (art and fonts) and this lighting only, so no HD pack of world
frames is made and the world is drawn from 1x art: the N>1 path is dormant support that only the twin tests, not a product path, and there is no capture on real HD world frames to wait for.

*Cost, Mac (1280x800, vsync off, 90 frames).* Crash Site cave with 6 lights: 3.4 ms Legacy, 4.7 ms with the look; Tarant at night with 14 lights: 5.9 ms and 8.7 ms; Ashbury with 12 lights: 5.6 ms and 7.8 ms (about 1.3 to 2.8 ms more).
The Steam Deck is not measured ([#2000](https://github.com/Simarglok/arcanum-steamwoven/issues/2000)); the line is off by default and the light list is bounded at 32, so a slow device simply leaves it off.

Checks: stage `relight` (Legacy byte-identical with the setting off, also after the look was on and off; the setting On with HD Off is byte-identical to Legacy; On with HD On equals the night-weighted mode at the look's strength;
the setting's saved value; frame times), the launcher self-test (the line's default, its saved line, shown again by the next launcher, Reset leaving it alone) and `ViewerSettingsConfigTests`.

## Relit look: light sources, cap and culling (ARC-RENDER-2207)

The relit light list has three groups, in this order: the carried lights (the hero's, every critter's saved or recalculated primary light, and the lit eye candy of ARC-MAGIC-1229, all from `AreaLocalLighting.CarriedPlacements`, with the wisps' glows
of ARC-RENDER-2064 appended), then the map's lights (`AreaLocalLighting.PosedPlacements`: sector stationary lights and the main map's object lights in the form of the shown hour, ARC-RENDER-030, each at its animation pose, ARC-RENDER-031), then
a smoke's synthetic extras. A light flagged OFF or DARK adds no relit term. Before ARC-RENDER-2207 the map's lights stood at their loaded pose, so an animated light (a flickering or swaying one) lit the relit look from a fixed rectangle while the
Legacy lattice moved it; the relit list now reads the posed rectangle (the frame's size and hot spot with the pose's offsets), pushed whenever the animation key changes (not while the lighting is toggled off or a rest holds the light). The radius cap and the culling stay as ARC-RES-2007 set them: of the lights whose disk
meets the shown view the 32 nearest the view's centre are uploaded (`AreaRelight.SetView`); on the largest installed map (5,083 object lights in k'na tha, 109 nocturnal) only the ones reaching the view count; the cap stays a bound on the shader loop, and the two known edges of the rule (with more than 32 lights in view the hero's torch can be dropped, and lights cut in and out at the 32nd as the view pans, see the experiment's findings) are unchanged and not a new decision of this slice. Legacy is untouched (the Legacy lattice reads the same poses as before). Stage `relight` checks that the relit map lights equal the lit posed placements and, on a map with an animated light, that the list changes when the animation moves it;
test `Posed_placements_follow_the_animation_pose_for_the_relit_light_list`.

## Relit look: numbers by surface and light source (ARC-RENDER-2208)

The rule of the look: **the original light says where it is bright, where it is dark and of what colour; the relit look adds the shape of the surface**, not a second brightness. All numbers are in one immutable record,
`RelitTuning` (`Arcanum.World`, `Lighting/RelitTuning.cs`), and `RelitTuning.Shipped` is the look of the game. The variants of the comparison sheets are named values (`RelitLook`: `OriginalLike` = A, the shipped one, `Softer` = B, `Brighter` = C)
for each of three groups: the ground; walls, scenery, lying items and roofs; critters with the light sources (`RelitTuning.For`). The answers to the sheets are in [#2208](https://github.com/Simarglok/arcanum-steamwoven/issues/2208#issuecomment-8144656592). The player chooses A, B or C for each group on the launcher's tab [HD effects](terrain-viewer.md) (ARC-UI-6538, `AreaRelight.Choose`); A is the default.

**Surfaces** (`RelitSurfaceKind`, from the drawn command: ground is what belongs to no object; else the art class: walls, doors and windows 1 and 3, lying items 6, critters 2, 12 and 13, everything else scenery; roofs by their place in the draw list).
A light gives a surface `falloff² x (Light x flat + Relief x (lit - flat))`: `flat` is what a flat surface would get, `lit` what the pixel gets with its normal.

| Number | What it does |
| --- | --- |
| `Light` | brightness added to the original's: the pools the look had before |
| `Relief` | turns the shape of the surface towards and away from the light; its sum over a flat surface is about zero |
| `Bend`, `Bevel` | how strongly luminance steps and the outline of a sprite bend the normal |
| `Reach` | how many texels away the steps are read (1 or 2): 2 leaves out the finest grain, which made large floors restless. At most `AreaTerrainChunks.Apron`, now 2, so a chunk's border still has its true neighbours |
| `Cap` | the most times brighter than the original a pixel gets: what is black there stays black (before, the backs of walls in dark rooms showed specks) |
| `Floor` | the least share of the original's brightness the side turned away keeps. It darkens all channels by one factor; taken away by channel, a warm light left blue outlines |

Roofs take nothing: in the original they have the outdoor light alone (ledger RF2), and the lamps stand under them.

**Light sources** (`LightSourceKind`, `LightSourceKinds` in `Arcanum.Data`): each kind has a factor on the light's colour, applied at the upload, so it costs the shader nothing. The rule and its sources:

- An object light belongs to an object (`Owner`), and the object's description number (field 22) names the source in every language: **fire** 31011 Torch, 31008 Fire, 30018 Candlestick, 31009 Candle;
  **lamp** 31010 Lantern, 15070 Electric Light, 31007, 4026 and 4039 Light. The numbers from 30000 are in the module's `mes/gamedesc.mes`, the others in `mes/description.mes`; another module than Arcanum may name its own numbers otherwise, which changes only the factor.
- A worn light (`CarriedLightRules`) is **fire**. The game keeps only its size, so a torch and a lantern in the hand cannot be told apart. A critter's saved light is a worn one when it has one of the four colours of LT12, else the
  creature's own glow, **magic**. A lit eye candy (a spell) is **magic**.
- A light of the map's sector belongs to no object, so the data do not tell what gives it: a kind of its own, **room**. On the 80 interiors and four main-map windows that is about half of the lights; of the object lights of scenery
  17 have another description (a stove, a crystal ball) and count as room too.
- The wisps' glow (ARC-RENDER-2064) is not in the original light at all, so it has its own factor `Glow` and takes neither the surface's numbers nor the cap.

**Tuning by eye:** `ARC_RELIGHT_GROUND`, `_WALL`, `_SCENERY`, `_ITEM`, `_CRITTER`, `_ROOF` = `light,relief,bend,bevel,reach`; `ARC_RELIGHT_FIRE`, `_LAMP`, `_MAGIC`, `_ROOM`, `_GLOW`, `_CAP`, `_FLOOR` = a number (0 to 8).
Several variants in one run: the night city scene of stage `relight` with `ARC_RELIGHT_SHOTS=1` and `ARC_RELIGHT_VARIANTS="name:GROUND=0.3,5,0.3,0,2;FIRE=1.2|name2:..."` ([reproduce](../research/relighting-experiment.md#reproduce)).

Checks: stage `relight` (every surface at zero is Legacy, each group of numbers changes the picture, no black pixel is lit, none falls below the floor, less than half of the brightness 1.6 added), the ground seam check of the owner self-test
at the widest reach, `RelitTuningTests`, `ObjectLightTests`. The 32-light list, its selection and the light level the rules read are unchanged.

## Interior lighting check in Dernholm (ARC-RENDER-4585)

Owner report of 2026-12-13 (map 1, cell (79113,105609), hour 08, scheme 1): a building interior lit like the street.
**Verdict: reconstruction slip** ([#4653](https://github.com/Simarglok/arcanum-steamwoven/issues/4653), fixed by
ARC-RENDER-4653), confidence high. It is not the hourly change.

| Reading (window centred on the hero's sector, 1236,1650) | Outdoor | Indoor |
| --- | --- | --- |
| Hour 08 | (241,230,238) | (74,80,98) |
| Hour 09 | (255,255,246) | (74,80,98) |
| Hour 09, session restored | (255,255,246) | (74,80,98) |

The building's floor cells (dx -3..5, dy -7..5 from the hero's cell) are indoor class and the street cells beside them
outdoor class, at both hours. Local lights add to the class colour (the hero's cell reads (116,126,154) at 08).

The defect was the window. It moves west once the hero stands 16 cells beyond the building's sector (x=79088 at
y=105609), centred then on (1235,1650), and it stays there when the hero walks back into the building (x=79113 is only
10 cells beyond that sector's edge). Its generated sector (1234,1651) has version 0xAA0000, which stores no light
scheme word; before ARC-RENDER-4653 `AreaLightingReader` refused it, the map got no lighting and every surface was drawn
with its source pixels. By day that is close to the outdoor colour, so only interiors looked wrong. A save loaded afresh
centres the window on the hero's sector and was lit again; a same-map quick load kept the unlit window.

In the original (source reading, [ledger OLS1–OLS3](../research/original-verification-ledger.md#light-scheme-of-an-old-version-sector-arc-render-4653)):
the game's sector loader 0x4D1A30 reads the scheme word only above version 0xAA0002 (0x4D1530, named here before, is
the editor's loader), the slot reset 0x4D1400 leaves it 0, sector entry 0x4F2330 takes 0 as the map default, and nothing
in the loader turns lighting off. ARC-RENDER-4653 does the same: the old sector reads scheme 0. Indoor class is tile bit
8 or facade bit 25 being 0 (0x5038C0), and an object's colour starts from the class of the tile under it (0x4DC210,
0x4D89E0), as ours does; a door or window and a wall have rules of their own ([ledger R6385-1, R6385-3](../research/ledger/ARC-RENDER-6385.md)).

Reproduce: `DAT_ROOT=<game folder> ./arcanum run --kind dotnet -- dotnet test tests/Arcanum.World.Tests --filter
"FullyQualifiedName~InteriorLightRealData" --logger "console;verbosity=detailed"`. In the viewer: load the report's
save, walk west to x=79088, wait for the window to load, walk back to x=79113; the building stays darker than the
street (images in the local archive under `ARC-RENDER-4653`).

## Bessie Toone's mine: ambient and the space beyond the walls (ARC-RENDER-4189)

Owner reports of 2026-12-06 (package 4dbc2cd7e, map `bessietoonesmine-fixed`, runtime map 2, hours 09): the mine lit like
day and the space beyond the walls grey stone instead of black. **Verdict: reconstruction slip, already fixed by
ARC-RENDER-4653** ([#4653](https://github.com/Simarglok/arcanum-steamwoven/issues/4653), merged 2026-12-16, after that
package); this task found no further difference inside the map (outside it, see the last paragraph; the [#3180](https://github.com/Simarglok/arcanum-steamwoven/issues/3180)
row for this map predates the fix, below). Confidence: high for the rule and for the current picture (captured on
`origin/main` 2026-12-19), high for the cause of the reports (control A below reproduces the report's picture from today's
code with the ambient switched off). The owner's save itself was not replayed in a window (it needs the viewer's F8); the
view was matched to the report's screenshot by its lanterns and the mine-cart row instead.

Original rule (source reading, F1 for 0x4A7DA0, 0x4A7DD0, 0x4A7EB0, 0x4A8060, 0x4115D0, 0x4DE0B0, 0x5038C0, 0x57D6C0; 0x4F2330 for the
scheme branch only): every map has an hourly scheme and no "dark" or "no daylight" flag exists. 0x4115D0 reads the map's
`LightScheme:` key, 0x4A7DA0 keeps it as the map default when it is 1 or more, sector entry 0x4F2330 takes the sector's
scheme value 0 (sector offset 0x4648) as the map default, 0x4A7DD0 and 0x4A8060 load the scheme's 24 hour keys (empty hours are filled by linear steps),
0x4A7EB0 applies the hour and 0x57D6C0 repeats it each game hour. The colour callback 0x4DE0B0 gives a tile or facade
whose outdoor bit is 0 (0x5038C0) the indoor colour; walls, critters, portals, scenery, containers, roofs, ground items
and outdoor tiles get the outdoor colour; lights and eye candy are not tinted.

What the mine holds (installed data): `LightScheme:2`, the catalogue's "Lighting Dungeon", whose only keys (hours 0 and 23)
read outdoor (0,0,0) and indoor (74,80,98), so every hour is the same; all nine sectors carry scheme word 0 (map default).
Of its tiles 26,541 are the Solid Rock tile and 8,229 the Black tile, both outdoor class, 604 outdoor dirt and 1,490 an
indoor floor tile in one sector. So the outdoor ambient is black at every hour and nearly everything, rock, walls and
objects included, is black without a light. **Beyond the walls the original draws tile art** (the Solid Rock and Black
tiles), not the clear colour and not a void tile; the rock is pure black because its ambient is black, and grey stone shows
only where a lantern's light reaches. That is the original's own behaviour and ours matches it: `AreaAmbientPolicy`,
`LightSchemeParser` and `TryResolveScheme` use the same channels and the same fill of empty hours.

Why the reports looked wrong: the mine's map (as the main map window in ARC-RENDER-4585) held a sector of an old version
(no scheme word); before ARC-RENDER-4653 `AreaLightingReader` refused it, the whole map was drawn unlit and every tile
showed its source pixels, which is the grey rock and the day-bright floor of the screenshots. `area-map-mode.md` already
listed this map as drawn unlit for sectors without the metadata section.

Current picture, same view as the owner's report (hero at cell (95,119), hour 09, window 2560 wide, camera set so the report's
lanterns and mine-cart row fall on the same pixels, within about 30 px horizontally and 70 px vertically; `./arcanum smoke map bessietoonesmine-fixed --stages
relight` in the shots mode with a temporary camera and window-size hook that is not committed). Four frames, in the local
archive under `ARC-RENDER-4189/final/composite3.png`: BEFORE (the report), control A (ambient switched off, today's code),
control B (ambient on, stationary lights removed) and AFTER (ambient on, lights on).
- Control A reproduces BEFORE: bright floor, grey stone beyond the walls, the same speckle at the shaft supports. So the
  report's picture is the unlit picture.
- Control B shows only the indoor-class floor strip, dim and uniform (patch mean about 13 of 255, no fall-off; its colour
  ratios against control A match the indoor colour (74,80,98)); walls, rock faces, figures and objects are black, as the outdoor
  ambient (0,0,0) predicts. So the walkable floor in this view is indoor class and takes the indoor ambient.
- AFTER shows the pools of the three lanterns that fall in the frame (BEFORE shows a fourth at its left edge, just outside
  our frame) on floor, rock faces and objects, and pure black elsewhere, rock beyond the walls included. The floor in AFTER is
  the indoor ambient plus the lantern light; walls, rock and objects get light only from the lanterns.

The grain-like speckle round the shaft supports (the dust-like dots at the right of the frame) is in all four frames,
BEFORE and control A included, so it is neither lighting nor this task's picture: it is the shaft sprites' own dithered
edge (a stippled see-through fringe in the art), drawn as the art holds it. That the original shows the same fringe is
not read (no capture of the original was compared); nothing in the lighting path produces it.

Bessie Toones in the HD town-map table ([hd-world-town-map-all-towns.md](hd-world-town-map-all-towns.md), "light differs
from the original (#3180)", error 22.2): measured 2026-11-24, when this map was drawn unlit. It is not re-measured here
(`tools/hd_pack/town_render.py` needs numpy and the player's town-map tiles); the row should be read as measured on the
unlit picture and re-measured on a current build before it counts against the light scheme.

NOT READ: the light-add function 0x4DE900, the tile draw routine and what is drawn outside the map's 192x192 limits;
whether a 0,0,0 ambient buffer gives exactly black pixels follows from the multiply but its combine step is unread. Open
possible difference: our viewer fills an area with nothing to draw with void grey (76,76,76) ([hd-world-town-map.md](hd-world-town-map.md)); what
the original draws outside the map's own cells is unread, so "ours matches" holds inside the map only.

## Open reads (F0)

Not read in the executable yet (from the lights-on-all-maps research, ARC-RES-069, now ledger LT1-LT15): the lighter and darker buffers and their arithmetic (0x4DE900, which stay as the [time and lighting contract](../world/time-lighting-contract.md) reads them); what `OF_DONTLIGHT` (object flag 0x100000, carried by 3,152 sector objects) does in the object renderer; the shadow builder (0x4D9B20) and `art\light\shadowmap.bmp` (0x4DE5D0), read by the slice that draws shadows; whether a light listed twice (A2) is drawn twice; the light ART loading time.

## NPCs the AI walked are lit where they stand (ARC-RENDER-4188)

Owner reports of 2026-12-06 (package 4dbc2cd7e, main map, hour 09): an NPC near the hero looked shaded in open daylight. **The report does not
reproduce on current main**: both saves, reloaded in a window at the report's view (hero centred, daylight), show the NPCs in the same daylight
tone as the ground (the captures stay in the local archive under `ARC-RENDER-4188`; their zoom differs from the report's). The likely cause of the
reports is the unlit-sector bug fixed by ARC-RENDER-4653 (as for ARC-RENDER-4189), after that package.

A different defect was found by code reading and is fixed here: the map's cached body colours (`AreaLocalLightView.Bodies`) are sampled at each body's
T0 cell, and only companions and ground bodies were re-sampled when moved. An NPC the AI walked kept the colour of its T0 cell (a house floor or a
shaded cell stayed dark in the open). `TerrainViewerApp.WalkedNpcLight` re-samples a walked NPC at its present cell with the same body rule
(`AreaLocalLighting.Body`, tile-class ambient plus the lights at the anchor); it runs when the view is rebuilt, one sample per walked NPC (about
0.03 ms per rebuild, the same on base and branch, a smoke window run). With carried lights in the view the relit look's weight is the same body
without them (`AreaItemLight`, ARC-RENDER-2298), as for the cached bodies.

Original rule (source reading, F1, no code recorded): the object-colour function 0x4DC210 reads the object's location (field 2) and offsets (fields
3 and 4) when it is called, takes the tile class under that cell (0x5038C0) plus the lights at the anchor (0x4D89E0); its caller 0x442520 is in the
object-draw path. So the original lights an object at its present cell at draw time, and this fix goes the same way. NOT VERIFIED: that 0x442520 runs
every frame. ARC-RENDER-4992 exe reading (F1, decompiled C): for every object type but wall and portal 0x4DC210 reads field 2 and the current fields 3 and 4 (generic getter 0x406CA0; the walk's location writer 0x43E770 rewrites them) and 0x4D89E0 anchors at tile screen point + (40, 20) + those offsets; when it samples is ledger WO13 and WO14 (ARC-RENDER-5680, below). ARC-RENDER-4992: the moved body's command carries the offset its walk has left inside the present cell (`AreaDrawCommand.StepOffsetX/Y`, the original's current
fields 3 and 4, `AreaCritterLights.StepOffset`), and `AreaLocalLighting.Body` / `AddCarried` anchor at the visual's offsets plus it, so a sample taken mid-step
follows the shift (companions and AI-walked NPCs; a body at its T0 place carries 0). ARC-RENDER-5143: an AI-walked NPC's present cell is the one under its
anchor (`AreaAiMover.CellAt`; the walk update re-bases the object there through 0x4B9420, ledger HL1), so its tile class, draw order and offsets change at the
half-step, while the goal machine holds the destination cell from the start of the step. ARC-RENDER-5144: an AI-walked NPC
keeps its map data's own offset only while its first walk goes straight; the first turn, the walk's end and (ARC-RENDER-5384) the end of any action that shows an animation drop it (`AreaAiMover.Rest`, ledger WO1 to WO9), so it is drawn and lit at its tile's centre. A knockback interrupted half way leaves the offset of its last sample until the same things drop it (ARC-RENDER-5551, WO9), the hero's too (ARC-RENDER-5593), also over a save (ARC-WORLD-5697). The sample is still taken only when the view is rebuilt.

**How often a walking body is lit** (ARC-RENDER-5680, ledger WO13 and WO14; both rule modes, no switch). By default the original keeps a critter's colour while a walk only writes pixel offsets, so it is lit once a tile, at the edge it
came in by, and keeps that light through the centre, a stop and up to the next border: steps of light beside a standing lamp, not a smooth change. `AreaHeldLight` keeps, for each moved body and for the hero, the offsets its colour was last
sampled at; the canvas (`TerrainCanvas.HeldLight`) lights the body there. New offsets are taken on a change of tile, when a light whose tiles hold the body's (the tile range of its rectangle widened by 40 and 20 pixels, `StationaryLightField.HoldsTile`) moves, takes its next frame, comes, goes or
is switched (`StationaryLightField.NearKey`: a torch carrier and an animated lamp light bodies anew inside the tile), and when the ambient changes. The hero, companions, NPCs and created critters go one way. The relit HD look draws this same
colour (and weighs its night by it without the carried lights) and adds its own per-pixel light on top, which still follows the body smoothly and is not changed. A map's start and a load forget all. Differences: the original's moved light takes effect one frame later (its
map ping runs before the walk), ours in the same frame; it takes the tiles of the union of a light's old and new rectangle, ours those of either; a critter that starts or stops
sneaking inside a tile is lit anew there in the original, ours at the next tile (the draw command does not tell the gait, and the light differs by less than a tile's step); ours samples at the first rebuilt view after the border, so the
offsets are those of our frame, not of the original's animation step. `AreaLocalLighting.LightLevel` (the light a check reads, LL1) stays at the tile's centre. The object shadows, kept the same way in the original, are not drawn yet.
Check: `AreaLocalLightingTests` (the edge, a changed light, an animated lamp) and the last part of stage `walked-offset`, which stands an NPC at six moments of a walk beside a lamp.

Check: stage `walked-offset` (ARC-RENDER-5144; on `crematorium-lev 1`, which has three such NPCs; its second part, ARC-RENDER-5382, compares the blood on a stepping NPC with the body's anchor and order in every frame; its third, ARC-RENDER-5383, hears an NPC's footsteps on both sides of a border of two ground kinds; its fourth, ARC-RENDER-5421, compares the blood on the walking hero with the placement the canvas draws it at; its fifth, ARC-RENDER-5551, stuns an NPC in the middle of a knockback's slide and requires its body at the slide's last sample and, once centred, on the tile's centre), and stage `critter-light`, part walked-npc-tint (main map by day and the Tulla interior; needs `--hero`): an NPC whose T0 cell is darker than a cell
near it is stood on that cell; the colour the canvas draws must equal the body rule there, be lighter than the cached T0 colour, and carry the
carried-light-free weight. On main it fails, on this branch it passes. `ARC_WALKED_TINT_CAPTURE` keeps the two frames, `ARC_WALKED_TINT_TIMING=1` the
timing.
