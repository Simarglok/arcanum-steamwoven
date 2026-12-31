# [FR-SCENE-014](FR-SCENE-014.md), ARC-WORLD-6794

A door the hero walks through is used by him: its trap meets him, its use script runs once, a round takes 2 points, and only then it opens (goal 11 to 12 to the door's run 70, [GT49](../../architecture/goal-table.md#the-s7-read-of-the-executable)). Before, the step opened it without any of these. The gamepad's plan of a turn counts the points (`PadTurn`). The status does not change.
