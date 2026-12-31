# Medical Arachnid, Illuminated Decoy and Explosive Decoy (ARC-TECHNOLOGY-6636)

2026-12-30. Source: [#6636](https://github.com/Simarglok/arcanum-steamwoven/issues/6636). Research only, no code. Three kinds of evidence, named in each row:

- **exe**: the exports of the retail 1.0.7.4 executable, one Opus reader (`arc-exe-reader`), no oracle run;
- **data**: the installed game (module Arcanum), read from its files; numbers only;
- **run**: our quest kit on the installed data (main 774a96578), a temporary test that is not in git: each item thrown at a free tile, in both rule modes.

Item numbers below are prototype files; a schematic and a script name the base number, which is 20 less.

## Result

There are **two** Medical Arachnids in the original. The one Hieronymous Maxim hands over (15232, spelled "Medical Arachinid") works: thrown, it becomes a following creature that heals the party. The one schematic 5040 makes
(15196) is an unfinished twin with no script: it lies where it was thrown. So the creature the owner met is real, in the unpatched game too, and only the crafted one is dead. The two decoys are dead in the original altogether.

## The items

| ID | Item | Original 1.0.7.4 | Evidence |
| --- | --- | --- | --- |
| R6636-1 | how such an item works | A generic item (type 14) without item flag 0x80 cannot be used: the use check 0x462C30 refuses without message, sound or cost; from a quick slot it goes onto the cursor. The working creature items act only when **thrown**: the scripts at points 7 (hit) and 8 (miss) turn the item into a critter ([TI6, TI12](technology.md)). The executable tests none of these prototypes by number outside the prototype default writer 0x468930, which runs only for a missing file. | exe |
| R6636-2 | Mechanized Arachnid 15086 | Script 1022: critter 28480, follows the hero without the follower limit. | data, TI6 |
| R6636-3 | Clockwork Decoy 15136 | Script 29017: critter 27411 (name 6719, which the AI treats as a decoy), draws everyone in the vicinity on itself. | data, TI6 |
| R6636-4 | Medical Arachnid of Maxim, 15232 | Script 30300: critter 28487, follows. Its talk script 30301 turns it back into 15232. Its heartbeat 30302 gives it the scroll 11162 (name 4006, spell 191, one charge) whenever it has none. | data |
| R6636-5 | how it heals | The AI heal step 0x4A8940 takes itself, its leader, then the leader's other followers. The scroll is on the light healing list: a target at 89 % or less is healed when there is no danger, at 69 % or less in a fight (0x4A8AA0). In a fight a roll of 1 to 100 above the healer's AI parameter 14 leaves only targets at 30 % or less ([SP1, SP2](npc-ai.md)). Mechanical targets are skipped, so never itself. Each scroll heals 20 hit points and is spent; the heartbeat makes the next one. | exe, data |
| R6636-6 | Medical Arachnid of schematic 5040, 15196 | No script, no spell. The same picture as 15232, price 4200 (15232: 4000). Thrown, it is an ordinary object that lands and lies there. | exe, data |
| R6636-7 | Illuminated Decoy 15190, Explosive Decoy 15191 | No script, no spell, no light; the numbers and the picture of the Clockwork Decoy. Thrown, they land and lie there. No critter prototype and no script file fits either by name. | exe, data |

All prototype files named here lie loose in `data/proto` (no archive holds a copy; the second copy a search shows is the same file seen from the game folder). Scripts 30300 to 30302 come from `arcanum2.dat`, no module or patch archive
replaces them. The schematics table comes from `arcanum4.dat`.

## The schematics and where a player meets them

| ID | Schematic | Product in the table | Paper | Finished item in the world |
| --- | --- | --- | --- | --- |
| R6636-8 | 5040 Medical Arachnid | base 15176, the dead twin; no schematic makes 15212, the working one | 14133: Maxim gives it with the item (dialog 1923, quest 1141, the camera of the crash site); also stock lists 7 (Inventor) and 115 (Multi-Inventor), rate 10 | 15232: two on the main map, one of them in Maxim's inventory (the holder of the other was not found). 15196: nowhere, only made |
| R6636-9 | 5050 Illuminated Decoy | base 15176 too, a slip: the decoy is 15170 | 14134: **nowhere**. No map object, container, stock list, encounter, script or dialog holds it | nowhere |
| R6636-10 | 5060 Explosive Decoy | base 15171, as named | 14135: one, in a barrel in the Wheel Clan | nowhere, only made |

In the whole table 5050 is the only schematic that makes the item of another schematic while an item of its own exists; 5040 names an item of the right name, but the dead one. Six more found schematics have a paper that lies nowhere: 4010
(Reanimator), 4020 (Clockwork Physician), 4440 (Bellringer, which makes the Noise Maker Decoy), 4870 (Schreck's Multi-Barreled Pistol), 5070 (Automaton Gunner) and 5200 (Wheel Clan Spectacles). Five have no paper at all: 4810, 4900, 5270,
5280 and 5430 ([placement census](../technology-evidence.md)).

## Comparison

The unofficial patches: the pages themselves could not be opened from this session (the fetch tool refused every host), so this column rests on **excerpts of a web search**, not on the full pages, and no patch was downloaded or looked into.

| Item | Original 1.0.7.4 | Unofficial patches (what the pages are quoted as saying) | Ours today, both rule modes |
| --- | --- | --- | --- |
| Medical Arachnid from Maxim | works | the reward of his quest in Caladon ([wiki](https://arcanum.fandom.com/wiki/Help_Hieronymous_Maxim)) | works. Run: the critter follows, holds the scroll, heals the hero from 8 to 46 of 46 and has a new scroll. Maxim's talk itself was not run |
| Medical Arachnid from 5040 | dead item | "now fully functional" when made by the player, listed under 080415 ([change list](https://terra-arcanum.com/drog/uap.html)). A fan fix of 2001 edits the product number in the table ([thread](https://terra-arcanum.com/forums/threads/medical-arachnid-bugfix.8908/)); the new number was not in the excerpt | dead item. Run: no script, it lies on the ground |
| Illuminated Decoy (5050) | the paper is nowhere; the table would make 15196; its own item is dead | restored in v081229, paper at inventors at 10 % ([change list](https://terra-arcanum.com/forums/threads/unofficial-arcanum-patch-v081229.15292/)); in the Extra Pack a creature that follows, carries a large light and starts no fight ([thread](https://terra-arcanum.com/forums/threads/extra-pack-for-the-unofficial-arcanum-patch.15003/)) | as the original. Run: 15190 lies on the ground |
| Explosive Decoy (5060) | can be made; dead item | restored in v081229, paper at inventors at 10 %; in the Extra Pack a Clockwork Decoy that explodes at its death, radius two tiles (same two pages) | as the original. Run: 15191 lies on the ground |
| Mechanized Arachnid, Clockwork Decoy | work | the first runs faster since 2.0.1, the second has its own sounds since v081229 (search excerpts) | work (`QuestScenarioCreatureItemRealDataTests`) |

The author of the Extra Pack is quoted as saying that the game has schematics and items of the decoys but no creatures or scripts; our own data show the same (R6636-7).

## Recommendation

**A fault of ours: none.** Everything above behaves in our game as in the original.

**A slip of the original that play reaches** (Original keeps it, Steamwoven corrects it behind its own switch, a `DataFixProfile` row beside DF1 to DF5):

1. **Schematic 5040 makes the working arachnid**: product 15176 becomes 15212, only while the table holds 15176 there. One number, no new content. A made item in an old save stays the dead one. First, because a player spends a
   Mechanized Arachnid and a Wonder Drug on nothing.

**Dead ideas of the original that Steamwoven could bring to life** (new content of our own, nothing taken from a patch; each its own small task, after the owner's choice):

2. **Explosive Decoy works**: thrown, it draws the enemies like the Clockwork Decoy and explodes when it dies. Next in order, because its paper can be found today and what it makes is useless. Balance: the Clockwork Decoy's life, and at its
   death the damage of the Explosive Grenade that went into it.
3. **Illuminated Decoy works, and 5050 makes it**: product 15176 becomes 15170; thrown, a creature that follows and carries a light, neither fights nor draws enemies. Balance: the light of the Electric Light that went into it.
4. **The paper of 5050 can be found**: at the inventors with rate 10, as the paper of 5040 is today. Only together with or after 3.

The table correction for 5050 alone is not worth a task: nobody can get the paper, and the decoy does nothing.

## Decided

The owner, 2026-12-30: item 1 is built, in Original too ("для Original тоже исправить"), as data fix [DF8](../../formats/data-fixes.md#schematic-products-df8)
([#6774](https://github.com/Simarglok/arcanum-steamwoven/issues/6774)). The tables above describe the game before it.

## Open

- The unofficial patches' own pages, to be read by someone whose tools may open them.
- The holder of the second placed 15232, and Maxim's hand-over played through in our game.
