# What the window actions cost in a round (ARC-COMBAT-5764)

2026-12-27, F1: the decompiled C read, the call sites and the counter's uses searched in the disassembly listing, nothing run. Source: [#5764](https://github.com/Simarglok/arcanum-steamwoven/issues/5764). It continues CT1 to CT4, [IW8](ui-audio.md), [IA14](items.md) and [HL2, RP1](skills.md).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5764-1 | the charge 0x4B7CD0 and its 14 call sites; the counter 0x5FC234 | The listing calls the charge from 0x423560 (a deferred cost), 0x428A10 (use an object, 2), 0x429B50 (cast, 4), 0x42A2A0 (skill attempt, 4), 0x42AA70 (pickup, 1), 0x42E590 (get up, 5), 0x430FC0 (step), 0x432700 (attack), 0x433270 (2, not for the local PC), 0x462CC0 twice and 0x462FC0 (item use, 4), 0x4B7150 (the stalled actor) and 0x57A320 (disarm traps, 4). No table holds its address, and only the combat module writes the counter. **An action that reaches none of these is free.** | Original |
| R5764-2 | the use's charge in 0x462CC0 and 0x462FC0 | The answer is dropped: the use goes on whatever is left. With 1 to 3 points and fatigue above 1 the PC overexerts; otherwise the points fall to 0, the subturn ends, and the use still happens. Only the item cursor's opener (0x571AA0) and the spell activation (0x57BC70 through 0x4B7AA0) ask first and refuse. | Original |
| R5764-3 | repair: 0x57A1F0 → 0x57A320 (skill 12) → 0x57A6B0 → 0x4C7160 | The skill bar's repair on an item builds the skill run and runs it at once. The same function charges 4 for skill 15 (disarm traps) and nothing for repair. | Original |
| R5764-4 | assembly: 0x56D530 → 0x56E720 | Neither the click nor the assembly checks or charges points. | Original |

## Each window action

| Window action | Original | Address | Ours |
| --- | --- | --- | --- |
| Read a written item, a schematic document included (use icon, right release) | 4 | 0x462CC0 | 4 |
| Read, by the button of the diagnostic inventory view (PROJECT) | the use's 4 | 0x462CC0 | **was 0, now 4 (ARC-COMBAT-5764)** |
| Eat or drink, a healing kit, a use its script stops | 4, once: the kit's goal 40 (0x428E10) charges nothing more | 0x462CC0 | 4 |
| A scroll or another item with charges or the magical flag | 0 | 0x462CC0 (IU1) | 0 |
| Lockpicks and an item that needs a target | asked (4) when the cursor opens, 4 at the use (0 for a magical item) | 0x571AA0, 0x462CC0 | the same |
| A trap device | asked (4) when the cursor opens; the use is 0, it leaves before the charge | 0x571AA0, 0x462CC0 → 0x4BC2E0, 0x462FC0 → 0x4BC480 | the same |
| An item whose use is a throw (use icon, round view) | 0 in the window; the throw's 2 at the end of goal 37 spare the local PC | 0x433270 | Original 0; Steamwoven 2 at the throw (`PcThrowCostsNothing`) |
| Steal or plant one item | 4 for each attempt | 0x42A2A0 | 4 |
| Repair with the skill | 0 | 0x57A320 | 0 |
| Assemble a schematic | 0 | 0x56E720 | 0 |
| Move, wear, take off, drop, take from an open body or container | 0 (opening it costs the 2 of the use) | 0x573850 (IW8), 0x428A10 | 0 |

The issue supposed that repair and assembly cost points and that a use is refused without them; the original does neither.

**Where a player meets it:** the Read button is shown in the diagnostic look of the inventory, which the debug mode switches on, and in the plain window when the game's art does not read. In the original look the use already charged.

Before the change the smoke stage `inv-carry` fails in its round: the note opens and the hero keeps all 8 points; now 8 becomes 4. `WindowActionPointsTests` holds repair and assembly free with 0, 3 and 5 points left.
