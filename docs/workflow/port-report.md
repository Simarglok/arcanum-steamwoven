# How much a class reaches back into the classes around it (ARC-DEV-5900)

Epic [#5894](https://github.com/Simarglok/arcanum-steamwoven/issues/5894) cuts `GameSessionOwner` and `TerrainViewerApp` into
classes. A cut is worth something only when the new class needs little of the old one, so the epic limits it: 10 ways back for a
part of the session, 40 for a part of the client. One command counts them, on any commit:

```sh
./arcanum port-report                          # every line of tools/il-compare/ports.tsv, on HEAD
./arcanum port-report session-flights          # one line of it
./arcanum port-report --plan FILE [--ref REF]  # a list of your own, to try another cut; another commit
```

It builds the commit once in the [launch queue](toolchain.md#launch-queue-arc-dev-033) (uncommitted changes are not measured and
it says so) and reads the compiled code with `tools/il-compare` (`Ports.cs`, tests in `PortsTests.cs`). It is a number for a
decision (70 s when the queue is free), no gate: exit 0 means measured, also above the limit; anything else means that nothing was measured.

## The list

`tools/il-compare/ports.tsv`, tabs between the columns, blanks inside a list:

| Row | What it reports |
| --- | --- |
| `slice NAME OWNER LIMIT FILES` | A planned cut: which members of the owner these files use and do not hold themselves. `File.cs:Method` takes a file from that method on |
| `core OWNER MEMBERS` | What every part gets from the shared core or scene. A slice names those it uses and does not count them |
| `class TYPE LIMIT` | A class that exists: what it is given to reach back with |
| `shared TYPE` | The core or the scene itself: its public and internal members, a settable one counted twice |

The PR that carries out a cut replaces its `slice` row with a `class` row; a test fails while a row names a file that is gone.

## What a planned cut counts

- Each member of the old class outside the slice counts once, however often it is used. Uses in the constructor of the old class
  do not count.
- **Read or change.** A member changes state when it, or anything it calls in this repository, writes a field of something that
  was not just made. A field of the old class counts as a read, and each change made through it counts by its own name
  (`_npcArrows.Remove`). For code of other libraries the name decides (`Add`, `Clear`, `Set…`, a method that returns nothing).
  In doubt it is a change, so the number of changes is an upper bound: a query that fills a cache is one too.
- The line also says how many of the slice's own members the rest of the old class uses: the size of the new class's open side.
- Not counted but listed: members from the `core` row and static methods, which go wherever they belong.
- The number is of today's code. A member that only the slice uses can move along with it; adding its file, or the file from that
  method on, to the row shows the effect.

## What an existing class counts

The ways back are in what the class is given: constructor and method parameters, settable members, its events.

- A delegate is one way back. An interface is as many as it has members. A record or struct given to the constructor has each of its
  members counted. So has a class that only holds such things, a tuple, and a list of them.
- **Grouping does not help.** The same members in a record, in a record inside a record, or split over two interfaces give the
  same number (tests).
- The same port given twice counts once.
- Whole classes with methods of their own are named in the last line and not counted. Whether one may be there is a question of
  the order of the classes: the old class itself in that line is the cut not made.

It cannot see a way back through a static field, or through `object` and a cast.

## The planned cuts of stage 2

Measured on 2026-12-26 at `8d4b75423`; the names are in the command's output.

| Cut | Ways back | Read | Change | Limit | Over | Its members the rest uses |
| --- | --- | --- | --- | --- | --- | --- |
| `session-flights` | 18 | 12 | 6 | 10 | 8 | 27 |
| `session-spell-runs` | 39 | 21 | 18 | 10 | 29 | 37 |
| `session-carry-load` | 47 | 24 | 23 | 10 | 37 | 27 |
| `client-sound` | 33 | 21 | 12 | 40 | within | 95 |
| `client-eye-candy` | 53 | 25 | 28 | 40 | 13 | 48 |
| `client-bodies` | 51 | 22 | 29 | 40 | 11 | 49 |

Only the sound fits as its files stand today. The flights are 8 over. The other four need another cut or a move of the state they
share first, before their issue starts.

For comparison, two classes that were cut out before this rule: `AreaProjectileFlights` has 55 ways back, `SessionSpellCaster` 85.
`SessionCore` and `ViewerScene` do not exist yet; their rows report the size once they do.
