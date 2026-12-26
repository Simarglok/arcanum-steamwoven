# [FR-ITEM-006](../items-economy.md#fr-item-006) — Weapons, ammunition pools and item properties of armor

Status: Implemented

## Implemented

Weapon, ammunition and armor fields (ARC-DATA-021); worn armor gives AC and resistances, the hero's attack takes the worn melee, bow and firearm weapon, the hero throws a throwing weapon and any item (ARC-COMBAT-015, ARC-COMBAT-017, ARC-COMBAT-023); ammunition stacks in hero and NPC lists are spent per shot, a shortage is a refusal without rolls (ARC-WORLD-066, ARC-COMBAT-013, ARC-COMBAT-015), an NPC shoots bow and firearm from its own stack (ARC-DEV-273, ARC-DEV-283);

in combat mode the hero and NPCs hold the worn weapon in the art and attack with it (ARC-RENDER-037, ARC-RENDER-038).

An NPC throws its weapon and its boomerang (ARC-COMBAT-1717, -3848).

Evidence: `AttackResolverTests`, smoke stages `weapon-hit` and `ranged`.

## Left

None.

An ammunition stack in a container is a rule mode switch (AMA5).

Reservation: parity of other weapon and armour properties outside the attack checks is not verified.

## Documents

[Combat fields](../../formats/combat-fields.md), [equipment](../../world/equipment-runtime.md), [hero attack](../../world/hero-attack-runtime.md), [ammunition](../../world/inventory-runtime.md#ammunition-arc-world-066)
