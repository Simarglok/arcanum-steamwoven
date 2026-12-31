# A held button and a trap on the ground just noticed (ARC-WORLD-6828)

Sources: the findings [TT9 and TT10](technology.md#trap-state-arc-world-076), [EX20](npc-ai.md), [GT106 to GT111](../../architecture/goal-table.md#the-s10c-read-of-the-executable) and [R6823-1, R6823-3](ARC-WORLD-6823.md) on the retail 1.0.7.4 executable, put together on 2026-12-31; no new reading.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6828-1 | the walk check and the hold (0x427110, 0x4270B0; 0x4FF5A0, 0x54DE50, 0x426040) | A trap object the walker does not know gets a spot attempt before the step onto its tile, and a notice ends the walk there. The hold does not learn of it: the next repeat, 251 ms after the last, orders the walk anew as a straight line, which goes round no known trap, the check skips a trap he knows, and the step sets it off (0x4305D0) without a roll. | in the original; Original keeps it (`NavigationRuleProfile.HeldPressSpringsNoticedTrap`), Steamwoven's repeats lead him no further onto it |
| R6828-2 | a trap known at the press | The first press plans a way round it (the search's cost of a known trap), every repeat a straight line over it, so a held button walks him onto it. | in the original; both modes keep it, the player knew of it when he pressed |

How ours does it: `AreaTraps` tells `HeldPressTraps` of every trap that the hero or a companion led by him notices, before a step, on it or at a use. On a walk that a repeat asked for, and on the way to a talk, a use, a search or an attack that one asked for, the step
onto such a trap is not given (`HeroAdapter.HeldWalkStopsBefore` in `StepBlocked`): the walk ends on the tile before it with nothing paid, and he stands still however long the button stays down. The route of a far walk asks the same at the step gate
(`HeroTrapWalkCheck`). Only the tile of the next step counts, so the button leads him on as soon as the straight line from where he stands goes past the trap; a trap beside the way stops nothing. A trap that is gone or disarmed, and one he would step over by a
spell, hold nobody back. A new press, and an order that no repeat gave (the gamepad's stick), forget the notice. Tests: `HeroTrapWalkTests` (the part of `PadTurnTests` over the grid, the route and the goals), `AreaTrapsTests`, the smoke stage `disarm`.
