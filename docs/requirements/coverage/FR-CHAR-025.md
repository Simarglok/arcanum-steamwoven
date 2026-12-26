# [FR-CHAR-025](../characters-skills.md#fr-char-025) — Carrying capacity and overload

Status: Implemented

## Implemented

Carrying capacity `500 × ST` and the hero's encumbrance level 0..6 by the thresholds 15/30/45/60/75/90 % (`CarryRules.Level`, `QueryHeroCarry`, ARC-WORLD-085, checked against the exe WE5–WE9); the consequences of the level in the session (ARC-WORLD-087, checked against the exe WE5, WE7–WE9): recalculation on item insertion and removal and on a change of base Strength and of Strength from effects removes all effects 158 and sets them anew with the cause "item" (speed −2, one per level and eight at the 6th), a record of the level change for the `critter.mes` message 11 + level, the fatigue timer 600/60/5 s at levels 4–6 (not below 4 fatigue, WEA2), running only below level 4 (`SessionHeroCarry.CanRun`);

the WEA1 switch (stack merging, owner decision A); in the viewer a ban on running and a message in the message window; the inventory window shows weight, the level with its weight threshold and speed (ARC-UI-015, ARC-UI-051).

An NPC's encumbrance level, effects and fatigue timer are kept (ARC-MAGIC-1506, -1568) and follow the strength its scheme buys (ARC-COMBAT-5649; a waiting companion's timer on the map it waits on, ARC-COMBAT-5710), the items that enter or leave its list and the effects that move its strength (ARC-COMBAT-5707); from level 4 it begins no run (ARC-COMBAT-5726).

The Speed a level takes away slows the walk (ARC-WORLD-5458, ledger WP4; `WalkPacesTests`).

## Left

None

## Documents

[Weight and encumbrance](../../world/inventory-runtime.md#weight-and-encumbrance-arc-world-085), [consequences](../../world/inventory-runtime.md#encumbrance-consequences-arc-world-087), [Locomotion](../../research/locomotion-evidence.md)
