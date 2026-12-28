# The break of an item on the ground (ARC-COMBAT-6246)

2026-12-28, F1: one reader, the decompiled C and, for R6246-1 and R6246-2, the assembly; nothing run. Source: [#6246](https://github.com/Simarglok/arcanum-steamwoven/issues/6246). It continues [OD4, OD12, OD15](combat.md) and [TT1, TT7, TT8](technology.md).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6246-1 | damage step 0x4B4390 at 0 hit points, trap test 0x4BBDD0, trigger 0x4BCB00, break 0x43F1C0 | Every target but a critter takes one path: the trap test, the trigger when it finds a trap, then the break. Nothing asks for the object's type, its origin or its holder. The script field falls to the prototype when the object has none of its own. A broken item is tested again when the next hit deletes it, so its trap goes off twice | Original; built for items with no row on the shown map |
| R6246-2 | spell damage 0x4518D0 | The attacker is the run's second source object (the caster, or the holder of an item that casts), and the context always gets the flags 0x280, so 0x200 too: a spell sets a trap off with no triggerer. The breaker of the BUST script stays the caster | Original; as built before |
| R6246-3 | native trap 0x4BCB70, script 30001 with header flags 0x5 | No radius: the triggerer is the only victim. Without one there is no damage, eye candy or sound; line 1 of `mes\trap.mes` is floated over a null object (what that shows is not read) | Original; a blow hurts the striker, a spell or a script nobody |
| R6246-4 | misc sound 0x4F1050, 0x41B930 | Of the items only a weapon has a break sound: its sound field + 1 when it breaks, + 2 when it is deleted; the field falls to the prototype. Types 6 to 14 are silent | Original |
| R6246-5 | burning tile 0x42A720 | The burning object is the attacker. Burning scenery counts as ranged (no triggerer); a burning creature with no weapon or a melee one is the triggerer of a trap its fire breaks | Original; not built: Steamwoven gives no triggerer whoever burns ([#6485](https://github.com/Simarglok/arcanum-steamwoven/issues/6485)) |

Installed data (`ItemTrapCensusRealDataTests`): the only trapped items are the script trap devices 15100 and 15120 (script 30001), by their prototypes; the main map holds one of each in a holder's list, and the hero can make them. No script gives an item another
use script that is a trap.
