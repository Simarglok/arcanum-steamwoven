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
decision (90 s when the queue is free), no gate: exit 0 means measured, also above the limit; anything else means that nothing was measured.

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

- Each member of the old class outside the slice counts once, however often it is used, inherited members too. Uses in the
  constructor of the old class do not count, nor the initial values of its fields.
- **Read or change.** A field of the old class counts as a read, and each change made to what it holds counts by its own name
  (`_npcArrows.Remove`). A method is a change when it, or anything it calls in this repository, may change the class or something
  the class holds.
- The report follows where a value came from (`AssemblyCode.Flow.cs`): through locals, closures, `async` and iterator methods,
  lists, elements, results, references and arguments, whatever the order of the code. **In doubt it is a change**: a query that fills
  a cache, a delegate the class holds, whatever it does, an interface nothing here implements. For code of other libraries the
  name decides (`Add`, `Clear`, `Set…`, a method that returns nothing, a `ref` argument, an array that is read into). The number of changes is therefore
  rather too high than too low; a list written as `[_bag]`, for one, adds a change `_bag.Value` that is not there.
- What a method outside the slice hands out goes by that method (`Give.Put`), not by the field it took it from. Methods that share
  a name are told apart by their parameters.
- The class itself given to other code, or put into another object, counts as one, `this to NAME`; it stands for every member that
  code uses, so look at it.
- The line also says how many of the slice's own members the rest of the old class uses: the size of the new class's open side.
- Not counted but listed: members from the `core` row and static methods, which go wherever they belong.
- The number is of today's code. A member that only the slice uses can move along with it; adding its file, or the file from that
  method on, to the row shows the effect.

It cannot see: a change through an object that the slice keeps in a field of its own (`_mine.Add(_bag)`, later `_mine[0].Put(1)`);
the read of `_bag` is counted, the change is not. What reflection does. What code of another library does later with an object it
was given. A change through a static field that other code keeps the class in.
A member that the old class implements for an interface alone, when a nested class of the slice calls it through that interface.

A row that names a file without a member of the class, a member or a method that is not there, or a class that does not exist is an
error, never a low number. Only a `shared` row may name a class that is still to come.

## What an existing class counts

The ways back are in what the class is given: parameters of its constructors and methods, settable members, its events, with those of
its base classes.

- A delegate is one way back. A port, that is an interface or an abstract class, is as many as it has members. A record or struct
  given to the constructor has each of its members counted, also inside another record or a tuple. So has a class that holds nothing
  but ways back. What a port's method, a delegate or a property hands out is opened in the same way.
- A class whose constructors are all private is given what its private ones get, or what its static methods that make one get,
  whichever is more. A method that implements an interface for that interface alone counts like a public one.
- A list or an object of ways back that the class only hands out counts too, because others can fill it. An object with state of its
  own that has such a member is named.
- **Grouping does not help.** The same members in a record, in a record inside a record, inherited, or split over two interfaces
  never give a lower number (tests).
- The same port given twice counts once.
- Any other class of this repository, one with state of its own, is named in a last line and not counted, however it is wrapped.
  Whether one may be there is a question of the order of the classes: the old class itself in that line is the cut not made. Lists,
  arrays and objects of other libraries that are given stand in a line of their own: shared state, to be looked at.

It cannot see a way back through a static field, or through `object` and a cast.

## The planned cuts of stage 2

Measured on 2026-12-26 at `8d4b75423`; the names are in the command's output.

| Cut | Ways back | Read | Change | Limit | Over | Its members the rest uses |
| --- | --- | --- | --- | --- | --- | --- |
| `session-flights` | 21 | 12 | 9 | 10 | 11 | 27 |
| `session-spell-runs` | 41 | 22 | 19 | 10 | 31 | 37 |
| `session-carry-load` | 55 | 27 | 28 | 10 | 45 | 27 |
| `client-sound` | 39 | 21 | 18 | 40 | within | 95 |
| `client-eye-candy` | 67 | 25 | 42 | 40 | 27 | 48 |
| `client-bodies` | 58 | 23 | 35 | 40 | 18 | 49 |

Only the sound fits as its files stand today. The flights are 11 over. The other four need another cut or a move of the state they
share first, before their issue starts.

For comparison, two classes that were cut out before this rule: `AreaProjectileFlights` has 66 ways back, `SessionSpellCaster` 95.
`SessionCore` and `ViewerScene` do not exist yet; their rows report the size once they do.
