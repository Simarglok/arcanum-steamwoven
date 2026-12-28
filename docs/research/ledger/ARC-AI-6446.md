# The interrupt before the combat-mode exit (ARC-AI-6446)

2026-12-28, the task's own reading of the decompiled exports only, F1, no oracle run. Source: [#6446](https://github.com/Simarglok/arcanum-steamwoven/issues/6446). It continues [R6340-3](ARC-RENDER-6340.md) and [FO5](npc-ai.md).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6446-1 | stop attacking (0x4AA4A0) | For an NPC with a focus: peace (0x4AA300), the interrupt of its runs at priority 3 (0x424070), the combat-mode exit (0x4B3F20). Then, focus or not, NO_ATTACK under a player character and the unlock. For a player character the whole of it follower by follower. | Original |
| R6446-2 | interrupt (0x424070, 0x44E2C0), stand-art end node (0x42B090) | An interrupted run's end nodes run at once, inside the interrupt. The stand-art node (goals 18 and 19, the attack, among those of [WO7](world.md)) shows the crouch (animation 5) for a concealed critter, so the exit after it is refused by the toggle (0x4B3F80, R6340-3): the critter crouches with its weapon in hand and stays in combat mode. The last argument of 0x424070 only keeps the interrupt off the network; it does not end the runs as killed. | Original |
| R6446-3 | change of place to another map (0x4D3E20) | The same order: its first call 0x4D3D60 interrupts at level 5, then comes the exit. A concealed traveller whose run ends in the stand-art node arrives crouched and in combat mode. The same-map change (0x4D39A0) calls 0x4D3D60 alone and leaves no combat mode. | Original |

What Steamwoven builds, in both rule modes: `GameSessionOwner.StopAttacking` commits the peace, calls the host's interrupt (`SessionPeaceFacts.Interrupt`) and decides the exit on the pose it left; `AreaAiHost.LeaveCombatModeForAnotherMap`
does the same for the followers that go to another map with the hero.

Not followed: an NPC that a script or a homecoming moves to another map without the hero (`GameSessionChangeOfPlaceMovers`) leaves combat mode whatever it shows, because the session does not know the pose. It does not matter for play: the move
clears its focus and enemies and the player does not see it there. When the player comes, a critter that had stayed in combat mode would leave it at the first AI pass that finds it out of the crouch (perform 0x4AC180 without danger).
