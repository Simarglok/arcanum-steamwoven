# Comparing the compiled code of two commits (ARC-DEV-5899, ARC-DEV-5900)

A change that only moves code (files into folders, a class into several files) proves it with one command:

```sh
./arcanum il-compare                          # HEAD with its merge base with origin/main
./arcanum il-compare --base REF --head REF    # two commits; the same one twice checks the comparison itself
./arcanum il-compare --move-map FILE          # members went to another class: each is compared with its origin
```

It prints `il-compare PASS` with what it tolerated, or `il-compare FAIL` with the members that differ and the first
different line of each (at most 60 lines; the log it names has all). Exit code 0 is the same code, 1 is a difference,
anything else means that nothing was compared (a build failed), which is not a pass.

- **What is built.** Both commits come from git (`git archive`; uncommitted changes are not compared and the command says
  so) and are built side by side in one `dotnet` run of the [launch queue](toolchain.md#launch-queue-arc-dev-033): the
  viewer's tool project and through it the client, World, Session, Presentation, Data, Simulation, Scripting, Input and
  Executable. Both must pin the same SDK. The temporary folder is removed at the end.
- **Configuration.** `Debug` by default, because it keeps every `Debug.Assert`. `--configuration ExportRelease` compares the
  optimized code the player gets, which has no assertions and other `#if` branches. There the pins report a whole body with an early
  `return` that became a method, although nothing changed; `Debug` does not.
- **Time.** About 100 s on the owner's Mac with little else running, 150 to 220 s while other lanes build and test
  (2026-12-25). The comparison of 102,000 methods is 5 to 12 s of it, the rest is the two builds.

The comparison is `tools/il-compare` (tests: `tests/Arcanum.IlCompare.Tests`, in the root solution). It reads the files with
`System.Reflection.Metadata`: loading them, as `tests/Shared/MethodIlHash.cs` does for the oracle receipts, would need every
Godot assembly to resolve and could hold only one of two assemblies with the same name.

## What counts as the same

Every type, field, property, event and method of a build is a text: its flags, signature, attributes, default values and
instructions, with each token replaced by the name of what it refers to. The two builds must have the same set of texts per
type. The order of the files, the folder of the checkout and line numbers are not in the texts.

Lambdas, closures, local functions, iterators, async methods, anonymous types and generated regular expressions have names
with a running number that changes when a neighbour moves. They are written out at the member that uses them and compared by
content. So is a file-local type when several files have one of that name. Generated code that no member uses is compared as members of its own.

These differences are tolerated. Those that change something at run time are printed, so read them:

| Tolerated | Condition |
| --- | --- |
| Compiler numbers | the content is the same; not printed |
| Godot script paths (`res://X.cs`) | the new path is the one of the file's rename in git, or of `--script-map FILE` (`OLD<tab>NEW` per line); not printed |
| Field initialisers of a partial class in another order | the same initialisers; two that stand in one file on both sides keep their order; two that swap do not set a static field of this assembly that the other one reads or sets, also through the methods they call |
| Godot's generated member tables in another order | the same statements, and all of them in files of Godot's source generators |
| Godot's list of script classes in another order | the same classes; not printed |
| Properties and public fields declared in another order | only reflection sees it; a JSON writer writes them in this order, so check a type that is saved |

## A change that moves members to another class

The move map says what went where, one line each with tabs between the words (no overload named means all of them):

```text
member	Arcanum.Session.GameSessionOwner._flights	Arcanum.Session.SessionFlights._flights
member	Arcanum.Session.GameSessionOwner.Launch	Arcanum.Session.SessionFlights.Launch
same	Arcanum.Session.GameSessionOwner._core	Arcanum.Session.SessionFlights._core
type	Arcanum.Session.OldRow	Arcanum.Session.NewRow
```

- `member`: a field, property, event or method. Its lambdas, iterators and the initialiser of a field go with it. The code must be the
  same after the move; its access (`private`, `internal`) may differ, and so may the compiler's notes on null (`string?`). A field may become a plain
  property of the same type and attributes, static only if the field was. Initialisers that move keep their order
  inside one new class; between two new classes the order is the one in which the old class creates them, which you read in its constructor.
- `same`: a field, or a property with a field of its own, that the new class has beside the old one and that holds the same object. You check in the constructor that it is given that object.
- A line that names nothing is an error, not a pass.

**An old reference kept.** The easiest mistake of a move: the new class takes an object in its constructor, the old class later sets its own field to
another one (`_audio` after a restart of the sound), and the new class goes on with the first. The code of the moved methods is equal, so only the fields show
it: when either field of a `same` line is not `readonly`, the report says `not always the same: NEW stands for OLD, and one of them is not a readonly field`.
Without the `same` line each moved method that uses the field is `changed in its move`. The repair is to read the field when it is needed, through the port
or the shared core or scene, not to keep it.

What still stands at the old place must be a plain forwarder: it calls the same overload of the new place with its own arguments in their order, reads or
writes the field, and does nothing else. A method that reads a moved field through such a property counts as the same code (a trial with the
session's random numbers, actor, rules, difficulty and revision in one new class: 400 methods read them through properties, 4 lines were left to explain).

The result of such a change is `il-compare FAIL`, because the new class, its constructor and the field that holds it are new. The PR explains each
line that is left; the `tolerated` lines say how many members moved, through which field the old names pass on, and which initialisers went along.

## Pins: the order of calls, the resets and the subscriptions

Every run also compares what the client does in order, on the compiled code of both sides:

| Pin | What must be equal |
| --- | --- |
| order | the calls, writes, conditions, loops and `try` borders, in their order, of `ProcessViewerFrame`, `AdvanceWorldGrid`, `_Ready`, `_ExitTree`, `ClearReadyMetrics`, `StopAreaTransitions` and `ReplaceAreaSession` |
| reset | the fields written from each of the last four, through every method of the client they may run; and per method what it writes and calls and under which conditions, so that a reset that is lost in one place is seen although another place writes the same field |
| event | for each event and each method, `+=`, `-=`, `Connect` and `Disconnect` with their handlers and the conditions that leave them out, in their order. A handler added under its old name and removed under its new one is reported: these are two delegates, and it stays subscribed |

A forwarder, a method that exists on one side only, a local function and the one implementation of an interface of the client are read as if
their code stood in the caller. So a call that became a forwarder, lines that became a method and a call through a port are equal. A field that
exists on one side only and holds a class of the same assembly is read as the class itself: `this._sound.Stop()` is what `this.Stop()` was.
A `pins:` line per assembly says how much was compared. The names of the methods are in `tools/local_dev/il_compare.py`; one that is gone from the base is an error.

## What it cannot see

- **Inlined constants.** The compiler writes a `const`, a `nameof` and a constant expression as its value. A changed value is
  reported wherever it is used, but a use replaced by an equal number is not.
- **Resources and project files.** Scenes, `project.godot`, `.uid` files, embedded files and what a project copies or packs. A
  scene that still names the old path of a moved script passes here and fails in Godot.
- **Native code.** What ReadyToRun or the JIT makes of the same instructions, and native libraries.
- **Some effects of the order of initialisers.** Seen are static fields of the same assembly through direct calls,
  iterators, async methods, lambdas and static constructors. Not seen are a
  delegate from elsewhere or an override that is called, the content of a shared list or dictionary, another assembly and files on disk. A swap may also be reported that does no harm:
  a lambda counts as run where it is made, and two initialisers that fill one cache through a method count as dependent.
- **The order of members** apart from the table above, and the other branches of `#if`.
- **What a package holds.** The name and version of each referenced assembly are compared, not its content.
- **Code that is not built:** tests, probes, labs and Python tools.
- **Moves to another assembly** are reported as a missing and a new member: the move map works inside one assembly.
- **What the new class is given.** Whether a constructor passes the right object, and when the new class is created, is read in the source.
- **Which of two new objects of one type** a pin's step runs on: the comparison of the method itself shows it, the pin does not.
- **Which value** a pin's step gets when the text is the same: a local that is set twice, a long call as an argument, a field read before or after it is written.
  The seven methods are often changed in a slice and stand in the list with their first different line only: read their whole diff, the pin says what still happens and in which order.
- **Order below the seven methods.** For the methods they call, a pin names what is lost or new, not a new order; the method itself is in the list of changed members.
- **The way from the client into another assembly** ends at the call: World and Session are compared member by member only.
- **A struct in a moved field.** A method called on it through a property works on a copy. Without arguments and on a `readonly` struct of this repository or a nullable value (`int?`) that is the same, and so is
  `?.` on a nullable value;
  any other use is reported, also a harmless one.
