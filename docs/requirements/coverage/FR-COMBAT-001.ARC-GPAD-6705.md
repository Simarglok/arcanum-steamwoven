# [FR-COMBAT-001](FR-COMBAT-001.md), ARC-GPAD-6705

What the gamepad tells of an order in the hero's turn is the plan of the same order over the map without the creatures the player does not see (`PadTurn.AsSeen`), also where one of them shuts a lane or stops a shot. In a round the hero of the quest kit goes round living critters, as the client's does (`QuestHeroLive`). No rule of the round changed. Tests: `PadTurnFightTests`. The status does not change.
