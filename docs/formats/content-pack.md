# Content packs of the community: format 1 (proposal)

Status: **on paper only, nothing reads a pack.** ARC-DEV-6043, epic
[#5894](https://github.com/Simarglok/arcanum-steamwoven/issues/5894). The page keeps the
classes and saves built now from closing the door to mods. Checked against main
`b7a69477a` and the installed game (retail 1.0.7.4, module `Arcanum`) on 2026-12-26 by
reading the code and counting names and entry numbers; no mod was tried and no game was run.

Every rule carries its state: **[D]** decided by the owner, **[P]** proposed here,
**[O]** open, the owner chooses ([list](#open-questions-for-the-owner)).

- **[D]** Rules and balance come first, then look and interface. The owner makes no new
  content, but mods of the community are provided for (2026-12-25).
- **[D]** Mods need versioned profiles ([decisions](../architecture/decisions.md), Compatibility).
- **[P]** A pack is a folder of data in the original's file formats. Authors are promised file
  formats, paths and ids, never C# types.
- An [HD pack](hd-pack.md) is something else: pictures for original art, no game data.

## Identity

```text
<packs folder>/<id>/
  pack.json
  mes/…  rules/…  proto/…  scr/…  dlg/…  sound/…  art/…   the original's paths
```

```json
{
  "kind": "arcanum-steamwoven-content-pack",
  "format": 1,
  "id": "fair-prices",
  "version": "1.2.0",
  "title": "Fair prices",
  "module": "Arcanum",
  "numbers": { "prototype": [[100000, 100019]], "script": [[6000, 6009]] }
}
```

| Field | Rule [P] | Reason |
| --- | --- | --- |
| `kind`, `format` | exactly these; another format is refused by name | a later format can change every rule below |
| `id` | `[a-z0-9][a-z0-9_-]{0,63}`, the folder's name, never changed by the author | saves keep it; the same rule as an HD pack's `id` |
| `version` | three numbers `0`..`9999` with dots | shown to the player; only compared for "the same or not" |
| `title` | 1..80 printable characters, one line | the list in the launcher |
| `module` | the module's name | the content stack opens one module (`ContentMountPlan.Discover`) |
| `numbers` | the ranges of new numbers the pack uses, by kind | a collision is found before the game starts |

`pack.json` is UTF-8, at most 64 KiB; an unknown or repeated property refuses the pack, as in
the HD manifest. The **hash** of a pack is the SHA-256 over its files in path order (lower-case
path, length, SHA-256 of each), `pack.json` included; the program works it out.

## Files

- **[P]** A file lies at the original's own path (`mes/description.mes`,
  `scr/06000name.scr`) in the original's format. Reason: the stack finds files by that path
  (`ContentStack.Resolve`), and the readers already refuse broken files with typed results.
- **[P]** Only listed folders and file kinds are read; any other file refuses the pack:

| Folder | Kinds | Folder | Kinds |
| --- | --- | --- | --- |
| `mes`, `oemes`, `semes` | `.mes` | `portrait`, `slide`, `townmap`, `worldmap` | `.bmp`, `.mes`, `.tmi` |
| `rules` | `.mes`, `map.patch` | `art` | `.art`, `.bmp`, `.mes` |
| `proto` | `.pro` | `maps`, `terrain` | `.sec`, `.mob`, `.prp`, `.jmp`, `.tdf`, `.txt`, `.mes` |
| `scr`, `dlg` | `.scr`, `.dlg` | `sound` | `.mp3`, `.wav`, `.mes` |

- **[P]** Not in format 1: movies, `.dat` archives and patches inside a pack, dependencies
  between packs, new spell numbers, themes of the interface, rule options, any program code.

### What is joined and what replaces a whole file

| File | Rule [P] | Reason |
| --- | --- | --- |
| `.mes` | **joined by entry number**: the pack's entry replaces the entry of that number, a new number is added, every other entry stays | otherwise two packs cannot both add a name, a quest or a sound |
| `.mes` that must have no gap: `rules/maplist.mes`, `rules/invensource.mes` | existing entries can be changed; added ones wait ([#6045](https://github.com/Simarglok/arcanum-steamwoven/issues/6045)) | `MapList.Read` stops at the first missing number; `InventorySourceRules.Read` cannot reach a set after a gap |
| `rules/map.patch` | lines added below the installed ones | each line names one object ([map patch](../world/map-patch.md)) |
| everything else | the pack's file replaces the whole file | one file is one thing: a prototype, a script, a dialog, a picture, a sound |

An entry is joined whole: a pack that changes one item of a shop's set carries the whole line.
A pack cannot remove an entry, only empty its text. The table is joined per load phase: over
the base copy for a file read at game start, over the winning copy for one read with the module
(`ContentPhase.Candidate`). [Data fixes](data-fixes.md) name exact copies by hash, so they
leave a pack's file alone.

### Where packs stand among the sources

Highest first, **[P]**: packs, the last in the player's order on top; the module folder;
`.patch9`..`.patch0`; the module archive; `data/`; prototypes built from the player's
executable; `arcanum*.dat`; the game folder; `tig.dat`. All but the packs is today's order
([content precedence](../research/content-precedence.md)).

A pack counts for **both** load phases. The first sketch only put packs above the module
folder; that is not enough. The original reads prototypes, `mes/description.mes`,
`rules/invensource.mes`, the sound tables and the art name tables before it mounts a module,
so `ContentPhase` never takes them from a module source: a pack with a module's role could
change no price and no item name.

### Order of several packs

- **[P]** The player's list in the launcher decides; a new pack goes on top. The list
  changes only from the main menu, because prototypes and tables are read once.
- **[P]** Two packs that change the same installed entry or file: the later one wins and the
  launcher says so. Order can decide here, as both mean the same thing.
- **[P]** Two packs that add the same **new** number or the same new path: refused, both are
  named. Order must not decide here, because saves keep the number and would change meaning.
- **[P]** An added number outside the pack's `numbers` is refused.

## Number ranges for new things

Counted in the installed game: names under `proto/`, `scr/`, `dlg/` and entry numbers of the
winning tables. A pack takes a part of the range and declares it.

| Kind | The installed game uses | Limit in the code | Range for packs [P] |
| --- | --- | --- | --- |
| Prototype file | 1,423 files, 1020..28491 | 999,999 (`SessionCreatedObject.MaxPrototype`, also in the save); six digits in the name (`ContentPrototypes.TryNumber`) | 100000..999979 |
| Script | 2,399 files, 997..30303; none in 6000..27999 | 99,999 (`ScrCatalogue.MaxScriptNumber`, also in the save) | 6000..27999 |
| Dialog | 709 files, 1000..3095 | the number and name of its script (`ScriptNameIndex`) | with its script |
| Map | 81 entries, 5000..5080 of `rules/maplist.mes` | 5000..5199 without a gap (`MapList.MaxEntries` = 200) | 5100..5199 |
| Name of an object | 1,448 entries, 1000..29723 in `mes/description.mes`; 1,152 entries, 30000..31213 in `mes/gamedesc.mes` | the last number of `gamedesc.mes` (`ObjectDescriptionCatalog.MaxNumber`) | 100000..999999 in `mes/gamedesc.mes` |
| Sound | 1,638 entries in six tables, 10..24069; one, 6000, in `sound/snd_user.mes` | none found | 100000..999999 in `sound/snd_user.mes` |
| Quest | 162 entries from 1000 to 1164 in `rules/gamequest.mes` | 1000..1999 (`ExperienceTables.LastQuest`, also in the save) | 1500..1999 |
| Reputation | 76 entries, 1000..1075 | 1000..1999 (`LastReputation`) | 1500..1999 |

- Prototypes: the original's own ranges (0x468610, `InventorySourceBuyRules.InBasicRange`)
  hold 1,423 numbers and all are taken, so a new item always lies outside them
  ([#6046](https://github.com/Simarglok/arcanum-steamwoven/issues/6046)). A script and a table
  name a prototype by its basic number, the file's number less 20.
- Scripts stay below 32,768: the voice of a dialog line keeps 15 bits of the script's number
  (`SoundCatalog.SpeechIdentity`, 0x4189C0), so a higher one would play another dialog's voice.
- Maps: the save keeps the runtime number, the entry number less 4999.
- **Not counted, so without a range yet:** which of the 3,200 global flags and 2,000 variables
  (`ScrCatalogue`) the installed scripts use, free picture numbers (bits of the art id),
  rumours and world-map areas.

## Limits

Checked before anything of a pack is parsed **[P]**:

| Limit | Value | Reason |
| --- | --- | --- |
| Packs active at once / listed | 16 / 64 | each adds a walk over its files at the start; 64 as for HD packs |
| Files of one pack | 10,000 | sixteen full packs stay under `ContentStackOptions.MaxLooseFiles` (200,000 for all folders) |
| Files under `art/`, all packs together | 1,024 | `AreaMapPlans.MaxLooseResources`: one more and no map opens |
| One file | 16 MiB | the cap of a loose picture in `AreaMapPlans`; the largest installed file apart from movies has 2,978,976 bytes |
| One pack | 1 GiB | policy; the installed pictures are 720 MB |
| Path | 200 characters, 8 parts, 128 characters each | installed: 107, 5 and 101 |

Characters of a path: printable ASCII without `\ : * ? " < > |`; no name starts or ends with a
space, ends with a dot, is `.` or `..`, or is a Windows device name; two paths that differ only
in case are refused, as today (`AmbiguousLooseName`). A pack holds no archive, so only
pictures and sounds are unpacked, inside their readers' limits (`ArtDecoderOptions`,
`SoundPayloadOptions`).

## What a pack must never do

| A pack must never | What refuses it today |
| --- | --- |
| run native code, C#, GDScript or a shell | nothing looks for such files: `src/` holds no `ResourceLoader`, `GD.Load`, resource pack or assembly load. The list of file kinds above has to refuse them by name. The original's scripts and dialogs are interpreted: a script run ends after 1,000 lines (`ScrRunOptions.OriginalLineBudget`), a dialog has limits of turns and effects (`DialogConversationOptions`) |
| be loaded by Godot (`.pck`, `.tscn`, `.res`) | the same: no such call in `src/`; keep it so |
| read outside its folder | paths with `..`, a drive or a leading slash are refused (`ContentStack.Resolve`); links inside a source are skipped (`IndexDirectory`). **Nothing refuses** a pack folder that is itself a link, or a file exchanged for a link after the start; `HdPackPath.HasLink` can be reused, but it tests only what lies below the root it is given, so the pack folder needs its own test |
| write anywhere | the stack opens files for reading only; no data file names a place to write to |
| change the installation, settings, other saves or other packs | the same; a script changes only the running game, which is what it is for |
| open the network or a web address | no network call in `src/`; `OS.ShellOpen` is called once, with a fixed Steam address |
| go over the limits above | the readers' limits hold per file; **nothing** counts files and bytes per pack |
| hand a movie to ffmpeg | **nothing refuses it**: `AreaMovieTable` takes the winner of `movies/<name>.bik`, whichever source it is in. The list of folders above has to |
| ship the original's files | **nothing can tell**; the project hosts and ships no packs ([AGENTS.md](../../AGENTS.md)) |

## What a save remembers

**Today: nothing.** The snapshot (schema 115) holds the ids of world and module, which say
nothing about files. `GameSessionOwner.Restore` checks that numbers lie in their ranges, not
that a prototype or script exists. An item of a missing pack would load and then have no
picture, no stored fields and no right price; a missing script would not run. Its root section
takes no unknown field, so remembering packs needs a new schema with an upgrade step (older
saves: an empty list). This page changes no schema.

**[P]** The snapshot, not the details file beside it (display only, `GameSaveLibrary`), holds the
active packs in order, each as `{ id, version, sha256, numbers, folders }`: S1 b) and S2 a) need
the last two when the pack itself is gone. A list of packs is not a rule mode, so safety rule 3
of the [rule modes](../world/rule-modes.md) stays as it is.

| At a load | Variants **[O]**, the recommended one first |
| --- | --- |
| **S1.** A pack of the save is missing or switched off | **a) refuse and name the pack and version; the save stays untouched.** b) as a), but open with a warning when the pack held only pictures, sounds and portraits. c) open always and drop what is unknown: loses items and quests without a way back |
| **S2.** The same pack, other version or hash | **a) say so, let the player go on or cancel; go on only when the new `numbers` still cover the old ones.** b) refuse: a corrected pack could never reach a running game. c) open silently |
| **S3.** A pack is active that the save does not know | **a) open and say so; the next save lists it.** b) refuse: a pack only for new games |
| **S4.** Only the order differs | **a) use the launcher's order and say so.** b) use the save's order: the content has to be opened again for the load |

