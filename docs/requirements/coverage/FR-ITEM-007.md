# [FR-ITEM-007](../items-economy.md#fr-item-007) — Equippable light sources and item effects

Status: Implemented

## Implemented

Light of worn items by effective power (ARC-WORLD-028); the hero's light is drawn in the viewer and goes in the step with wielding, unwielding and item state (ARC-DEV-335, B50, stage `worn-light`), the saved light of companions and NPCs goes with them (ARC-DEV-353); item spells on item events go through the trigger host (ARC-MAGIC-020…025, see FR-ITEM-005);

item wield and unwield scripts (wield on/off, "remove", "insert") run in the session through the script host, their effects on the hero are applied together with the move (ARC-SCRIPT-042); item scripts read the hero's stat (get stat) and take effect rules from the hero's effect tables, so the eight technology books (insert 30017, remove 30018) give expertise in their discipline equal to intelligence while they lie in the backpack, and the hero's effect list holds 1024 records (ARC-DEV-366).

An NPC's carried light follows its rewield (ARC-MAGIC-1561) and its walk (ARC-RENDER-4188).

Evidence: smoke stage `worn-light`, `CarriedLightTests`, `AreaNpcCarriedLightTests`.

## Left

None.

Written magick and technology points take the wield scripts off and on again (`SessionSpellCasterTraitIndexAtLineTests`).

A dropped, sold or given book runs its remove script (`DropHeroItem`, `GiveItemToNpc`).

## Documents

[Equipment](../../world/equipment-runtime.md)
