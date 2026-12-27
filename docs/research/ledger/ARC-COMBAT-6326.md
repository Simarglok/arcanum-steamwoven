# The hero's weapon switch after its own critical miss (ARC-COMBAT-6326)

Source: [#6326](https://github.com/Simarglok/arcanum-steamwoven/issues/6326). It continues [R5765-1](ARC-MAGIC-5765.md) and [CR11](combat.md).
2026-12-27, F1: the decompiled C of 0x4B6410, 0x4B4390, 0x4B5580, 0x4B83E0, 0x465170 and 0x4C62E0, read by the implementer; nothing run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6326-1 | critical miss into the damage step (0x4B6410 → 0x4B4390 → 0x4B83E0) | The critical miss writes the attacker into the context's target and leaves the attacker field as it is, so both name the same critter. The damage step's one call at its end is made for the target with the attacker as the hint: a PC that lost its weapon by its own critical miss asks for the next one with **itself** as the hint. The call comes last, after the item triggers and the weapon wear 0x4B5580, by the same mark and the same four branches as R5765-1. | Original, both modes. Closes the gap named in OH3 |
| R6326-2 | what the hint does (0x465170, 0x4C62E0, 0x4C69F0) | The distance to itself is 0, so every weapon reaches the hint and the best one of all is taken, not the best that reaches the enemy: a sword may come up against an enemy far away. The magnetic inversion that lowers a firearm's chance is read from the hero, not from the enemy. | Original, both modes |
| R6326-3 | reach | A strike on a critter: any critical miss that turns on the hero (d100 ≤ 50) and rolls a weapon effect, or an arm hit that leaves the weapon too heavy. A strike on an object or a wall never misses; its only critical miss is a technological weapon that fails in magickal hands (0x461700). A projectile's critical miss never reaches the damage step (CR11, TQ31), so a bow, a firearm with a missile and a throw ask nothing. | Reached by ordinary play (`QuestScenarioOwnMissSwitchRealDataTests`) |
