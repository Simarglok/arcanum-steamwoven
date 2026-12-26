# [FR-COMBAT-009](../combat-magic-tech.md#fr-combat-009) — Critical hits and misses have consequences

Status: Implemented

## Implemented

The chances of critical outcomes (the common skill check, checked in the exe, ARC-SKILLS-003 SC13) and the multiplier in the resolver; a critical miss of a swing or instant shot hits the hero.

The original's critical-effect tables (ARC-COMBAT-009, checked in the exe by two readers, CR1–CR15): stun, knockout, knockdown, crippling, blinding, scars, dropping the helmet and the weapon, damage to the weapon and armor on a hit, destruction and explosion of the weapon and ammunition on a miss — by the weapon table, the hit location, the body type and Constitution checks, with rolls in the original's order;

the session applies them in the hero's attack (and on a self-hit), the dropped items of NPCs and the hero (in the ground-items store, ARC-WORLD-059) land on the cell that the original's drop chooses: distance 2–4 and up to 10 direction attempts from the session generator, the path by the viewer port (ARC-COMBAT-010, checked in the exe by two readers, DC1–DC8);

the recording of a PC's crippling is done by the session's attack steps (ARC-UI-097).

The stun (goal 57, counter (20 − Constitution) / 2, ARC-DEV-137) lasts its animation 23 for the hero and NPCs and the stunned one cannot act while it plays (ARC-COMBAT-1741: the stunned ART named by N1, unarmed and shield-less, plays frame by frame and counts its plays; a body whose art has no such file plays its own stand for the countdown, ARC-COMBAT-5605; a hero in a monster body reads the species' own stunned ART where it has one and within the byte limit, ARC-COMBAT-1865: in the installed art 24 species have it).

The worn armour's critical-hit script and the item drop script run (ARC-SCRIPT-2828, -2853), an NPC that dropped its weapon or armour looks for one (ARC-WORLD-1288), and an NPC fights with what it wears now (`AreaCombatHost.Worn`).

Evidence: `CriticalEffectsStateTests`, `ArmourCriticalScriptStateTests`.

## Left

None that a player notices: the original's limit of NPC path searches per real second for the drop's path is not modelled (no issue, DCA2).

## Documents

[Attack resolver](../../world/attack-resolver-runtime.md), [skill check](../../world/skill-check-runtime.md), [hero attack](../../world/hero-attack-runtime.md), [wear](../../world/attack-resolver-runtime.md#wear-arc-combat-007), [critical effects](../../world/attack-resolver-runtime.md#critical-effects-arc-combat-009), [research CR1–CR15](../../research/ledger/combat.md#critical-effects-arc-combat-009), [drop cell](../../world/inventory-runtime.md#drop-cell-arc-combat-010)