## Three examples against today's readers

Read in the code, not run. "Today" means the same file put into the installation by hand.

### 1. A changed price and a changed name

- **Price:** `proto/006049 - ….pro` as a whole file, under the installed file's exact name (a
  second name with that number makes both unreadable, `ContentPrototypes.AmbiguousNumbers`).
  Read by `ContentPrototypes.Read`, then `CombatFieldReader.ReadPrototype` (`Worth`), used by
  `AreaBarterData.Load` and the trade window's `ItemFacts`. Items already in a save follow,
  because the save keeps the number, not the price; a map object with its own worth keeps it.
- **Name:** one entry of `mes/description.mes`, read by `ObjectDescriptionCatalog.Load`.
- **In the way:** `ContentMountPlan.Discover` takes no packs, and both files count only from a
  base source ([#6044](https://github.com/Simarglok/arcanum-steamwoven/issues/6044)). The name
  would need the whole table of 1,448 entries, so a second pack with one other name undoes the
  first: `ContentResolution.Winner` is one file, and `MesFile.Parse` refuses a repeated number
  ([#6045](https://github.com/Simarglok/arcanum-steamwoven/issues/6045)).

### 2. A new item with a script

- **Item:** `proto/100000 - name.pro` (`ContentPrototypes.Open` takes the number); its type
  comes from the file, not from the number (`AreaPrototypeItems.Item`).
- **Name and picture:** an entry 100000 in `mes/gamedesc.mes` (`ObjectDescriptionCatalog.Find`);
  the name tables `art/item/item_ground.mes` and `item_inven.mes` with their `.art` files
  (`AreaObjectArt.ResolveItemInventory`, `AreaItemIcons`), or an installed picture.
- **Script:** `scr/06000name.scr` through `ScriptNameIndex.Build` and `ScriptContent.Script`;
  the prototype's script list attaches it (`AreaPrototypeItem.Scripts`).
- **Into the world:** made by a script (create object), or by an entry of
  `rules/invensource.mes`.
- **In the way:** `ScriptNameIndex.IsBase` lists the base roles by name, so a new script from 1000
  up that only a source of a new role holds is never found (#6044). A shop or loot set that names the item
  is emptied whole (`InventorySourceBuyRules.LootLineFails`), and `AreaBarterData.Load` skips
  its fields, so it is priced as unidentified (#6046). `AreaMapPlans.CreateChecked` ties each
  art name table to one file and its hash, so a joined table is refused (#6045).
  Placing it on an installed map needs that map's generated object file, whole
  ([#6047](https://github.com/Simarglok/arcanum-steamwoven/issues/6047)).

### 3. A new sound

- **Replaced:** `sound/<name>.mp3` or `.wav` at the installed path, found by
  `SoundCatalog.ResolveFile` in any source, checked by `SoundCatalog.OpenPayload` (32 MiB, the
  pack's 16 MiB is lower). This works today with a file in the module folder.
- **Added:** an entry 100000 in `sound/snd_user.mes`, which `SoundCatalog.ResolveSfx` asks after
  the six installed tables; a script plays it by number (play sound, action 82).
- **In the way:** only #6044 and #6045: without joining, the pack's table hides the one
  installed entry, and a second pack with sounds hides the first.

### Found beside the examples

- A map cannot come from a pack at all: `AreaMapPlans.CreateChecked` accepts `.sec` and `.mob`
  files of the module archive only (#6047). The range for maps is kept free until then.
- A creature drawn from a loose picture file stands but has no walk or fall: moving bodies read
  archives only ([#6048](https://github.com/Simarglok/arcanum-steamwoven/issues/6048)).

## Open questions for the owner

None blocks the epic; the recommended answer comes first.

1. **S1 to S4**, the four rows about saves above. Recommended: a) in each.
2. **Who gives out number ranges?** a) **The author picks and declares; a collision is refused
   by name.** b) A public list in this repository where authors reserve ranges.
3. **When are packs built?** a) **After rules and balance, before look and interface**, in the
   order #6044, #6045, #6046, then maps (#6047). b) After look and interface.
