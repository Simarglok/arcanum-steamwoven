# Comparing the compiled code of two commits (ARC-DEV-5899)

A change that only moves code (files into folders, a class into several files) proves it with one command:

```sh
./arcanum il-compare                          # HEAD with its merge base with origin/main
./arcanum il-compare --base REF --head REF    # two commits; the same one twice checks the comparison itself
```

It prints `il-compare PASS` with what it tolerated, or `il-compare FAIL` with the members that differ and the first
different line of each (at most 60 lines; the log it names has all). Exit code 0 is the same code, 1 is a difference,
anything else means that nothing was compared (a build failed), which is not a pass.

- **What is built.** Both commits come from git (`git archive`; uncommitted changes are not compared and the command says
  so) and are built side by side in one `dotnet` run of the [launch queue](toolchain.md#launch-queue-arc-dev-033): the
  viewer's tool project and through it the client, World, Session, Presentation, Data, Simulation, Scripting, Input and
  Executable. Both must pin the same SDK. The temporary folder is removed at the end.
- **Configuration.** `Debug` by default, because it keeps every `Debug.Assert`. `--configuration ExportRelease` compares the
  optimized code the player gets, which has no assertions and other `#if` branches.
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
- **Moves between types or assemblies** are reported as a missing and a new member: this command has no type map.
