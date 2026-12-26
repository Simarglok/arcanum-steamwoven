# [FR-NAV-001](../world-travel-runtime.md#fr-nav-001) — A click sets the path target, while direct input sets a direction

Status: Partial — in the viewer

## Implemented

LMB on the ground sets the route goal and, held, repeats it every 250 ms to the tile under the pointer with the flight mark of the run (ARC-INPUT-1938, GT114a), the stick sets a direction; running by Ctrl and Always Run (ARC-WORLD-020); on all viewer maps.

ARC-WORLD-121: approaching an object picks the reachable cell with the minimum full-route cost; the cave regression check walks to three Barrels and the exit from six positions taken from bug reports.

ARC-DEV-146 (MIG13 S10b): LMB on the ground is goal 3 of the hero (`pc`) in the goal table, running by Always Run and Ctrl is goal 4: a walk starter with a movement gate, retargeting of a walking run in place, interrupt at level 3 (RMB, round start, map close); the end node stops the route.

ARC-DEV-148 (S10b-2a): the hero's turn (goal 53) is stepped by the table: 30 ms per 45 degrees by node 0x42C440, the end node turns on to the goal;

ARC-DEV-149 (S10b-2b): hero walking is driven by the nodes of goals 3/4/5/6/53 over the hero ports: goal 3 (goal 4 with the run-flag node when encumbrance is below 4) tests the exact arrival, plans the path (walk budget and a straight line when there is no path, flag 0x400), pushes turn 53 and goal 5 when needed, goal 5 makes one table step at a time (the step is placed on the hero body through the route follower, steps go without a gap), after each segment (up to 8 cells) the plan is rebuilt;

a step refused by the grid and a blocked last step of a segment end the run without replanning, no path is a 1 s pause of goal 6 (in a round the end is immediate); action points remain the grid's charge step.

Long-distance goals and the corridor remain with the route follower;

ARC-DEV-150 (S10b-2c): the hero's location is written to the session when the engine commits a cell (the CellCommitted event), after each grid advance and before the cell entry checks (traps, map entries, portals); the commit points (throw, attack, projectile, combat mode, round turn) are removed, all readers take the location from the session.

ARC-DEV-163: a step placed on the hero body in the tail of a walking step starts only at the end of that step, and in a frame the table steps before the body, so a goal 5 call could arrive before the placed step began; goal 5 took such a step for a refusal and the run ended after 4 cells of 12 (maps wild and ruins);

now goal 5 waits a frame while the follower holds the placed step, and ends the run only when the grid refused the step or the hero was moved off the cell.

Approaches to objects became table goals in S11 (see the column "What is missing").

ARC-INPUT-1936 (GT107): a left press on the ground with either Shift key held does nothing (`WalkRequest.Shift` answered `Ignored`, no walk, no held flag); smoke `movement`, `HeroRequestsTests`.

ARC-INPUT-1937 (0x551F80, 0x4F28A0): the left-press pick (and the hover pick) sees through the PC's followers and the dead critters in combat mode with no Alt key held, so the press walks to the object or tile behind them (`AreaHover.PickSeesThrough`, viewer `PressPickSpared`); smoke `attack`, `AreaHoverTests`.

The held left button repeats the walk (ARC-INPUT-1938), an approach whose step was refused plans again (ARC-WORLD-3899), and a dead critter blocks no approach (ARC-WORLD-4594).

## Left

No preview of the route is drawn (no issue; the original draws none on the ground).

The keyboard moves the view, not the hero, as in the original.

The gamepad schemes are FR-PRODUCT-002's.

## Documents

[Click route](../../world/click-route-runtime.md), [walking and running](../../world/gait-runtime.md), [controls of the original](../original-keyboard-mouse.md)
