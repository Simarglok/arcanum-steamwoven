# Crash Site terrain identifier resolution (ARC-RES-004)

## Scope and verdict

This is a bounded, read-only terrain-resource investigation for the frozen
Crash Site sector. It adds no loader, renderer, full map traversal, object
parser, precedence policy, extracted asset, or original-game payload to the
repository.

**Verdict:** the selected sector's tile/facade table decodes into its two
packed identifier classes and, after applying the callback's tile
name normalization, resolves all 4,096 cells to one candidate in the explicit
`arcanum2.dat` source. Every selected frame was boundedly inspected before the
representative decodes. The earlier source reading (F0) also establishes a bounded,
renderer-independent diagnostic footprint/crop/flip specification for the
tile and editor-facade draw calls below. This does not establish source
precedence, lighting/palette parity, a general runtime facade layer, or static
scenery readiness.

All statements about the original's functions below are an earlier source reading (provenance in git history), cited by the executable address of its function; level F0 (not checked in the executable) unless a ledger row is cited. They are
not independent format confirmation. Retail byte measurements are labelled as
such.

## Frozen input and byte boundary

The input remains the R3 module described in
[crash-site-framing.md](crash-site-framing.md):

| Field | Value |
| --- | --- |
| map / start | `Arcanum1-024-fixed`, `(92958, 82592)` |
| sector / packed identifier | `(1452, 1290)` / `86570436012` |
| local origin / extent | `(92928, 82560)` / `64 x 64` |
| selected DAT entry | ordinal `463`, compressed, decoded length `47291` |
| module fingerprint | `355938305` bytes; SHA-256 `8bddf7ae4b8f0606efd64f9137f904cfa4787d80ef85fa04d06a3def9dadc76f` |
| explicit resource fingerprint | `147991122` bytes; SHA-256 `4078653c740b2b62473a6d6b60efe4c822390fc1b0958194ac0bffa1d493e24d` (`arcanum2.dat`) |

The independent project probe's bounded prefix establishes zero lights and a
4,096-word table at offsets `4..16387`; the table order is now also tied to
`tile_id_from_loc` (0x4D7090) and the tile-number packing:
`ordinal = localX | (localY << 6)`. Thus ordinal is x-major within each
successive local-Y row, with `localX = ordinal & 63` and
`localY = (ordinal >> 6) & 63`. The sector tile list loader (0x4F7C30) reads the
serialized values into this 4,096-element array; `tile_art_id_at` indexes it
with that ordinal (`tile_art_id_at`, 0x4D70B0). This does not establish semantics for any later sector
suffix bytes.

The real R3 table contains 3,033 high-nibble-0 words and 1,063
high-nibble-11 words, 1,041 distinct words overall. Under the functions cited,
those classes dispatch to tile and facade handling, respectively. There were
no other high-nibble classes in this table. These are retail aggregate
measurements; no raw identifier list is retained.

## Executable function map: identifier, lookup, resource, frame

### Dispatch and packed fields

An earlier source reading of the ART library's identifier functions (F0) is the
behavioral source for these field interpretations.

* `tig_art_type` reads bits `28..31`. The selected classes
  are `TIG_ART_TYPE_TILE` (0) and `TIG_ART_TYPE_FACADE` (11).
* For a tile, `tig_art_tile_id_create` defines: `num1`
  bits `22..27`, `num2` bits `16..21`, edge/variation-1 bits `12..15`,
  variation-2 bits `9..11`, indoor/outdoor type bit `8`, flip flags `7` and
  `6`, palette bits `4..5`, and the low flags. The accessors
  `sub_503700` and `sub_5037B0` apply the two fixed edge tables and low-flag
  adjustment, but the callback does not consume an
  unnormalized sector word directly.
* For a facade, `tig_art_facade_id_create` and its accessors
  define its number as bits `17..24` plus 256 when bit 27
  is set, tile number bits `11..16`, type bit 25, flip bit 26, frame bits
  `1..10`, and walkability bit 0.

