# [FR-CHAR-022](../characters-skills.md#fr-char-022) — Permanent and temporary modifiers

Status: Partial — in the viewer

## Implemented

The hero's effect list in the session: adding, four kinds of removal, end timers on the queue, the damage shift when maximums change (checked against the exe, EF1–EF10); the skill changes of effects enter the hero's skill levels (ARC-SKILLS-002).

ARC-DEV-348: the NPC effect list in the session (adding, removals by number and cause, the starting list from map data, health and fatigue maximums on top of life facts, the damage shift, timers, saving, schema 85 by the step 84→85, now 87);

ARC-WORLD-1144: the strength, willpower and constitution changes of the NPC list reach its maximum hit points and fatigue (exe 0x43D5A0, 0x43D630, 0x45D670);

ARC-MAGIC-027: attribute and resistance changes of the NPC and hero list reach combat values (speed, Strength, resistances after armor and the poison bonus and before the 0..95 clamp, checked against the exe, RE1), the spell's Effect component takes the NPC list.

An NPC's effect list is read in the combat values, the resistances, the poison tick, the follow facts and the reaction (ARC-MAGIC-027, ARC-UI-1145, ARC-WORLD-5119), script actions add and remove effects (77, 78), and the sheet's resistance rows count them (ARC-UI-1145).

ARC-WORLD-5360: the effects an NPC's data stores (race, background, gender, encumbrance; 1278 of 3792 placed NPCs have one that changes something) count in its stats, resistances and maxima from the start and stay when the session's list takes over.

ARC-COMBAT-5408: the skill changes of an NPC's list reach its attack, dodge, backstab and throwing levels, a levelled follower's too (exe 0x4C5EB0, 0x4C65E0).

ARC-COMBAT-5647: the stat and derived stat lines of an NPC's character sheet are the fight's values, encumbrance's speed among them (exe 0x4B0490).

ARC-COMBAT-5703: an NPC's skills on its sheet, in the AI's skill checks and in a level step's purchases follow the session's effect list and poison, as in the fight (exe 0x4C5EB0, 0x4C65E0).

## Left

A levelled NPC's level effects are parked ([#5359](https://github.com/Simarglok/arcanum-steamwoven/issues/5359)).

## Documents

[Durable effects](../../world/durable-effects-runtime.md), [NPC effects](../../world/durable-effects-runtime.md#npc-effect-lists-arc-dev-348), [hero skills](../../world/hero-skills-runtime.md)
