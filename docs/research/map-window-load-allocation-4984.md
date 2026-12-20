# Map window load allocation, second slice (ARC-WORLD-4984)

Issue [#4984](https://github.com/Simarglok/arcanum-steamwoven/issues/4984), found by ARC-WORLD-3459
([first slice](map-window-load-allocation-3459.md)). Scope: what the load worker allocates per main-map window move in the `plan`, `lighting`
and `read` stages. Not measured here: the process memory after a long walk, frame times.

## Method

Same probe and spans as the first slice (`load.worker.*`, `alloc-kib`: the worker thread's allocated managed bytes per window load), run
headless instead of through the `soak-moves` smoke (the Mac's screen was locked, and the smoke needs a window): the opt-in test
`MapWindowLoadAllocationRealDataTests` (`DAT_ROOT` = the game folder, `ARC_LOAD_ALLOC=1`) calls the viewer's worker load
(`AreaMapLoadOperation.Execute`) for 13 window moves of the main map around the soak's town sector (1409,1314), one sector per move, with the
content stack's index shared as the viewer shares it (`ContentStack.EnableSharing`). The first load is cold and left out; the table is the mean
of the 12 warm loads, three runs each before and after (the three runs agreed to 1 MiB). Allocated bytes do not depend on the build flavour.

The headless total is not the smoke's: it also counts `stack` (16 MiB, the shared index's handle and catalogue) and `scene` (41 MiB), which
the first slice's table left out, and its walk is not the smoke's walk. The stages this slice changes are measured the same way in both.

Same files admitted and verified: for each of the 39 loads the test prints a fingerprint of what the load admitted (every input's key, length
and SHA-256, the object and draw-command counts, the lighting state and object-light count) and of the window's plan (every file, every input
identity and the limits the owner builds under). The 39 fingerprints before and after are identical.

## Result (MiB allocated per window load, mean of 12 warm loads, three runs)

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
  Retained: one 40-byte record per mobile object, at most 4 files, held by a static table for the life of the process, least recently used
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

## Left (not done)

Follow-up: [#5149](https://github.com/Simarglok/arcanum-steamwoven/issues/5149). The rest is mostly the build's own payload, retained for the window's life, and its re-reads:

- `read.strict` 179 MiB: sector reads and terrain records (I3, about 111 MiB: 25 sectors of 4 096 terrain records, objects and visuals)
  and the aggregate parse (I4, about 51 MiB).
- `read.scene` 80 MiB: the step inspection (about 33 MiB, which reads the aggregate again) and the scene plan (about 47 MiB).
- `plan` 30 MiB: the terrain grid decoded again (about 12 MiB, and again for the overview), the resource and map-folder key scans
  (about 13 MiB).
- `lighting` 40 MiB: the local lighting lattice (about 16 MiB), the ambient channel table (about 11 MiB, the result).
