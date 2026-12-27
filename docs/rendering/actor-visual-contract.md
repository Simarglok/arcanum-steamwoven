# Proposed actor visual contract

## Status

This is a **bounded typed contract**, not a general actor API. The bounded research
chain identifies one direct, single-layer monster's source selector, both
actions, resource ordinals, group/flip bindings, palettes, frames, geometry,
and raw ART FPS. The exact pinned-source actor route now has a documented,
state-dependent placement relation in
[actor placement evidence](../research/actor-placement-evidence.md), while this
contract remains `NOT READY` because original-runtime placement has not been
observed.
The historical standalone terrain-viewer actor preview consumes this exact profile through a
separate caller-selected, fixed-authenticated actor archive. Every unknown is
typed unsupported, never filled by a default; this does not change runtime
readiness or authorize a generalized `Arcanum.Data` actor interface.

## Types

ARC-RENDER-006's WORLD consumer uses the distinct closed HumanFixed profile
below and the same checked normal placement. Its screen-octant
facing numbers remain **project diagnostic policies**,
not source compass/scheduler/speed or original movement/collision claims.
See [WORLD policy](terrain-viewer.md#integrated-world-diagnostic-policy).
The historical original-runtime `NOT READY` conclusion above is unchanged.

```text
ActorSelector
  safeSourceId, moduleFingerprint(length, sha256), moduleDatOrdinal,
  objectType, prototypeAid?

EffectiveActorVisualId
  packedSelector:uint32,
  source: Direct | PrototypeDefault,
  composition: SingleLayer | CompositeUnsupported | Unknown

ActorVisualContract
  selector: ActorSelector,
  effectiveVisualId: EffectiveActorVisualId,
  idle: ActorActionVisual, walk: ActorActionVisual,
  evidence: EvidenceReference[], readiness: Ready | Unsupported | NotReady

ActorActionVisual
  action: Idle | Walk,
  sourceActionCode:uint32,
  resourceFingerprint(length, sha256), resourceDatOrdinal,
  packedSelector:uint32, cadence: ActorCadence,
  facings: FacingBinding[]

FacingSelector
  opaqueSourceValue:uint32

FacingBinding
  selector: FacingSelector, physicalGroup:int, flipX:bool,
  requestedPalette:int, effectivePalette:int,
  frames: ActorFrameVisual[]

ActorFrameVisual
  sequenceIndex:int, physicalFrameIndex:int,
  width:int, height:int, hotX:int, hotY:int, offsetX:int, offsetY:int,
  sourceActionMarker:int?, evidence: EvidenceReference

SourceDerivedActorPlacement
  isometricMapCellX:int64, isometricMapCellY:int64,
  cameraOriginX:int64, cameraOriginY:int64,
  instanceOffsetX:int, instanceOffsetY:int,
  renderFlags:uint32, placementPath: ArtFrameHotspot | CachedRenderUnsupported | Unknown,
  effectiveHotX:int, effectiveHotY:int,
  scalePercent:int, shrunk:bool,
  topLeftX:int, topLeftY:int, classification: PinnedCeDerived

ActorCadence
  rawArtFramesPerSecond:int,
  sourceScheduledInterval:int?,
  authority: ArtMetadata | SourceScheduler | CallerOverride | Unknown

EvidenceReference
  claimId, immutableSource, location, classification,
  confidence, limitation
```

`source` distinguishes a field-0 direct value from an exactly-one valid
prototype default. `composition` must remain `CompositeUnsupported` or
`Unknown` unless evidence proves the selected actor is single-layer. The
current selected source chain is `Direct` and `SingleLayer`; that does not
generalize to other actor records. The contract contains exactly Idle and Walk.
`FacingSelector` is deliberately opaque: the current eight numeric values are
a bounded admitted set with an explicit group/flip table, not an invented
compass convention.

## Render boundary

For the admitted isometric source route, the caller supplies map cell,
camera/view origin, direct instance offsets, action/facing/frame, and render
state. The source hotspot relation is admitted only when
`ORF_08000000` is clear: `topLeft = locationXy(mapCell) + instanceOffset +
(40,20) - effectiveHotspot`, after the original's mirror, single-precision
scale rounded to the nearest whole number (halves to the even one), and (when
shrunk) shift right by one ([R6290-1](../research/ledger/ARC-RENDER-6290.md)); see the [placement evidence](../research/actor-placement-evidence.md)
for domains and operation order. With `ORF_08000000` set, the source instead
uses cached `RENDER_X/Y/WIDTH/HEIGHT` and returns before current-ART frame
lookup/hotspot placement. The selected metadata evidence does not establish
that flag, so `CachedRenderUnsupported` and `Unknown` are fail-closed states;
they must not be represented by a hotspot default. ART frame offsets remain
metadata and are not added by the normal object rectangle. `flipX` preserves
the selected physical mapping and changes the effective hotspot before the
rectangle is formed. `locationXy` is the original's location-to-screen rule (0x4B8680).

This is a source-derived documentation shape, not a runtime API or a readiness
claim. A future consumer must use checked widened arithmetic and make every
missing/unsupported input typed unsupported; it must not treat absent instance
offsets, camera state, scale, or frame data as zero/default.

Raw ART FPS is retained as metadata. The source move path can select Walk but
also derives the runtime pause from scheduler/stat inputs, so cadence authority
is `SourceScheduler`, not an FPS-derived walking speed. FPS does not define
position updates, collision, grid position, navigation, or locomotion. A caller
override is explicit; no frame rate inference is allowed.

## Closed HumanFixed WORLD profile (ARC-RENDER-006)

WORLD selects one complete fixed human layer, not a reusable character engine.
The mapping-only source is type2/body0 female fixed underwear/armor0, shield0,
weapon0, layer0/order0, requested=effective palette0. It has no proven human
NPC/module association and exposes no race, appearance, equipment or compositing
selection. The historical standalone monster preview profile was retired (ARC-DEV-3634).

| Dimension | Bounded evidence / production contract | Not established |
|---|---|---|
| Source | Authenticated existing actor archive; Idle selector `0x20000000` ordinal2667, Walk `0x20000040` ordinal2668 | NPC identity, original player appearance |
| ART metadata | Idle 8 physical groups × 1 frame, raw6 FPS, marker0; Walk 8 × 10, raw17 FPS, marker9; full 88-row numeric metadata commitment | Art markers as logical actions; original scheduler |
| Logical actions / cadence | Idle0/Walk1; positive raw6/17 rates drive diagnostic clock; action reset, same-action facing retains phase | Original animation/motion-speed parity; fallback cadence |
| Facing | Project octants clockwise up..up-left 0..7; source facings opaque 0..7; both action group tables `[0,7,6,5,4,5,6,7]`, flips `[false,true,true,true,false,false,false,false]`; the AREA Run and Vault resources (ARC-WORLD-020/021) reuse this table without independent verification | Original compass meanings |
| Geometry | Per-frame signed hotspots/unequal dimensions; mirrored hotX=`width-hotX-1`; no ART offset added in normal uncached scale100 placement | Normalized-size sprites, HD replacement assets |
| Anchor | Single world foot anchor Project(position)+(0,20) (WORLD; the AREA chart uses +(40,20), the diamond centre, since ARC-RENDER-011); baseline Idle rect(-9,-55,28,77), Walk(-14,-53,27,75) | Sprite bounds as collision or gameplay footprint |
| Coverage | Exactly 55 reachable keys (Idle5/Walk50), 457676 packed RGBA bytes (36384/421292); physical 88 rows are not 88 cache entries. The AREA game view alone loads `HumanFixedArea` (ARC-WORLD-020/021): plus Run selector `0x20000180` ordinal2671, 8 × 10, raw20 FPS, and Vault `0x20000340` ordinal2677, 8 × 9, raw8 FPS: 150 keys, 1259440 bytes ([gait runtime](../world/gait-runtime.md)); since ARC-COMBAT-005 also the bare-handed Attack `0x20000501` ordinal2683, 8 × 9, raw15 FPS, action frame 6, commitment `a311084c…`: 195 keys, 1705144 bytes, actor key cap 195 ([hero attack runtime](../world/hero-attack-runtime.md)) | OS/native allocation from algebraic byte sums |
| Presentation | Original raster size, nearest filtering; source/export actual main-viewport comparisons must independently cover all admitted directions/frames and reject hidden/wrong-facing controls | Headless or texture-only comparisons as GUI passes |

The profile is closed and immutable in Core. Source admission authenticates
original archive identity plus all physical numeric metadata before retaining
the reachable catalogue. Checked unique-key accounting precedes RGBA retention;
the key ceiling is the loaded profile's own count.
WORLD's aggregate remains256 MiB, at most4096 terrain keys and five statics;
its selected union ceiling is4156.
An ordinary app holds uploaded textures and immutable metadata, not decoded
RGBA arrays. Cancellation, stale generations, upload rollback, reload and exit
must preserve single ownership; byte sums alone do not prove that lifecycle.

The independent research packet separates source-semantic evidence, physical
rows, reachable-key enumeration, independent wire decode, local attributed
reference-image observation and unknowns. Source-semantic evidence is a source
reading (F0) unless the verification ledger lists it. ArcNET is not
the independent oracle. Original assets/pixels and local paths stay ignored/local
and must not enter commits, PRs or public attachments.

For later HD work preserve this same world anchor and separately defined world
footprint. Do not move the world position to compensate for a replacement
image's dimensions. This task adds documentation only, no HD assets or system.

## Hero body (ARC-UI-039)

The AREA hero is no longer always the fixed human woman. `HeroBody.For(race, gender, armor = 0, palette = 0)`
(`src/Arcanum.Presentation/HeroBodyArt.cs`) gives the body and gender bits of the PC's art id from the race table (ledger
[HB1](../research/ledger/character.md#hero-body-arc-ui-039)): `EFM` elf man, `GHM` halfling and gnome men, `DFM` dwarf man,
`HGM` half-ogre man, `HMM` human, half-elf and half-orc men, `HMF` every woman (an elf woman takes the human body, rule N1).
The `armor` part (art id bits 20..23, 0 underwear) names the armour code of the file and `palette` (bits 4..5) the ART palette
decoded; the viewer sets both from the hero's worn body armour (`HeroBody.Wearing`, its use art's subtype and palette, ledger BA1–BA6;
[body armour art](../world/equipment-runtime.md#body-armour-art-arc-world-112)), 0 and the base art's palette (0 for a creatable PC) without one.

`HeroBodyArt.Load` reads the body's five ARTs (stand, walk, run, vault, unarmed attack: the `HumanFixedArea` selectors with the
body, armour and palette bits) by name from the actor archive (resource 1), checks 8 groups and the palette, takes frames, rate and action frame from
each header and the walk and run strides from the frame offsets of groups 1 and 2 (L7), and decodes the frames the facing table
reaches (195 keys for every creatable body; caps `MaxKeys` 896, which a monster body shares since ARC-COMBAT-5562, and 16 MiB RGBA, 32 MiB for a monster body). The profile has id `HeroBody` and no metadata
commitment: the archive identity is authenticated by the map load. The opt-in test reads the human woman by name and gets the
pinned `HumanFixedArea` back (ordinals, selectors, frames, rates, strides and its 1,705,144 RGBA bytes).

ARC-MAGIC-052: a hero with a monster body from the Trait component (Polymorph, the body spells) is read by `HeroBodyArt.LoadMonster` (`HeroBody.Monster`: class 12, species, palette, weapon part) into the same five-action profile and facing table from the monster ARTs of the species (stand 0, walk 1, run 6, attack 20, fall 7 and get-up 8 when it has them, since ARC-MAGIC-1219 the low attack 21 for the fire elemental, the only species that has one; the throw 14 is not loaded: nothing in a monster body can play it, owner D2). The weapon part of the art id is 0 out of combat mode and 1 in it (the original's PR1/PR2; the body swaps on a combat-mode change; the attack animations always carry 1, as the human body's do). The file is the original's missing-art repair's choice (PR4): the stand with weapon part 0 missing is the stand with part 1, the walk with part 1 missing is the walk with part 0 (the lizard man and the phantom knight keep their own `bb` walk), a missing run is the walk; the air elemental (species 28) therefore reads. A palette the ART does not hold is read as palette 0 (PR5: the original draws palette 0's table then; the elementals' ARTs hold palette 0 only and the body spells ask for palette 1) while the art id keeps the requested palette. An action it still has no ART for (the vault, the attack of a species with none) plays the nearest ART it has under the action's own selector with the weapon part 15, and a species without a stand ART (or with other than eight rotations, or with no palette at all) is refused and the hero keeps its own body; a refused body is tried again at the next Trait apply. The read's limits are ARTs of 4 MiB (`AreaArtArchives.MaxArtBytes`, as for the NPC bodies), 896 frames and 32 MiB RGBA (the fire elemental, the largest a spell makes, takes 31.5 MB, the air elemental with its stunned ART 695 frames and 30.2 MB; ARC-COMBAT-5562). Every installed species except the spider queen (30, no installed spell makes it; its 49.8 MB are over the RGBA limit) reads in both modes. The smoke stage `trait-body` observes Polymorph (sheep) and the four body spells (air, earth, fire, water): weapon part, the attack frame against the stand pose, palette, the END in the data's order and with the Trait restore first.

The map load still publishes `HumanFixedArea`. Each frame the viewer compares the session hero's body with the drawn one; on a
change (new game, loaded save, a map publication that brought the fixed human back) it loads the body once a run, uploads its
textures and swaps the actor's profile, its plan and its gait timing (`DiagnosticGridActor.UseProfile`); a map publication swaps
before its first frame. Companions and NPC movers step with their own bodies ([gait](../world/gait-runtime.md#the-bodys-own-stride-arc-world-5468)). Without a hero, or for a race outside the creation table,
the fixed human is drawn. A body that does not read or swap is drawn as the fixed human with the human timing, logs
`ARC-UI-039 hero body=… FAILED reason` and is not retried that run. The HUD's gait line names the drawn body. The first sighting of a
body reads the archive on the frame (about 0.05 s per body on the owner's Mac); the archive is the same file the map load
authenticated, read again after that check.

Not implemented: the worn armour, shield and weapon art (ARC-WORLD-112 and later), NPC walk animations. The PC's Speed sets the
pace of its walk ([pace by Speed](../world/gait-runtime.md#pace-by-speed-arc-world-5458)).

## Support matrix

| Condition | Result |
| --- | --- |
| Direct or exactly-one matching prototype default, single layer, both actions, admitted facings/groups/palettes/frames, unique resource, checked caller inputs including known `ORF_08000000` clear state, pinned-source rule **and** independent original-runtime observation | `Ready` |
| Missing/duplicate/mismatched prototype; invalid mask/envelope; unknown composition | `Unsupported` |
| Cached-render state (`ORF_08000000` set), or unknown render flags | `Unsupported` |
| Resource/action/facing mapping, palette, ART metadata, caller input, or cadence authority unknown | `Unsupported` |
| Only the pinned-source placement relation is available; original-runtime observation/parity is absent | `NotReady` |
| Bounded census ends without a complete non-humanoid candidate | `NotReady` with aggregate reasons |

## Implemented / not implemented / remaining work

Implemented: the fixed-profile terrain-viewer diagnostic consumed this bounded
shape with an explicit caller anchor/state, all admitted frames, and raw-FPS
preview controls. That manual preview was deleted by
[ARC-DEV-3405](https://github.com/Simarglok/arcanum-steamwoven/issues/3405); the
shape remains in synthetic regression tests
([#3577](https://github.com/Simarglok/arcanum-steamwoven/issues/3577)). It was a
diagnostic presentation subset, not a runtime API or placement-parity result.

Not implemented: these types in `Arcanum.Data`; a general actor parser;
composite equipment; source scheduler; movement; collision; pathfinding;
archive precedence; or gameplay.

Owner authorization now permits a separately bounded fixed-profile diagnostic
consumer that labels all anchor/render state as caller policy and preserves
`NOT READY` original-runtime parity. It is not a general actor API or a
replacement for the independent original-runtime placement observation.

Remaining work: obtain the minimal independent original-runtime placement
observation listed in the [placement evidence](../research/actor-placement-evidence.md)
before any compatibility/readiness claim or expanded consumer.
