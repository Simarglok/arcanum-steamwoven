# [FR-NAV-005](../world-travel-runtime.md#fr-nav-005) — AI perception and line of fire are different checks

Status: Implemented

## Implemented

Perception and target search are researched in the AI plan (ARC-RES-039, ARC-RES-057, ARC-RES-056).

Two different checks are implemented: sight and hearing (`AwarenessRules.See` / `Hear` by exe 0x4AF260 / 0x4AF470, ARC-WORLD-078, I2; excess distance with the refusal reason) and line of fire (`LineOfFireRules.Trace`, ARC-COMBAT-012; sight only uses its trace).

The viewer's AI host gives them to hostility and targets (`AreaAiHost.See` / `Hear`; target choice, witnesses, pickpocketing), a hero strike requires a clear line to the target (ARC-COMBAT-015), a spell checks the line from the caster (`AreaSpellCastMap`), an NPC ranged attack hits the creature blocking the line (ARC-DEV-284);

the window of the hovered creature shows how hidden the hero is from the NPC (ARC-UI-109, OH11); a concealed hero, follower or NPC below prowling expert steps, draws and times the stealth walk (animation 3, ARC-RENDER-2539; a follower the AI host does not hold and a monster-body hero too, ARC-RENDER-2564).

The script conditions can see and can hear (28, 29) call these checks for every observer (ARC-SCRIPT-1773, -1863), and blindness, paralysis and Perception 20 are read (ARC-AI-1519).

Evidence: the awareness and line-of-fire tests of the Simulation and World projects.

## Left

None.

## Documents

[AI plan](../../research/npc-combat-ai-plan.md), [hostility](../../research/npc-ai-hostility.md)
