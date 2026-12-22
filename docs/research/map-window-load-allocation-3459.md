# Map window load allocation (ARC-WORLD-3459)

Issue [#3459](https://github.com/Simarglok/arcanum-steamwoven/issues/3459), found by ARC-RENDER-3414. Scope: what the load worker allocates
per main-map window move. Not measured here: the process memory after a long walk.

## Method

`./arcanum smoke pr --stages soak-moves --env ARC_PERF_PROBE=1 --env ARC_SOAK_STAGE_MINUTES=4` (the same save, the same walk across window
moves, three runs before and three after). The probe's `load.worker.*` spans (`alloc-kib`, the allocating thread's managed bytes) are averaged over
all window loads of a run (59-115 loads per run). Allocated bytes do not depend on the build flavour; times in a smoke run do (a debug
build, a shared machine), so they are listed only as a rough guide.

## Result (MiB allocated per window load, mean of three runs)

| span | before | after |
| --- | ---: | ---: |
| `load.worker` (whole) | 700.8 (701.7 / 700.1 / 700.7) | 563.1 (562.7 / 563.8 / 562.8) |
| `open` | 145.1 | 26.3 |
| `actor` | 25.4 | 6.4 |
| `read` (strict + scene + copy) | 256.6 | 256.8 |
| `plan` | 113.5 | 113.5 |
| `lighting` | 105.9 | 105.9 |
| `transitions` | 12.1 | 12.0 (one run 19.7: the first load) |

Total: -138 MiB per load (-19.6 %). `read.strict` and `read.scene` trade about 18 MiB between them (the strict read now builds lazily the names the
index no longer builds in `open`); their sum is unchanged.

## Cause and change

Every load opened the module and resource archives again and parsed their directories (94 000 entries in six files: a byte array per name, an
opaque array, the lower-cased name index, a SHA-256 of every raw name for the entry identity, a dictionary row per entry), only to throw them
away with the previous window.

- `DatArchive.OpenShared(path)` and the owner's open keep the parsed directory (`DatDirectory`: footer and immutable entries) in a process table.
  A file is keyed by its identity: path plus the stamp read from the open handle (device, inode, size, modification and change times, the
  `FileStamp` of the verified-file memo), not by a path stat and not by the limits. A file written, replaced or renamed over, even with its
  modification time put back, has another stamp and is parsed again; where the system gives no stamp (or the input is an archive member held in
  memory) nothing is shared. A later open reuses a directory only when its own limits would have accepted the file (`DatDirectory.Admits`).
  Each archive has its own stream, so reads, disposal and the entry/archive check are unchanged.
- The table is least-recently-used and bounded: at most 16 files and 600 000 entries in all. The game folder's six archives hold 93 980 entries.
- `AreaDataOwner` hangs the name index (a frozen dictionary) and the entry identities on the directory, built once per directory and input key.
- The map load, the plan's member reads and the step inspector open their archives through `OpenShared`.

Same files admitted and verified: every input is still authenticated (path stamp memo or hash) before its directory is borrowed.

## Retained memory

The table keeps the directories and their derived indexes after a window is gone, which the old code did not. Measured on the first (cold)
open of a run, with a forced collection before and after: the heap grows by about 145 MiB, and that figure is the owner's own structures too
(the shown window holds the same objects), so the table's extra retention while a window is shown is a share of it and after the window
is released it is at most that. The independent review's estimate (not measured) is about 550-600 B per entry, so about 50-55 MiB for the 94k entries of one game folder and about 300 MiB at most with the table full; the 145 MiB above is the whole cold open and only bounds it from above. It is paid once per process instead of once per window. The resources smoke forgets the table before its cold
baseline and after the reload. The table is not released at session end; `DatArchive.ForgetSharedDirectories()` does it.

## Left (not done, larger or riskier)

`read` 257, `plan` 113 and `lighting` 106 MiB are mostly real payload: members inflated, hashed and decoded for each window (the plan inflates
every member again to hash it; the lighting readers decode their files per window). Caching those needs a content memo keyed by the same
authentication and is a separate slice. The second slice is ARC-WORLD-4984 ([second slice](map-window-load-allocation-4984.md)).
