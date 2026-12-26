# [FR-COMBAT-001](../combat-magic-tech.md#fr-combat-001) — The player switches between real-time and turn-based combat

Status: Implemented

## Implemented

`R` turns the hero's combat mode on and off with the exit rule (ARC-COMBAT-004), which an active NPC near the hero that fights it or its followers closes for the R key, the right release and a dialog start (the AI host's threat scan, ARC-COMBAT-1935); the world map's opener `W` asks the same gate: message 600 and no map under attack, else it leaves combat mode and opens (ARC-UI-1940);

right-click in the world exits it for a standing hero, as in the original (ARC-COMBAT-022), then interrupts the hero's walk, approach and attack at level 3 and turns the hero toward the pointer with goal 53 (RR5, ARC-DEV-145); a turn-based round exists in the session (ARC-COMBAT-003); in the viewer `Space` toggles turn-based mode (only the active hero turns it on, checked against the exe), a round starts with combat mode and ends when it exits (ARC-COMBAT-020).

The default combat mode is a line of the Options window, kept with the settings, and Space toggles it.

Evidence: smoke stages `turn-based` and `ai-turn-based`, `TurnBasedRulesTests`, `AreaGameOptionsTests`.

## Left

None.

The Fast Turn Based mode is FR-UI-006's.

## Documents

[Real time](../../world/real-time-combat-runtime.md), [turn-based round](../../world/turn-based-round-runtime.md), [combat research](../../research/combat-core-evidence.md)
