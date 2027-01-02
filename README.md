# Arcanum Steamwoven

![Banner: a town of dark inlaid wood with smoking chimneys, a clock tower and a red airship; the steam weaves itself into cloth in the sky. Beside it stands the name Arcanum Steamwoven.](assets/readme/banner.webp)

A new engine for **Arcanum: Of Steamworks and Magick Obscura**, the 2001 role-playing game by Troika. It is written from
scratch, it is open source, and it plays the game from your own copy of Arcanum.

**It is an alpha, and it is not complete.** You can create a character, walk out of the crash site and play: talk, fight,
cast, build, steal, trade, travel. You will also meet bugs and missing pieces, so do not make this your first playthrough.

**What you need**

- Your own copy of Arcanum, from GOG or Steam; the launcher can import both. We test with the GOG release, version 1.0.7.4.
  The Steam copy is less tried: its import has not met a real Steam download yet.
- A Mac with Apple Silicon (M1 or later) and macOS 13 or later, or a PC with Windows 11 (x64). So far the game has been
  played on macOS 27 and on one Windows 11 device, a handheld PC.
- A build of the game from the [releases page](https://github.com/Simarglok/arcanum-steamwoven/releases).
  [How to start it](#get-it-running) is below.

This is an unofficial fan project. It is not affiliated with the owners of the game, and none of the game's files are here:
without your own copy there is nothing to play.

![A frame of the game: a street in Ashbury by day, with brick buildings, palms and street lamps, between the two bars of the original interface.](assets/readme/town-day.webp)

## What you can do in it

- **Make a character**, or take one of the ready-made heroes. Backgrounds, levels, skills, Fate Points and automatic
  levelling schemes are in.
- **Explore.** Every map of the game opens: the big world, the towns, houses, dungeons and caves. You travel by the world map,
  with random encounters on the way. Day turns to night, and people go to bed.
- **Talk.** Dialogues with their voices, quests, rumours, the logbook, reputations, newspapers.
- **Fight** in real time or in turns: blades, bows, guns, grenades, called shots, critical hits.
- **Use magick and technology**: spells, summoned creatures, schematics and the things you build from them.
- **Travel in company.** Companions follow you, fight, take orders and have opinions about what you do.
- **Live off it**: trade, gamble, repair, pick locks and pockets, lay and disarm traps.
- **Watch and listen**: the original music, sounds, movies and ending slides.
- **Save and load**, with a quick save.

![A frame of the game: Tarant at night, with a look into a lit house with a library and a fire, and street lamps outside.](assets/readme/town-night.webp)

![A frame of the game: trading with a villager: his goods at the left, what the hero wears at the right, and his price in words.](assets/readme/trade.webp)

These three pictures are frames of our own build, played with the mouse and without HD.

## What is missing

- **The gamepad interface is new, and most of it still looks plain.** Nobody has played the whole game with it yet. Its
  [new look](#the-new-look) has begun with the play screen; the other screens [follow](https://github.com/Simarglok/arcanum-steamwoven/issues/6417).
- **No multiplayer.** It comes [after the single-player game](https://github.com/Simarglok/arcanum-steamwoven/issues/3868).
- **Saves of the original game do not load**, and you cannot choose another module, such as Vormantown.
- **Small things differ from the original.** For example, a key ring cannot be picked up and objects
  cast no shadows.
- **It can still hang or crash on a Mac**; [we are working on it](https://github.com/Simarglok/arcanum-steamwoven/issues/3541).
- **Quests are checked mostly by automated tests**, not by people playing them. Expect surprises.

The long and exact version is the [coverage matrix](docs/requirements/coverage.md): what works and what is left, requirement
by requirement.

## The new look

The launcher and the gamepad interface are getting a look of their own, in two themes: **brass and dark wood**, and **thin brass on
dark glass** for play at night. You choose one, or **Auto**, which is dark while your device is in dark mode, in the launcher
(page Screen, line Theme) or in the gamepad options of the game: it is one setting. The mouse
interface stays that of the original.

**What you have today:** the launcher and the play screen of the gamepad are drawn in the new look, in both themes, since January 2027; an
older build still shows them plain. The rest is a **design that is still being built**, and the words beside each picture say so.

### The launcher

The launcher starts the game, finds your Arcanum, and keeps the settings for the screen, the rules and new builds. Both
pictures are the launcher as it is now, in the two themes. Still a design: the [name in letters of its own and a town](https://github.com/Simarglok/arcanum-steamwoven/issues/7053) whose
steam weaves itself into cloth, on the first page.

![A frame of the launcher: its first page in brass and dark wood, with the tabs Play, Screen, HD, Game and Advanced, a large brass Play button and the facts of the start at the right.](assets/readme/launcher-wood.webp)

![A frame of the launcher: the same page with the theme Dark Glass, in thin brass on dark glass, with Play in blue.](assets/readme/launcher-glass.webp)

### The gamepad interface

Pick up a gamepad and the screen changes: large texts, lists you walk through with the stick, and a line at the lower edge that names
the buttons. It shows the signs of your own gamepad: Xbox, PlayStation, Steam Deck or Nintendo. Everything is put together from one
kit of separate parts, so a panel can move or grow without being drawn anew, and a theme is only another set of the same parts.

![A frame of the game: the play screen for the gamepad in brass and dark wood at the railway station of Ashbury, with health, fatigue, gold, the quick slots and the button prompts over the world.](assets/readme/play-wood.webp)

![A frame of the game with the theme Dark Glass: the same place and the same screen in thin brass on dark glass.](assets/readme/play-glass.webp)

Both pictures are frames of the program of 1 January 2027, in the two themes. Since then the letters on the buttons are blue in the glass, and the
corner with the time, the bars and the experience strip below them have their new look ([new frames](https://github.com/Simarglok/arcanum-steamwoven/issues/7101) follow). The bag, the character, the talks and the other screens are next ([#6417](https://github.com/Simarglok/arcanum-steamwoven/issues/6417)).

**[More pictures of the new look](docs/player/new-look.md)**: the other pages of the launcher, more screens for the gamepad, the
pictures for your Steam library and how the kit of parts is made.

## Two sets of rules

You choose the rules at the first start and can switch them later in the options.

- **Steamwoven** (the default) is the original game with its known bugs fixed, a few doubtful rules made more
  logical and a few improvements.
- **Original** keeps the rules of version 1.0.7.4, odd ones included. Crashes and other purely technical bugs are fixed here too.

[How the two sets of rules differ](docs/player/rule-differences.md) lists every difference in plain words, one line each, with a
proposal to keep it or not. Developers find the exact description in the [registry of rule modes](docs/world/rule-modes.md).

## Controls

The mouse and the keys are those of the original: click to walk, talk, use or attack, **I** for the inventory, **C** for the
character, **L** for the logbook, **W** for the world map, **R** for combat, **Space** for turn-based, **F7** and **F8** for quick save
and quick load. All of them are in [Hotkeys](docs/player/hotkeys.md).

**A gamepad** plays the game too, with an interface of its own: pick it up and the screen changes, and the lower edge names the
buttons. Touch the mouse or a key and the original interface is back. A new game begun with the gamepad starts with turn-based
combat, unless you have chosen a mode before.

If something looks wrong, press **Ctrl+B** on a keyboard. The game writes a report with a picture, a log and a save into a folder on your
computer. It sends nothing anywhere, and the report holds pieces of your game, so do not publish it.

## HD

The game looks like the original. An optional HD pack redraws the interface and its texts and changes the light at night; the
characters and the world keep their original pictures. The **H** key switches it on and off. The pack is made from the game's own
art, so it stays on the player's device and is never shared here, and the tools with which you could make your own
[are not ready](https://github.com/Simarglok/arcanum-steamwoven/issues/2362). For now, play without it.

## Get it running

1. Take the newest build from the [releases page](https://github.com/Simarglok/arcanum-steamwoven/releases): the `.dmg` for a Mac
   with Apple Silicon, the `.zip` for Windows 11. These are nightly test builds, not finished versions.
2. Install and start it. The builds are not signed by a known publisher, so macOS or Windows stops the first start;
   the [player's instruction](docs/player/alpha-build.md) shows how to allow it.
3. Show it the folder of your Arcanum, choose the rules and press **Play**. Your Arcanum folder is only read, never changed.
4. When a newer build is out, the launcher offers it: press **Download it**, then **Restart now**.

**A Steam Deck or another SteamOS device?** There is a first test build, the `.tar.gz`: [how to install it and what to try](docs/player/steamos.md).

No Windows at hand? The launcher can unpack the GOG installer on a Mac. This, a Steam copy and the place of your saves are in the
same instruction.

### Build it yourself

You can also build it from this repository. Both the macOS and the Windows build are made on a Mac.

1. Install Godot **4.7.2 .NET** as `/Applications/Godot_mono.app`, with its export templates, and Xcode's command line tools.
   The build also needs .NET SDK **10.0.405**; if it is missing, the command below stops and prints how to install it.
2. Clone the repository and build:

   ```sh
   git clone https://github.com/Simarglok/arcanum-steamwoven.git
   cd arcanum-steamwoven
   ./arcanum package mac      # or: ./arcanum package win
   ```

The build is then in `artifacts/packages/macos` or `artifacts/packages/windows`. The rest is in
[packaged builds](docs/workflow/packaging.md).

## For developers

C# on .NET 10 with Godot 4.7.2. Reading the game's files, the rules and the state of the game do not depend on Godot; Godot
draws, plays sound and takes input. How the original behaves is read in its executable, and no code of the original or of its
reconstructions is used.

- [Where is what](docs/architecture/where-is-what.md): from a behaviour of the game to its code
- [Component catalogue](docs/project/status.md) and [documentation index](docs/README.md)
- [Vision](docs/project/vision.md), [architecture decisions](docs/architecture/decisions.md) and [research method](docs/research/method.md)
- [Contributing](CONTRIBUTING.md), [task workflow](docs/workflow/tasks.md), [agent rules](AGENTS.md) and the
  [issues](https://github.com/Simarglok/arcanum-steamwoven/issues), where the backlog lives

The toolchain is pinned ([toolchain](docs/workflow/toolchain.md)). The root checks, which need no game files:

```sh
dotnet restore Arcanum.Steamwoven.sln --locked-mode && dotnet build --no-restore && dotnet test --no-build --filter "TestCategory!=RealData"
python3 -B tools/research/dat_probe.py --self-test
python3 -B tools/original-oracle/oracle.py --self-test
python3 -B tools/local_dev/run_tests.py
./arcanum smoke self-test --headless
python3 -B tools/docs_check.py
```

A documentation-only change runs only the last one. Tests on your own game files are
[opt-in](docs/workflow/toolchain.md#opt-in-original-data).

`./arcanum` is the developer's launcher; `./arcanum --help` lists everything, and the
[launcher page](docs/workflow/local-development.md#project-launcher) explains it.

```sh
./arcanum setup                  # find the installed game and configure the launcher
./arcanum area                   # start the game from a developer build
./arcanum map NAME               # open one map
./arcanum run --kind KIND -- COMMAND   # any Godot run, export or dotnet build and test, one queue for all
./arcanum smoke pr --auto        # the smoke checks a change needs
./arcanum package mac|win|linux  # the player's build
./arcanum clean                  # which old builds may go; never delete artifacts/ by hand
```

`area` and `map` need a [developer build exported first](docs/workflow/local-development.md#universal-map-mode-candidate-arc-dev-015).

## Licence

The [MIT licence](LICENSE) covers only the project's own code and documentation, not Arcanum and not the products of others that
the project uses (the engine, libraries, fonts, tools). Each of those stays under its own licence: the
[third-party notices](THIRD-PARTY-NOTICES.md) say what was taken, from where and on which terms. Whoever uses the project
commercially has to remove or license the parts that are free only for non-commercial use; they are marked there (today there
are none). The one picture here made from the game's art is the
[app icon](assets/app-icon/README.md), drawn after its emblem.
