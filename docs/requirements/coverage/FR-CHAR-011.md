# [FR-CHAR-011](../characters-skills.md#fr-char-011) — Derived attributes

Status: Implemented

## Implemented

Nine derived attributes from effective values; the sheet shows eight (ARC-UI-007); the attack uses speed.

The derived values feed the combat, the party limit, the reaction, the carry weight and the healing rate, and the aptitude adds the sector's adjustment (ARC-MAGIC-028, -031, ARC-WORLD-3975).

Speed sets the pace of the walk, run and stealth walk of the hero, the companions and the NPCs, with haste, slowing, overload and crippled legs in it, as in the original (ARC-WORLD-5458, 0x42EE90 and 0x437990; `ActorGaitTests`, `WalkPacesTests`). An NPC, a companion and a created critter take the stride of their own body and a dwarf's faster rate, seen or not (ARC-WORLD-5468, ARC-AI-6307; `AreaBodyStrideTests`); a sneaking one is drawn from the file that times it, with the weapon it shows (ARC-RENDER-6340; `AreaBodyMoveTests`).

## Left

None for the attributes.

## Documents

[Walking pace](../../world/gait-runtime.md#pace-by-speed-arc-world-5458), [attributes](../../world/character-stats-runtime.md), [character sheet](../../rendering/terrain-viewer.md#character-sheet-arc-ui-007)
