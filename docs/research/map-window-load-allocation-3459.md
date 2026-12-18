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
| `load.worker` (whole) | 700.8 (701.7 / 700.1 / 700.7) | 565.4 (571.1 / 562.4 / 562.6) |
| `open` | 145.1 | 26.0 |
| `actor` | 25.4 | 6.6 |
| `read` (strict + scene + copy) | 256.6 | 256.8 |
| `plan` | 113.5 | 113.5 |
| `lighting` | 105.9 | 105.9 |
| `transitions` | 12.1 | 12.0 (one run 19.7: the first load) |

Total: -135 MiB per load (-19 %). `read.strict` and `read.scene` trade about 18 MiB between them (the strict read now builds lazily the names the
index no longer builds in `open`); their sum is unchanged.

## Cause and change

Every load opened the module and resource archives again and parsed their directories (about 100 000 entries: a byte array per name, an opaque
array, the lower-cased name index, a SHA-256 of every raw name for the entry identity, a dictionary row per entry), only to throw them away with
the previous window.

- `DatArchive.OpenShared(path)` and the owner's open keep the parsed directory (`DatDirectory`: footer and immutable entries) in a process table
  of at most 16 files, keyed by path, length, last write time and the reader limits (the owner's open: by the input's authenticated SHA-256,
  role and limits). Each archive still has its own stream, so reads, disposal and the entry/archive check are unchanged; a changed file is parsed again.
- `AreaDataOwner` hangs the name index and the entry identities (built once per directory and input key) on the directory.
- The map load, the plan's member reads and the step inspector open their archives through `OpenShared`.

Same files admitted and verified: every input is still authenticated (path stamp memo or hash) before its directory is borrowed.

## Left (not done, larger or riskier)

`read` 257, `plan` 113 and `lighting` 106 MiB are mostly real payload: members inflated, hashed and decoded for each window (the plan inflates
every member again to hash it; the lighting readers decode their files per window). Caching those needs a content memo keyed by the same
authentication and is a separate slice.
