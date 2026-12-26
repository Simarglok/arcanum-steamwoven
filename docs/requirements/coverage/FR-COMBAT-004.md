# [FR-COMBAT-004](../combat-magic-tech.md#fr-combat-004) — The action target is validated before application

Status: Implemented

## Implemented

A refusal before the rolls: an inactive attacker, a dead target, out of reach; a click in combat mode on a living NPC brings the hero within weapon range; a click on a corpse and on one's own companion works as in the original (FA1–FA6); the hero also attacks objects — doors, containers, scenery, traps, items on the ground (ARC-COMBAT-008);

in the viewer, an Alt-click in combat mode on a door, window, container or scenery, as in the original (OD14); the original's line of fire (0x4ADE00) picks the object that is hit when the reach is greater than 1: an NPC or object on the line takes the hit instead of the target (ARC-COMBAT-012, checked in the exe by two readers, RA4–RA10; switch `CornerStepCountsBothRoutes`);

before an attack the attack target checks reach and a clear shot for any weapon (0x429960: distance not greater than range, line-of-fire cost below 26, no other obstacle), otherwise it approaches; Steamwoven stops the approach of a ranged weapon on the first cell with a clear shot, Original walks to the target (EX9, `RangedApproachSkipsClearShot`);

a wall on the line takes the shot without damage (ARC-COMBAT-015, checked in the exe by two readers, RH1, RH5).

Throws and boomerangs are validated too (ARC-COMBAT-017, -019), and a hit reads the target's awareness for the backstab (ARC-COMBAT-1929).

Evidence: `HeroClickRulesTests`, `AttackRulesTests`, smoke stage `fire-order`.

## Left

None.

## Documents

[Hero attack](../../world/hero-attack-runtime.md), [attack resolver](../../world/attack-resolver-runtime.md)
