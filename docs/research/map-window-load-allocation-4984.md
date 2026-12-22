# Map window load allocation, second slice (ARC-WORLD-4984)

Issue [#4984](https://github.com/Simarglok/arcanum-steamwoven/issues/4984), found by ARC-WORLD-3459
([first slice](map-window-load-allocation-3459.md)). Scope: what the load worker allocates per main-map window move in the `plan`, `lighting`
and `read` stages. Not measured here: the process memory after a long walk, frame times.

## Result through the soak-moves smoke (the first slice's method)

`./arcanum smoke pr --stages soak-moves --env ARC_PERF_PROBE=1 --env ARC_SOAK_STAGE_MINUTES=4` (the same save and walk as the first slice),
before = base `5d5bedc10`, after = this change. The probe's `load.worker.*` spans are averaged over all window loads of a run (103-121 loads).
Two runs after and one before: a second run before was cut off by the shared launch queue's wait. The one run before is the only before run; it is
consistent with the [first slice's](map-window-load-allocation-3459.md) published "after" values to 0.2 MiB in every stage it lists (`open`
26.1 against 26.3, `plan` 113.5, `lighting` 105.9, `read` 256.6 against 256.8). The whole `load.worker` here also counts `stack` and `scene`, which the first slice's table
leaves out, so its total is not that table's 563.

| span | before | after |
| --- | ---: | ---: |
| `load.worker` (whole) | 586.6 | 403.1 (402.9 / 403.2) |
| `plan` | 113.5 | 29.2 |
| `lighting` | 105.9 | 38.2 |
| `read` (strict + scene + copy) | 256.6 | 244.2 |
| `read.strict` | 179.9 | 167.6 |
| `read.scene` | 74.8 | 74.8 |
| `open` | 26.1 | 13.8 |
| `scene` | 41.5 | 41.4 |
| `stack` | 16.4 | 16.4 |
| `transitions` | 18.6 (the run's first load) | 12.0 |
| `actor` | 6.4 | 6.4 |

Total: -184 MiB per window load (-31 %). Every run passed the stage.

## Headless harness (second measurement, with fingerprints)

Same probe and spans, run headless without a window: the opt-in test
`MapWindowLoadAllocationRealDataTests` (`DAT_ROOT` = the game folder, `ARC_LOAD_ALLOC=1`) calls the viewer's worker load
(`AreaMapLoadOperation.Execute`) for 13 window moves of the main map around the soak's town sector (1409,1314), one sector per move, with the
content stack's index shared as the viewer shares it (`ContentStack.EnableSharing`). The first load is cold and left out; the table is the mean
of the 12 warm loads, three runs each before and after (the three runs agreed to 1 MiB). Allocated bytes do not depend on the build flavour.
Its walk is not the smoke's walk, so its numbers differ slightly from the table above; the stages this slice changes move the same way.

Same files admitted and verified: for each of the 39 loads the test prints a fingerprint of what the load admitted (every input's key, length
and SHA-256, the object and draw-command counts, the lighting state and object-light count) and of the window's plan (every file, every input
identity and the limits the owner builds under). The 39 fingerprints before and after are identical.

| span | before | after |
| --- | ---: | ---: |
| `load.worker` (whole) | 605.6 (605.6 / 605.6 / 605.6) | 423.3 (424.0 / 423.0 / 423.0) |
| `plan` | 117.0 | 30.2 |
| `lighting` | 111.6 | 39.5 |
| `read.strict` | 190.9 | 179.4 |
| `open` | 24.1 | 12.3 |
| `read.scene` | 79.6 | 79.6 |
| `read.copy` | 4.7 | 4.7 |
| `scene` | 41.2 | 41.2 |
| `stack` | 16.4 | 16.4 |
| `transitions` | 12.0 | 12.0 |
| `actor` | 6.4 | 6.4 |

Total: -182 MiB per load (-30 %). The cold first load also fell, from about 1 753 to about 1 640 MiB.

## Changes

No-cache changes (the same lookups, built smaller):

- `AreaAmbientPolicy.Channels` built a table of every terrain and visual record of the window (about 106 000) to look up the ART of about
  40 000 draw commands; it now builds one table of the commands' visuals and fills it from the records (lighting about -45 MiB). Which record a
  visual takes is unchanged: the last terrain record of its key, else the first visual record of its key.
- `ObjectLightReader` looked up the tile under each core object in a table of every terrain record (about 100 000) and built a field table
  per object; it now keeps only the cells under core objects and one field table for all objects (lighting about -29 MiB).
- The owner hashed each input with a new 64 KiB buffer at the load's first and last authentication (about 200 inputs, I0 and I7), and
  `VerifiedFileMemo` hashed each small file the plan identifies (about 200 prototypes) with another; both now rent the buffer from the
  shared pool (`open` -12, `read.strict` about -12 and `plan` about -11 MiB; the prototypes of this installation are loose files). The
  budget still admits the buffer per input as before.
- The strict read's sector survey made a name string for every one of the module's 75 591 entries to find the window's `.sec` files; the
  test now runs on the raw name bytes with the same mapping, and only the matches get a string (`read.strict` about -10 MiB).

Caches (each states what it keeps, who owns it and when it is dropped):

- **Mobile file digests** (`AreaMapMobileMemo`, `plan` -55 MiB). The plan parsed the whole map-wide mobile file again on every window move
  to count the objects standing in the window and their prototypes. It now keeps a digest of that parse: per mobile object its location,
  type, prototype number, own identity and parent identity (the two identities as numbers, equal exactly when the identities are). Key: the
  loose file's path, length and SHA-256 (`VerifiedFileMemo`, the identity the plan records for that input), taken before the read and kept
  only when it is the same after the read; a file written, replaced or renamed over has another identity and is read again. Only a catalogue
  under the default options and a loose aggregate are memoized (an aggregate in an archive and the editor's `.mob` files are read as before).
  Retained: one 48-byte record per mobile object, at most 4 files, held by a static table for the life of the process, least recently used
  dropped first; `AreaMapPlans.ForgetMobileDigests()` empties it (the resources smoke does, beside the other process stores). Thread-safe:
  one lock, immutable digests.
- **Sector plan facts** (`WorldCatalog.ReadSectorFacts`, `plan` -21 MiB). The plan parsed each window sector again for its object count
  and prototype numbers. They are now kept per archive member of the content stack's index, in a `ConditionalWeakTable` keyed by the
  member's `DatEntry`.
  The table holds an entry only while its member, so the index that read it, is alive: a shared stack keeps its index across window loads
  until an archive changes size or time, the host resets sharing or the plan is evicted (`ContentStack.OpenShared`); a private stack's
  index goes with the stack. Retained: an object count and a few dozen prototype numbers per sector a walk has planned. Thread-safe
  (`ConditionalWeakTable`), entries immutable; only a catalogue under the default options uses it. The owner still reads and
  authenticates every sector it builds, so the table changes only what the plan counts, from the same member's bytes. An archive rewritten in
  place with its size and modification time put back keeps the shared index (as it did before this change); a count from the old bytes can
  then only make the plan's limits or prototype list miss what the owner reads, which the owner refuses.

## Third slice (ARC-WORLD-5149): the strict build's and the step inspection's throwaway tables

Issue [#5149](https://github.com/Simarglok/arcanum-steamwoven/issues/5149). Same harness, same walk, same method (warm-load mean of 13 window loads; two
runs after agreed to 0.1 MiB, the baseline is the table above). The test's fingerprint now also carries a `deep=` hash of what the load keeps (every
object's key, location, disposition, direct and effective fields with their elements, every terrain record, and the step evidence digest); it was
run on origin/main (`b1fbaf21b`) and on this change, and **all 13 fingerprints (inputs, object and command counts, lighting, `deep`, plan) are identical**.

| span | before | after |
| --- | ---: | ---: |
| `load.worker` (whole) | 423.0 | 353.6 (353.6 / 353.6) |
| `read.strict` | 179.1 | 126.4 |
| `read.scene` | 79.6 | 63.4 |
| `plan`, `lighting`, `open`, `scene`, `stack`, `transitions`, `actor`, `read.copy` | unchanged | unchanged |

Total: -69 MiB per load (-16 %). Only garbage was removed; nothing the load keeps changed, and **no cache was added** (no new retained memory).

- **Effective fields without a merged table** (`AreaBuilder.AddObject`, `read.strict` about -21 MiB). Every object merged its prototype's and its own fields into
  a sorted dictionary, read three to six slots from it and copied it into the retained field list. It now looks a slot up in the object's table and then the
  prototype's, and writes the retained list from the two tables in slot order (same entries, origins and budget charges).
- **The aggregate scan keeps only what it asks** (`ObjectWireReader.Read(onlySlots)`, `read.strict` about -14 MiB). The strict build parsed every record of the
  map-wide mobile file into a full field table to register its identity and read its location, though most of them stand outside the window. The scan now
  reads each record with exactly the same validation, byte limits, budget charges and hashes, but keeps only the location (slot 1) and the holder of a held
  item (slot 37); a record that stands in the window is read in full again for the build. The test `ObjectWireReaderSlotFilterTests` pins that a filtered read has the
  same length, identity and both hashes and refuses the same bytes.
- **Cheaper record tables and digests** (`ObjectWireReader`, `read.strict` about -17 MiB): the field table is a sized `Dictionary` (slots are added in ascending
  order and never removed, so it enumerates in the same order the sorted tree did), and every SHA-256 hex string is written once from a stack buffer in lowercase.
- **The step evidence digest streams** (`AreaStepInspector`, `read.scene` about -16 MiB): the evidence bytes (several MB for a window) were written into a growing
  memory stream, copied once more to an array and hashed; they now go straight into the incremental hash. The terrain table is sized once and the per-sector
  distinct-cell check is a bit set.

## Left (not done)

Follow-up: the rest is mostly the build's own payload, retained for the window's life, and a few re-reads (numbers are the baseline of the table above, minus
this slice where it changed them):

- `read.strict` 126 MiB: terrain records of 25 sectors (about 37 MiB, retained: two inline visual keys per record), the objects of the window sectors and
  their visuals (about 40 MiB, mostly retained), the in-window aggregate records (about 11 MiB) and the filtered scan (about 14 MiB).
- `read.scene` 63 MiB: the step inspection's terrain evidence (about 7 MiB retained) and the scene plan (about 47 MiB, the draw commands, retained).
- `plan` 30 MiB: the terrain grid (`WorldCatalog.ReadTerrain`) is decoded again by the plan, the load and the overview (about 12 MiB in all; a memo keyed by the
  file's identity as `AreaMapMobileMemo` does would retain one grid), and the resource and map-folder key scans (about 13 MiB).
- `lighting` 40 MiB: the local lighting lattice (about 16 MiB, retained) and the ambient channel table (about 11 MiB, the result).
