# A held button and a trap just noticed (ARC-WORLD-6823)

Sources: the decompiled exports of the retail 1.0.7.4 executable and the goal node records of its data tables, read 2026-12-31. One reader, no oracle (F1).

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6823-1 | the notice and the hold (0x428A10, 0x441980, 0x4BC090; 0x64C6D8, 0x4FF5A0, 0x54DE50) | The use node of goal 12 meets the door's trap. A notice marks the door (object flag 0x2000000), tells line 0 of `mes\trap.mes` and ends the whole run, the walk with it, before the shut door. It touches neither the held flag 0x64C6D8 nor the button's state, so the next repeat, 251 ms after the last, starts a new walk; the straight line of a held run tests no trap of a door, the walker uses the door again, and a known trap goes off without a roll. A trap that does not remove itself goes off at every further repeat. | in the original; Original keeps it (`NavigationRuleProfile.HeldPressSpringsNoticedTrap`), Steamwoven's repeats leave the thing alone |
| R6823-2 | a container, and a hold that began on the door (0x54DE50, 0x54ED30, 0x572370) | A press on an object leaves the held flag 0, so every repeat over it is a new click. The search of a container meets its trap (0x441980) and a notice refuses it; the next repeat searches again and the trap goes off. A hold that began on the ground uses no object under the pointer (GT108). | in the original; the same switch |
| R6823-3 | a companion's notice (0x4BC090, 0x4BBFE0, 0x45DDA0) | A critter led by the player character sets the same mark, so the player character knows the trap too, gets no roll and sets it off by a use. It notices a door's trap only by using the door itself. A free NPC leaves no mark. | in the original; a companion's notice during the hold stops the repeats too |

Not read: whether the effect of a trap that went off keeps the hero from acting at the following repeats (0x4BCDC0, 0x45D790).

How ours does it: `AreaTraps.Noticed` tells `HeldPressTraps` (held by `HeroAdapter`) of a trap noticed at a use; a new press, and an order no repeat gave, forget it. On a way that a repeat asked for (a walk, or the way to a talk, a use, a search or an attack behind the door), the hero's door goal refuses such a door
(`AreaDoorHost.HeroHoldsBack`) while the trap is known by the answer the gamepad's stick asks (`AreaDoorHost.HeroKnowsTrap`), before any action point is paid; a repeat over such a container or door is dropped (`WorldRouteClickMode0`). The stick itself is
unchanged. Tests: `HeroDoorWalkTests` (the part of `PadTurnTests` over the grid, the route and the goals), `AreaTrapsTests`, the smoke stage `disarm`.