The probe implements only these two branches. Invalid or a third class is a
fail-closed error; no default resource or placeholder is selected.

### MES initialization and pathname lookup

The real chain is callback based, not a filename guess:

1. `main` (0x401000) installs `name_resolve_path` (0x41DAE0) as the ART
   library's file-path resolver; the ART library's initialization stores that
   callback.
2. The ART library's path builder delegates every non-misc ART ID to that
   callback, and its existence check uses that resolved path.
3. `name_init` (0x41CA40) loads the name-table subsystem. Its actual
   initialization sequence invokes `a_name_tile_init` (0x4EAC80) then
   `a_name_facade_init` (0x4EC370). The tile initializer requires exact
   MES keys `0`, `100`, `200`, `300`, and `400`: range counting starts only
   when each category's exact start exists, loading resets only at the first
   four starts, and edge loading searches exact key `400`
   (0x4EAC80, the tile name counting and loading functions from 0x4EB270, the
   edge loader 0x4EB5E0; `mes_entries_count_in_range` 0x4D4550). The facade
   initializer requires 1 through 511 entries and exact key `0`, sorts the
   loaded MES entries, and appends their values sequentially to
   `facade_names[index++]` (0x4EC370 and its loader).
4. `name_resolve_path` normalizes first and dispatches tile and facade IDs to
   `a_name_tile_aid_to_fname` and `a_name_facade_aid_to_fname`
   (0x4EAE90, 0x4EC3F0). Tile lookup chooses the MES category from
   outdoor/type and flip bits, then `build_tile_file_name` (0x4EAF70) applies the
   actual edge/variation and ordering rules. Crucially, `name_normalize_aid`
   (0x41D510) clears a tile's palette and all four low flag bits before that
   dispatch, through the ART library's palette and flag setters. The
   probe keeps the raw identifier for frame/palette evidence but uses
   `rawId & ~0x3f` only for the callback pathname calculation. Facade lookup uses
   its decoded number as a zero-based ordinal into the sorted,
   sequentially-populated `facade_names` array, then constructs its ART
   pathname (0x4EC3F0). It is not a MES-key lookup.

The companion probe parses only brace-keyed MES entries needed by these two
lookups and fails closed on malformed syntax or duplicate keys. It requires the
five exact tile initialization keys `0`, `100`, `200`, `300`, and `400` before
forming the four tile categories; later keys within a category may remain
gapped. Facade initialization rejects counts outside 1–511 and a table without
exact key `0` before it forms the sorted ordinal table. For facades it
deliberately discards the numerical keys only after sorting, retaining values
in ordinal order, matching the cited initialization path. It preserves the
source token before `/` exactly rather than applying an unsourced trim. Its
positive ordinal regression uses gapped keys (`0`, `25`, `100`, `333`) and
proves packed ordinal `3` selects the fourth sorted value rather than looking
for key `3`; this valid gapped lookup does not relax the initialization key-0
requirement. Synthetic DAT fixtures drive malformed, missing and duplicate lookup, a
non-zero facade start, each shifted/missing tile anchor, unsupported class,
invalid selector, normalized duplicate candidate, normalized case/separator
pathname, separated corrected versus historical candidate inventories, and
every resolver branch through the production archive lookup path. The macOS
probe explicitly models a **non-Windows** DAT-database comparison: lowercase
ASCII plus `\\`→`/` conversion, with exactly one normalized candidate required
in the selected source. In the earlier reading of the database name comparison,
the slash conversion was a non-Windows conditional branch and a no-op on Windows
before lowercasing (F0). This experiment makes no Windows-path or
cross-profile duplicate claim. The bounded local run reports representative
chains below, but no MES text or decoded pixels.

### Selected frame and metadata

