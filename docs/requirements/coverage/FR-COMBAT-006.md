# [FR-COMBAT-006](../combat-magic-tech.md#fr-combat-006) — Attack animation is synchronized with the game action

Status: Partial — in the viewer

## Implemented

The hero's attack ART plays at speed, the hit on the action frame; with ARC-RENDER-037 in combat mode the hero holds and attacks with a weapon (the ART and tempo of its weapon slot, WA1–WA8); with ARC-RENDER-039 a low attack on a crouching, lying or low target and a boomerang throw, as the original chooses (WA4, WA9, WA10);

with ARC-RENDER-038 an NPC's attack in the AI host plays the attack ART of its body (animation 20/21/14 and the weapon it shows in combat mode, WA1/WA4; tempo by WA9, hit on the action frame), in combat mode the NPC stands with a weapon; a killed or stunned NPC is drawn with the last frame of the fall;

ARC-UI-1737: with the violence filter on every death plays the fall-down animation (7) and leaves no pool of blood (ledger OH2; `HitGoreRules` is the hit effect's index rule; ARC-RENDER-1794 draws the blood eye candy of a hit (0x433020, ER5, OH2): a weapon's attack end, a spell's Damage component and a trap's damage ask the entry of the animation list `Rules\AnimEyeCandy.mes` (0x5DE670) that the rule picks, the viewer plays it on the struck critter with the add's limit of 3, with the violence filter on the clean effect 7; a critical hit plays none, as in the original; ARC-RENDER-1991: the hero's and an NPC's poison tick (0x4B1170) that hurt its victim runs the damage effect of kind 2, the poison splotch (index 1), which the violence filter does not change; the weapon's own hit effect with its veto of the blood and the hit effect (0x4377C0, kind 3; the Tesla Rod and Bronwyck's Gun have one, ARC-RENDER-1990, smoke stage `weapon-hit`; ARC-RENDER-2011 plays the weapon's begin and swing effects on the attacker, turned to its facing, with the entry's sound; ARC-RENDER-2035 adds the held throw's swing for a thrown weapon object and the flight's steps a tick from the projectile-speed kind)).

The hero's cast: the release frame (the action frame of the cast's eye candy, without eye candy the release is immediate) starts BEGIN (ARC-MAGIC-015, ARC-MAGIC-017).

An NPC's and a companion's attack plays from its own ART, and the hero's death animation follows the killing blow (ARC-COMBAT-1793).

## Left

The cast's eye candy has no tint or autoscale ([#5770](https://github.com/Simarglok/arcanum-steamwoven/issues/5770), FR-MAGIC-012); an NPC's attack outside combat mode and without ART does not refuse as in the original (no issue, no installed case known).

The weapon list's looping and static entry quirks, the no-art render flag and the NPC begin's gates are parked ([#2738](https://github.com/Simarglok/arcanum-steamwoven/issues/2738)).

## Documents

[Hero attack](../../world/hero-attack-runtime.md), [real time](../../world/real-time-combat-runtime.md), [cast in the viewer](../../world/spell-cast-host.md#the-viewer-arc-magic-015)
