# A script's null object: every command (ARC-SCRIPT-6335)

2026-12-27: read in the exports of the retail 1.0.7.4 executable. Nothing run. The scripts and the wall prototype were read from the installed data (`DAT_ROOT`). It goes on from [R6309-1 to R6309-4](ARC-SCRIPT-6309.md).

The null handle is slot 0 of the object pool, the prototype `001020 - Wall.pro` (F2, R6309-2). Its fields: type 0, name 400, flags 0x4000, spell flags 0, art class 1, 350 hit points, no location, no script. A field a wall does not have reads 0 and writes a line in the log (0x406CA0, 0x40C260, 0x406D10; F1). Nothing read here crashes, and only the dialog action ends the run.

"Ours": **same** answers as the original; **nothing** is a request not made, which a player cannot tell from the original's; **stops** ends the run (`MissingObject`), and no installed run without an attacker reaches it.

| ID | Subject | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6335-1 | the guard conditions of nobody (0x4451B0) | F1. Has item (17), wields (21) and has reputation (33) are false. Is named (20) is true for the wall's name 400 only. Quest state (6) compares the quest's game-wide state (0x4C4CB0, 0x4C51A0), as for any object that is no PC. | Original; built |
| R6335-2 | get stat (33) of nobody (0x4B0490) | F1. The type test comes before every stat: 0 is stored. | Original; built |
| R6335-3 | following (18), corrected | F1. The leader is compared with the second object without a null test, so two null objects, or a critter without a leader and a null second object, are true. [R6309-3](ARC-SCRIPT-6309.md) holds for a second object that is there. | Original; not built: every installed test without an attacker names the player second |
| R6335-4 | everyone in the group (13) of nobody (0x44B4E0, 0x4411C0) | F1. One entry, null. | Not built: of the scripts without an attacker only 2351 loops so (line 9), and its first line in the loop leaves it for a dead object, which nobody is (0x45D8D0). Ours skips the loop; the result is the same |

## Conditions

| No. | Condition | Null object | Ours |
| --- | --- | --- | --- |
| 6, 17, 20, 21, 33 | the guard conditions | R6335-1 | same |
| 18 | following | false; R6335-3 | same for a second object that is there, else stops |
| 2 | has gold (0x464780) | true for an amount of 0 or less | false |
| 8, 9, 11, 12, 13, 14, 15, 16, 19, 25, 27, 30, 31, 35, 37, 38, 47, 48, 51, 52 | blessing, curse, bad associates, polymorphed, shrunk, body spell, invisible, mirror image, monster of type, surrendered, switched off, invulnerable, in combat, influenced by spell, animal, undead, identified, knows spell, prowling, waiting for leader | false | same |
| 36, 40 | is open, rumor known | false | same |
| 39 | jilted | false | stops |
| 22 | is dead (0x45D8D0) | **true** | false |
| 23 | has max followers (0x45D360) | **true** | false |
| 26 | in dialog (0x460460) | true while the dialog window is open | false |
| 49 | mastered college (0x4B1CB0) | true for -1 only | false |
| 10 | met PC before (0x4C0C40) | false; true when both are null | stops |
| 28, 29 | can see, can hear (0x4AF260, 0x4AF470) | false for a null observer; a null target is taken at tile 0,0 (F0) | stops |
| 34 | within range (0x4B96F0) | from tile 0,0 (F0) | stops |

## Actions