For these types the ART library has no rotation branch:
`tig_art_id_rotation_get` returns zero for both tile and facade.
`tig_art_id_frame_get` selects frame zero for tiles and the
facade's 10-bit frame field for facades.
`tig_art_id_palette_get` takes bits `4..5` only for a
tile and returns palette `0` for a facade; facade bits `4..5` instead belong to
its frame field. The synthetic regression gives a facade a frame whose bits
`4..5` are nonzero and requires its selected palette to remain zero. For each
bounded representative the probe uses that `(group=0, selected frame,
type-specific selected palette)` selection with the existing
`ArtDecoder.Inspect` and `ArtDecoder.Decode`; it rejects an out-of-range frame
or entry above 1 MiB before decode.

The project ART decoder's supported one-frame byte contract is documented in
[art.md](../formats/art.md). This confirms a selected physical frame and its
bounded metadata for representatives, but not timing, palette effects,
resource precedence, or visual parity.

## Read-only local result

The following command was run against the frozen module and one explicitly
chosen local resource archive. Paths are supplied by the operator and are not
recorded here.
`Arcanum.TerrainProbe` left `tools/` with ARC-DEV-6166; it is in git at commit `e68cd81c8`:
run its commands in a checkout of that commit ([removed probes](method.md#removed-probes)).

```text
export DOTNET_ROOT="$(python3 -B tools/local_dev/sdk.py)"
export PATH="$DOTNET_ROOT:$PATH"
dotnet restore tools/research/Arcanum.TerrainProbe/Arcanum.TerrainProbe.csproj --locked-mode
dotnet build tools/research/Arcanum.TerrainProbe/Arcanum.TerrainProbe.csproj --no-restore
dotnet run --project tools/research/Arcanum.TerrainProbe/Arcanum.TerrainProbe.csproj --no-build -- --self-test
dotnet run --project tools/research/Arcanum.TerrainProbe/Arcanum.TerrainProbe.csproj --no-build -- --module <frozen-module.dat> --resource <explicit-resource.dat> [--inventory <read-only-installed-archive> ...] [--loose-root <read-only-art-root> ...]
```

The executed real-data run used the explicit base archive `arcanum2.dat` and
reported:

```text
input module_bytes=355938305 module_sha256=8bddf7ae4b8f0606efd64f9137f904cfa4787d80ef85fa04d06a3def9dadc76f resource_bytes=147991122 resource_sha256=4078653c740b2b62473a6d6b60efe4c822390fc1b0958194ac0bffa1d493e24d
database_path_profile=non-windows-macos ascii_lowercase=true backslash_to_slash=true
lookup tables tile_categories=31,6,2,13 facade_entries=373
module sector_ordinal=463 decoded_bytes=47291 tiles=4096
resolution tile_cells=3033 facade_cells=1063 unique_tile_ids=284 unique_facade_ids=757 source_candidates=1 tile_unresolved_cells=0 facade_unresolved_cells=0
coverage zero_matches=0 ambiguous_candidates=0 bad_selectors=0 unsupported_behavior=0 selected_frame_validated=4096
normalization branch=tile-outdoor-forward changed_cells=457 changed_ids=86 raw_zero_cells=457 raw_zero_ids=86 recovered_cells=457 recovered_ids=86
normalization branch=tile-single-material changed_cells=0 changed_ids=0 raw_zero_cells=0 raw_zero_ids=0 recovered_cells=0 recovered_ids=0
branch kind=tile name=tile-outdoor-forward cells=1269 ids=253 resolved_cells=1269 unresolved_cells=0 representative=true
branch kind=tile name=tile-single-material cells=1764 ids=31 resolved_cells=1764 unresolved_cells=0 representative=true
branch kind=facade name=facade-ordinal cells=1063 ids=757 resolved_cells=1063 unresolved_cells=0 representative=true
inventory set=corrected candidate_paths=220 sources=8 sources_with_candidates=1 candidate_entries=220 precedence=not_inferred
inventory set=historical_pre_normalization candidate_paths=86 sources=8 sources_with_candidates=0 candidate_entries=0 precedence=not_inferred
loose_inventory set=corrected candidate_paths=220 roots=3 roots_with_candidates=0 candidate_entries=0 precedence=not_inferred
loose_inventory set=historical_pre_normalization candidate_paths=86 roots=3 roots_with_candidates=0 candidate_entries=0 precedence=not_inferred
placement relative(0,0)=0,0 relative(1,0)=-40,20 relative(0,1)=40,20 start(30,32)=80,1240
integrity module_before_after_match=true resource_before_after_match=true
```

The original pre-normalization probe result—2,576 resolved tile cells and 457
unresolved cells—is retained as historical evidence. The bounded comparison
shows its cause: all 457 cells (86 distinct raw IDs), and no other branch,
changed pathname when the callback's tile palette/flag normalization was
applied; their former paths each had zero candidate while their normalized
paths resolve uniquely. The corrected run has zero missing/ambiguous/bad
selector/unsupported results and validates all 4,096 selected ART frames.
Both selected input fingerprints were recomputed before and after and matched;
the tool writes neither source input nor decoded payloads.

### Reproducible representative chains

The following is the complete bounded representative output from that run, not
a corpus dump. `local` is `(x,y)` within the fixed 64×64 sector and `entry` is
the unique raw-ASCII pathname winner's DAT ordinal in `arcanum2.dat`. The
`anchor` is the projected cell anchor including the source-confirmed `+1` X
tile/facade rectangle adjustment; it is a boundary, not a claim that these ART
metadata fields have been reduced to a C# destination rectangle.

| kind / branch | local / ordinal / raw identifier | packed interpretation and lookup | unique ART winner and physical selection | metadata / confirmed anchor |
| --- | --- | --- | --- | --- |
| tile / `tile-outdoor-forward` | `(8,6)` / `392` / `0x000111C0` | `num1=0,num2=1,edge=1,variation=0,outdoor=1,flip1=1,flip2=1,palette=0,low=0`; forward outdoor pairing | `art\\tile\\drtgrs6a.art`, entry `4587`; group `0`, frame `0`, requested/effective palette `0/0` | `78×40`, hot `(39,39)`, offset `(0,0)`; anchor `(-79,280)` |
| tile / `tile-outdoor-forward` | `(61,8)` / `573` / `0x000111C1` | `num1=0,num2=1,edge=1,variation=0,outdoor=1,flip1=1,flip2=1,palette=0,low=1`; forward outdoor pairing | `art\\tile\\drtgrs6a.art`, entry `4587`; group `0`, frame `0`, requested/effective palette `0/0` | `78×40`, hot `(39,39)`, offset `(0,0)`; anchor `(-2119,1380)` |
| tile / normalized recovery | `(53,12)` / `821` / `0x000131C1` | raw low flag `1` normalizes to pathname ID `0x000131C0`; raw callback-emulation path had zero candidates, normalized outdoor-forward path wins | `art\\tile\\drtgrs4a.art`, entry `4577`; group `0`, frame `0`, requested/effective palette `0/0` | `78×40`, hot `(39,39)`, offset `(0,0)`; anchor `(-1639,1300)` |
| tile / `tile-single-material` | `(18,0)` / `18` / `0x000001C0` | `num1=0,num2=0,edge=0,variation=0,outdoor=1,flip1=1,flip2=1,palette=0,low=0`; same-material rule | `art\\tile\\drtbse0a.art`, entry `4490`; group `0`, frame `0`, requested/effective palette `0/0` | `78×40`, hot `(39,39)`, offset `(0,0)`; anchor `(-719,360)` |
| facade / `facade-ordinal` | `(27,32)` / `2075` / `0xB6000801` | `number=0,tile=1,type=1,flip=1,frame=0,walkability=1,palette=0`; sorted facade-name ordinal | `art\\Facade\\BHull.art`, entry `90`; group `0`, frame `0`, requested/effective palette `0/0` | `78×40`, hot `(39,39)`, offset `(0,0)`; anchor `(201,1180)` |
| facade / `facade-ordinal` | `(27,31)` / `2011` / `0xB6000802` | `number=0,tile=1,type=1,flip=1,frame=1,walkability=0,palette=0`; sorted facade-name ordinal | `art\\Facade\\BHull.art`, entry `90`; group `0`, frame `1`, requested/effective palette `0/0` | `78×40`, hot `(39,39)`, offset `(0,0)`; anchor `(161,1160)` |
| facade / `facade-ordinal` | `(27,30)` / `1947` / `0xB6000804` | `number=0,tile=1,type=1,flip=1,frame=2,walkability=0,palette=0`; sorted facade-name ordinal | `art\\Facade\\BHull.art`, entry `90`; group `0`, frame `2`, requested/effective palette `0/0` | `78×40`, hot `(39,39)`, offset `(0,0)`; anchor `(121,1140)` |

The selected representatives cover every observed branch and include a bounded
failure-to-resolution chain. R2 re-ran the same immutable inputs after adding
the placement calculation: each listed tile produced an un-clipped
`78×40` source/destination at its anchor; the two raw-low-flag tile samples
reported `flip_x=true`; each listed facade produced an `80×40` footprint but
a frame-bounded `78×40` source/destination with `flip_x=false`. The output
format makes another holder of the frozen input reproduce the same identifier
→ lookup → ART → frame/metadata → placement chain without committing a MES
table or decoded ART payload.

The single resource archive was intentionally passed explicitly. A bounded
read-only inventory checked the installed `arcanum1.dat`, `arcanum2.dat`,
`arcanum3.dat`, `Arcanum4.dat`, `tig.dat`, selected `Arcanum.dat`,
`Vormantown.dat`, and `Arcanum.PATCH0`, using their before/after SHA-256
values. It separately compared both generated sets: the 220 corrected
non-Windows/macOS-normalized paths and the 86 distinct historical
pre-`name_normalize_aid` paths responsible for the 457 prior misses. The
corrected set occurred 220 times, all once in `arcanum2.dat`; it occurred zero
times in every other inspected archive. The historical set occurred zero times
in all eight archives, including `arcanum2.dat`.

The same run also performed direct, bounded `File.Exists` checks only for those
two generated path sets under the three relevant loose ART roots at the
installation root, its `data` child, and its `modules` child. All three ART
roots existed, but none of the generated corrected or historical candidate
files existed below them; both sets therefore had zero loose candidates. This
is not a recursive scan and it does not define a loose-file policy. If a historical-path
candidate had existed, `name_resolve_path` would still call
`name_normalize_aid` before `a_name_tile_aid_to_fname`, so that historical path
could not be the callback-selected path for this macOS profile. No such
candidate was observed. Together these bounded results rule out another
inspected DAT/PATCH, a discovered duplicate, or a discovered loose candidate as
the cause of the historical 457 misses; they do **not** establish general
module/PATCH/loose-file precedence.

## R2 renderer-independent tile/facade placement specification

This diagnostic specification is an earlier source reading (F0), cited by
function address; it is not an execution of the original, a renderer, or a
pixel/lighting-parity result. `location_xy` (0x4B8680) gives the relative point `(40 * (localY - localX), 20 * (localY + localX))`.
Both callers add one X pixel, therefore the diagnostic anchor is
`A = (40 * (localY - localX) + 1, 20 * (localY + localX))`. Arithmetic is
signed integer addition/subtraction with no rounding.

| call / source | initial footprint at `A` | selected ART metadata effect |
| --- | --- | --- |
| isometric tile draw under `tile_draw` (0x4D6950) | `(A.x,A.y,78,40)` | frame width/height bound the copy; `hot_x`, `hot_y`, `offset_x`, and `offset_y` are not read here |
| `facade_draw` editor path (0x4C9E70) | `(A.x,A.y,80,40)` | frame width/height bound the copy; the four geometry metadata values are not read here |

For a visible/dirty rectangle `V` and selected frame bound
`B=(0,0,frameWidth,frameHeight)`, let `F` be the table footprint. The exact
unscaled crop used by both call chains is `D0=intersection(F,V)`,
`S0=D0-F.origin`, `S=intersection(S0,B)`, and
`D=(F.x+S.x,F.y+S.y,S.width,S.height)`. An empty intersection emits nothing.
The input source/destination rectangle sizes are equal, so `art_blit` takes its
integer non-stretch branch in the ART library's blitter.
`TigArtBlitInfo` carries only rectangles/palette/blend state,
and neither terrain caller invokes `tig_art_frame_data`: viewer hotspot
alignment is explicitly inapplicable here.

Path normalization does not replace the raw draw ID. A tile flips sampled X
only when raw bits 7 and 6 and low flag bit 0 are all set:
`tig_art_blit` toggles X and `art_blit` reads
the selected source X in descending order. Its footprint
and destination do not move, and this path has no Y flip. A facade's bit 26 is
flippable, but `facade_draw` supplies no flip flag and
`tig_art_id_flags_get` returns zero for facades; this
bounded call chain therefore establishes no facade mirror.

Adjacent un-clipped examples are tile `(0,0)` `F=(1,0,78,40)`, tile `(1,0)`
`F=(-39,20,78,40)` with overlap `(1,20,38,20)`, and tile `(0,1)`
`F=(41,20,78,40)` with overlap `(41,20,38,20)`. A facade `(1,0)` has
`F=(-39,20,80,40)` and overlaps tile `(0,0)` at `(1,20,40,20)`.
For one sector, tile's outer/inner loops move by `(40,20)` then `(-40,20)`
(isometric tile draw under 0x4D6950); facade loops `y` then `x` (0x4C9E70).
Thus the bounded order is `(localY ascending, localX ascending)`. In editor,
`gamelib_draw_editor` (0x404740) draws tiles then facades, so the
diagnostic/editor layer order is tiles then facades. `gamelib_draw_game` draws
tiles but not facades (`gamelib_draw_game`, 0x4046F0): this does not claim a normal
game-runtime facade layer or scenery/object/roof ordering.

`Arcanum.TerrainProbe --self-test` independently exercises nonzero signed
hotspots/offsets (non-use), raw tile flip, set facade flippable bit (non-flip),
viewport crop, smaller-frame crop, successful no-draw outcomes for empty
footprint/viewport and source/frame intersections, and adjacent X/Y overlap.
The real-data run
uses the same calculation for every representative and reports footprint,
source, destination, and raw-ID flip state.

## Source fingerprints and bounded inventory scope

Sources of the ARC-RES-004 correction (the retired evidence ledger, carried
here). Original data was read only; the repository holds no extracted bytes,
asset names, previews, installation paths or credentials.

| Source | Identifier | Use | Status / limit |
| --- | --- | --- | --- |
| Module archive | `Arcanum.dat`, 355,938,305 bytes, SHA-256 `8bddf7ae4b8f0606efd64f9137f904cfa4787d80ef85fa04d06a3def9dadc76f` | exact map and sector selectors | experimentally verified local input; not a retail-canonical or precedence claim |
| Resource archive | `arcanum2.dat`, 147,991,122 bytes, SHA-256 `4078653c740b2b62473a6d6b60efe4c822390fc1b0958194ac0bffa1d493e24d` | the one explicit terrain lookup source | same limit |
| Installed-source inventory | `arcanum1.dat` `6dd9d10ef0932e02fc88f0eb5367b1bc37275db51d60bd68ac9bd7ef2d478576`; `arcanum3.dat` `cbadd76bb3df798fa25dcc05871af1ea751c1164fb1426dccc520cd7d9edc499`; `Arcanum4.dat` `975d43854fca8b7dd74e2b12ef2ff3fe6d3c0f99dc541151d33001469f89710c`; `tig.dat` `c9b48eb6396c514eba3805fb4847df67db3c67ef9f13a79ea21bbf7dd329a09b`; `Vormantown.dat` `163a9560ad7d684f486167bf91ad6da0fdef8bd7fd1082fc054084611da04345`; `Arcanum.PATCH0` `d9a3313f71d78115dcac489296bf3d8a5801dd55b20267bd6017b7a898364bce` | duplicate check for the 220 corrected and 86 historical paths | all eight fingerprints matched before and after; no precedence policy inferred |
| Loose-ART check | the installation's ART root, `data` and `modules` | direct generated-path check | all three roots existed, none held a candidate; no recursive scan or loose-file policy inferred |
| Project code | `src/Arcanum.Data/DatArchive.cs`, `ArtDecoder.cs` | bounded DAT opening and selected-frame decode | independently authored; no scene-parity or precedence claim |
| Earlier source reading | sector (0x4CEF70-0x4D31C0), location (0x4B8440-0x4B99C0), name (0x41CA40-0x41F240, 0x4EAC80-0x4ED440) and ART-identifier functions | sector sequence, coordinate packing, isometric relation, ART-ID context | level F0, not independent corroboration |
| Community catalogue | preserved toolkit metadata | Crash Site context | reported only; not byte-level map proof |

## Corrected boundary and remaining probe limits

`Arcanum.CrashSiteProbe` reuses `DatArchive`, caps the selected entry at 1 MiB
and validates arithmetic before each count-dependent region. On the frozen input
it frames zero lights, the 4,096-word table, the roof and all enabled
intermediate sections, then the object window `17140..47287` with terminal
count at `47287..47291` (the `1` at `16388` is a roof discriminator; see
[crash-site-framing.md](crash-site-framing.md)). Its v119 delimiter is framing
evidence, not an object model or scenery classifier.

`Arcanum.TerrainProbe` supports only the observed tile/facade classes and an
explicit one-archive source set. It pins and reports both source fingerprints,
verifies them again after the read-only run, and applies source-attributed MES
callback rules including the tile normalization that clears palette and low flag
bits before filename construction. It rejects malformed MES, requires tile keys
`0`, `100`, `200`, `300`, `400`, rejects facade tables outside 1-511 entries or
without exact key `0`, requires one exact raw-path candidate, and uses
`DatArchive` plus `ArtDecoder` for a selected bounded entry/frame. Unsupported
classes, missing or duplicate candidates, invalid selectors and unresolved
lookups fail closed; no fallback path or generic precedence is inferred.

The probe's pathname comparison is the non-Windows/macOS branch (lowercasing and
backslash-to-slash); Windows behavior was not claimed. The bounded one-source
resolver covers all 4,096 records only for the recorded explicit source: it
establishes neither a general resource-precedence policy nor a complete rendered
sector. The location formula comes from an earlier source reading of
`location_xy` (0x4B8680, F0); the numeric synthetic checks verify its relative
arithmetic only, not visual parity.

The terrain-only loader contract built on this evidence is
[terrain-loader.md](../world/terrain-loader.md); the readiness verdicts are in
[crash-site-framing.md](crash-site-framing.md#separate-readiness-verdicts).

## Remaining blockers

* Determine baseline/anchor, placement, and overlap evidence for the selected
  static examples. ARC-RES-007 establishes their selected-version envelope,
  bounded static predicate, and current-ART/prototype chain, but none of those
  facts proves a visual baseline or occlusion rule.
* Establish lighting/palette treatment, dirty-rectangle/camera policy, and a
  measured renderer comparison before claiming terrain scene or original visual
  parity. The source shows editor-only facade layering, not a normal game
  facade pass.
* Preserve the distinction between these F0 rules from an earlier source
  reading and any independent retail-byte evidence. An implementation or
  catalogue derived from them does not create a second corroborating source.
