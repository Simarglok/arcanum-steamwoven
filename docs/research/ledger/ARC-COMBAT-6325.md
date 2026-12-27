# The wear of the hero's own gear, whatever it came from (ARC-COMBAT-6325)

Source: [#6325](https://github.com/Simarglok/arcanum-steamwoven/issues/6325). It adds nothing to the reading of the functions: [CW1 to CW10](combat.md) (0x4B4390, 0x4B54B0, 0x4B5580), [DU4](items.md) and [OD12](combat.md) (0x43F1C0) hold them, read twice.
Measured 2026-12-27 on the installed data (retail 1.0.7.4) by the opt-in scenario `QuestScenarioWornGearFightRealDataTests` and a census of the prototypes and the placed NPCs.

| ID | Subject | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6325-1 | whose items wear | The wear asks the critter's wear slot (1000 to 1008) for its item and nothing about where the item came from; the original has no starting kit as a kind of item. | Original. Steamwoven took no item of the hero as soon as one of them was not of the starting kit: a gap of the host, closed |
| R6325-2 | how much a weapon loses | A melee hit that did damage costs the weapon points by the struck one's material (CW6): 4 on stone, 5 on metal and on a creature of fire, 2 on wood, 0 on flesh; less with the weapon's magick or technology (half at 50) and by its kind (axes 2 less, maces and staves of subtypes 5 and 13 1 less). Of the 3792 NPCs placed in the installed maps 3629 are of flesh, 50 of stone, 48 of metal, 19 of fire, the others of gas and liquid (0). A sword of 100 points (prototype 6082) breaks at its 25th hit on stone, its 20th on metal. | Original, both modes alike |
| R6325-3 | how much armour loses | 10 a hit, only from fire damage after resistance, a critical that damages armour, or the one installed weapon with the damage-armour flag (prototype 6173). Plate of 400 points (prototype 8095) breaks at the 40th such hit. | Original, both modes alike |
| R6325-4 | a hundred rounds of the hero (level 1, starting skills) in that sword and plate, healed each round | Original: flesh 64 hits given, 5 taken, sword 100 → 100, plate 400 → 390; stone 3 given, 95 taken, 100 → 88, plate whole; metal 14 given, 100 taken, 100 → 10 (two criticals took 10 each), plate whole, the sword knocked away twice; fire 1 given, 9 taken, 100 → 95, plate 400 → 330. Steamwoven: 100 → 90 (one critical) and 390; 88 and whole; 70 and 390; 75 and 220 (24 hits taken). | The rules are the same; the numbers differ by the dice |

An NPC's and a companion's items had no such gap: `AreaCombatHost.Worn` reads each worn item from its map row, another map's or window's row, or its prototype, whatever it came from.
