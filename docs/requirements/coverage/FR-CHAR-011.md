# [FR-CHAR-011](../characters-skills.md#fr-char-011) — Derived attributes

Status: Implemented

## Implemented

Nine derived attributes from effective values; the sheet shows eight (ARC-UI-007); the attack uses speed.

The derived values feed the combat, the party limit, the reaction, the carry weight and the healing rate, and the aptitude adds the sector's adjustment (ARC-MAGIC-028, -031, ARC-WORLD-3975).

Speed sets the pace of the walk, run and stealth walk of the hero, the companions and the NPCs, with haste, slowing, overload and crippled legs in it, as in the original (ARC-WORLD-5458, 0x42EE90 and 0x437990; `ActorGaitTests`, `WalkPacesTests`).

## Left

None for the attributes.

The walk of an NPC or a companion does not yet take its own body's stride, nor a dwarf's faster rate ([#5468](https://github.com/Simarglok/arcanum-steamwoven/issues/5468)).

## Documents

[Walking pace](../../world/gait-runtime.md#pace-by-speed-arc-world-5458), [attributes](../../world/character-stats-runtime.md), [character sheet](../../rendering/terrain-viewer.md#character-sheet-arc-ui-007)
