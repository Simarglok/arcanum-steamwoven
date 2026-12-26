# [FR-NAV-007](../world-travel-runtime.md#fr-nav-007) — Lock picking is resolved through a skill and updates the access state

Status: Partial — in the viewer

## Implemented

Door locks in the step data; the exit rule through a locked door (ARC-RES-049); the lock-picking skill unlocks, locks and jams a door or container in the session's lock state with relocking after an hour or a day, steps and door use read the new state (ARC-SKILLS-006, checked against the exe, PL1–PL7; in the viewer "Pick a lock" and a press on a door: the lockpick cursor is goals 33 → 67 with approach 8, ARC-DEV-185, S12e; the run is saved, ARC-DEV-319; the hero does not play the lock-picking animation loop).

The guard witnesses of a pick, an attack or a lock spell on a portal or container (0x4AEE50: NPCs within 10 tiles that guard the object or are guards, sight or hearing, the catching-thief script, the attack event or the -20 reaction and the shouted line to the offender) are built (ARC-AI-2084, ledger [GW1-GW8](../../research/ledger/npc-ai.md#guard-witnesses-built-arc-ai-2084)).

A container is picked by a press as a door is (ARC-UI-1127), a follower with the better score picks for the hero (ARC-COMBAT-1777, -1878), and a script starts a pick through the use-skill goal (ARC-SCRIPT-2752).

## Left

The lock-picking animation is not played (no issue, FR-CHAR-019).

Lockpicks with charges or a magical flag are parked ([#2751](https://github.com/Simarglok/arcanum-steamwoven/issues/2751)).

## Documents

[Ledger: locked portal](../../research/ledger/world.md#leaving-a-building-through-a-locked-portal-arc-res-049), [skills](../../research/skills-evidence.md), [lock picking](../../world/pick-locks-runtime.md)