| No. | Action | Null object | Ours |
| --- | --- | --- | --- |
| 33, 34 | get stat, get object type | 0 | same |
| 32, 38, 39, 47, 84, 89, 95, 108 | get armor, social class, origin, skill, area, faction, location, fatigue points | 0 | stops |
| 29 | get reaction (0x4C0CC0) | 50 | stops |
| 70 | get weapon type (0x4649C0) | 1, no weapon | stops |
| 71 | distance between (0x4B96F0) | the distance of the other object from tile 0,0 | stops |
| 107 | get hit points (0x43D600, 0x43D5A0) | 350 and 350, the wall's | stops |
| 80, 91 | the magick-tech adjustments (0x461620, 0x461540) | the value as given | 80 without a target the same, else stops |
| 111 | get armor coverage (0x465C30) | -1 | same |
| 15 | assign object (0x44B9B0) | null is stored | same |
| 18 | loop for over one object | one round with nobody; R6335-4 | the loop is skipped |
| 7, 54, 55 | call script, call script in, call script at (0x44B030, 0x45B8C0, 0x45B620) | the callee runs with nobody | same |
| 81 | call script ex (0x441980) | a null triggerer is handed on; a null attachee runs nothing | same; a null attachee stops |
| 125 | remove script call (0x45BFF0) | the first waiting call of that script with a null attachee is removed | same |
| 16, 25 to 28, 49, 50, 51, 63, 72, 73, 117, 119 | quest state, blessings and curses, map location, rumor and its quelling, quest experience, reputation, fate point, quest unbotched | nothing | same |
| 22, 30, 31, 35, 36, 45, 46, 53, 58, 60, 64, 65, 69, 74 to 79, 88, 93, 94, 104, 109, 112, 114, 115, 120, 124, 126 to 130, 134, 135, 137 to 141 | disband, reaction, gold, attack, standpoints, lock state, kill, damage, book, picture and plaque, walk and run to, heal, effects, use item with skill, toggle open, become prone, written start, eye candy, stop attacking, spell mastery, steal coins, item actions, stop spell, schematics, faction, ammunition, adjust stat, auto level scheme | nothing | nothing |
| 21, 41 | make follow (0x45DE90), transfer item (0x462480, 0x466640) | nothing for a null follower or giver; a null leader takes the follower's leader away, an item handed to nobody is lost | nothing |
| 23, 86 | float line (0x44B1F0), newspaper headline (0x568430) | a line looks for the first PC around tile 0,0: nothing is shown; a headline over nobody hangs at tile 0,0 | nothing |
| 4 | dialog (0x40DA20) | no talk, and the run ends | same |
| 44, 102, 40, 52, 56, 57, 59, 62, 66, 68, 83, 92, 99 | the teleports, transform, create object, the flag toggles, art number, animation, create item, destroy, play sound on, rename, change script | written to the wall prototype in memory, or done at tile 0,0 (a technical bug); animation only writes a line in the log | nothing |
| 48, 61, 118, 121, 122, 136 | the casts | nobody casts, as action 61 does; a null target is not settled (F0) | the same for the caster, nothing for the target |

## Installed scripts that run without an attacker

`ScriptNullAttackerRealDataTests` runs the 203 scripts of dying (12), the 10 of taking damage (23) and the 33 of bust (30) with nobody behind the event, 400 times each with random answers of the world, and the scripts they call with nobody. The lines that ask nobody something:

| Script | Reached | Original there | Before |
| --- | --- | --- | --- |
| 3014, damage, line 0 | always | get stat 0: the chance below 0 never kills it, the damage goes on (0x4B0490) | stopped: no damage |
| 1037, line 7, then line 9 | always; line 8 is not reached | no item, line 9 asks quest 1013's state (0x462480, 0x4C4CB0) | stopped: no hit points left, but no fall and no death |
| 1037, line 3, line 11 and, from its call, line 10 | yes | the call keeps nobody; the quest is set for nobody (0x4C4D20) | the same |
| 1480 line 4, 2051 line 12, 2342 line 0 | 1480 and 2342 always, 2051 when the flag of its line 0 is set | not named so (0x4451B0); 2342's run to (74) is not reached | stopped: no hit points left, but no fall and no death |
| 1637, lines 2 to 4 | always | the state of quest 1111 (0x4C4CB0); setting it for nobody does nothing | stopped: no hit points left, but no fall and no death |
| 2062, line 3 | always | the state of quest 1058 | stopped: no hit points left, but no fall and no death |
| 1104 line 0, 1524 line 1 | always | nothing (0x4C57E0, 0x4C4D20) | the same |
| 1805, line 2 | always; the reputation (72, lines 4 and 10) is not reached | type 0 (0x406CA0) | the same since R6309-2 |
| 1088, 1244, 1250, 1257, 1528, 1675, 1950, 2093, 2170, 2192, 2713 | yes | the callee runs with nobody (0x44B030, 0x45B800, 0x441980) | the same |
| 2827, line 10 | yes | attack by nobody: nothing (0x4A9650) | the same |
| 13 of the bust scripts: teleport (44), create object (52) | yes | see the actions table | the same |

## Where nobody is behind the damage

Poison, a script's damage and kill, and a spell cast without a caster (R6309-4). A fire and a trap give themselves, also a fire a spell made: the script host did not know the type of a created scenery, so script 3087 stopped and the fire did no harm; it answers 3 now. A spell keeps its caster's handle after his death. The scripts then read an object that is there. `QuestScenarioNullAttackerRealDataTests` plays each on installed critters.
