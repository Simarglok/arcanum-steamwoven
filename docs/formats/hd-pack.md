# HD pack and recipe format (ARC-DATA-014)

Status: **format, Godot-free reader, import and device budget, with synthetic tests.**
Code: [`src/Arcanum.Data/Hd`](../../src/Arcanum.Data/Hd); tests:
[`tests/Arcanum.Data.Tests/Hd`](../../tests/Arcanum.Data.Tests/Hd). Nothing here draws
an HD frame: binding textures, caches and the HUD are the viewer's
([ARC-RENDER-014](../rendering/terrain-viewer.md#hd-render-path-arc-render-014)), the setting, toggle and
active pack choice the viewer's too ([ARC-UI-006](../rendering/terrain-viewer.md#visual-profile-setting-and-toggle-arc-ui-006)), the build tool (`./arcanum hd-build` / `hd-import`) is ARC-DEV-003.
Interface art entries (slice kind `interface`, ARC-DEV-242) are [below](#interface-art-arc-dev-242); the viewer draws them since ARC-UI-089 ([terrain viewer](../rendering/terrain-viewer.md#visual-profile-setting-and-toggle-arc-ui-006)). Terrain chunk entries are bound since ARC-RENDER-016 (`ResolveTerrainChunk`). The rules this
format serves are in the [HD presentation contract](../rendering/hd-presentation-contract.md)
(ARC-RENDER-013, with its ARC-DATA-014 and ARC-RENDER-016 amendments).

Owner decisions it follows (2026-10-16, [decisions](../architecture/decisions.md), HD
pack): the pack is a separate local directory outside the repository and is not
distributed; it is obtained either by building it on the device from a recipe or by
importing a ready pack built on another device. After the owner rejected the measured
plain upscales (the edge kept its steps), the direction became "1 + 3": a **4×
soft-edge** pack as the base, and a generative experiment (ARC-RES-038). So scale and
alpha mode are recipe fields, 4× with soft alpha is the default shape, 2× stays
supported, and the method is **not** fixed by the format.

Nothing original or derived enters git: no ART pixels, HD frames, model weights,
adapters trained on Arcanum art, screenshots or real manifests. Tests generate synthetic
frames in temporary directories.

Operating the installed pack (staging, diff-only update, backup, rollback, iCloud copy) is
[`docs/workflow/hd-pack.md`](../workflow/hd-pack.md).

## Pack directory

```text
<pack>/
  manifest.json        identity, review, recipe pin, build record, entries
  recipe.json          the recipe it was built from (any name, pinned by hash)
  frames/…/*.png       one 8-bit RGBA PNG per entry (any layout under the rules below);
                       in a pack of version 2 also *.webp, and one file for several entries
```

A pack is **portable**: pictures (PNG, in [version 2](#version-2-the-form-for-other-devices) also WebP) and JSON only, every path inside is relative, and nothing
names a user folder, an OS or a GPU path. The same directory works after being copied to
macOS, Linux/SteamOS or Windows, onto a case-sensitive or case-insensitive file system.
Paths (`file`, `recipe.file`) are lowercase ASCII segments `[a-z0-9_-]` with inner dots,
joined by `/`, 1..8 segments, each at most 64 and the whole at most 200 characters; no
`.`/`..`, no leading or trailing dot, no backslash, drive or absolute form, no Windows
device name (`con`, `prn`, `aux`, `nul`, `com0-9`, `lpt0-9`); entries end in `.png`
(version 2: or `.webp`), the recipe in `.json`. A file or any directory below the pack root that is a symbolic
link (or a Windows junction), dangling or not, is refused when read, so a pack cannot
reach outside itself; other reparse points such as cloud-sync placeholders are ordinary
files. Every pack file must be a non-empty regular file: an empty file, a FIFO or a device
(which report length 0) is refused as unreadable without being opened. JSON files are UTF-8 without a byte-order mark; text that is not valid UTF-8 or
holds an unpaired surrogate makes the file malformed.

**Layout convention (ARC-DEV-376).** The reader reads every `file` as the manifest gives it and ignores unlisted files, so how a pack is laid out is
not part of the format. The player's local interface pack keeps `interface/<screen>/<kind>/<art>-f<NNN>.png` with a `layout-map.tsv`, `INDEX.md` and
`index.tsv` at its root; the rules, the map and the tool commands that keep it are in [`docs/workflow/hd-pack.md`](../workflow/hd-pack.md#pack-layout-arc-dev-376).

**Optimized textures (ARC-DEV-376).** A device-local cache of mipmapped textures, named by each PNG's SHA-256, sits beside the game's data and never inside
a pack; it is not part of the format ([workflow](../workflow/hd-pack.md#optimized-textures-arc-dev-376)). `HdPack.SpriteFileSha256`, `CheckPrepared`,
`DecodeFrame` and `InterfaceSprites` are the calls it uses.

Where packs live (discovery, `HdPack.Discover`): a **collection** is a folder whose
subdirectories are packs (the game's own pack folder, e.g. `user://hd-packs/`, or
`local/hd-packs/` in a checkout, which git ignores); a **pack location** is one pack
directory the user chose anywhere (an external drive, a shared folder). Hidden
subdirectories (leading `.`) are skipped; at most 64 packs per collection are opened
(option). Each listed pack carries its own open result, so one broken pack hides
nothing. One pack is active at a time; the viewer chooses it (ARC-UI-006): `ARC_HD_PACK`, else the
first pack that opened and is not rejected in `user://hd-packs/` and, in a source run, the checkout's
`local/hd-packs/`.

### Widescreen main-menu art

The viewer uses an optional `main-menu-16x9.png` at the root of the active pack when HD interface art is on. The file sits
outside the sprite manifest. It is an opaque, non-interlaced 8-bit RGBA PNG with a 16:9 header, up to 3840 × 2160 and 40 MiB.
Its middle 75 percent of width registers with the original 800 × 600 menu frame. The viewer draws it behind the labels on the
same transform, in every layout (the Steamwoven one included), and a window narrower than 16:9 crops its sides. It backs every
menu window that draws the table scene (main menu, Single Player, New Game and the in-play menus; ARC-DEV-344); the options
window and the other windows keep their own art. With HD interface art off, or with a missing or unusable file, the menu draws
its normal 4:3 art (ARC-UI-122; retired by ARC-UI-3003 and restored by [ARC-UI-3483](https://github.com/Simarglok/arcanum-steamwoven/issues/3483)). Keep the source and the
generated art on the player's device.

### Start-up loading pictures

With HD interface art on, the [start-up loading picture](../research/startup-loading-picture.md) of the original,
`art\splash\<name>.bmp`, is drawn from the optional file `splash/<name>-16x9.png` of the active pack (the installed
game's names are `splash1`, `splash2` and `splash3`; ARC-UI-3501). Like the main-menu picture it sits outside the
manifest and is an opaque, non-interlaced 8-bit RGBA PNG with a 16:9 header, up to 3840 × 2160 and 40 MiB. The viewer
draws it centred on black and fitted to the window: a 16:10 window is padded above and below, a wider one at the sides.
A missing or refused file, a rejected pack or HD off leaves the original picture. The file is bound to the picture's
name only, so a modification that replaces a bitmap of that name still shows the pack's picture under HD. Pack
readiness counts the three installed names when the folder has them.

## manifest.json

```json
{
  "schema": 1,
  "kind": "arcanum-steamwoven-hd-pack",
  "id": "crash-site-bodies-4x",
  "scale": 4,
  "review": "unreviewed",
  "recipe": { "file": "recipe.json", "sha256": "<64 hex>" },
  "build": { "builder": "arcanum hd-build", "builderVersion": "1", "createdUtc": "2026-10-16T12:00:00Z",
             "gpu": "Apple M4 Pro", "os": "macOS 27" },
  "entries": [
    { "kind": "sprite", "file": "frames/0000.png", "sha256": "<png sha256>", "bytes": 12345,
      "slice": "crash-site-exterior-bodies",
      "art": { "sha256": "<ART payload sha256>", "view": 40960, "nameSha256": "<ART name sha256>" },
      "group": 0, "frame": 0, "palette": 0,
      "legacy": { "width": 64, "height": 47, "rgbaSha256": "<Legacy RGBA sha256>" },
      "review": "unreviewed" }
  ]
}
```

Every object has exactly its listed properties: an unknown or duplicate property, a
non-integer number, or a string outside its pattern refuses the pack. `schema` is 1, or 2
for the form below; a later incompatible format raises it, and a reader refuses a number it
does not know (`UnsupportedSchema`).

### Version 2: the form for other devices

The pack on the owner's Mac is the source: PNG, `schema` 1, one file per entry. It is never replaced by a compressed one (owner decision 2027-01-01). `schema` 2 is the smaller form of
the same pack for the archive and the devices that install it. It differs in three things only:

- an entry's `file` may end in `.webp` and is then a [WebP picture](#webp-pictures-version-2), lossless or lossy; PNG entries may stand beside it;
- several entries may name one `file` when their `sha256`, `bytes` and the width and height of `legacy` are equal (else `DuplicateFile`). Each entry keeps its own key, Legacy hash
  and review mark and is bound by itself. An import copies such a file once, a check reads it once, the optimized texture cache has one texture for it (it is named by the hash), and a
  town map has one texture for the tiles that share a file and have the same Legacy pixels (`HdPack.SharedFile`);
- the [main-menu picture](#widescreen-main-menu-art) and the [start-up pictures](#start-up-loading-pictures) may be `.webp` under the same name; the PNG goes first when both are there.

A game from before version 2 refuses such a pack (`UnsupportedSchema`) and the [archive](#archive-of-the-installed-hd-arc-dev-6660) that carries it. Version 1 keeps its rules: a `.webp`
file is `InvalidPath` and a repeated file `DuplicateFile`. The tools of `tools/hd_pack` change the PNG source only and refuse a pack of version 2; `./arcanum hd-archive` writes version 2
from it ([the small form](../workflow/hd-pack.md#the-small-form-arc-dev-7069)).

| Field | Rule |
| --- | --- |
| `id` | `[a-z0-9][a-z0-9_-]{0,63}`; the import directory name |
| `scale` | integer N; accepted by default: 2 and 4 (`HdPackOptions.Scales`); must equal the recipe's |
| `review` | `unreviewed` / `approved` / `rejected` (pack); per entry the same (written by the ARC-RENDER-015 review, below) |
| `recipe` | relative path and SHA-256 of the recipe file, which must parse |
| `build` | printable ASCII labels, 1..128 characters, no `/` or `\` (so no local path can hide in them); `createdUtc` exactly `yyyy-MM-ddTHH:mm:ssZ`; `gpu` is recorded because outputs depend on it (ARC-RES-033) |
| `entries` | 0..400,000 (option); each `file` used once (version 2: [shared files](#version-2-the-form-for-other-devices)); each sprite key once; each terrain chunk (slice, x, y) once |

**Identity.** `HdPackIdentity` = (`id`, `scale`, SHA-256 of the `manifest.json` bytes).
The manifest pins every file by hash, so the identity covers the whole pack. A rebuild,
even of the same recipe on another GPU, and any review mark are a new identity, and HD
caches keyed by it reload. A copy (import) keeps the identity.

### Sprite entries: the portable frame key

**Dormant (ARC-RENDER-2175, owner decision 2026-11-15).** HD graphics means fonts, interface and light only: the viewer does not bind a pack's `sprite` or terrain-chunk entries under the HD option (every world frame draws Legacy as `WorldDormant`), and the pack builder for them (ARC-DEV-003) is deferred. The format, the reader, the identity oracle and this section stay in place for a later decision; the developer variable `ARC_HD_WORLD_SPRITES=1` runs the old path for a manual run on a sprite pack and makes the `hd` smoke skip its gate check (the toggle smokes and self-tests open the gate in code).

An HD frame is bound to the **install-independent part** of the ARC-RENDER-013 frame key
(`HdSpriteKey`):

| Part | From `AreaFrameKey` / `AreaVisualRecord` |
| --- | --- |
| `art.sha256` | `PayloadSha256`: SHA-256 of the whole ART entry after resource precedence (ARC-DATA-011) |
| `art.view` | `ViewLength`: decoded bytes the frame is read from (132..2³¹−1); since ARC-DATA-036 the ART's own extent for every AREA visual: bytes after the last frame are excluded (a pack built from map-mode frames before it misses the few frames of such an ART, which draw Legacy). A frame decoded outside the owner (`HdFrameQueries.ArtIdentity`) still uses the whole entry |
| `group` | physical group (0..7) |
| `frame` | frame (0..4095) |
| `palette` | **effective** palette slot (0..3): an HD frame is built from the RGBA of its own slot (ARC-RES-033) |
| `alpha` | optional, only `"masked"` (ARC-UI-113), only in a slice whose kinds include `interface`: the alpha check is the `masked` rule, not the slice's mode |

The DAT source role, ordinal, offset, flags and sizes of `AreaEntryIdentity` are left out
on purpose: they describe where the bytes sit in one installation, not what they are. The
checks bind the entry to this device's Legacy frame:

- `legacy.width`, `legacy.height`, `legacy.rgbaSha256`: the decoded Legacy frame
  (`AreaVisualRecord.RgbaSha256`) must be identical, or the frame is `SourceMismatch`.
- `art.nameSha256`: `AreaEntryIdentity.NameSha256` (SHA-256 of the raw entry name bytes).
  It only classifies a miss: a key the pack lacks whose ART name the pack knows from
  **other** ART bytes is `SourceMismatch` (a mod or another game version replaced the
  ART); anything else, including another frame of an ART the pack has, is
  `FrameMissing`.

### Terrain chunk entries

```json
{ "kind": "terrainChunk", "file": "chunks/4_1.png", "sha256": "…", "bytes": 1, "slice": "ground",
  "chunk": { "x": 4, "y": 1, "size": 512, "padding": 32 },
  "tiles": ["<Legacy RGBA sha256 of each composed tile/facade frame, in plan order>"],
  "legacy": { "width": 512, "height": 512, "rgbaSha256": "<composed level-0 chunk>" },
  "review": "unreviewed" }
```

Terrain is upscaled as composed 512-pixel chunks with neighbour padding, never tile by
tile (ARC-RES-033). An entry is parsed, validated (size equal to the recipe's
`terrain.chunkSize`, padding equal to its `terrain.padding` ≥ 32, legacy size equal to the
chunk, 1..4,096 tile hashes, slice selecting `terrainChunk`) and integrity-checked like a
sprite. The file is exactly `scale · size` square: the padding is neighbour context used
while building and cropped away, never stored.

**Binding a chunk (ARC-RENDER-016).** The viewer asks `HdPack.ResolveTerrainChunk` with an
`HdSpriteQuery` made by `HdSpriteQuery.ForTerrainChunk`: chunk coordinates as
`AreaTerrainChunks` numbers them in the map's chart, the SHA-256 of the composed level-0
Legacy chunk (transparent where no tile is drawn) and `HdChunkKey.TilesDigest` of the
`tiles` list (the SHA-256 of the lowercase hex hashes, each followed by a line feed). The
`chunk.x`/`chunk.y` pair is unique per slice only, so one pack can hold the chunks of two
maps in two slices (for example `exterior-ground` and `cave-ground`): candidates at the
coordinates are matched by composed Legacy frame and tile digest. No entry at those
coordinates is `FrameMissing`; entries there that all differ are `SourceMismatch` (a mod or
another version changed a tile); then the entry's review mark, file, PNG, size and alpha
checks apply as for a frame, against the composed chunk's binary alpha.

## Frame files

One PNG per entry in exactly one profile (`HdPng`): 8-bit RGBA (colour type 6), deflate,
filter method 0 with any of the five row filters, no interlace, IDAT chunks consecutive,
IEND last with nothing after it, every CRC correct, a valid zlib header, inflated data of
exactly the image size and a matching Adler-32 (the deflate framing itself is not
checked beyond what .NET's inflater reports; the file hash covers the bytes).
Ancillary chunks are skipped; any other critical chunk, PLTE included, is unsupported. The decoder refuses an image above
the pixel limit before inflating it and requires the inflated data to be exactly
`h·(1 + 4w)` bytes. `HdPng.EncodeRgba` writes this profile deterministically.

### WebP pictures (version 2)

One still picture per file, lossy (VP8, with its alpha beside it) or lossless (VP8L). `HdWebp.ReadHeader` checks the head before anything is allocated for the picture, because the
decoder takes its sizes from the same untrusted bytes:

- the RIFF size is the file's size, and the chunks fill the file exactly;
- the file holds one `VP8L` or one `VP8 ` chunk, or a `VP8X` canvas followed by an optional `ALPH` and that picture. An animation, a colour profile, EXIF or XMP data, any other chunk and
  anything after the picture are refused (`WebpUnsupported`);
- a lossy picture is one shown key frame without scaling, and its alpha is there exactly when the canvas says so;
- the canvas and the picture have the same size, and that size is exactly `N·w × N·h` and within the pixel limit.

Only then the decoder runs, and it must give exactly the pixels of that size, else the frame is `WebpMalformed`. The alpha rules are those of a PNG, so a lossy picture needs lossless
alpha (`cwebp` keeps it so unless told otherwise), and a lossless one should be made with `-exact`, which also keeps the colour under clear pixels. A side is at most 16,383 pixels.

`Arcanum.Data` has no WebP decoder: the program gives one (`HdPackOptions.Webp`). The game gives the engine's own (`GodotWebp`, `Image.LoadWebpFromBuffer`), which is
[libwebp](https://chromium.googlesource.com/webm/libwebp), BSD 3-clause with Google's patent grant, already part of every Godot build, so no library is added. Without a decoder a pack of
version 2 still opens and can be checked and imported; its WebP frames are `WebpUnsupported` and draw Legacy.

Which kind for which picture (measured 2027-01-01 on the owner's Mac with the decoders of the game, one thread, read + SHA-256 + decode):

| Pictures | PNG | WebP lossless | WebP lossy, quality 95 |
| --- | --- | --- | --- |
| 400 town tiles of Ashbury, 256 × 128 | 196 ms, 10.6 MB | 116 ms, 7.3 MB | 315 ms, 6.9 MB |
| 12 world-map tiles, 1000 × 1000 | 425 ms, 21.3 MB | 181 ms, 14.7 MB | 172 ms, 3.7 MB |
| 8 full-screen pictures, 3200 × 2400 | 1,242 ms, 40.9 MB | 621 ms, 29.7 MB | 338 ms, 6.0 MB |

So town tiles are better lossless (lossy saves almost nothing on them and reads slower than PNG), and lossy is worth it for large pictures.

PNG and not raw RGBA, because the whole game is ~21 GB raw at 2× and ~84 GB at 4× for one
palette per ART (ARC-RES-033 census); packs can be partial and per slice, so early packs
hold only the frame keys a map uses.

## Binding a frame on this device

`HdPack.ResolveSprite(query, legacyRgba)` takes the portable key, the ART name hash and
this installation's decoded Legacy frame (its pixels must hash to the query; a
contradiction or a null field is a caller error and throws). It returns `Hd` with exactly
`N·w × N·h × 4` bytes or a per-frame refusal; it never throws for pack content and one
refusal changes no other frame. In order:

1. Pack review `rejected` → `PackRejected`.
2. Key absent → `SourceMismatch` or `FrameMissing` (above); Legacy size or RGBA hash
   differs → `SourceMismatch`; entry review `rejected` → `FrameRejected`.
3. `Invalid` with a reason: HD frame above the pixel limit (`TooLarge`, default 64 M
   pixels), file missing, unreadable or a link (`FileMissing`, `FileUnreadable`), size
   not the declared `bytes` (`FileSize`), SHA-256 differs (`HashMismatch`), not the PNG
   profile (`PngMalformed`, `PngUnsupported`), not exactly `N·w × N·h`
   (`SizeMismatch`), or the alpha check fails (`AlphaMismatch`). A WebP outside its profile or with damaged data is
   `WebpMalformed` or `WebpUnsupported`.

**Alpha check**, by the recipe's alpha mode, against this device's Legacy alpha (binary in
the original art):

- `soft` (default): every HD pixel with alpha > 0 lies within one Legacy texel of the
  Legacy silhouette (its parent texel or one of the 8 around it is opaque), and the HD
  mask (alpha ≥ 128) and the nearest-replicated Legacy mask have an intersection over
  union of at least the recipe's `minIoUPermille` (900..1000). The edge may soften and
  move by up to one Legacy texel; it may not grow blobs or lose shape.
- `legacy`: every HD texel has exactly its parent Legacy texel's alpha (hard edge; with
  it, HD coverage equals Legacy coverage pixel for pixel).
- `legacySmooth` (ARC-UI-111; no recipe fields, the IoU is fixed at 900 ‰): the Legacy silhouette with an anti-aliased edge.
  (1) An HD pixel whose parent texel and all in-frame 8 neighbours lie on one side of the Legacy mask (alpha ≥ 128) has exactly
  its parent's alpha, so there is no square background, no growth and no leak; only the pixels along the edge may take any
  alpha. (2) A single-texel hole or speck (at least two in-frame 4-neighbours, all on the other side of the mask) keeps its
  centre (the pixels within a quarter texel of the texel's centre) on its own side of 128, so holes and colour keys survive.
  (3) The HD mask and the nearest-replicated Legacy mask have an IoU of at least 900 ‰. Exact Legacy alpha also passes it.
- `masked` (ARC-UI-113; never a recipe or slice mode, only an **entry's** own `"alpha": "masked"`, see below): the owner's mask
  replaced the Legacy alpha, so the HD alpha may be smaller than the Legacy silhouette in any way, but no HD pixel has alpha > 0
  farther than one Legacy texel from it (its parent texel or one of the 8 around it is opaque). No IoU gate, no hole rule: the
  mask decides the shape. An entry without the field is checked by its slice's mode as before.

There is **no comparison with reference HD hashes**: cross-GPU bit-exactness of the
upscalers is not established (ARC-RES-033), so packs are checked for integrity and
against the installation, not for reproducing someone else's pixels.

## Review marks (ARC-RENDER-015)

`HdPackReview.Save(pack, marks, packReview)` writes approve/reject marks into
`manifest.json`; the [ART viewer](../project/components/Arcanum.Godot.md#hd-beforeafter-review-arc-render-015)
calls it for each mark. Only the `review` values change: every other property, value
and order is copied (compact JSON, non-ASCII and HTML-like characters unescaped). The
rewritten manifest is parsed as a pack and compared with the opened one (everything but
the marks equal) before it is written to a hidden `.manifest-review-<guid>.tmp` in the
pack directory and renamed over `manifest.json`. Nothing is written when the marks equal
the current ones (`Unchanged`), when `manifest.json` is no longer the bytes the pack was
opened from, checked before writing and again just before the rename (`Changed`), when it
is missing, unreadable or a link (`ManifestUnreadable`), when the rewritten manifest would
not open as the same pack (`Invalid`), or when the file system refuses (`WriteFailed`, the
old manifest stays). The new manifest takes the directory's default file permissions. A marked pack is a new identity; frame files are
never touched.

For review, `HdReviewComparison.Compare` decodes the Legacy frame from the entry's own
view, physical group, frame and palette of the given ART bytes and binds the HD frame as
`ResolveSprite` does, except that review marks do not refuse it and a failed alpha check
still returns the pixels (`AlphaMatches` false) so the reviewer sees what the game would
refuse. It reports `ArtMismatch`, `ViewOutOfRange`, `LegacyUndecodable`, `PaletteMismatch`
(the slot falls back) or `Refused` with the pack's reason. `HdReviewIndex` finds a pack
frame for a shown frame (the full view first, otherwise the same group/frame/palette under
another view of the same bytes), counts marks and steps in manifest order.

## Import of a pack built elsewhere

`HdPackImport.Import(source, collection, replace)`:

1. The source must open, and `VerifyIntegrity` must find every entry file present, of the
   declared size, with the declared SHA-256 and a PNG or WebP header of exactly `N·w × N·h`.
   Any problem refuses the import (`IntegrityFailed` with counts per reason); a damaged
   copy is never imported partly.
2. Only `manifest.json`, the recipe and the entry files are copied (other files in the
   source are ignored), each re-hashed while copying, into a hidden
   `<collection>/.import-<guid>/`, which is opened again and must have the same identity.
3. The staging directory is renamed to `<collection>/<id>`. An installed pack of that id
   is kept (`AlreadyExists`) unless `replace` is set, also when another import installed
   it in the meantime. With `replace`, an installed pack of the same identity that is
   intact is still kept (`AlreadyExists`; this also stops a pack reached through a link
   from replacing itself), while a damaged one is repaired. Otherwise the old pack is
   moved aside to a hidden `.replaced-<guid>`, replaced and deleted, and moved back if the
   rename fails. A source inside `<collection>/<id>` is always refused (`SourceInvalid`):
   by path before copying, and, for one reached through a link or a differently spelt
   path, by finding its manifest gone once the old pack moved aside, which moves the old
   pack straight back before anything is deleted. If even
   that fails, the result names the hidden directory that still holds it; such a
   directory is never removed automatically. A copy that is in place but does not open
   there is `InstalledButUnreadable`. Staging directories older than a day, left by an
   interrupted import, are removed at the next import.

The source is never modified (the copy reads each file once more and refuses one that
changed size or hash since the check). The installation is not consulted at import: frames are
checked against it when bound, so a pack imported onto a device with a modded or other
game version still works for every frame whose Legacy bytes match, and the rest draw
Legacy with a reason. It reads folders; the archive of a whole HD has [an installer of its own](#installing-the-archive-arc-dev-6658).

## recipe.json

A recipe says what to build and exactly how; it holds no pixels and no paths and may be
kept in the repository under MIT. Examples, all parsed by the tests (examples of methods
ARC-RES-033 measured or the format must hold, **not** defaults or recommendations):

- [`hd-recipe-x4plus-4x-soft.json`](examples/hd-recipe-x4plus-4x-soft.json): the decided
  shape, 4× with soft alpha (network, Real-ESRGAN x4plus at native 4×, colour bleed).
- [`hd-recipe-av3-2x.json`](examples/hd-recipe-av3-2x.json): 2× with the Legacy hard edge.
- [`hd-recipe-hq2x.json`](examples/hd-recipe-hq2x.json): an algorithm, no model.
- [`hd-recipe-generative-4x.json`](examples/hd-recipe-generative-4x.json): the
  provenance a generative pack records; every name and hash in it is a placeholder.

| Field | Rule |
| --- | --- |
| `schema`, `kind` | 1, `arcanum-steamwoven-hd-recipe` |
| `id` | as a pack id |
| `scale` | the pack scale N (accepted: 2, 4) |
| `slices` | 1..64 `{name, map, kinds}`; names unique; `map` an id resolved by the build; `kinds` from `player`, `critter`, `npc`, `scenery`, `container`, `item`, `wall`, `facade`, `tile`, `terrainChunk`, `interface` (ARC-DEV-242), no duplicates; optional `alpha` (the same object as the recipe's) is the slice's own policy and wins over the recipe's for that slice's entries. Which kinds a renderer binds is the contract's rule (characters and objects first) |
| `method` | below |
| `rgb` | optional colour preparation `{edgeExtend: 1..64, fill: "mean"}`: opaque colours bled into the transparent area, the rest the mean colour (stops the dark halo of networks) |
| `alpha` | `{mode: "soft", minIoUPermille: 900..1000}`, `{mode: "legacy"}` or `{mode: "legacySmooth"}` (the last two take no `minIoUPermille`; the gate for `legacySmooth` is fixed at the reader's default) |
| `terrain` | `{chunkSize: 512, padding: 32..256}`, present exactly when a slice selects `terrainChunk` |

`method.kind` decides which pins are required (others are refused):

| Kind | Required | Optional |
| --- | --- | --- |
| `network` | `tool`, `toolVersion`, `toolSha256`, `model`, `licence`, `modelFiles` (1..8 `{name, sha256}`), `nativeScale`, `downscale`, `tileSize` (1..4096, explicit), `tta` (must be `false`) | `parameters` |
| `generative` | `tool`, `toolVersion`, `model`, `licence`, `modelFiles` (base model, control models), `nativeScale`, `downscale` | `toolSha256`, `tileSize`, `adapters` (1..16 `{name, sha256, weight}`: LoRA and similar), `seed` (0..2⁶³−1), `prompt`, `negativePrompt` (1..4,000 UTF-16 code units, any language, line feeds and tabs allowed, no other control characters, so CR LF line ends are refused), `parameters` |
| `algorithm` | `tool`, `toolVersion`, `toolSha256`, `nativeScale`, `downscale` | `licence`, `parameters` |
| `external` | `tool`, `toolVersion`, `nativeScale`, `downscale` | `toolSha256`, `licence`, `parameters` |

- `nativeScale` equals `scale` with `downscale: "none"`, or is a multiple of it with
  `downscale: "box"` (an offline box downscale at build time, e.g. a 4× model for a 2×
  pack; never a runtime filter).
- Network tiles are explicit because automatic tiling depends on GPU memory and changes
  the output; the build refuses an input side larger than the tile (one tile per input),
  and TTA is off (ARC-RES-033). With a terrain section the tile must hold a padded chunk
  (`chunkSize + 2·padding`, at least 576).
- `parameters` are up to 32 `name: "value"` labels (`[a-z][A-Za-z0-9]{0,31}`, values
  printable ASCII without `/` or `\`) for anything else a method needs (sampler, steps,
  denoise, control strength, magnify method).
- Labels and file names never carry paths. Weights and adapters are never in the
  repository; an adapter trained on Arcanum art is derived from it and stays local like
  the pack. A model's own licence is the owner's check (`licence` is recorded, not
  judged).

## Interface art (ARC-DEV-242)

A slice of kind `interface` holds the HD redraws of interface ART (`art/interface/*.art`: panels, strips, buttons, gauges, icons). Its
entries are ordinary `sprite` entries; the key is built by `HdInterfaceKey` so the builder and the viewer agree without the DAT entry
fields:

| Part | Interface ART |
| --- | --- |
| `art.sha256`, `art.view` | SHA-256 and byte length of the **whole file** the content stack's winner holds (interface art is read whole, with trailing bytes allowed) |
| `art.nameSha256` | SHA-256 of the lowercase ASCII path `art/interface/<file>` (`HdInterfaceKey.Path`), not a DAT entry's raw name; a file name that already starts with `art/` is its own path (ARC-UI-3503: the default font `art/morph15font.art` of `tig.dat`) |
| `group`, `palette` | 0 and 0 (interface art draws palette slot 0) |
| `frame` | the frame number |

Interface art needs the `legacy` or the `legacySmooth` alpha mode (never `soft`: a soft alpha erases single-texel holes, ARC-RES-094).
`legacy` is the exact parent-texel alpha (holes, colour keys and the hard edge are the original's, which shows as 4-pixel steps on
every diagonal edge at 4×); `legacySmooth` (ARC-UI-111, what the importer writes) keeps the interior, holes and colour keys exact and
anti-aliases only the edge. A pack of soft-edged sprites and interface art therefore sets `"alpha":
{"mode":"legacySmooth"}` on the interface slice and keeps its recipe-level soft alpha for the rest; the check follows the entry's slice
(`HdPack.ResolveSprite`, review and integrity alike). A sprite entry may carry `"alpha": "masked"` (ARC-UI-113, the only value; a slice
without the `interface` kind refuses it, and an older reader refuses the pack): its alpha is then checked by the `masked` rule above
and not by the slice's mode. The importer writes it for frames given an `alphaMask` or `ellipse` (below), so a button keeps only its
circle and not the rim and corners of the original frame; every other entry is unchanged. One pack is active at a time, so the interface
slice lives in the pack that also holds the sprites. Example: [`hd-recipe-interface-redraw-4x.json`](examples/hd-recipe-interface-redraw-4x.json) (an interface-only
pack).

**Import of the owner's redraws** (`tools/hd-interface-import`, local files only, nothing derived enters git). The redraws come from
an external generator and are not registered to the original's pixels; the import registers and locks them (the U3 method of
ARC-RES-094, its note is PR #733):

```sh
./arcanum run --kind dotnet -- dotnet run --project tools/hd-interface-import -- --module "<game>/modules/Arcanum.dat" --plan PLAN.json --pack <pack dir> [--dry-run]
```

The plan (`HdInterfacePlan`, kind `arcanum-steamwoven-hd-interface-plan`) lists items; image paths are relative to the plan file:

| Item mode | Image | Steps |
| --- | --- | --- |
| `sheet` | a redraw of a sheet of Legacy frames side by side (`columns` for a grid; `pad` texels of bled border, grey between; any scale, aspect kept or free space around) | fit the whole sheet then each frame (NCC of the blurred luma, coarse to fine, scale and offset per axis), translation refinement against the Legacy silhouette, bicubic resample to the scale, lock (unless `"lock": false`), smooth Legacy alpha |
| `exact` | an image that already covers exactly one frame (a stitched strip) | resample, lock (unless `"lock": false`), smooth Legacy alpha |
| `ready` | one image per tile, already registered at exactly `scale·w × scale·h` | lock (unless `"lock": false`), smooth Legacy alpha |
| `ready` with `"coverage": true` | one coverage image per tile (ARC-DEV-361), grey, exactly `scale·w × scale·h` | none: the image is taken as it is (no lock, no Legacy alpha): red = green = blue = the image's grey, alpha 255 where the grey is above 0 and 0 elsewhere; refused when a texel is not grey or when ink lies farther than one Legacy texel from the Legacy glyph (the `masked` rule, checked at build); the frame is written with `"alpha": "masked"` |

**Font glyph frames (ARC-DEV-361).** The glyphs of a bitmap font (an interface ART of 225 frames, frame *n* is character *n* + 31) are ordinary
`interface` sprite entries keyed like any interface frame, with `"alpha": "masked"` and a coverage image as above: the HD frame of a glyph holds its
coverage in red, green and blue and alpha 255 on every ink texel, 0 elsewhere (a partial alpha would be scaled twice on the premultiplied
font canvas). No new entry field, slice kind or alpha mode exists; an older reader that knows `masked` binds them, one that does not refuses the pack, as
for ARC-UI-113. The viewer takes such an entry for a glyph of the **Coverage** text blend only ([viewer](../rendering/terrain-viewer.md)); a pack
with no font entry draws the Legacy text, and a glyph the pack leaves out (control-character placeholders, a frame whose trace vanished,
the coloured frame 0) draws its Legacy frame. The frames come from `tools/hd_font` ([HD font tracing](../workflow/hd-font.md)); the plan
for the importer is written by `hd_pack.py fonts-plan`, never by hand ([workflow](../workflow/hd-pack.md#traced-fonts-in-the-pack-arc-dev-361)).

**Alpha mask (ARC-UI-113).** Some original overlay buttons (`char_minus`, `char_plus`, `oldchar_*`, `char_htft*`, slider buttons) carry
pieces of the plate under them (a copper rim, black corners). The HD plate is redrawn separately, so the Legacy alpha of such a button
leaves a light square round it. A tile or a `derived` frame of any item mode may therefore name where its alpha comes from instead of
the Legacy alpha, with one of:

| Field | Meaning |
| --- | --- |
| `"alphaMask": "path.png"` | a grey PNG (white = keep, black = clear; a colour file takes the mean of its channels, an alpha channel is ignored; path relative to the plan file). Its size is the Legacy frame's `w × h`, smoothed like `legacySmooth` (a texel is kept at ≥ 128; the edge is the bilinear, one-HD-pixel ramp), or the HD frame's `scale·w × scale·h`, taken as the alpha itself |
| `"ellipse": [cx, cy, rx, ry]` | Legacy pixels from the frame's top-left corner (texel `x` covers `x..x+1`; the whole of a 19×19 frame is `[9.5, 9.5, 9.5, 9.5]`); the edge is anti-aliased at the HD resolution by 8×8 samples per HD pixel |

Giving both is an error. The mask only removes: a texel the Legacy frame leaves transparent stays transparent (an HD mask or an ellipse
is cut to the Legacy-opaque texels; a Legacy-size mask is intersected with them), and a mask that leaves nothing opaque is refused. A
partly covered edge pixel takes the colour of the nearest fully covered pixel within one Legacy texel, so the edge shows the button and
not what the redraw has beyond the circle. A `derived` frame without its own field takes its base tile's. The frame is written with
`"alpha": "masked"`; frames without a field are built exactly as before, so existing plans and packs work unchanged.

The **lock** pulls the redraw's luma, box-reduced to the Legacy grid over the opaque texels, back to the Legacy luma (four rounds)
and its low-frequency chroma to the Legacy chroma (two rounds), by bicubic-enlarged residuals; `coarse` > 0 blurs the corrections over
that many Legacy texels (the "c" variant). A `derived` frame (a button's other frames) is the redrawn tile plus the bicubic-enlarged
Legacy difference `frame − frame 0`, then locked (ARC-UI-117: `"lock": false` on an item of any mode skips the lock of every frame the item builds, derived frames included, so they stay the registered redraw plus the bicubic Legacy difference and keep the redraw's own tone; the default is `true`, and the fit, the Legacy difference and the alpha are the same). The alpha (ARC-UI-111) is the Legacy mask enlarged bilinearly and steepened to about one HD pixel: texels whose 3×3 Legacy
neighbourhood is uniform keep their parent's alpha, an axis-aligned edge stays as crisp as the original's, a staircase diagonal becomes
a one-pixel gradient, single-texel holes keep their centre. HD pixels near the edge whose parent is transparent take the nearest
opaque-parent colour (within one Legacy texel), so the new partial alpha shows the art's edge and not the generator's background. A frame
whose smooth alpha fails the `legacySmooth` check (a tiny all-edge frame) takes the exact Legacy alpha. The tool prints the fit of each
frame (NCC, scale, offset); a weak fit (a sheet whose pictures the generator drew smaller inside their cells) needs `ready` images
registered otherwise. An existing pack gets the slice added or its interface entries replaced (every other entry, the pack's review and
its recipe method stay; the manifest is a new identity), a missing one is created; frame files are written first, the manifest last,
and the pack is opened and verified again. The image reader takes 8- and 16-bit grey, grey+alpha, RGB and RGBA, no palette or interlace.

## Portrait entries (ARC-UI-2865)

The original draws a portrait from one bitmap of its `portrait\` folder: 64 × 64 `<stem>.bmp` (character sheet, save and load list, hover panel, loot and
barter windows, follower frames at 32, identify and repair) and 128 × 128 `<stem>_b.bmp` (character creation and the premade browser; a stem without a large
bitmap draws the small one). The HD pack redraws such a bitmap as an entry of kind `portrait` (4× → 256 × 256 and 512 × 512):

```json
{ "kind": "portrait", "file": "interface/portraits/heroes/portrait-hum1_b-f000.png", "sha256": "<png sha256>", "bytes": 12345,
  "slice": "interface", "portrait": { "path": "portrait/hum1_b.bmp" },
  "legacy": { "width": 128, "height": 128, "rgbaSha256": "<Legacy RGBA sha256>" }, "review": "unreviewed" }
```

Owner decision (the owner's request of 2026-11-19 on #2865, as the coordinator relayed it: portraits go into the HD pack and are drawn from there). The format follows the
rest of the pack, so nothing else changes:

| Part | Rule |
| --- | --- |
| `kind` | `portrait`; the entry's exact properties are the common ones (`file`, `sha256`, `bytes`, `slice`, `legacy`, `review`) and `portrait`. An older reader refuses a pack that holds one (unknown kind), like `masked`. |
| `portrait.path` | the original bitmap's path, lowercase, exactly `portrait/<name>.bmp` with `<name>` of `[a-z0-9_-]` and at most 48 characters. The key of the entry, unique in the pack (`HdPortraitKey`). A name outside the pattern has no HD entry and draws the BMP. |
| `slice` | a slice whose kinds include `interface` (the pack's `interface` slice): a portrait is interface art, so the slice's Legacy alpha rule applies, and no new slice or recipe change is needed. |
| `legacy` | the bitmap's decoded pixels as `Arcanum.Data.Characters.PortraitBitmap` reads them (uncompressed 1/4/8/24-bit Windows bitmap, top row first, alpha 255): width, height and the SHA-256 of the RGBA. The importer and the viewer hash the same decoder's pixels, so a bitmap another game version or a mod replaced is `SourceMismatch` and draws the BMP. |
| HD file | the pack's one PNG profile (8-bit RGBA), exactly `Scale × Legacy size`, **fully opaque** (a portrait has no alpha; the importer writes alpha 255 and the slice's alpha check holds). Taken as it is: no registration or lock. |
| key | carried as an `HdSpriteKey` (hash of the path, `View` 0, group, frame and palette 0), so the pack's lookup, file checks and the device cache serve portraits like frames (`HdPack.ResolveSprite`, `CheckPrepared`, `InterfaceSprites`); `HdEntryKind.Portrait`. The review tool (`HdReview`) lists sprites only and leaves portraits as they are. |

The viewer (`PortraitHd.Texture`) makes every portrait texture from the bitmap's own pixels and keeps its size (64 or 128), so every draw site keeps its on-screen
size and layout; with the HD setting on and an entry for that bitmap it draws the redraw (mipmapped and filtered down for the 32 × 32 follower frames), per file,
otherwise the BMP. Import: `hd_pack.py portraits-plan` writes the plan (kind `arcanum-steamwoven-hd-portrait-plan`) from the delivered redraws, the importer
(`hd-interface-import --plan`) checks each redraw against the bitmap it reads from the game and writes the entries into a staging pack (a portrait plan replaces only the portraits it names; the pack's sprites and other portraits stay), and the update goes in with `apply --add-new`
([workflow](../workflow/hd-pack.md#portraits-arc-ui-2865)).

## World-map entries (ARC-RENDER-3079)

The world-map window draws the 64 map tiles (`worldmap/smallmapchunksNNN.bmp`, 250 × 250, 8 × 8) and the continent picture (`Map_Zoomed`, 365 × 365) from bitmaps of the
module. The owner decided on 2026-11-21 ([decisions](../architecture/decisions.md), [#2952](https://github.com/Simarglok/arcanum-steamwoven/issues/2952)) that these get HD entries, and that
none is redrawn by a generator; the picture itself (a non-generative upscale, [ARC-RES-2992](../rendering/hd-world-town-map.md)) was staged by [#3065](https://github.com/Simarglok/arcanum-steamwoven/issues/3065).
The pack holds a bitmap as an entry of kind `worldmap` (one tile) or `map-zoomed` (the continent picture), built exactly like a portrait entry:

```json
{ "kind": "worldmap", "file": "interface/world-map/maps/worldmap-smallmapchunks001-f000.png", "sha256": "<png sha256>", "bytes": 1234567,
  "slice": "interface", "worldmap": { "path": "worldmap/smallmapchunks001.bmp" },
  "legacy": { "width": 250, "height": 250, "rgbaSha256": "<Legacy RGBA sha256>" }, "review": "unreviewed" }
```

`map-zoomed` is the same with `"map-zoomed": { "path": "worldmap/map_zoomed.bmp" }` and a 365 × 365 `legacy`. An older reader refuses a pack that holds either (unknown kind), like `portrait`.

| Part | Rule |
| --- | --- |
| `kind` | `worldmap` or `map-zoomed`; the entry's exact properties are the common ones (`file`, `sha256`, `bytes`, `slice`, `legacy`, `review`) and the property named like its kind, which holds `path` only. |
| `path` | the original bitmap's path, lowercase, exactly `worldmap/<name>.bmp` with `<name>` of `[a-z0-9_-]` and at most 48 characters (the names come from entry 50 of the module's `worldmap/worldmap.mes`: the tile base name and `ZoomedName`, lowercased). The key of the entry, unique in the pack (`HdMapKey`; a path is one entry whichever kind it names). A name outside the pattern has no HD entry and draws the BMP. |
| `legacy` | the bitmap's decoded pixels as `Arcanum.Data.Characters.PortraitBitmap` reads them (the same reader as a portrait: an uncompressed 1/4/8/24-bit Windows bitmap, top row first, alpha 255): width, height and the SHA-256 of the RGBA. **A `worldmap` entry is 250 × 250 and a `map-zoomed` entry 365 × 365**; any other size is refused when the pack opens. A bitmap another game version or a mod replaced is `SourceMismatch` and draws the BMP. |
| ratio | the HD file is exactly `Scale × Legacy size`, so the integer ratio is the **pack's recorded `scale`** (2 or 4): a tile is a multiple of 250 (500 or 1000), the continent picture a multiple of 365 (730 or 1460). There is no per-entry ratio, so the one texture machinery (`HdInterfaceTexture`, the device cache) serves these entries unchanged. The map textures claim no device scale, so they draw from the mip chain (trilinear) into their rectangle and not from an area-resampled copy. Cost: an HD tile at 4× is 1000 × 1000 pixels (about 5 MB with mips) and the window's textures are kept while it is open, so up to about 450 MB for the 64 tiles; the device cache holds the converted tiles so the first draw only uploads. |
| `slice` | a slice whose kinds include `interface` (the pack's `interface` slice): a map bitmap is interface art for the alpha rule, so the slice's Legacy alpha applies and the HD file is **fully opaque** (a map has no alpha). No new slice or recipe change is needed. |
| HD file | the pack's one PNG profile (8-bit RGBA). Taken as it is: no registration or lock. |
| key | carried as an `HdSpriteKey` (hash of the path, `View` 0, group, frame and palette 0), so the pack's lookup, file checks and the device cache serve these entries like frames (`HdPack.ResolveSprite`, `CheckPrepared`, `InterfaceSprites`); `HdEntryKind.WorldMap` and `HdEntryKind.MapZoomed`. The review tool (`HdReview`) lists sprites only and leaves them as they are. |

The viewer (`WorldMapHd.Texture`) makes every tile and the continent texture from the bitmap's own pixels and keeps its size (250 or 365), so the draw rectangles, the dots, the hover boxes and
the clicks stay in the original's coordinates; with the HD setting on and an entry for that bitmap it draws the redraw into the same rectangle (`Map_Zoomed` x4 = 1460 × 1460 into its 365 × 365),
per file, otherwise the BMP. Import: `hd_pack.py maps-plan` writes the plan (kind `arcanum-steamwoven-hd-map-plan`) from a folder of the pictures (`<base>001.png` .. `064.png` at `250 × scale`, `map_zoomed.png` at
`365 × scale`), the importer (`hd-interface-import --plan`) checks each picture against the bitmap it reads from the game and writes the entries into a staging pack (a map plan replaces only the bitmaps it names;
the pack's sprites, portraits and other maps stay), and the update goes in with `apply --add-new` ([workflow](../workflow/hd-pack.md#world-map-pictures-arc-render-3079)); every step has a dry run.

## Town-map entries (ARC-RENDER-3106)

The town-map window draws a town's picture from tiles of `townmap/<town>/<town>NNNNNN.bmp` (64 × 32, 8-bit, the layout of the `.tmi` record, [ARC-UI-084](../rendering/hd-world-town-map.md)); a town is up to
thousands of tiles (Ashbury 2,991, all 125 towns 64,199). The owner decided on 2026-11-21 ([decisions](../architecture/decisions.md), [#2952](https://github.com/Simarglok/arcanum-steamwoven/issues/2952))
that town maps are **rendered by our engine at scale 1.0** (no hero, NPCs or critters, roofs closed; [render path](../rendering/hd-world-town-map.md#render-path-arc-render-3063)) and kept as pack entries
of kind `townmap`, one per tile, built exactly like a world-map entry:

```json
{ "kind": "townmap", "file": "interface/town-map/ashbury/townmap-ashbury-000748-f000.png", "sha256": "<png sha256>", "bytes": 29850,
  "slice": "interface", "townmap": { "path": "townmap/ashbury/ashbury000748.bmp" },
  "legacy": { "width": 64, "height": 32, "rgbaSha256": "<Legacy RGBA sha256>" }, "review": "unreviewed" }
```

An older reader refuses a pack that holds one (unknown kind), like `portrait` and `worldmap`.

| Part | Rule |
| --- | --- |
| `kind` | `townmap`; the entry's exact properties are the common ones (`file`, `sha256`, `bytes`, `slice`, `legacy`, `review`) and `townmap`, which holds `path` only. |
| `path` | the original tile's path, lowercase, exactly `townmap/<town>/<town>NNNNNN.bmp` as `AreaTownMapLayout.TilePath` builds it: the town (the folder name of `rules/townmap.mes`, lowercased) of at most 40 characters of `[a-z0-9 '._-]` with no edge space or dot (the shipped names use letters, digits, space, apostrophe, dot and hyphen), and the tile index as six digits. The key of the entry, unique in the pack (`HdTownMapKey`). A tile outside the pattern has no HD entry and draws the BMP. A tile of another module with the same path has other pixels, so the `legacy` check refuses it (the pack has one key space, as for every other kind); the module is not in the key. |
| `legacy` | the tile's decoded pixels as `Arcanum.Data.Characters.PortraitBitmap` reads them (an 8-bit palette tile becomes RGBA, alpha 255): **64 × 32**, and the SHA-256 of the RGBA; any other size is refused when the pack opens. A tile another game version or a mod replaced is `SourceMismatch` and draws the BMP. Tile 000000, which stands in for every tile the town has no file for, is an entry like the others. |
| ratio | the HD file is exactly `Scale × Legacy size`, so the pack's **recorded `scale`** is the ratio: **256 × 128 at a 4× pack, which is render scale 1.0** (the tile covers 256 × 128 pixels of the `.tmi`'s picture at scale 1, the original covers the same area with 64 × 32 at scale 0.25) and 128 × 64 at a 2× pack (render scale 0.5). There is no per-entry scale (an extra property is refused), so one pack carries one render scale. The render scale is `pack scale / 4`. |
| `slice` | a slice whose kinds include `interface` (the pack's `interface` slice): a tile is interface art for the alpha rule, so the slice's Legacy alpha applies and the HD file is **fully opaque**. |
| HD file | the pack's one PNG profile (8-bit RGBA, written opaque). The town render's tiles are 24-bit RGB PNGs: the importer takes them as they are and writes RGBA with alpha 255. |
| key | carried as an `HdSpriteKey` (hash of the path, `View` 0, group, frame and palette 0), so the pack's lookup, file checks and `ResolveSprite` serve these entries like frames; `HdEntryKind.TownMap`. The device cache (`HdPack.InterfaceSprites`, `hd-cache`) **leaves them out**: a town has thousands of tiles, drawn once per device scale from the area copy and never as a mip chain, and converting them would put gigabytes into the cache. |

**The grid is the original's.** The viewer keeps a tile's texture at its Legacy size (64 × 32; `TownMapHd.Texture`), so `AreaTownMapPlan` (the tile size is that of the original's tile 000000), the scroll, `ToPixel`, `CellOf`
(the fog bit), `ToLocation` (clicks) and the party marker read the `.tmi`'s own scale 0.25 and are the same whatever the pack holds; with the HD setting on and an entry for the tile that was read (the stand-in's entry is tile
000000's) the same texture draws the pack's redraw into the same 64 × 32 rectangle. A tile of another size than tile 000000 (a mod's) has no HD question and draws as before, so it cannot break the layout. The picture
is far larger than the screen it is drawn on (a 256 × 128 tile on a 1080p screen covers 0.45 device pixels per picture pixel), and a 1:1 draw of it rings: the textures claim their view's device scale and draw the **area copy** of [#3091](https://github.com/Simarglok/arcanum-steamwoven/pull/3091) (`InterfaceHd.DirectFor`: resampled once per device scale on a worker with the area filter,
drawn 1:1 from that copy), with the Legacy pixels drawing while the copy of a tile is made (`HdInterfaceTexture.AreaFirst`: no PNG decode and mip chain per tile on the main thread); the copy is made at the device scale at every scale, whole scales included, and at most the pack's own (the redraw as it is), always on the worker,
and a tile the pack cannot serve draws the BMP. A tile of a town that is gone is released at once (its images are freed and its queued copy is dropped). A faded tile (a tile beside the revealed ones) draws its polygon with the same texture.

Import: `hd_pack.py townmap-plan` writes the plan (kind `arcanum-steamwoven-hd-townmap-plan`) from the folder of one town's rendered tiles (`<Town>NNNNNN.png` at `64 × scale` by `32 × scale`, `--expect` the town's
tile count), the importer (`hd-interface-import --plan`) checks each picture against the tile it reads from the game and writes the entries into a staging pack (a town plan replaces only the tiles it names; the pack's sprites,
portraits, maps and other towns stay), and the update goes in with `apply --add-new`; each town is one plan ([workflow](../workflow/hd-pack.md#town-map-tiles-arc-render-3106)). A staged tile needs no row in
`layout-map.tsv`: it is placed at `interface/town-map/<town>/` (the town with every character outside `[a-z0-9_-]` turned into `-`); a town name longer than 33 such characters keeps its first 26 and `-` and 6 hex of the SHA-256 of the whole name (the staging file name `townmap-<town>-NNNNNN-f0-<hash>.png` must fit a 64-character path segment; ARC-RENDER-3107) as `townmap-<town>-NNNNNN-f000.png` and `apply` appends its row.

## Item pictures (ARC-UI-6180)

The inventory pictures of items (`art/item/<file>`) are ordinary sprite entries of the slice `interface`, so an older reader opens a pack that holds them and draws the originals (its device cache converts them for nothing). What is particular to them (`HdItemKey`, `HdItemImport`):

| Part | Rule |
| --- | --- |
| key | the sprite key: SHA-256 of the ART file, its length as the view, group 0, frame 0 and the **effective palette** (0 to 3, bits 4 and 5 of the item's art id). Two palettes of one file are two entries with their own Legacy hash. |
| `legacy` | size and SHA-256 of the RGBA the game decodes with that palette. Another file or other pixels (a mod, another version) have no entry and draw the original. |
| HD file | exactly `Scale` × the original's size (4 px per original pixel) under the rule `masked`: ink at most one original pixel outside the original's outline. The importer clears what lies further out. It refuses a picture that loses more than 1 % of its ink, and one where the cut would show as a step: a connected patch of cleared ink, at least half opaque, that is one original pixel (4 picture pixels) or more long. The message names the picture, the place and the length. |
| place | staged as `interface/item-<file>-f0[-pP]-<hash>.png`, laid out as `interface/items/pictures/item-<file>-f000[-pP].png`; no row of `layout-map.tsv` is needed. |
| device cache | left out, like the town maps: a picture is decoded on a worker when the game reads the item. |

**How the client draws them** (`ItemPictures`, `src/Arcanum.Godot/Hd`). The frame keeps the original's size, so cells, place and click areas do not change; the HD pixels are area-resampled on a worker to the size the control draws them at and drawn on whole device pixels (moved by half a pixel at most, so nothing is filtered twice),
and until that copy is there the original's pixels draw in the same rectangle. The copy is asked for when the game reads the item's picture (at a load, when an item is taken, when a container or a shop opens), so a window normally finds it ready. The copies
kept, in memory and as textures together, are at most 96 MB (about 900 pictures at 1920 x 1080, 230 at 3840 x 2160); past that the least recently used go, never one that a visible control drew last. With the HD option off the pack is asked nothing.

## Font files (ARC-UI-6531)

A pack may hold whole font files of the player's own (owner decision 2026-12-28, [#6519](https://github.com/Simarglok/arcanum-steamwoven/issues/6519): the
typefaces whose terms give no right to pass them on belong to the local pack, never to the repository or a build). They have a list of their own beside
the manifest, **`fonts/fonts.json`**, so `manifest.json`, the pack's identity and every other file stay as they were, a pack without fonts is as valid as
before, and an older reader does not see them (it ignores unlisted files).

```json
{
  "schema": 1,
  "kind": "arcanum-steamwoven-hd-pack-fonts",
  "fonts": [
    { "arts": [27, 327], "file": "fonts/example/example.ttf", "sha256": "<64 hex>", "bytes": 68044,
      "name": "Example", "version": "1.0", "author": "Somebody", "source": "https://example.org/font",
      "terms": "what its terms allow, in one line",
      "termsFiles": [ { "file": "fonts/example/readme.txt", "sha256": "<64 hex>", "bytes": 896 } ] }
  ]
}
```

| Field | Rule |
| --- | --- |
| list | UTF-8 JSON, at most 256 KiB, exactly the properties shown, 0..32 fonts |
| `arts` | 1..16 interface art numbers (`interface.mes`), 0..65535; an art has one font in the whole list |
| `file` | the pack's [path rule](#pack-directory), under `fonts/`, ending in `.ttf` or `.otf`; at most 8 MiB; every file named once |
| `sha256`, `bytes` | of the whole file |
| `name`, `version`, `author`, `terms` | printable ASCII, at most 128, 128, 200 and 1000 characters |
| `source` | an `https://` address, at most 300 characters |
| `termsFiles` | 0..8 texts of the terms (`.txt`, `.html`, at most 1 MiB each), kept beside the font; the game does not read them |

`HdPackFonts.Open(pack)` reads the list and `Read(art)` the font of one art. Nothing is thrown for pack content and nothing here touches the other
entries: the answer is the checked bytes (`Found`) or one of `PackRejected`, `NoList`, `ListUnreadable` (also a link), `ListInvalid`, `NoEntry`,
`FileMissing`, `FileUnreadable` (a link, an empty or a special file), `TooLarge`, `SizeMismatch`, `HashMismatch`, `NotAFont`, each of which means "draw the
fallback". One bad entry makes the whole list invalid. `NotAFont` is decided from the table directory alone: a TrueType or OpenType header (no
collection, no web font), at most 64 tables, each inside the file and named once, the tables `cmap`, `head` (with its magic number), `hhea`, `hmtx`,
`maxp` and an outline (`glyf` with `loca`, `CFF ` or `CFF2`). It is not a full check of the font: the text engine still parses it.

Only the reader is here; which text is drawn in which font is the viewer's
([#6533](https://github.com/Simarglok/arcanum-steamwoven/issues/6533)). Installing: [workflow](../workflow/hd-pack.md#font-files-in-the-pack-arc-ui-6531).
`HdPackImport` copies only what the manifest lists, so it brings no fonts.

## The baked kit as WebP

A baked set of the Steamwoven kit ([`bake.py`](../../tools/steamwoven_ui/kit/bake.py)) is a folder with `manifest.json` and one PNG per part. A manifest of `schema` 2 may say
`"format": "webp"` of a part; its file is then `<part id>.webp`. Without the field, or with `"png"`, it is the PNG; any other value leaves the part out. The game takes lossless files
only (a part is drawn pixel by pixel), compares the size in the file's head with the manifest before it decodes, and draws the HD pack's frame for a part it refuses, as for a damaged PNG.
A game from before version 2 reads no set of `schema` 2.

## Archive of the installed HD (ARC-DEV-6660)

One zip carries the HD of one device to another: the installed pack with every file of its folder (the [fonts](#font-files-arc-ui-6531) and the pictures outside the
manifest too) and the four baked sets of the Steamwoven kit. `./arcanum hd-archive` writes it ([workflow](../workflow/hd-pack.md#the-hd-archive-in-the-cloud-folders-arc-dev-6660)). It is local like the pack: never in git, never distributed.

| Entry | What it is |
| --- | --- |
| `steamwoven-hd.json` | the description, always the first entry, under 64 KB |
| `steamwoven-hd-files.json` | the list of files, always the second entry |
| `hd-packs/<pack id>/...` | the pack folder |
| `steamwoven-ui/baked/<step>/...` | the baked sets `x1`, `x1-2`, `x1-3`, `x2-3` |

An archive of the [small form](../workflow/hd-pack.md#the-small-form-arc-dev-7069) has the same entries with pack and kit of version 2, and leaves out `INDEX.md`, `index.tsv` and
`layout-map.tsv`, which only the tools of the PNG pack read.

The folders are those of the game's user folder. All entries are stored, not compressed (PNG and WebP gain nothing), there are no entries for folders, and the zip is a
Zip64 one (more than 65,535 entries). So the description can be read from the first 64 KB of the file, without its directory at the end.

`steamwoven-hd.json`:

| Field | Value |
| --- | --- |
| `schema`, `kind` | `1`, or `2` when the pack or the kit in it is of [version 2](#version-2-the-form-for-other-devices) (a game from before version 2 then refuses the archive at its head, `OtherVersion`, and keeps the installed HD); `arcanum-steamwoven-hd-archive` |
| `createdUtc` | when the archive was made, `yyyy-MM-ddTHH:mm:ssZ`: the date of the HD that the player sees |
| `pack` | `id`; `manifestSha256`, the pack's identity; `fontsSha256` of `fonts/fonts.json`, or null without fonts |
| `kit` | `steps`: for each step in the order above `step` and the `manifestSha256` of its `manifest.json`; `sha256`, the kit's identity: SHA-256 of the lines `<step> <manifestSha256>\n` |
| `files` | `list`, `listBytes`, `listSha256`: the second entry; `count` and `bytes` of the files it lists |

`steamwoven-hd-files.json` has `schema` 1, `kind` `arcanum-steamwoven-hd-archive-files` and `files`, one row `{"file", "bytes", "sha256"}` for every other entry, sorted by
name. It holds no date, so the same HD gives the same `listSha256` whenever the archive is made.

Names below the pack folder and the kit folder follow the pack's portable paths (ASCII letters, digits, `_`, `-` and inner dots, at most 8 segments of 64 and 200
characters, no Windows device name), but capitals are allowed (`INDEX.md`); no two differ only in capitals. At most 200,000 files and 16 GiB.

### The description beside the archive (ARC-DEV-6659)

`steamwoven-hd.json` in the same folder lets the launcher name an archive that it may not open, because a cloud program may hold it. It has `schema` 1, `kind`
`arcanum-steamwoven-hd-archive-note`, `archive` with `file` (`steamwoven-hd.zip`) and `bytes` (the size of that file), and `description`, the content of `steamwoven-hd.json` inside
the archive. `HdArchive.ReadBeside` reads at most 64 KB and takes it as untrusted: a wrong field is the same as no file. It is only a hint: an install reads the description inside the
archive. When `bytes` is not the size of the archive, one of the two has not arrived yet, and the archive is not offered.

### Installing the archive (ARC-DEV-6658)

`HdArchive` reads the format, `HdArchiveInstaller` installs it into the game's user folder; both are Godot-free
([`src/Arcanum.Data/Hd`](../../src/Arcanum.Data/Hd)). `HdArchive.ReadDescription` needs only the first 64 KB. The archive is untrusted:

1. The description must be of schema 1 or 2 (`OtherVersion` otherwise) with the four steps and a pack id that is a folder name; the list must have its size and SHA-256, its count and its
   sum of bytes. Every name must lie below `hd-packs/<id>/` or one of the four sets and be portable (above); two names that are one on Windows, or a name that is a file and a folder, refuse the archive.
2. The zip's directory may not be larger than the description's count allows. Before the first file is written every entry of the zip is compared with the list: a foreign, repeated or renamed entry or a link is `Refused`, a missing one or another size is `Damaged`.
3. There must be room for all files (each with a cluster of 4 KB) and 256 MB more. The files go into `.hd-install/new/` in the user folder, each hashed once while it is written.
4. The unpacked pack must open, and its manifest and its font list must name exactly the files of the list; the four sets must read whole (`SteamwovenKitCheck`). Whole but not readable by this build is `DoesNotFit`.
5. Only now the installed HD is touched: a mark `.hd-install/exchange` is written to the disk, the old pack, the old kit and the old note `hd-installed.json` are renamed into `.hd-install/old/`,
   the new ones take their places, and the mark goes. A rename that fails for five seconds puts everything back (`InUse`).

A cancel is heard until step 5. An archive that is refused, cancelled or cut off in steps 1 to 4 leaves the installed HD byte for byte; the work folder goes at once, or, after a killed game, with the
next start of the launcher or the next install. A start that finds the mark first puts the old folders back (`Repair`); while it cannot, the game reads neither the installed pack nor the installed
kit, so it never draws a mix. `.hd-install.lock` keeps two installs, and a start beside an install, apart.

`hd-installed.json` is the archive's description: the launcher shows its date as long as the installed pack still has its manifest, and says when this build no longer reads the pack or the kit.

An installed pack beside a folder `hd-pack-backups` is maintained by [`tools/hd_pack`](../workflow/hd-pack.md) entry by entry, and a whole new folder would drop that work: the
installer refuses it (`KeptByTools`). So the button does nothing to the pack on the owner's Mac.

Limits: a second copy of the game that is already being played keeps the manifests it has read and may meet new files; close it before an install. A folder that is a link is refused, not followed. The files are not forced to the disk one by one, so a power cut within seconds after an install may leave damaged files; the pack's own
checks then draw the original for them, and a new install repairs them.

## Device budget file

`HdDeviceBudget` / `HdDeviceBudgetCodec` read the per-device HD limits that the contract
amendment defines (`user://hd_budget_v1.json` in the game; the host owns storage):

```json
{ "schema": 1, "areaVisibleBytes": 1309649536, "areaRetainedFrames": 512,
  "areaRetainedBytes": 536870912, "worldBytes": 1073741824, "terrainBytes": 805306368 }
```

Every limit is optional and defaults to its ceiling; a value above the ceiling is clamped
to it; 0 turns HD off in that domain; a missing, malformed (negative, non-integer,
unknown or duplicate property) or other-schema file loads as the ceilings. The example
lowers terrain to 48 chunks of 4× (16 MiB each), which suits a 16 GB shared-memory
handheld (Steam Deck class) that also wants room for the game.

## Limits (`HdPackOptions`)

| Option | Default |
| --- | --- |
| `Scales` | 2, 4 |
| `MaxManifestBytes` | 256 MiB (the manifest is parsed in memory) |
| `MaxRecipeBytes` | 1 MiB |
| `MaxEntries` | 400,000 (whole game: 337,513 frames for one palette per ART) |
| `MaxFrameFileBytes` | 256 MiB |
| `MaxHdFramePixels` | 64 M (256 MiB RGBA) |
| `MaxPacksPerCollection` | 64 |
| `MaxReportedProblems` | 100 problems listed; all are counted |

## Not ready / out of scope

- The setting, toggle and diagnostic key are ARC-UI-006's and the HD draw, caches and HUD counter
  ARC-RENDER-014/016's ([viewer](../rendering/terrain-viewer.md#hd-render-path-arc-render-014)); no build or import command (ARC-DEV-003). The before/after
  review (ARC-RENDER-015) reviews sprite entries only; terrain chunk entries are bound in the
  AREA view (ARC-RENDER-016) but not shown by the review tool.
- One active pack; layering several packs is not defined. A whole-game manifest near the
  limits needs about its own size in memory to open; an index split is a later change.
- Archive import, pack signing and any distribution mechanism are out of scope (the pack
  is not distributed).
- Real packs, real installations and other GPUs are not exercised; every test is
  synthetic. Visual quality of any method is ARC-RES-033/038 and ARC-RENDER-015.

Provenance: format and code written for this repository from its own frame keys and the
public PNG specification and WebP container and bitstream descriptions (RFC 9649, RFC 6386).
