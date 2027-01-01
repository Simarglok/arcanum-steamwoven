# Rules of the code structure

Why: code that is easy to find, parts that cannot reach into each other, and room for customization later, without a change of
behaviour. The plan, its order and its proof are in the epic [#5894](https://github.com/Simarglok/arcanum-steamwoven/issues/5894).

Owner decision (Aleksandr, 2026-12-25), word for word: «доделай задачи которые ждали, потом переходи к плану рефакторинга. Предлагаю
1 и 2 этап до запуска игровых задач».

## The rules

`tests/Arcanum.Session.Tests/Architecture` reads the source of `src/` with the compiler and checks them with the root tests. What
broke a rule on 2026-12-26 is listed in [`code-structure.tsv`](../../tests/Arcanum.Session.Tests/Architecture/code-structure.tsv)
(rule, name, number). The numbers only fall.

| Rule | Named in the list | Why |
| --- | --- | --- |
| A project refers only to the projects and packages `CodeStructureTests.cs` lists for it; only the client (`Arcanum.Godot`) names Godot | - | The rules run and are tested without the engine |
| `GameSessionOwner` and `TerrainViewerApp` do not grow, in lines or in files | `lines`, `files` | New behaviour goes into a class of its own |
| A source file has at most 1,000 lines | `long-file` | One topic, read in one go |
| A field of these two classes is set only in the file that declares it | `field-written-elsewhere`, the number of other files that set it | Who changes it is seen in one place |
| The running scene (`ViewerScene`: game, map, mode, walker, kit, rules) is set only by `TerrainViewerApp`; every other part of the client reads it | `scene-write`, the places in one file that set it or name a method that does | A part cannot switch the game or the map under the others |
| A session state class (`PartyDomain`, `Story` ...) is changed only by itself | `state-write`, the places in one file that set its members or change its collections | Its rules cannot be passed by |
| What all parts of the session share (`SessionCore`: version, hero's place, random numbers, rules, difficulty) is set only by `GameSessionOwner`; the random numbers are every part's to use | `core-write`, the places in one file that set it | A part cannot move the hero or switch the rules under the others |
| `SessionCore` knows no session state class and no large class, not even through the types of its members | `core-reaches` | A part names each class it uses |
| A session state class hands out no collection that others can change | `open-collection` | The same |
| A port of the script world (`AreaScriptWorld`) and of the AI scene (`AreaAiScene`, `AreaAiSharedPorts`) is required | `optional-port` | A forgotten port is a compile error, not a refusal at run time |
| Rules (`RuleMode`, `GameRules` and the profiles in it) are never left to a silent default | `defaulted-rules` | A call that forgets them plays by the wrong mode |
| An option of the rules is applied only in the function marked `AppliesRuleOption` beside its formula | - | A call past it would play without the player's setting |
| No other class is given `GameSessionOwner` or `TerrainViewerApp` or keeps one | `holds-large-class` | A class says what it needs: a port |
| A new comment says first what the code does; a task code stands last or only in the commit. Old text stays | - | The reader wants the behaviour, not its history |

The comment rule needs the diff, so `./arcanum smoke verify-pr` checks it
([`structure_check.py`](../../tools/local_dev/structure_check.py)), and there a raised number fails too.
It also counts `lines`, `files` and `long-file` as the tests do, without a build: `python3 -B -m tools.local_dev.structure_check`
names what is over its limit, else says how many lines the two large classes have left.

A part that a state class holds (`HeroLists`, `ObjectRecords` ...) counts as the class itself: the names of its changing methods stand in `PartChanges` of `Measures.cs`, and a new one is added there.

The tests cannot see a change through a local name (`var order = _party.Order; order.Add(x)`), nor a collection that a method hands out
through one, and they do not read `tools/terrain-viewer`, whose app derives from the client's.

## A window

A new window, and an old one when it is rewritten anyway, is a class of its own in the shape `IViewerWindow`
([`ViewerWindows.cs`](../../src/Arcanum.Godot/Interface/ViewerWindows.cs)); the first is
[`FateWindow.cs`](../../src/Arcanum.Godot/Character/FateWindow.cs). It gets the `ViewerScene` and one port with what it asks of
the client, at most 40 members (`./arcanum port-report`, a `class` row in `tools/il-compare/ports.tsv`), never the client or the session's owner.

| The shape asks | What the window answers |
| --- | --- |
| `IsOpen` | Is it on screen |
| `Close(reason)` | It closes, or does nothing when it stays open for this reason. Called only while it is open |
| `SceneClosed()` | The map on screen goes away: a load, a failure, the end of the program. Not sent for the walk between the Crash Site and its cave, which both stay loaded |
| `SessionReplaced()` | Another game took over without a load of a map; the scene already holds it, its walker and its map |
| `MapWindowMoved()` | The same game goes on in another part of the same map |

- The three events stay apart, because windows forget different things at each. None has a default: a new window that forgets one does not
  compile, and an empty answer says why it is empty.
- `TerrainViewerApp` holds one written, ordered list, `_windows`, and uses it for closing and for these events only. The frame, the order of
  drawing, the keys and the bar's buttons stay calls by name at their written place. No window enters itself in the list, and there is no event bus.
- A load that opens another map closes the scene; it does not call `SessionReplaced`. A window that keeps something of a game compares the
  game's mark (`ObjectMark`) with the scene's when it uses it.
- The client still names a window where it stands in the frame, takes keys, has a button, starts reading its art and is left out of
  the save's picture. The port is answered in `TerrainViewerInterfaceModes.cs`, beside the list.

## A class cut out of the session

`FlightDomain` (the shots, spell missiles and projectiles in the air) is the first one; the next cuts have the same shape:

- **The class** holds the state and every method that changes it, in `<Name>Domain*.cs` files of one topic folder. Lists and counters are private, others get read-only views.
- **Its constructor** takes `SessionCore` and one port, never `GameSessionOwner`, and keeps both in readonly fields. A closed state class it needs is given beside them.
- **The port** (`IFlightPort`) names the ways back, at most 10. It stands above the class that asks; `GameSessionOwner` implements it explicitly. What changes later (`Goals`) is asked anew each time, never kept.
  A class that asks nothing back has no port (`ObjectFlagDomain`).
- **The old names** that callers use on an object stay in one file of `GameSessionOwner` (`GameSessionFlights.cs`) as plain forwarders: the public ones for the host, the private ones for the
  rest of the session. Static methods, nested records and views are named at the class itself (`FlightDomain.TurnedBack`, `_flights.Shots`).
- **The order**: `SessionCore`, then the state classes, then the cut classes in the order in which they were cut. A class is given only what stands before it and reaches the state of all others
  through its port; a static rule without state (`DropCellFits`) may still be called at `GameSessionOwner`. That one stands last and makes them all; a class asks its port nothing while it is made.
- **The restore** keeps its order: `SessionRestore.Read` ([`SessionRestore.cs`](../../src/Arcanum.Session/Saves/SessionRestore.cs)) calls the static checks where `Restore` did and never sees the session; `GameSessionOwner.Restore` makes one from the
  parts it gives back (`RestoredSession`). A class reads its own part back; a part of `GameSessionOwner` is read in the file that captures it (`ImportGoals`). A check that needs what stayed behind stays too (`ImportMissiles`, beside the spell runs).

## A class cut out of the client

`ViewerEyeCandy` (playing and drawing eye candy, and its light) is the first one, `ViewerBodies` (standing and walking bodies) the second, `ViewerSound` the third, `ViewerFallenBodies` (the fall and the lying body) the fourth, `ViewerCursorItem` (the item on the game cursor) and `ViewerHeroThrow` the fifth and sixth, `ViewerCursor` (the cursor's art), `ViewerHoverRing` (the ring round the hovered object), `ViewerHeroItems` (wearing, taking off and repairing in the inventory window), `ViewerMaintainBar` (the bar of the maintained spells), `ViewerWispGlow` (the glow of the wisps in the relit look) and `ViewerBarCounters` (the counters of the interface bar) later ones; the next cuts have the same shape:

- **The class** is `Viewer<Topic>*.cs` in the topic folders and holds the state and every method that changes it. Private is what only it uses. It is no Godot node: the app stays the only one.
- **Its constructor** takes `ViewerScene` and one port, never `TerrainViewerApp`, and keeps both in readonly fields. What runs now it reads from the scene.
- **The port** (`IEyeCandyPort`, above the class) names the ways back, at most 40, by their old names. The app implements it explicitly in `TerrainViewer<Topic>Port.cs`. An answer is asked anew
  each time and never kept: a load puts another game and another map behind it.
- **The old names** stay in that same file as plain forwarders, for the rest of the client and for the smoke stages, so the tool assembly stays identical. Fields that smoke stages change are internal.
- **The order**: `ViewerScene`, then the cut classes in the order in which they were cut. The constructor of the app (`TerrainViewerInterfaceModes.cs`) makes them all; a class asks its port nothing
  while it is made and is given only what stands above it. Frame, ready, exit and reset lines stay in the app and call the old names.
- **What il-compare still shows**: a moved method that asks the port, as `changed in its move`. With the old names put back for those of the port its text must be the one on `main`.

## When the test is red

- **MORE**: the change broke a rule at the place named. Correct the code, not the list.
- **LESS**: something was repaired. Write it down, in the same PR; the lines of the two large classes only when they are more than
  250 below their number:

  ```sh
  ARC_STRUCTURE_UPDATE=1 ./arcanum run --kind dotnet -- "$(python3 -B tools/local_dev/sdk.py)/dotnet" test tests/Arcanum.Session.Tests --filter "FullyQualifiedName~CodeStructureTests" -v q --nologo --logger "console;verbosity=minimal"
  ```

- **A rename or a move** shows as MORE and LESS. The same command takes the new name as long as the rule's sum does not grow (never a new
  long file). Look at the lines it added: one repaired and one new fault look the same.
- **A merge conflict in the list** (two tasks lowered neighbouring lines): keep both sides, delete the markers, run the command. It
  measures the merged source and takes the lower of two lines, so nobody works a number out by hand.
- **A number that has to rise** needs the owner's word. Change the line by hand and add a fourth column with the date and the reason;
  `verify-pr` lets a raised line pass only with a new reason.
