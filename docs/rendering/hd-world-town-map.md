# HD world map and town maps (ARC-RES-2992)

Status: **research, 2026-11-20** (work item ARC-RES-2992, [#2992](https://github.com/Simarglok/arcanum-steamwoven/issues/2992)). Docs only; every
probe, capture and composite stayed in the ignored `local/` of the owner's Mac, and no pixel, hash or image of the game is in this note: only
kinds, counts, sizes and measured numbers. Requirements touched (status unchanged):
[FR-UI-004](../requirements/ui-media-lifecycle.md#fr-ui-004), [FR-UI-007](../requirements/ui-media-lifecycle.md#fr-ui-007),
[FR-PRODUCT-001](../requirements/content-product.md#fr-product-001).

Context: the [gap census](hd-pack-gap-census.md#world-map-and-town-map-screen-travel-arc-res-2983) found that the world-map window draws bitmaps that
the HD pack has no entry kind for (the 64 map tiles of 250 × 250, `Map_Zoomed` 365 × 365, and 57,522 + 6,677 town-map tiles of 64 × 32). The owner
decided on 2026-11-19 that none of them is redrawn by a generator (a redraw moves coasts, rivers and roads that the route and the markers depend
on). Two ideas were tested: render the town maps with our own engine, and upscale the world map as one picture with a non-generative model. The
entry kinds for these bitmaps were the question of [#2952](https://github.com/Simarglok/arcanum-steamwoven/issues/2952); this note handed it its inputs
(the last section), and the owner approved them on 2026-11-21 ([decisions](../architecture/decisions.md)).

## Verdicts

| Part | Verdict |
| --- | --- |
| Town maps (AC1) | **Pure render.** The original tiles are the town's area drawn by the engine at 1:1 and decimated to 1/4 (nearest neighbour). No hand-painted additions found in the three towns tested (the small differences (two found first, two more later) are classified in part, see "Executable check and the open details"). Rendering with our engine is feasible and reproduces the original at scale 0.25 to a mean error of about 1.8 of 255 (on the compared pixels of the stitched town). |
| Town maps at a larger scale (AC2) | Feasible: same renderer, larger sampling step. Proposal and cost below (extrapolated, not measured at the larger scale). |
| World map (AC3) | Feasible, with a caveat: a super-resolution x4 upscale (Real-ESRGAN family, not text-prompted) is sharper but moves outlines more than plain resampling. Best of the three models tried: `realesr-animevideov3` (edge F1 0.945 against 0.965 for plain Lanczos). `Map_Zoomed` is derived from the same big picture. |

## Town maps: original tiles against our render (AC1)

**Method.** The `.tmi` record (version, map number, picture W × H in isometric screen pixels, columns, rows, origin location, scale 0.25; the
layout is in [ledger row WM69](../research/ledger/ui-audio.md#world-map-window-arc-ui-073) and `AreaTownMapInfo.Parse`) gives each tile's rectangle
in the town's picture. A throwaway local seam of the AREA viewer (a camera job: output size, zoom 1, shot offsets from the town origin; **not committed**,
it hooks the `door-close` smoke stage) took 1:1 captures of 3 × 3 sector windows around the town sectors, the captures were stitched into the town
picture, decimated to 1/4 and registered against the mosaic of the original tiles. Towns: Ashbury, Shrouded Hills, Tarant (the three of the issue).

| Town | Compared pixels (both non-black) | Mean abs. error (RGB, 0–255) | Pixels with difference < 5 | < 10 |
| --- | ---: | ---: | ---: | ---: |
| Ashbury | 5.9 M | 1.81 | 97.4 % | 99.4 % |
| Shrouded Hills | 7.0 M | 1.87 | 97.3 % | 99.3 % |
| Tarant | 12.6 M | 1.94 | 97.6 % | 99.3 % |

**Findings.**

- **Registration.** Picture pixel = full 1:1 render pixel; the origin location sits at the picture centre `(W/2, H/2 + 20)` (the 20 is the cell centre
  against the viewer's foot anchor; no horizontal offset). On a test region, shift (0,0) gives an error of 1.1 against about 13 at ±1 pixel, so the alignment is exact (the table's 1.8–1.9 is over the whole town and includes the unrendered objects below).
- **Filter.** Nearest neighbour: our pixel `(4i + 2, 4j + 2)` of the 1:1 render matches (error 2.1 on a test region of about 1,000 compared pixels per tile); the next-best phase gives 11.3,
  a box filter 9.5, a 2 × 2 centre mean 8.0. The original's high-frequency energy matches nearest (14.7 against 14.8; box gives 6.6).
- **Palette.** Every tile has its own 256-colour adaptive palette (268 distinct palettes among the first 300 tiles). Quantising our pixels to a tile's
  own palette lowers the error from 1.84 to 0.66 (300 Ashbury tiles): the quantisation is most of the texture-level residual. The original's choice of
  index is not plain nearest-in-RGB (48 % exact index match; the rest unexplained).
- **Lighting.** Consistent with the area's own lighting, not a hand-set scheme: the RGB ratio of our render to the original is 1.03 / 1.03 / 0.96 on average
  (up to 4 % off; the viewer ran at its default clock, hour 15). The original tiles were rendered at **noon** ([ARC-RENDER-3180](#the-hour-of-the-original-tiles-arc-render-3180)).
- **Drawn:** static objects (buildings, fences, lamps, plants, ships) and roofs, closed (but for [two interiors](#rooms-under-closed-roofs-arc-render-6765)). **Not drawn:** NPCs and critters (three NPCs and one ship-deck
  NPC of our render are absent in the original). **No text or labels** anywhere in the difference image.
- **Differences found.** The hero's own house shows its roof hidden in ours (about 6,800 pixels in Ashbury) but closed in the original: a render path must
  force roofs on. One Tarant spot differs (read as a door in the first pass; see below). One Ashbury cluster of about 390 pixels (a row of small features and a rock in ours) is
  classified in part below (ARC-RES-3064). A thin line at window boundaries is visible in the Tarant difference (a capture seam of the probe, not of the original).
- **Black border.** The stair-stepped border follows the **tile** grid, not the sector diamond. A full sector is exactly 200 tiles. The rule "any pixel
  of the tile lies in a rendered sector" reproduces 2,757 of the 2,990 non-black Ashbury tiles with no false positive; the remaining 233 tiles
  (about one tile of fringe) are not explained by that rule (an empirical fit of ours; the true rule belongs to the offline tool, see below). Inside a rendered sector nothing is black. Ashbury's rendered sectors: x 503–505 by y 974–977 plus
  (502,976).

Not tested here: other towns, interiors, Vormantown, other clock hours.

### Executable check and the open details (ARC-RES-3064)

Read 2026-11-21 in the exports (strings, imports, the two tile functions; one reader). **The executable only reads town-map tiles.** The tile file name
`townmap\<name>\<name>%06d.bmp` is referenced by exactly two functions, the loader 0x563000 (builds the name; falls back to tile 0 when the file is
missing; loads the picture through the shared bitmap loader 0x5630F0) and the existence test 0x4BEDD0 (tile index against the town's reveal bitmap, then a
file check). It imports `CreateFileA` and `WriteFile`, but the only BMP writers with a live caller are the savegame preview (`save\%s.bmp`) and the screenshot key
(`screen%04d.bmp`), plus a debug art-frame dumper (0x5360F0, 640 × 480, no caller in the export); none touches town maps, none chooses palette indexes for town tiles, none walks sectors. So the tiles were produced **before shipping by a tool
outside the game** (not in the executable, not in the player's data); its rules cannot be read from the player's installation.

- **Border rule (AC1): not needed for an HD render.** The game does not decide the border; it draws a tile when its reveal bit is set and its file exists, fades or fills the rest black
  (ledger WM77). Our render decides its own extent. Recommendation: draw a tile when any of its pixels lies in a rendered sector (reproduces 92 % of
  the original's non-black Ashbury tiles with no false positive) and **accept one tile of fringe** beyond that, or keep the original tile set's own
  extent where a pack must match it exactly. The 233 tiles of fringe stay unexplained at the tool's level, as the tool is not available.
- **Palette choice (AC2): out of scope for 24-bit HD tiles.** The game loads each BMP with its own palette and expands it to the display format; the
  quantiser that chose the indexes lived in the offline tool. A 24-bit HD tile has no palette. The 48 % exact-index measure is therefore only a
  description of the shipped tiles, not a rule to reproduce.
- **Differences (AC3), classified as far as the evidence reaches** (re-read from the saved 0.25 renders against the original mosaics and the object
  lists of the areas, no probe re-run, the capture folders were gone):
  - *Ashbury rock* (about 127 strong pixels, cell (32364, 62531), sector (505, 977)): a **mobile record (critter class)**, drawn as a boulder by ours,
    absent in the original, consistent with "the original tiles hold no NPCs or critters" (**original content state, not a bug of ours**; confidence
    about 85 %; the prototype was not looked up).
  - *Ashbury tuft row*, *Tarant wall band* and *Tarant ship deck*: **artefacts of the first probe**, none is left in the committed render path
    ([#3086](https://github.com/Simarglok/arcanum-steamwoven/issues/3086), measured below).

**The three details of the first pass (ARC-RES-3086, 2026-12-28).** The towns rendered by the committed path (a lattice of windows, #3063) were compared with the original tiles at the named cells, at 0.25:

| Place | Compared pixels | Mean error | Pixels off by more than 15 |
| --- | ---: | ---: | ---: |
| Ashbury tufts, X 32353-32362, Y 62525-62529 | 20,087 | 2.23 | 0.87 % (all of them the rock above) |
| Tarant wall, X 61930-61934, Y 65630-65639 | 30,327 | 1.98 | 0.02 % |
| Tarant ship deck, (62201, 65665) and (62205, 65666) | 18,750 | 2.06 | 0.01 % |

- The tufts stand in both pictures and the wall is continuous in both: the probe's 3 x 3 windows drew their outer ring without what lies beyond it.
- **The off flag is not ignored by the offline tool.** The off scenery on these maps is **night scenery** (scenery flag 0x4, the light cones of lamps, [LT4, LT5](../research/ledger/world.md)): the hour decides it, and by
  day it is off in the original and in ours. Both objects of the deck are such cones. Of the off scenery Ashbury's picture holds 68 objects, Tarant's 155 and Shrouded Hills' 16, night scenery without exception; at none of them do more than 12 % of the pixels
  around its foot (28 x 40 at 0.25) differ by more than 15.
- So none of the three is a render bug of ours and none is a content state of the original.

## Town maps at a larger scale (AC2)

**Scale.** A tile covers 256 × 128 screen pixels of the town picture at every scale, so fog (one bit per tile, `WM78`), the tile under the PC marker
and the layout (columns, rows, origin) are **unchanged**; only the pixel size of a tile changes, and the viewer derives it from the tile
file (tile size = size of tile 000000, scale from the `.tmi` record). The loader reads tile size from an **uncompressed 8-bit BMP only, at most 512 pixels a side and 64 KB**
(`AreaTownMapLayout.TryTileSize`, `MaxTileBytes`): an 8-bit 256 × 128 tile (about 33 KB) fits, but 24-bit or PNG tiles need a loader change. A tile at scale 0.5 is 128 × 64, at scale 1 it is 256 × 128. The PC marker position uses
`ToPixel`, which multiplies by the scale of the `.tmi` (fog `CellOf` and click-to-tile `ToLocation` use the same scale); so a pack entry must also carry the
scale (or the loader overrides it), otherwise the marker is off by the tile-size ratio.

**Proposal: 0.5 as the default, 1.0 as an option.** The Steamwoven composition is scaled by `s = min(W / 800, H / 600)`, which is 3.6 at 3840 × 2160 and
1.8 at 1920 × 1080 (window pixels are drawn at `s` device pixels each). A scale-0.25 picture is therefore enlarged 3.6 times at 4K; 0.5 reduces that
to 1.8 and 1.0 gives 0.9, which is native at 4K. 0.5 is enough up to about 1080p–1440p and is half the linear size of 1.0 (a quarter of the bytes);
1.0 is the sharp one for 4K.

**Cost (the 0.25 figures are measured, the rest is extrapolated).**

| Item | Measured / extrapolated |
| --- | --- |
| Viewer start per window run | about 18 s (measured) |
| One shot at zoom 1 (viewer window 5120 × 1296, the height clamps at the screen) | about 0.9 s (measured) |
| Ashbury (6 windows of 3 × 3 sectors) | about 4 min (measured; shots per window were fewer than Tarant's 48) |
| Tarant (9 windows) | about 10–12 min with all 48 shots per window (measured); about 8 min if each window renders only its own sectors (not tested) |
| Stitching, Tarant | about 2:50 (measured, throwaway Python; a production writer would write tiles directly) |
| Tile size at 0.25, 8-bit BMP with its own palette | about 4 KB on disk (Tarant 24.7 MB, Ashbury 12 MB, measured on the shipped tiles; the file itself is about 3.1 KB, the rest is file-system blocks) |
| All 64,199 tiles at 0.25 | about 0.25 GB (extrapolated) |
| All 64,199 tiles at 0.5, 8-bit with own palette | about 9.3 KB per tile (file size), about 0.6 GB (extrapolated) |
| All 64,199 tiles at 1.0, 8-bit with own palette | about 33.8 KB per tile (file size), about 2.1 GB (extrapolated) |
| Total render time for 125 towns | order of hours on the Mac (extrapolated from two towns; most towns are far smaller than Tarant and Ashbury) |

Larger tiles at 8 bits would force a 256-colour quantisation of a 1:1 render, which loses colour at 1.0; a pack entry could store 24-bit PNG tiles
instead, which needs the loader change above (a format decision of #2952, approved 2026-11-21). A render at 0.5 or 1.0 is not a decimation of the 1:1 capture by 4 but by 2 or 1 (nearest at phase 1 or 0, or the
1:1 capture itself): that choice is not measured here.

**What the render path needs (smallest design).** A viewer run per 3 × 3 sector window at zoom 1 with: the area's own light (fixed hour), roofs forced
on, no hero, no NPCs or critters, no UI, an exact camera seam (the probe's seam shows it is a small piece of code); then cutting tiles by the `.tmi`
layout, sampling at the scale chosen, writing the pack entries and the scale. The tile-inclusion rule at the border (233 of 2,990 in Ashbury) has to be
either pinned down or replaced by a rule of our own (include a tile when any of its pixels is in a rendered sector, then accept the one-tile fringe).
Nothing of this exists in the viewer today. Follow-ups: the render path [#3063](https://github.com/Simarglok/arcanum-steamwoven/issues/3063), the open details of the border rule, palette choice and two differences [#3064](https://github.com/Simarglok/arcanum-steamwoven/issues/3064), and staging the upscaled world map [#3065](https://github.com/Simarglok/arcanum-steamwoven/issues/3065).

## Render path (ARC-RENDER-3063)

Status: **built and measured on Ashbury, 2026-11-21** ([#3063](https://github.com/Simarglok/arcanum-steamwoven/issues/3063)). Owner decisions: render scale
**1.0** (the 1:1 frame, no reduction; 0.5 by a 2 × 2 box from the same frame only if space is needed later, nearest at 0.5 is not taken); no hero, NPCs or
critters, roofs closed (but for [two interiors](#rooms-under-closed-roofs-arc-render-6765)). The pack entry kind, the writer into the pack and the loader are [#3106](https://github.com/Simarglok/arcanum-steamwoven/issues/3106) (done, ARC-RENDER-3106), the other towns [#3107](https://github.com/Simarglok/arcanum-steamwoven/issues/3107) (done, [all town maps](#all-town-maps-arc-render-3107)); this section is the render itself.

**Parts.** `ARC_TOWNCAP=JOB.json` through the `door-close` stage of the map smoke (`tools/terrain-viewer/Godot/TerrainViewerTownCapture.cs`): the capture
takes the viewport at camera centres given as picture offsets from the town map's origin location, with the hero not drawn (`SetActorVisibilityForReadback`),
no critter body (`TerrainCanvas.HideCritters`: art classes 2, 12, 13, 14, so fallen bodies and AI-moved NPCs go too, and spell eye candy, class 14, which a static render has none of; scenery, doors and items stay), every
roof drawn (but for [two interiors](#rooms-under-closed-roofs-arc-render-6765); `_areaRoofsClosed`: no recalculation at the hero cell, every roof block filled off and faded off, no wall fade), every overlay layer of the
viewer hidden, the pointer's highlight and rings cleared, and the clock at noon (hour 15 until ARC-RENDER-3180). The capture changes the viewer's state for the run (the clock, the hover highlight) and is meant for a throwaway window process. `tools/hd_pack/town_render.py` (numpy and Pillow, the venv `local/res094/venv`;
unit tests `test_town_render.py`) plans the windows, runs them through `./arcanum smoke map`, stitches the captures and cuts the tiles. Everything it writes
stays under the ignored `local/`.

**Tile set.** The tiles written are exactly the tiles the original has (`AreaTownMapSource.TileExists`, 2,991 for Ashbury with tile 000000), so the border
follows the original's stair-step by construction and no inclusion rule of our own is needed: the rule of the research ("any pixel in a rendered sector",
2,757 of 2,990) is not used. A tile's index is row × columns + column; tile 000000 (the stand-in for a missing tile) is cut like the others.

**Windows.** One run is a window of 3 × 3 sectors (a viewer started with `--sector`), and a window draws its outermost ring of sectors **without what
lies beyond it**: a tall object of the next sector (a roof, a wall) is missing at the edge. The first plan (greedy 3 × 3 windows, every pixel from the first
window that held it) left a thin black diagonal where two windows met and made one Ashbury building look like two with a passage (a roof piece and a wall
of the sector next door missing, which is not off-flag scenery, [#3086](https://github.com/Simarglok/arcanum-steamwoven/issues/3086)). The plan is now a **lattice of
windows at a step of 2 sectors** (the phase with the fewest windows), every lattice window that holds a needed sector, and each pixel is taken from the window in
which its sector lies **deepest** (distance to the window's edge in sectors, at least 0.5 from some window inside the needed sectors). A sector counts as needed when at
least 25 % of its pixels lie in the tiles to write (the fringe below that is drawn as the neighbour's edge). Ashbury: 14 needed sectors, 7 windows, 60 shots of
5120 × 1296.

**Check against the original (AC1, AC2), Ashbury, scale 1.0 sampled like the original (nearest at phase 2 → 0.25):**

| Measure | Ashbury render |
| --- | --- |
| Compared pixels (both non-black) | 6,087,271 of the original's 6,098,193 non-black pixels (99.8 %) |
| Mean absolute error (RGB, 0–255) | 1.68 (1.81 in the research, which still had the NPCs); 97.4 % of the pixels differ by less than 5, 99.5 % by less than 10 |
| Worst 64 × 64 window (at 0.25, stride 32, at least a quarter of it compared) | mean error 6.3; the earlier stitch had 14.4 at the building that showed a gap, while its whole-town mean was 1.71 |
| Pixels non-black in ours only | 650 (the render adds nothing outside the original's tiles) |

The window metric is part of the tool (`stitch --original DIR`, limit 10 per window; it exits with a failure over the limit) because a whole-town mean hides a local gap.
The windows of the highest error left are low-level vegetation texture (plants at nearest sampling, a one-pixel phase difference), not missing objects; the eye
check of the two findings above is the render after the lattice change. Not measured: the fog bit and the PC marker (they use the layout, which is unchanged,
and the scale of the `.tmi`, which the loader slice carries), other towns.

**Cost (AC3), measured on Ashbury:** capture 692 s for 7 windows (26–184 s each) on a Mac whose window queue was shared with other threads, so queue waits are in it and it is an upper
bound; stitch with the check 24 s on a quiet Mac (289 s once while the Mac was busy; numpy, not tuned); 24-bit PNG tiles at 1.0 are 37.7 KB each (112.7 MB for the town), about
12.6 KB at 0.5 by a box. A second full run with the final tool gave the same pixels and bytes. For all 125 towns (64,199 tiles; `town_render.py cost --index townmap-index.tsv` prints each)
that scaled to about **4.3 hours at most and 2.4 GB at 1.0** (measured later for all towns: 1.07 h of capture and 2.26 GB, [all town maps](#all-town-maps-arc-render-3107)) (0.8 GB at 0.5), Tarant (6,191 tiles) about 25 minutes and 233 MB. This is an extrapolation by tile count; it assumes every town
is a window run of the main map: the interior maps among the 125 (for example "Ashbury Crematorium - Lev 1") are separate maps of the module, so their capture needs `--area-map` and its own sector, which
the plan does not know yet ([#3107](https://github.com/Simarglok/arcanum-steamwoven/issues/3107); Vormantown is its own module).

**Drawing a tile of 256 × 128 (ARC-RENDER-3106).** Built: the tiles are entries of kind `townmap` of the pack ([format](../formats/hd-pack.md#town-map-entries-arc-render-3106)), the scale is the pack's (256 × 128 at the
4× pack, render scale 1.0), and the viewer keeps the **original's grid**: the texture of a tile keeps its Legacy size (64 × 32), so the plan's tile size, `ToPixel`, `CellOf`, `ToLocation`, the scroll and the party marker
stay in the `.tmi`'s own scale 0.25 and nothing about the fog or the marker changes with the pack (the loader slice therefore needed no scale in the layout maths). On a 1080p screen the composition is enlarged by 1.8, so the tile is drawn at 0.45
device pixels per picture pixel, and a straight draw of it rings; the tiles are resampled once per device scale on a worker with the area filter ([#3091](https://github.com/Simarglok/arcanum-steamwoven/pull/3091),
`InterfaceHd.DirectFor`) and drawn 1:1 from that copy; the Legacy pixels draw for the moment a tile's copy is made; the copy is made at every device scale (whole scales included) up to the pack's own, so no PNG decode or mip chain is built on the main thread for the hundreds of visible tiles. The
limits of the original loader (an 8-bit BMP of at most 512 pixels and 64 KB, `AreaTownMapLayout.TryTileSize`, `MaxTileBytes`) stay for the original's tiles; the pack's 24-bit PNG tiles never pass through them.
Measured on Ashbury (2,991 tiles staged, `verify --deep` passes, 88 MB): in the map smoke at device scale 1.333 all 126 tiles of the opened window draw from the area copy, and the same run without the pack's tiles draws the BMPs.

## All town maps (ARC-RENDER-3107)

Status: **render path run on all 114 town maps of the Arcanum module, 2026-11-24, and again at noon on 2026-12-28** ([#3107](https://github.com/Simarglok/arcanum-steamwoven/issues/3107)); the table of every town (125 with Vormantown) is
[hd-world-town-map-all-towns.md](hd-world-town-map-all-towns.md) (generated by `town_render.py report` from the measured run). Slice 3 of #3063; the owner decisions are unchanged (scale 1.0, no NPCs, critters or hero, roofs closed but for [two interiors](#rooms-under-closed-roofs-arc-render-6765)).

**Which map a town map is drawn from (AC1).** The original shows the town map whose number is the first metadata word of the sector the party stands in
(`AreaWorldMap.ReadAreaTownMaps`). `AreaTownMapScan` (run through the `ARC_TOWNCAP` job with `"scan": true`) reads every sector file of every map of a module and writes, per town map number, the map and the
sectors that carry it (`townmap-sectors.tsv`), with every `.tmi` record (`tmi-all.tsv`) and every town's tile list (`tiles-all/NUMBER.txt`); the plan of all towns needs that one run. Result for the Arcanum module (81 maps):

- All 114 town maps have a map; none is without one. **20** are towns of the main map (`Arcanum1-024-fixed`; `crash-site` is town map 2); their `.tmi` origin is main-map coordinates and they run as before (a lattice of 3 x 3 sector windows,
  `--sector`). **94** are interior maps of 54 other map folders; one map holds several town maps (`wheel clan` 7, `k'na tha` 6 and `vendigroth underground` 6, at different origins; `bmc` 4, `caladon-castle main floor` 4, `void-kerghans castle` 4, `tulla interior` 3,
  `ashbury haunted castle` 3 and others). The origin of the `.tmi` (for example 96, 96 or 672, 96) is in that map's own coordinates, so the sector it names is the one the plan needs.
- K'na Tha 2 (73) is the only number on two maps: interior sectors of `k'na tha` carry it too, but its origin (95872, 92352) is main-map coordinates, so the plan takes the main map (of the maps whose carrying sectors exist, the one nearest the origin: `pick_map`).
- Every interior map has at most 78 sector files, below the limit above which a map opens as a window (`AreaMapPlans.MaxSectorFiles`), so it **loads whole**: one run, no `--sector`, no window edge, so no lattice and no "deepest window" rule are needed (`plan_windows(whole=True)`).
  The picture geometry, the tile list (`AreaTownMapSource.TileExists`) and the stitch are the same as in the main-map path.

**Differences from the main-map path.** The hero starts at the map's own start tile (any cell works: the origin of the picture is found from the hero's foot anchor and the isometric difference of the two cells, as before); the roofs are closed by the same capture code; the `door-close` stage that hosts the capture
runs the same way in every map. The clock hour has **no effect** in most interior maps (their light scheme holds one pair of colours for all hours), but
it does where the scheme changes with the hour (the Void, Qintarra; [ARC-RENDER-3180](#the-hour-of-the-original-tiles-arc-render-3180)).
The viewer's void grey ((76, 76, 76), or (77, 77, 77) by the Godot build) shows where a whole map has nothing to draw; the stitch treats grey regions of at least 5 x 5 pixels as filler like the other filler colours (a grey pixel of a stone texture stays), so tile 000000 and the stair-step edge of a town stay black like the original's.

**Vormantown (11 towns, [#3176](https://github.com/Simarglok/arcanum-steamwoven/issues/3176)).** The module's 11 town maps (6,677 tiles) are all in one map, `multiplayer-map` (32 x 32 sectors, 78 sector files; the sectors that carry each number were read by running `AreaTownMapScan` and `AreaTownMapSource` on `Vormantown.dat` in a throwaway console host over the Core project, since the viewer cannot start that module; the host is not in git). They cannot be rendered yet:
`AreaMapLoadOperation` and three other area loads mount the content with the default module Arcanum, so a run on `Vormantown.dat` (`--env ARC_SMOKE_MODULE=Vormantown` of a map smoke, new in this slice) stops at `AREA_MAP_SOURCES_MISMATCH` before a map is read. Their plan is in the table (status `blocked`).

**The run (AC2, AC3), measured on the Mac, 2026-11-24.** 114 towns, 57,522 tiles, 184 windows, 1,163 shots of 5120 x 1296:

| Measure | Result |
| --- | --- |
| Capture, all towns (sum of the viewer runs; queue waits included) | 3,852 s (1.07 h): the interior towns 5-40 s each, the largest main-map towns 190-400 s (Tarant 399 s, 11 windows). The extrapolation of #3063 (4.3 h) was four times too high |
| Stitch with the 64 x 64 check, all towns | 0.23 h (numpy; Tarant, 35,840 x 17,920, the longest) |
| Bytes, 24-bit PNG tiles at 1.0 | 2.26 GB (39 KB per tile on average); Vormantown would add about 0.25 GB by tile count |
| Mean error against the original at 0.25 (all compared pixels) | median over the towns 1.44, highest 25.2 (Bates Tunnel, a dark interior) |
| 64 x 64 window limit (10) | **78 of 114 pass** (worst window among them 8.7; three tiny maps, Bates Mansion Lev 2, Caladon Mafia Underground and Tulla Interior - Simeons Hallway, have no 64 x 64 window with a quarter of its pixels compared, so only their mean error checks them); 36 fail, classified below |

**The 36 towns over the window limit (AC2), as classified on 2026-11-24.** The first two classes are settled since: [what was left of the light](#what-was-left-of-the-light-arc-render-3180) and
[sectors without a file](#sectors-without-a-file-arc-render-3179). Classified by looking at the worst window of each (labelled composites, `town_render.py composite`) and at the numbers; the class is in the result column of the table.

- **Render difference of ours, light (24; [#3180](https://github.com/Simarglok/arcanum-steamwoven/issues/3180)).** Objects, walls and floors are the same as in the original tile; the original is darker, warmer or tinted differently (the interior's light scheme and lights, not the clock): 21 interior maps and Dernholm, Vendigroth Ruins and Bedokaan Village.
- **Render difference of ours, sectors without a file (4; [#3179](https://github.com/Simarglok/arcanum-steamwoven/issues/3179)).** Qintarra, Tsen Ang, K'na Tha 1 and 4: the original holds terrain (water, ground) at the edge of the town where the whole-map load draws nothing for a sector without a file.
- **Original content state (8).** Black Root, Tulla, Roseborough, Thanatos and K'na Tha 2 show another set of objects than the viewer (a gate where the original has a tree, palms, a cliff where it has grass); Wheel Clan 3, Kree and Iron Clan HQ:
  the original tile holds its own missing-art placeholder (a red and blue striped square with the text "bad art"), which is not rendered and must not be copied. Judged by eye; there is no executable check of why the objects differ.
- No **capture artefact** class was left once the void grey was filtered (before it, Void-islands, Dernholm - Castle and Uncharted Cave failed on grey tiles).

The tiles of all towns but Ashbury (already staged by #3106) are staged, one town per plan, into a **test copy** of the pack with the commands of [the pack workflow](../workflow/hd-pack.md#town-map-tiles-arc-render-3106), not into the installed pack; installing them is the owner's call. Result: 57,522 `townmap` entries (114 towns), 1.73 GB of entries, `verify --deep` passes. Three town names are too long for a 64-character path segment in the staging file name (Void-Kerghans Castle Lev Final Chamber, Ashbury Haunted Castle - Ground Floor, Caladon - Panarrii Temple Basement); the pack writer now shortens such a name with a hash (`HdTownMapKey.FileTown`).

## Sectors without a file (ARC-RENDER-3179)

The original makes a sector without a file from the terrain template of its map, on every map, interiors included ([ledger R3179-1](../research/ledger/ARC-RENDER-3179.md)). Our whole maps left the viewer's grey there, in the town pictures and
in play. A whole map now draws the generated neighbours of its own sectors ([contract](../world/whole-map-plans.md#sectors-drawn-around-a-whole-map-arc-render-3179)). Effect on the four towns of
[#3179](https://github.com/Simarglok/arcanum-steamwoven/issues/3179), "before" on main of 2026-12-27:

| Town | Before, mean / worst window | Now, mean / worst window | Result |
| --- | ---: | ---: | --- |
| Qintarra | 3.983 / 26.98 | 2.445 / 25.6 | original content state: the entrance was moved |
| Tsen Ang | 3.772 / 30.28 | 1.689 / 14.79 | original content state: the entrance was moved |
| K'na Tha 1 | 6.912 / 44.2 | 1.905 / 9.65 | pass |
| K'na Tha 4 | 2.912 / 41.54 | 1.97 / 15.77 | original content state: trees and floor strips differ |

("Before" is worse than the table of 2026-11-24 because the build's grey had become 77, which the stitch did not yet take as filler; "now" is at noon.)

What is left over the limit in three of them is **original content state**: the map data were edited after the tiles were made. The evidence is in [what was left of the light](#what-was-left-of-the-light-arc-render-3180): the shift test for the entrances of Qintarra and Tsen Ang;
for K'na Tha 4 the map's records, which hold no tree, hidden ones included, where the tile shows one.

## The hour of the original tiles (ARC-RENDER-3180)

The original's tiles show **noon**. Void-islands, whose light scheme changes most from hour to hour, has a mean error of 2.441 at hour 15 and 1.116 at hour 12 (worst window 4.83 and 3.5), Qintarra 2.793 and 2.445. It explains the ratio
1.03 / 1.03 / 0.96 of the first comparison. `town_render.py` renders at hour 12.

## What was left of the light (ARC-RENDER-3180)

[#3180](https://github.com/Simarglok/arcanum-steamwoven/issues/3180) listed 24 towns as "light differs". Measured again:

- **Bates Tunnel** (25.2 / 40.0, mean / worst, on 2026-11-24) and most of **Bessie Toones** (22.2 / 41.9) were already right on main of 2026-12-27: 1.21 / 1.95 and 1.88 / 21.7. The light rules merged in between fixed them; which one was not looked for.
- **Dernholm**: a real bug of ours. Its doors were lit by the dark indoor tile under them; the original lights a door by the tile in front of it ([ledger R6385-1](../research/ledger/ARC-RENDER-6385.md), fixed by ARC-RENDER-6385, which this group found on its own as well).
  Mean / worst window: 1.65 / 12.79 on 2026-11-24 (1.84 / 6.88 on main of 2026-12-27, at hour 15), 1.50 / 4.11 now: pass.
- **The other towns: original content state, not light.** The map data differ from what the tiles were made of. Two checks, both on the worst windows:
  - *The lights agree everywhere else.* Of the lamps of a map the neighbourhood matches the original tile (mean error below 5) at 203 of 207 in Tarant Sewers Massive, 13 of 14 in Kryggyrd's Falchion, 24 of 26 in the BMC, 49 of 55 in Wheel Clan 2 and
    21 of 21 in the Trap Disarm Dungeon. A wrong rule of light would miss at all of them.
  - *The same picture fits after a whole-pixel shift.* The object of the window is in both pictures, at another place, and the shift differs from object to object, so it is no offset rule:

| Town | Object | Shift at 0.25 (pixels) | Error unshifted | Error shifted |
| --- | --- | --- | ---: | ---: |
| Bessie Toones | exit | (4, 1) | 40.1 | 4.8 |
| Shrouded Hills Panarii Temple | door | (-5, 0) | 27.3 | 3.1 |
| Caladon Panarii Temple | door | (2, -7) | 32.7 | 2.7 |
| Trap Disarm Dungeon | door | (-1, -8) | 34.3 | 4.2 |
| Iron Clan HQ 2 | pillars | (13, -5) | 35 | 15 |
| K'na Tha 6 | statue | (33, 2) | 47.7 | 10.1 |
| Qintarra | entrance | (5, -7) | 50.7 | 7.3 |
| Tsen Ang | entrance | (-8, -25) | 42.2 | 12.5 |

What differs in the towns still over the limit, by town. The towns of the shift table are measured by it. For the others the lamps were compared with the map's list of lights, and the rest was judged by eye on the
worst windows (original, ours, difference) beside the map's object records; there is no executable check of when a map was edited:

| Town | In the original tile, against the installed map data |
| --- | --- |
| BMC 2, Wheel Clan 2, Void-Kerghans Castle final chamber, Ruins of Szabo, Temple of Derian Ka, Crash Site Cave | a lamp stands elsewhere or has another colour |
| Wheel Clan 1 | the exit stands in the black outdoor void; now one indoor floor tile lies under it, so it takes the indoor ambient too |
| Kryggyrd's Falchion, Ruins of Szabo 2, Tarant Sewers Massive | rocks, wall pieces and a ladder were added or moved later |
| The Lair of Bellerogrim | the camp and a skeleton came later, lamps moved |
| Tulla Interior - Simeons Chamber | another animation frame of the portal, another door |
| K'na Tha 3, 4, 5 and 6 | strips of floor, wall segments, doors, trees, plants and a statue changed; a tree missing in ours is in no record of the map, hidden ones included |
| Vendigroth Ruins | a tree and pits moved |
| Bedokaan Village | the ground of a path was painted again |

**All towns again, 2026-12-28, at noon:** 114 towns, 57,522 tiles, 2.27 GB, 1.17 h of capture (queue waits included). 81 pass (78 before: Dernholm, Bates Tunnel and K'na Tha 1 are new), the worst window among them 9.65;
the median of the mean errors is 1.50 and the highest 12.86 (Thanatos - LandBridge). 33 are over the limit, every one by original content state: the 25 of this section and of [the sectors without a file](#sectors-without-a-file-arc-render-3179), and the 8 classified on 2026-11-24.

The limit of 10 per window is unchanged; these towns keep `window-fail` with this class in [the table](hd-world-town-map-all-towns.md). An HD tile shows the map the player walks on, so ours is the one to install.

**What the comparison does not see (ARC-UI-6762, 2026-12-30).** It measures only the pixels drawn in both pictures. Counted over all 57,522 installed tiles, 112 towns draw at least 98 % of the original's drawn pixels; Bates Mansion Lev 2 draws 2.4 % and
Tulla Interior - Main Floor 5.5 %: black closed roofs cover their rooms, though the table said `pass` for both. Settled in the next section.

## Rooms under closed roofs (ARC-RENDER-6765)

Five town maps are drawn from an interior map that has roofs. The maps store every roof block closed (no fill bit in any sector file), so the original's tiles that show rooms were taken without the roofs, not under opened ones. Each of the five was rendered both ways and compared with the original (2026-12-30):

| Town map | Original shows | Lost pixels, roofs closed | Lost pixels, roofs off | Drawn with |
| --- | --- | ---: | ---: | --- |
| Bates Mansion Lev 2 (38) | the rooms | 97.6 % | 0.4 % | roofs off |
| Tulla Interior - Main Floor (96) | the rooms | 94.5 % | 0.2 % | roofs off |
| Caladon Mafia Underground (86) | the closed roof | 0 % | 100 % | roofs closed |
| Tulla Interior - Simeons Hallway (97) | the same pixels either way, and with the roofs off 1,886 pixels the original does not draw (3 with them closed) | 0 % | 0 % | roofs closed |
| Tulla Interior - Simeons Chamber (98) | no difference: no roof lies in the picture | 0.4 % | 0.4 % | roofs closed |

(The two 90 % numbers are the installed tiles of ARC-RENDER-3179, counted by ARC-UI-6762.) `ROOFS_OFF_TOWNS` in `town_render.py` names the first two; the plan writes `"roofs"` into the capture job and `TerrainViewerTownCapture` then draws no roof and covers no room. `--roofs closed|off` overrides it for a comparison.
The other 109 town maps are drawn from maps whose capture is unchanged. With the roofs off, the mean colour of the original's drawn pixels is within 0.6 of 255 per channel in both towns, and the picture lies on the original's pixel for pixel (error 2.1 and 1.7, over 10 at a shift of one pixel).

**The check.** `compare_original` now also counts the original's drawn pixels that ours leaves black (`lost_share`); over `LOST_LIMIT` (2 %) `stitch` stops with `FAIL: lost pixels` and `all` records `lost-fail`. The other 112 towns are under the limit by the count of ARC-UI-6762 on the installed tiles.

## World map: one picture, non-generative upscale (AC3)

**Method.** The 64 tiles of 250 × 250 (row-major 8 × 8) are joined into one 2000 × 2000 picture and upscaled x4 (8000 × 8000) with
`realesrgan-ncnn-vulkan` (already the project's tool, [HD upscale research](hd-upscale-research.md)), three models, plus a Lanczos x4 baseline. The
result is downscaled back to 2000 × 2000 (box) and compared with the original: mean absolute error, SSIM on luma, and a Canny edge check of the
outlines (coast, river, road, mountain line, text) with precision, recall and F1 at 1 and 2 pixels of tolerance (the Lanczos row is the practical
ceiling of a pure resampler, so a model is judged by how close it gets to it).

| Model (x4) | Time for 8000 × 8000 | MAE | SSIM | Edge precision / recall (1 px) | Edge F1 (1 px / 2 px) |
| --- | ---: | ---: | ---: | --- | --- |
| Lanczos (baseline, not a model) | seconds | 4.16 | 0.973 | 0.984 / 0.946 | 0.965 / 0.991 |
| `realesr-animevideov3` | 24 s | 7.17 | 0.952 | 0.971 / 0.921 | **0.945 / 0.982** |
| `realesrgan-x4plus` | 96 s | 10.43 | 0.832 | 0.956 / 0.797 | 0.869 / 0.933 |
| `realesrgan-x4plus-anime` | 58 s | 12.93 | 0.690 | 0.974 / 0.550 | 0.703 / 0.772 |

Every column but the time (taken from ARC-RES-2992) is printed by one command, about 10 s for the four pictures:

```text
python3 -B tools/hd_pack/world_map_upscale.py outline --original WorldMap_full_2000x2000.png \
  --candidate lanczos=up_lanczos.png --candidate animevideov3=up_realesr-animevideov3.png \
  --candidate x4plus=up_realesrgan-x4plus.png --candidate x4plus-anime=up_realesrgan-x4plus-anime.png
```

The pictures are local only. The joined map (`inbox/world-map-arts/worldmap-assembled/`) is since 2027-01-01 in an archive on the owner's external disk
([ARC-DEV-6985](../workflow/local-data.md#what-was-moved)); it is made again by joining the 64 tiles of the installed game as in **Method** above (no script in git does it). The upscales of ARC-RES-2992 are under `local/res2992/world/`
(a missing one is made again with `realesrgan-ncnn-vulkan -i MAP -o OUT -n MODEL -s 4 -t 250 -f png`).

**Numbers replaced on 2026-12-24 (ARC-DEV-3080, [#3080](https://github.com/Simarglok/arcanum-steamwoven/issues/3080)).** The outline script of ARC-RES-2992 was lost and its Canny
thresholds were never written down, so its outline numbers cannot be made again. The rebuilt check (Canny 40/100, step 4 of the recipe below) was run on the same upscaled files: MAE and SSIM agree with
the first table (within 0.1 and 0.002), the outline numbers of the three models do not. The old F1 at 1 px / 2 px was 0.964 / 0.973 for Lanczos, 0.918 / 0.943 for `animevideov3`, 0.801 / 0.833 for `x4plus`
and 0.804 / 0.831 for `x4plus-anime`. The thresholds were set in ARC-RENDER-3065 on the Lanczos row only, so its F1 at 1 px agrees by construction;
they were not changed here to fit the model rows. Both checks put Lanczos first and `animevideov3` as the best model; the two x4plus
models were level in the old check and are apart in this one, so the size of an outline difference depends on the check.
The run used Python 3.14.6, opencv-python-headless 5.0.0, numpy 2.5.5 and Pillow 13.0.0.

**Reading, by eye on the crops (coast with trees, the Grey Mountains ridge, the "Stonewall Range" label; the owner has the composite).**

- `animevideov3` keeps the paper tone and the ink colours, makes lettering and line work crisp, and keeps shapes where they were. It makes the canvas
  grain of the parchment somewhat more visible.
- `x4plus` turns the canvas grain into a regular grid pattern and loses part of the fine strokes (recall 0.80).
- `x4plus-anime` washes the colours out and draws horizontal streaks over the ground; it is not usable.
- Lanczos is the faithful but soft baseline: it only reproduces the original softness at x4.

The honest reading is that this model **sharpens line work and lettering and is the best of the models tried, but its outline fidelity (F1 0.945) is below
that of plain resampling (0.965)**: about 8 % of the original's edge pixels have no result edge within one pixel, and about 3 % of the result's edge pixels have no
original edge nearby. All three models are Real-ESRGAN networks (GAN-trained super-resolution, no text prompt); no model from another family was run. Whether this matters is the
owner's look at the crops, not a number; a route or marker overlay is drawn by code on the map, so the outline movement only shows against the
picture itself. A low-strength re-detail pass was **not** tested (the owner ruled out generators for the base picture).

**`Map_Zoomed` (365 × 365, continent view).** The original `Map_Zoomed` agrees with a plain downscale of the 2000 × 2000 map (mean error 6.9 with a box
filter, 5.2 with Lanczos). The same downscale of the upscaled picture gives 7.1 (box), so deriving it from the big picture keeps the two views
consistent as well as the original does. The original scales a `Map_Zoomed` of another size to its 365 rectangle (ledger row WM53), but our viewer draws the texture at its
own size and keeps 365 constants for the dots and the hover box (`AreaWorldMapArt.cs`, `AreaWorldMapArtView.cs`), so a larger `Map_Zoomed` (x4 = 1460 × 1460) needs a
draw-to-rectangle change ([#3079](https://github.com/Simarglok/arcanum-steamwoven/issues/3079), done: the texture of a tile or of `Map_Zoomed` keeps the bitmap's own size, 250 or 365, and draws the pack's picture into that rectangle, so the dots, the hover box and the clicks stay in the original's coordinates; [format](../formats/hd-pack.md#world-map-entries-arc-render-3079)); the black margins of 68 pixels are added by the window.

**Cut back.** The 8000 × 8000 picture was cut into 64 tiles of 1000 × 1000 (about 112 MB as PNG for the whole set; the single 8000 × 8000 picture is 164 MB as PNG); the cut took
6 s. A single large picture is equally possible; the tile split only follows the original's file layout.

**Recipe chosen by the owner (2026-11-21, ARC-RENDER-3065): "Blend A", an edge-masked blend of `realesr-animevideov3` and Lanczos.** The plain network
turns the canvas weave of the parchment into a grid and the plain Lanczos picture is soft, so the picture takes the network only on strong ink lines and
lettering and Lanczos everywhere else (still non-generative: a super-resolution network and a resampler, no text prompt). Plain `animevideov3` and the wider
mask ("Blend B") are dropped; plain Lanczos is the fallback. The recipe is the script [`tools/hd_pack/world_map_upscale.py`](../../tools/hd_pack/world_map_upscale.py)
(`blend`, `cut` and `outline` commands; needs numpy, opencv-python-headless and Pillow; tests `python3 -B -m unittest tools.hd_pack.test_world_map_upscale`):

1. The 2000 x 2000 map is upscaled x4 with `realesrgan-ncnn-vulkan -n realesr-animevideov3 -s 4 -t 250` (the network picture) and with Pillow's Lanczos (the baseline).
2. The mask is made on the original: Gaussian blur sigma 1.0, Canny 100/200, edge components under 30 pixels dropped (paper grain), dilation by an ellipse of radius 2
   original pixels, Gaussian feather sigma 1.2 original pixels, then cubic resize to 8000 x 8000. About 27 % of the picture is covered (measured on the owner's local map; the thickness gate of the final recipe below narrows this to about 14 %).
3. Result = mask x network + (1 - mask) x Lanczos, per channel, rounded.
4. Outline check (rebuilt, the script of ARC-RES-2992 was lost, [#3080](https://github.com/Simarglok/arcanum-steamwoven/issues/3080)): the candidate is box-downscaled back to
   2000 x 2000 and compared with the original; Canny 40/100 (chosen in ARC-RENDER-3065 so that Lanczos gives F1 0.965, close to the 0.964 of the lost script), tolerance as an elliptical dilation of radius 1 and 2
   (a plus-shaped 3 x 3 and a 5 x 5 disc, so a diagonal step of one pixel is outside tolerance 1).

| Picture (x4) | MAE | Edge precision / recall (1 px) | Edge F1 (1 px / 2 px) |
| --- | ---: | --- | --- |
| Lanczos | 4.16 | 0.984 / 0.946 | 0.965 / 0.991 |
| `animevideov3` plain | 7.17 | 0.971 / 0.921 | 0.945 / 0.982 |
| **Blend A (chosen)** | 5.07 | 0.982 / 0.940 | **0.960 / 0.989** |
| Blend B (wider mask, dropped) | 5.37 | 0.982 / 0.933 | 0.957 / 0.987 |

The models table above was measured with the same check, so the two tables compare directly. Seams: the
fine canvas weave has the same strength in the blend's transition band as in plain Lanczos (ratio of the weave to the far field 0.93 against 0.92 for Lanczos), so no
step in the texture was measured at the mask border; Blend A and Lanczos were also compared at the display scales 0.9 (4K) and 0.6 (1440p) of the x4 texture.

**Sea-hatching fix and the final picture (owner review 2026-11-21 and 2026-11-24, ARC-RENDER-3065).** The owner's look at the 0.9 crops found one defect in Blend A: the dense grey
hatching of the sea beside the coasts (strokes 1 to 2 pixels wide) is caught by the mask as edges, and the network turns it into thick black-and-white blotches
(the `Lanczos` picture keeps it as soft grey hatching). What was tried, each judged by eye on four hatching crops and by the numbers below:

- A mask gate on dark ink (a pixel counts only near luma below 90): not enough, the hatching has dark strokes too.
- A limit on the network's move from Lanczos, `L + clamp(V - L, -k, k)`, and a local min/max limiter: the blotches are inside both limits; only a tiny `k` removes them, and then the gain is gone.
- **Back-projection onto the original** (option "Q"): after the blend, the original minus the box downscale of the picture is added back (bicubic), once. The picture then agrees
  with the original at its own resolution; the thick blotches shrink to fine strokes. Back-projecting only the network picture (option "P") gave the same look on the crops and leaves
  flat paper exactly Lanczos, but a lower outline score (below).
- At the display scale 0.9 (4K) the owner chose Q, with the condition that thin light halos around the hatching strokes would send dense hatching to Lanczos. They are visible.
  Rather than detecting hatching zones (a hatching detector on orientation, saturation or network deviation also took tree shadows, frames and the compass, or missed the enclosed straits),
  the mask itself was changed: **the network counts only near thick dark ink**. A pixel is a core when it is dark (luma below 100) and at least 1.5 original pixels from a non-dark pixel (a stroke about 3 pixels
  wide or more); the mask is the old edge mask times the dilated cores (radius 3, feather sigma 1.0). Shoreline, trees, mountains and the stems of lettering are cores; the 1 to 2 pixel sea hatching, thin roads and grid lines are not, so they stay Lanczos
  without a zone map.

**The final recipe is Blend A with the thickness gate and one back-projection (`world_map_upscale.py blend`).** Measured on the owner's map with the script (the canvas column is new and uses the mask of the final recipe for its flat zone, so Blend A reads 1.16 here):

| Picture (x4) | MAE | Edge F1 (1 px / 2 px) | Blotch pixels (luma more than 60 from Lanczos) | Canvas strength vs Lanczos |
| --- | ---: | --- | ---: | ---: |
| Lanczos | 4.16 | 0.965 / 0.991 | 0 | 1.00 |
| `animevideov3` plain | 7.17 | 0.945 / 0.982 | not measured | 1.36 |
| Blend A (before the fix) | 5.07 | 0.960 / 0.989 | 0.35 % | 1.16 |
| Q: Blend A, back-projected | 1.86 | 0.986 / 0.997 | 0.12 % | 1.26 |
| **Final: Q with the thickness gate** | **1.77** | **0.986 / 0.997** | **0.03 %** | 1.20 |

The canvas strength is the high-pass energy of flat paper and water (the mask is 0 there) over that of Lanczos; the original drawn at x4 with nearest pixels reads 1.27 and with bicubic 0.95, so the final
picture is not stronger than the original's own canvas. Outline gates of the owner's decision: edge F1 at 1 px above the Lanczos baseline (0.986 against 0.965, met), canvas not stronger than the original (met), MAE next to the earlier rows (above; the SSIM column exists only in the first model table).
Lanczos stays the fallback. Cost of the fix: thin ornaments and hairline serifs of lettering get less of the network (mask coverage 0.136 against 0.27), the compass rose is softer than in Blend A; the lettering and coasts are as crisp as in Q.

The 8000 x 8000 picture is cut by `world_map_upscale.py cut` into the 64 tiles `smallmapchunks001.png` .. `064.png` (1000 x 1000, row-major) and `map_zoomed.png` (1460 x 1460, Lanczos from the whole picture), with a `SHA256SUMS.txt`; `hd_pack.py maps-plan`, `stage` and `apply --add-new` put them into the installed pack
([workflow](../workflow/hd-pack.md#world-map-pictures-arc-render-3079)); installed 2026-11-24 (backup `ARC-UI-3065-c3bc53185579`, `verify --deep` 7141 entries, 0 problems).

Not tested after the fix: a further free model (only the three bundled with the project's `realesrgan-ncnn-vulkan` were run; the project has no other
super-resolution tool installed), x2 or x3 variants, test-time augmentation, a comparison on the owner's 4K screen against the stopgap of
[#2993](https://github.com/Simarglok/arcanum-steamwoven/issues/2993) (a 1:1 draw of the original tiles; the owner's look on the 4K screen moved to [#3154](https://github.com/Simarglok/arcanum-steamwoven/issues/3154), which removes that stopgap; done in ARC-UI-3154: with a redraw for every tile in the pack the map view draws at the composition's scale, otherwise the stopgap stays).

## Recommendation (AC4)

1. **Town maps: render with our engine.** The tiles are a pure render, so a larger one is a render at a larger scale, not a redraw; no generator is
   involved. Start with 0.5 and decide 1.0 after the owner's look at one town; keep the `.tmi` layout and the fog and marker logic unchanged and carry
   the scale in the pack entry. Ship it as a follow-up task (#2952 was decided on 2026-11-21).
2. **World map: Blend A (the edge-masked blend above), the tile split and the derived `Map_Zoomed`**, picked by the owner on the crops (2026-11-21); plain Lanczos is the
   fallback, the original pixels stay the stopgap of #2993. Do not use the `x4plus` models. A re-detail pass stays an option only if
   the outline check still passes. The pack loader for the kinds `worldmap` and `map-zoomed` and the draw of `Map_Zoomed` into its rectangle: [#3079](https://github.com/Simarglok/arcanum-steamwoven/issues/3079) (done, ARC-RENDER-3079).
3. **Both** are local derived bitmaps of the player's own installation: never in git or distributed ([content rules](../../AGENTS.md#implementation-and-evidence)); the pack holds
   them.

## Questions handed to #2952 (the entry kind for bitmaps; approved)

Approved as written by the owner on 2026-11-21 ([decisions](../architecture/decisions.md)); slides and splash are outside this note and stay out of HD for now (2026-11-24).

- A kind for one-per-file bitmaps `worldmap` (64 tiles named as in the original, any size multiple of 250 and an integer ratio recorded) and
  `map-zoomed` (one picture), so the loader draws them at their own size.
- A kind for town-map tiles keyed by `(module, town, tile index)` with a recorded scale (0.5 or 1.0), the `.tmi` layout staying with the original;
  24-bit PNG tiles are allowed (8-bit with a palette is not needed).
- A pack may be built by the owner's machine only (the existing rule); the render of the town maps is a build step like the HD font.

## Local evidence (not in git)

`local/res2992/world/` holds the three upscales, the Lanczos baseline, the 64 cut tiles, the crops and the outline script; `local/res2992/town/` holds the
stitched 0.25 renders, the capture seam source, the registration and metric scripts and the composites. The probe seam and its hook were removed from
the working tree before this commit.
