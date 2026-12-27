# [FR-COMBAT-005](../combat-magic-tech.md#fr-combat-005) — An attack resolves a hit, a dodge and a miss

Status: Implemented

## Implemented

The attack resolver (location, Technology refusal, Magick cancellation, check, dodge 2 × level, fate, critical miss) is called by the hero's attack on the action frame with rolls from the session generator (ARC-COMBAT-005); the level and training of the hero's weapon, dodge and backstab skills come from the hero's skills (ARC-SKILLS-002);

the attack and dodge checks are the common skill check, checked in the exe together with the attack call (ARC-SKILLS-003, SC16–SC17; a small own light gives ¾ of the darkness penalty, SC9); a bow and a firearm have range: impossible beyond the weapon's range, 5 per cell beyond half the Perception up to Master, impossible when the line of fire is closed, otherwise its cost as cover (ARC-COMBAT-015, SC8, RA2);

a throw is checked with the Throwing skill, impossible beyond the throw range by strength and weight (ARC-COMBAT-017, TW4–TW5).

An NPC's melee hit on the hero or another NPC goes through the same resolver: the monster damage table, bare hands with gloves or a weapon (0x465F70, AH1), experience by XP9/XP10, the hero's fate "critical miss" (ARC-WORLD-092).

A melee strike with a wielded dagger (art subtype 2; sword, axe or two-handed sword above apprentice) on a target that does not face the attacker is a backstab: the AI host's facing, sight and silent hearing facts decide it, the damage and critical terms were in the resolver (ARC-COMBAT-1929, ledger VC27);

a throw or shot is never one.

The hit chance for the combat panel is computed by `AttackChanceRules` without rolls (the common attack check, ARC-UI-124).

With the `auto switch` setting on, the hero's weapon that the attack's wear broke is replaced at once by the best weapon left for the struck target (0x4B5580 → 0x4B83E0 → 0x465170, ARC-COMBAT-1720; also after an attack with no ammunition, 0x4B3170, and a strike that took the struck hero's weapon, 0x4B4390, ARC-COMBAT-1738, a weapon the crippled arm dropped among them, [R5765-1](../../research/ledger/ARC-MAGIC-5765.md); after the hero's own critical miss: [ARC-COMBAT-6326](FR-COMBAT-005.ARC-COMBAT-6326.md)).

Every resolved hit tells the host before its damage step, which runs the weapon's hit and critical-hit scripts and the attacker's critter-hits script (ARC-SCRIPT-1483, ledger CP1–CP5; the installed poison weapon scripts too since ARC-SCRIPT-1562, CP7–CP10, and the area and alignment weapons since ARC-SCRIPT-1661, CP11–CP13).

The hero attacks in melee, with a bow and a firearm, throws a throwing weapon, a boomerang (ARC-COMBAT-019) and any item (ARC-COMBAT-023, ARC-UI-063); a thrown item rolls against a struck critter that is dead at the roll like any critter (50 easier, no dodge, no damage; ARC-COMBAT-2392), while the original's line of fire never names a corpse, so the viewer's struck-critter choice and the NPC throw never do (ARC-COMBAT-2416, TW9);

ARC-COMBAT-2735: the Alt attack on a door, window, container, scenery or wall with a "default throws" weapon throws at the object's tile and strikes no object (ledger RH2/TW1);

ARC-COMBAT-2415 checks the ammunition of a thrown weapon with an ammunition type (hero pack throw, NPC throw of its wielded weapon: enough units are spent, too few leave the item switched off on the thrower's tile, nothing rolled after the hit location; ARC-COMBAT-2699: an NPC throw whose rolls the bounded stream cannot give spends the ammunition too, and a bow or firearm an NPC wields is thrown, so it reaches the check).

An NPC's boomerang flies and returns (ARC-COMBAT-3848).

Evidence: smoke stages `ranged`, `npc-shot` and `npc-throw`, `ProjectileRulesTests`.

## Left

None.

Reservation: parity with the running original outside the attack and dodge checks is not verified.

## Documents

[Attack resolver](../../world/attack-resolver-runtime.md), [skill check](../../world/skill-check-runtime.md), [hero attack](../../world/hero-attack-runtime.md), [hero skills](../../world/hero-skills-runtime.md)
