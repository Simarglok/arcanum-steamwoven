# Godot 4.8 with this project: trial (ARC-DEV-3865)

Slice 1 of epic [#3864](https://github.com/Simarglok/arcanum-steamwoven/issues/3864), run on 2026-12-31 at commit
`11de03760` (Apple M4 Pro, macOS 27.3, .NET SDK 10.0.405, runtime 10.0.16). A trial only: the project stays on Godot
4.7.2. All trial edits were made on a local branch and in a scratch worktree and are not in git. Of the .NET 10 epic
#3853, two items were still open: #3857 (new performance base line) and #5624 (the owner plays the .NET 10 package).

**Answer: the game builds, starts, plays, saves and loads on Godot 4.8 as on 4.7.2, and its pictures show no visible change,
in the original look and in HD. Nothing found forbids the switch. It brings little that the game does not already have, and Godot has
corrections for touch buttons and the rendering thread waiting for a later 4.8 release. Advice: go, but wait for 4.8.1, then
do slice 2. All of this is from one Mac; Windows was packaged and not run.**

## In plain words

| Question | Answer |
| --- | --- |
| Does it build? | Yes. The game client compiles without a change. One line of a developer tool had to change |
| Does it start and play? | Yes. The complete smoke run gives the same on both versions: 33 of 34 steps pass, 768 passed checks, and the one red step is the same ([below](#the-large-comparison)). The exported Mac game starts to the main menu |
| Does it save and load? | Yes, with the real game's data: quick save and load, the save list, the load after death, saves in the middle of a throw, an attack or a pickup |
| What gets better for the player? | By Godot's change list several faults of the Metal driver are repaired; by our runs also one cause of rare crashes (the count of a C# array), which our client already avoids |
| What gets worse? | The launcher can freeze in one layout until our side is changed; Alt+Enter gets a second meaning; a finger moves the launcher's lists twice, once by Godot and once by us |
| Which pixels change? | Nothing the eye can see. Two spell pages differ by at most 1 of 255 in about 0.2 % of their pixels, and the developer's diagnostic panel has other rounded ends on its scroll bar ([below](#pictures)) |
| How big are the packages? | Mac 244.0 MB against 252.0 MB on 4.7.2 (3 % less), Windows 262.6 MB against 263.2 MB, unpacked and without the movie programs the packager adds |
| Frame times | Not measured: such a run needs the owner's word. To measure: idle, walk and the 180 fps load scenario on the packaged build, and the memory after a long walk |

## What is proved, what is only read, what needs a device

| Statement | Standing |
| --- | --- |
| The client, the tool project and both labs build; both projects import | run on 4.8 |
| The complete smoke run gives the same checks as 4.7.2, real saves and loads among them | run on both, one commit |
| The pictures of the game are the same, original look and HD | run on both, with a second 4.7.2 run as the measure of chance |
| The exported Mac game (Apple Silicon) starts; the Windows export is complete and carries .NET 10.0.16 | Mac: run on both. Windows: the files checked, never started |
| The headless self-test passes on 4.8 after the changes [below](#what-had-to-change) | run on 4.8, two full passes; the single corrections were tried in more runs |
| The scroll bar's place and the finger's order do no harm on 4.7.2 | run: 3 of 3 self-tests pass |
| The launcher can end in an endless layout loop | run: 2 of 8 self-tests on 4.8, 0 of 5 on 4.7.2, 0 of 12 on 4.8 with the correction |
| Releasing a `StringName`, and an image under the rendering thread, still breaks | run on both with a [stress project](#known-crashes) |
| The packaging step for the macOS template does not fit | read in the template and in `tools/local_dev/mac_image.py`; the trial export went around it, and `./arcanum package` was not run |
| Alt+Enter switches to full screen by itself | read in Godot's upgrade page and pull request 39708; not pressed |
| Our finger scrolling and Godot's act together | read in both sources |
| The Metal corrections, the ANGLE correction | read in Godot's change list |
| Touch, pads, the frame rate and the graphics drivers on the Ally X | **only the device can show it** |
| Direct3D 12, Vulkan and OpenGL on Windows | **only a Windows machine can show it** |
| An Intel Mac, a macOS older than 27 | not tried |

## The large comparison

`./arcanum smoke complete`, one version after the other, both at `11de03760`. Each has 33 of 34 steps green and the same
768 lines `PASS`. The red step is `town` on both: the attack finds no route to a target three cells away. That was a fault of
the smoke run itself (#6871) and is repaired on main since. 4.8 wrote no error or warning of the engine that 4.7.2 does not write, and no
layout loop. Because of the red step the stage `resources` did not run in `town` on either version; it passed in the three other
steps that hold it, and alone.

**Speed, not a measurement.** In the complete run `resources` took 22 to 35 s on 4.8 and 10 to 16 s on 4.7.2. Run again alone,
twice on each version in turn, it took 12.5 s on 4.8 and 13.0 s on 4.7.2, so the difference did not come back.

**Memory, from the same logs and not a measurement.** The engine's own static memory is about 22 MiB higher at the start on
4.8 (58 against 36). The reported video memory is much higher too (Crash Site 610 against 232 MiB), but the old number was
wrong: 4.7.2 subtracts some textures twice on Metal, and 4.8 repairs that
([124497](https://github.com/godotengine/godot/pull/124497)). So these logs cannot say whether 4.8 needs more. Every limit
of ours that reads this number (the soak stage among them) has to be set again after the switch.

### Pictures

Each set was taken twice on 4.7.2 and once on 4.8; a difference counts only when the two 4.7.2 runs do not show it.

| Set | Result |
| --- | --- |
| HD at 2560 x 1440 with the interface kit, 44 pictures: dialogue, bubble, messages, logbook, schematics, inventory, loot, barter, sheet, maps | 43 the same in every pixel. In the other one the top bar differs in every pair of runs, also within one version |
| World, original look: map changes, object art, outside light, a lamp, object shadows by the hour | the same in every pixel |
| Menu, bar, sheet and text, original look, 52 pictures | the diagnostic panel (its changing numbers, the ends of its scroll bar), and two spell pages by at most 1 of 255, in 0.21 % and 0.26 % of the pixels |

The Crash Site run with its picture switch on ends with `AREA_SOURCE_PIXEL_MISMATCH` on both versions; without the switch the
step passes on both.

## What had to change

| Change on the trial branch | Why |
| --- | --- |
| `Godot.NET.Sdk` 4.8.0 in four projects, new lock files | the version |
| `SpinBox.Suffix` replaced by `Format` in `ViewerApp.HdReview.cs` | marked obsolete, and warnings are errors here. The only compile error |
| The launcher's lists keep the place of their scroll bar (`ScrollMode.Reserve` in `LauncherView.cs`) | the layout loop below |
| Two launcher tests send a finger as the engine does: the mouse copy first, then the touch, both down and up | 4.8 buttons take the touch itself and ignore the mouse copy; the old order made a button fire twice |

**The layout loop.** The program writes `Message queue out of memory`, then the line `Object was deleted while awaiting a
callback` 1,392,623 times, and ends or hangs. In the run that was traced it began on the page with the folder list, at
1920 x 1080 with the largest text and the margins of a television, after the focus moved down. The likely cause: the scroll bar appears, the wrapped
text gets narrower, its height changes, the bar goes again. Godot 4.8 changed how containers share their space, and the
same fault in scroll areas is open there
([126906](https://github.com/godotengine/godot/issues/126906), list
[126235](https://github.com/godotengine/godot/issues/126235)). With the place of the bar kept, 12 of 12 runs had no loop
(they still ended at the finger test, which was corrected later);
at the earlier rate of 2 in 8, chance alone would give that in about 3 of 100 cases. Other scroll areas of the game
(inventory, barter, item service, character sheet, diagnostics) were not tested for it.

**A finger.** In 4.7.2 a button acted on the mouse event that the engine makes from a touch. In 4.8 it acts on the touch.
By the engine's source a real finger works, because the mouse copy comes first and is over when the button acts. The scroll
areas changed too: 4.8 moves them by finger on every system and lets them glide on, while `LauncherView` moves them as
well. Slice 2 should take our own movement out.

## Known crashes

A small project (four threads make and release engine values while a fifth forces garbage collections) ran three times
per case and version, six seconds each, and the count ten times more. So few runs show that a fault is there; they do not prove
that one is gone.

| Case | 4.7.2 | 4.8 |
| --- | --- | --- |
| No engine values (control) | 3 of 3 pass | 3 of 3 pass |
| Count of an array | 4 of 13 fail (3 crash, 1 hangs) | 13 of 13 pass |
| Release of a `StringName` | 2 of 3 hang; 2 of 2 in a second round | 3 of 3 hang; 1 of 2 in the second round |
| Release of a `NodePath` | 1 of 3 hangs | 1 of 3 hangs |
| `StringName` left to the finalizer, release of an array, of a dictionary | pass | pass |
| Image released while the rendering thread uploads it | 3 of 3 fail (2 abort, 1 hangs) | 3 of 3 abort |

**A crash can look like a freeze.** In the hung `StringName` runs a thread had crashed in the engine, and Godot's crash
handler then waited for a lock that never came free, with the main thread waiting for a lock too. Such a run leaves no crash report. The
same was seen on both versions.

| Issue | On 4.8 | Evidence |
| --- | --- | --- |
| #2680, crash on the finalizer thread | **unchanged** for the likely cause | `Array.cs`, `StringName.cs` and `DisposablesTracker.cs` are identical in both versions; the release of a `StringName` breaks on both. The finalizer case itself did not break in three runs |
| #6801 and #6845, reading an array's count | **fixed** in the engine, as far as the runs show | 4.8 reads the count itself ([121334](https://github.com/godotengine/godot/pull/121334)); 0 of 13 runs fail against 4 of 13. Our crash was in the engine's own code and the one of the stress project that was looked at in the garbage collector, so it is the same call, not proved to be the same crash. The upstream report, [124016](https://github.com/godotengine/godot/issues/124016), is still open |
| #5686, image and rendering thread | **unchanged** | the engine function is identical; 3 of 3 runs abort. `HeldImage` has to stay |
| #6655, separate rendering thread with OpenGL | **half repaired**, not checkable on the Mac | the ANGLE crash is repaired ([122122](https://github.com/godotengine/godot/pull/122122)); the crash while new letters are uploaded is open ([126109](https://github.com/godotengine/godot/issues/126109)). The refusal has to stay |
| #3479, remote debugger lost at the restart | **unchanged**: stays repaired | run on both without a window, on Vulkan because our restart is refused with Metal: the restarted game keeps `--remote-debug` and connects to a listener again |
| #3485, smoke window keeps its old size | **unchanged**: not seen on either version | closed; its zoom floor stage passes on both. It was seen once, so one run says little |
| #6403, video memory of the soak stage | **not checkable** before the limit is set again | closed; no soak run on 4.8, because the number it reads [changes its meaning](#the-large-comparison) |
| #3496, #5326, macOS hang when processes start | not checkable | a fault of macOS itself, not of Godot |
| #5329, comparison of garbage collectors | **not checkable** now | the batch waits for the owner's go |

## macOS and Windows

- **macOS.** 4.8 needs macOS 13 on Apple Silicon and 11 on Intel; our package asks for 13 already. Its change list names
  repairs of Metal: a data race when shaders load (120545), a buffer overrun (120589), a crash at the start (123439). None of them is tied to a report of ours.
- **Windows (Ally X).** The list names: no more slowdown with mice that report very often (109639), all mouse moves handled
  when a touch screen is used (122825), automatic calibration of a pad's gyroscope, on by default (121487), smoothing of
  lines switched off on Direct3D 12 (123142). None of it was run.
- **HD text.** The same in every pixel on the Mac ([pictures](#pictures)), although two changes might touch it: neighbouring pieces of text
  with one font are shaped as one (122402), and kerning in the fallback text server (121546).

## The next slices

**Slice 2 (#3866), one pull request of middle size.** Four project files with lock files; five places in the two GitHub
workflows that fetch Godot; the version in the tools and documents; `mac_image.arm_template`, because the 4.8 template
holds one program for each processor (`godot_macos_release.arm64`) and no `.universal` one; the four changes above;
Alt+Enter switched off (`display/window/size/enable_toggle_fullscreen_shortcut`) or led to `ViewerWindowMode`; our finger
scrolling. The scroll bar's place and the order of the test's finger can go in before the switch: with both, 4.7.2
passes the self-test 3 of 3.

**Slice 3 (#3867), small for the pictures, the rest is measuring.** No picture of the game changed visibly, so no look
needs explaining.
What is left: the frame times above with `--kind solo`, the memory and the limits that read it, and the owner's play on the
Mac and on the Ally X, where touch, pads, Direct3D 12 and Vulkan are seen for the first time.

**Go, wait or not.** Go, with 4.8.1. The one crash that 4.8 repairs is already avoided in our client by #6801 and #6845; the
others stay. On 2026-12-31 Godot had 51 merged corrections marked for 4.8, among them a button that does not report its
release after a touch ([126692](https://github.com/godotengine/godot/pull/126692)) and the end of the rendering thread
([126350](https://github.com/godotengine/godot/pull/126350)). No date for 4.8.1 is known.

## How the trial was kept apart

The 4.8 editor and the export templates for macOS and Windows x64 came from the release page
[4.8-stable](https://github.com/godotengine/godot-builds/releases/tag/4.8-stable), were checked against its
`SHA512-SUMS.txt`, and the editor against Apple's notarization. They lie beside 4.7.2 in `/Applications/Godot_mono_4.8.app` and
in the template folder `4.8.stable.mono`; `godot_canonical` and the pins are unchanged. The C# packages came from the
editor itself. Every trial run had a home folder of its own (`HOME`), which moves Godot's settings, its shader caches and
the game's user folder; the HD pack in it was a copy. The runs wrote their smoke journal into a folder of their own.

## Not tried

Frame times; a soak run or a long session; any run on Windows, so also Direct3D 12, Vulkan, OpenGL, touch and pads; an Intel
Mac; `./arcanum package` itself; upstream's trial branch for the release fault; the 4.8 editor's window.

## Sources

[Upgrading to Godot 4.8](https://github.com/godotengine/godot-docs/blob/master/tutorials/migrating/upgrading_to_godot_4.8.rst),
[change list of 4.8](https://github.com/godotengine/godot/blob/4.8-stable/CHANGELOG.md), and the engine's source at the tags
`4.7.2-stable` and `4.8-stable`. Plain numbers in brackets are pull requests of `godotengine/godot`.
