# Topic folders of the source projects

The files of `Arcanum.World`, `Arcanum.Session` and the game client
(`Arcanum.Godot`) lie in topic folders, one level deep, with the same names in
every project. [`source-folders.csv`](source-folders.csv) is the map: project,
file name or name pattern, folder (`.` is the project's root). Of several
matching patterns the one with the most characters besides `*` decides, so a new
part of a split file (`AreaAiHost*.cs`) needs no row. A new file no pattern covers
needs one: `tools/local_dev/test_move_sources.py` names it. Folders change no
namespace.

All three projects are moved. The move is one command,
`python3 -B tools/local_dev/move_sources.py World` (or `Session`, `Godot`);
it also rewrites the cited paths, and it is run again
after a merge conflict, once the conflicting files are resolved and added.

The tools of the interface have folders of their own:
[folders of the interface tools](../ui/steamwoven-tool-folders.md).

## Choosing a folder

1. The folder is the behaviour a player or a maintainer would name, not the kind
   of class. A window, its host and its session rule share the folder name.
2. `Hero`, `Npc`, `Area` or `AtLine` in a name decide nothing; what the thing
   does decides. Look at the callers, not at the name.
3. Two folders fit: the topic whose state or outcome the file changes wins over
   the topic that calls it. A part of a split class follows its own topic.
4. `Interface`, `Hud` and `Rendering` hold only what serves several topics.
5. `Diagnostics` holds only what a player's game works without.
6. The pages of one window stay together, and so do the parts of the save codec.
7. A topic folder of `Arcanum.Simulation` keeps its name here even for one file. A
   new name needs three files over all projects; the root holds five at most.

## The folders

| Folder | What is in it |
| --- | --- |
| `.` | The entry points: the session's owner and the core its parts share, the world's assembly, the client's app, its frame and the running scene |
| `Ai` | What NPCs decide and do by themselves: heartbeat, danger, hostility, morale, beds, guards, generators |
| `Animation` | How bodies, scenery and eye candy move and which art they show |
| `ChangeOfPlace` | Going from one map or place to another: transitions, transfers, teleports of the hero and NPCs |
| `Character` | A critter's stats, effects, experience and load; the character sheet and the new character |
| `Clock` | The frame step, the game clocks, sleeping and waiting |
| `Combat` | Attacks, damage, throws, projectiles, turn-based rounds, knockdown, death |
| `Diagnostics` | Bug reports, owner checks, probes, overlays and seams of automated runs |
| `Dialog` | Talking: the conversation, its actions on the session, greetings, voice |
| `Equipment` | What is worn and wielded: wear slots, best weapon, wield scripts, worn art |
| `Events` | The session's timed events and the world they run in |
| `Goals` | The table of running goals, its stepper and the hero's requests |
| `Hd` | The HD pack, the Steamwoven interface kit and their textures |
| `Hotkeys` | The hotkey bar and its keys |
| `Hud` | The bars of the game view: strips, counters, messages, life bars, floating lines |
| `Input` | Mouse, keyboard and controller before they mean a game action |
| `Interface` | What several windows share: modes, hover, picking, cursor, text, quantity question |
| `Items` | Items and containers: inventory, looting, barter, shops, dropping, item scripts, restock |
| `Launcher` | Before the game: game folder, installation, monitors, the launcher's screen |
| `Lighting` | Ambient and local light, glows, the relit look |
| `Locks` | Doors, windows and containers as things that open, close and lock |
| `Magic` | Spells: casting, running, missiles, mana, spell bars |
| `Maps` | Reading a map and showing it: records, load, plans, window moves |
| `Menus` | Main menu, options, quit question, start-up picture |
| `Movement` | Steps, pace and place of a walker; who stands where |
| `Movies` | Movies and slide shows |
| `Navigation` | Finding a route and following it |
| `Objects` | Objects of the world as such: identity, records, flags, creation, breaking |
| `Pad` | The gamepad interface: its layers, focus, prompts and pages, the pad in the client, what is near the hero and the target he faces |
| `Party` | Followers: joining, orders, loyalty, portraits |
| `Randomness` | The game's random numbers |
| `Reaction` | What an NPC thinks of the hero |
| `Rendering` | Drawing the world: canvas, terrain, roofs, walls, texture caches, camera |
| `Reputation` | The hero's reputations |
| `Residency` | Which sectors are in memory and their saved history |
| `Saves` | Save files: library, slots, codec, quick save, the save window |
| `Scripts` | Running the game's scripts and applying what they do |
| `Settings` | Rule and interface settings, start arguments, settings files |
| `Skills` | Using a skill: healing, lockpicking, pickpocketing, repair, gambling, stealth |
| `Sound` | Music, ambience and sound effects |
| `Story` | Logbook, newspapers, quests and written texts |
| `Technology` | Schematics, assembling, tech degrees in play |
| `Traps` | Traps and trap devices |
| `Travel` | The world map, town maps, notes and random encounters |
