# [FR-COMBAT-008](../combat-magic-tech.md#fr-combat-008) — Damage is composed by type, resistance and protection

Status: Implemented

## Implemented

A damage package by type, immunities, resistances, difficulty, the critical multiplier; the damage of the hero's attack is applied to the NPC's life; NPC resistances come from its fields; armor wear at the hit location (fire after resistance, weapon flag, crit) and wear of the attacker's weapon by the target's material, bare hands hurt the attacker but do not kill (ARC-COMBAT-007, checked in the exe by two readers, CW1–CW10);

damage to objects with the door/container material deduction and breaking by object type (ARC-COMBAT-008, OD1–OD12); the viewer passes the base durability of the hero's and NPCs' items, so wear also happens in the game; damage without an attacker (script 60/138, spell, burning, trap) reaches the doors, windows, containers, scenery and traps of the map with the same state: the material deduction on a door/container, breaking at 0 HP (ARC-DEV-255, `GameSessionOwner.DamageObject`, no schema change; the trap and the BUST script at a break run in the viewer with ARC-DEV-260: for the hero's attack and for damage without an attacker, `AreaObjectBreakHost`);

the same damage without an attacker reaches items on the ground and worn ones (acid, cell burning) through their durability (ARC-COMBAT-025, OD16); spell damage goes through the same damage step without an attack roll (`AttackResolver.DamageStep`, ARC-MAGIC-012: resistances, difficulty, full damage by current HP, MG35 and MG36 are switches).

In the viewer the damage of the hero's and an NPC caster's cast, of a trap, burning and a script goes through the same damage step: floating numbers (on creatures and, ARC-COMBAT-1138, on objects and ground items), the pool's experience share and the kill reward (ARC-DEV-295, XP9/XP10), the death line (ARC-DEV-296), the damage-received script (point 0x17, ARC-DEV-261; ARC-COMBAT-1141: also the script kill, which then leaves only the 32000 pin, the poison tick and each object of an acid chain) can cancel the step, the victim's AI learns of the hit (ARC-DEV-281, ARC-DEV-292);

an NPC hits the hero with the same resolver (ARC-WORLD-092, ARC-DEV-273).

The hero's and the NPCs' resistances take their worn items, race and effects (ARC-MAGIC-027, ARC-MAGIC-1658), and spell damage reads the NPC's effect list.

Evidence: `SpellResistanceSessionTests`, `LifeStateTests`, smoke stage `weapon-hit`.

## Left

None.

Reservation: parity with the running original is not verified.

## Documents

[Attack resolver](../../world/attack-resolver-runtime.md), [object damage](../../world/object-damage-runtime.md), [life](../../world/life-state-runtime.md), [spell damage](../../world/spell-damage-heal.md) ARC-COMBAT-1832: the object flag 0x400000 (invulnerable) a script's toggle wrote on the hero or an NPC lies over the map data's in the damage step, the life's damage, the spell target filter and the AI's hostility facts (ledger CQ9–CQ11);

ARC-WORLD-2493: a script's destroy of a map NPC takes its invulnerable items out and drops them (ledger DD1–DD8);

ARC-WORLD-2502: so is a script's destroy of a container of the shown map (its destroy point first; the invulnerable items dropped on its cell, a junk pile only destroyed, a never generated 0x200 container regenerated first, ledger DD9);

ARC-WORLD-2503: a created critter's destroy (a summon's expiry or dispel) drops the invulnerable items of its list the same way (ledger DD10; no installed item prototype carries the flag, so only an item the hero gave it can).
