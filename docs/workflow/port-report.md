# How much a class reaches back into the classes around it (ARC-DEV-5900)

Epic [#5894](https://github.com/Simarglok/arcanum-steamwoven/issues/5894) cuts `GameSessionOwner` and `TerrainViewerApp` into
classes. A cut is worth something only when the new class needs little of the old one, so the epic limits it: 10 ways back for a
part of the session, 40 for a part of the client. One command counts them, on any commit:

```sh
./arcanum port-report                          # every line of tools/il-compare/ports.tsv, on HEAD
./arcanum port-report Arcanum.TerrainViewer.ViewerFallenBodies # one line of it
./arcanum port-report --plan FILE [--ref REF]  # a list of your own, to try another cut; another commit
```

It builds the commit once in the [launch queue](toolchain.md#launch-queue-arc-dev-033) (uncommitted changes are not measured and
it says so) and reads the compiled code with `tools/il-compare` (`Ports.cs`, tests in `PortsTests.cs`). It is a number for a
decision (90 s when the queue is free), no gate: exit 0 means measured, also above the limit; anything else means that nothing was measured.

## The list

`tools/il-compare/ports.tsv`, tabs between the columns, blanks inside a list:

| Row | What it reports |
| --- | --- |
| `slice NAME OWNER LIMIT FILES` | A planned cut: which members of the owner these files use and do not hold themselves. `File.cs:First..Next` takes the part from one member up to another (`Next` stays outside), `File.cs:First` the rest of the file, `File.cs:..Next` its beginning; a file may stand there several times |
| `core OWNER MEMBERS` | What every part gets from the shared core or scene. A slice names those it uses and does not count them |
| `view OWNER MEMBERS` | State that will be a closed class of its own, below the planned ones. A slice says a second number: without the reads of these members, changes still count |
| `class TYPE LIMIT` | A class that exists: what it is given to reach back with |
| `shared TYPE` | The core or the scene itself: its public and internal members, a settable one counted twice |

The PR that carries out a cut replaces its `slice` row with a `class` row; a test fails while a row names a file that is gone.

## The two numbers

A planned cut and a class that exists say the same two, so the number before a cut and after it can be compared:

```text
class Arcanum.TerrainViewer.ViewerEyeCandy: 22 ways back kept (limit 40), 1 passed with calls
  kept, 22 by constructor(client): IEyeCandyPort: SpellMapActive, SpellData, ...
  passed, 1 by AddEyeCandyLights(near): Func`5<...>: near
```

- **Kept**: what the class has all the time. That is what its constructor is given, members that others set, its events, lists that others fill, and a parameter that its method, static or not, puts into the object,
  into another object of the class that it is given or into a static field of the class, itself or by what it calls. For a planned cut the members of the old class that it uses come first (`change`, `read`). **The limit is for this number.**
- **Passed with calls**: every other interface, delegate or record of them that a method gets as a parameter, also a static method, so a static class has these too. The class can use it while the call runs. It is printed beside the limit with its names, never left out:
  through it the class does reach the rest of the game.
- **Set back in a `finally`** is passed too: a field that takes the parameter for the length of the call (`_activeSpellSystem` of the spell runs), when the same method sets it to null in a
  `finally` that no condition, no way out and no call before the `try` can skip, and no method of the class copies the field. Set back in any other way counts as kept.
- What is kept in one place and passed in another counts once, as kept. In doubt a parameter is kept: one that goes into another object of the class (or of a class above or below it, or in a list of them), also when a `finally` takes it out again or the field holds only numbers; a method without code here, an `async` method that puts it into a field, a lambda that does.
  A field whose type has no place for a way back, at any depth, keeps none: numbers, or a list of them.
- `(leads back to GameSessionOwner through SessionSpellCaster)` marks a passed interface behind which the old class stands: a type of this repository that answers it is the old class or holds it in its fields, at any
  depth; the shortest way is named. For a slice the old class is its owner, for a class every owner in the list. No mark does not mean that there is no way: a delegate is not followed, nor what stands in
  a field of type `object`.

## What a planned cut counts

- What the slice is given itself counts by the rules of an existing class (below), without the constructor of the old class, for the methods and hooks that the rest of the class or others use.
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
- The line also says how many of the slice's own members the rest of the old class uses, and a line below names them: the size of the new class's open side.
- Not counted but listed: members from the `core` row and static methods of the old class that the slice uses, which go wherever they belong. What a static method of the slice is given counts like that of any other method.
- The number is of today's code. A member that only the slice uses can move along with it; adding its file, or the part of
  the file it stands in, to the row shows the effect.

It cannot see: a change through an object that the slice keeps in a field of its own (`_mine.Add(_bag)`, later `_mine[0].Put(1)`);
the read of `_bag` is counted, the change is not. What reflection does. What code of another library does later with an object it
was given. A change through a static field that other code keeps the class in.
A member that the old class implements for an interface alone, when a nested class of the slice calls it through that interface.

A row that names a file without a member of the class, a member or a method that is not there, or a class that does not exist is an
error, never a low number. Only a `shared` row may name a class that is still to come.

## What an existing class counts

The ways back are in what the class is given: parameters of its constructors and methods, settable members, its events, with those of
its base classes. Which of them are kept and which are passed: [the two numbers](#the-two-numbers).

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

It cannot see a way back through a static field of another class, one put into an object of the class that comes as `object`, as an interface or inside an object of another class, a parameter that the class hands on to another object it was given with the same call, or through `object` and a cast. Nor does it see work that
is stored to run later without a delegate in the field: a kept `Task` of an `async` method, a lazy sequence (`_all.Select(x => x + port.Cell)`), a callback registered with another library
(`token.Register(port.Revise)`); such a parameter is reported as passed.

## The planned cuts of stage 2

The first measurement (2026-12-26, whole files): flights 21, spell runs 41, carry load 55, eye candy 67, bodies 58, sound 39. Only the sound fitted.
The list now holds the cuts that fit; why these, what else was measured, and the order of the work are on the page
[stage 2: the cuts inside the limits](../architecture/stage-2-cuts.md).

For comparison, two classes that were cut out before this rule: `AreaProjectileFlights` had 66 ways back, `SessionSpellCaster` 95, kept and passed together (2026-12-26).
`SessionCore` has 15 open members, 5 of them settable (20 in the report): the random numbers by every part, the other four by `GameSessionOwner` only.
`ViewerScene` has 17 open members, 7 of them settable, all set by the client's app only.
