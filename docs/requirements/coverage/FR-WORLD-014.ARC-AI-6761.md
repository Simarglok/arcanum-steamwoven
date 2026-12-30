# [FR-WORLD-014](FR-WORLD-014.md), ARC-AI-6761

Change: a map NPC with a dialog that joins the hero outside a dialog (Dominate Will, a script's join) has its companion body in the next frame, in the game and in the quest kit: it follows the hero and its AI pass runs. Before, it stood still until the group was bound for another reason (a dialog's end, a map change). When it leaves it is run by the AI host in the next frame, as its own NPC on its map data's cell and as a free body of the group elsewhere. A join or a leave in a dialog builds the group once, at the dialog's end, as before. The game and the kit ask one function (`AreaLedMapNpcBodies.Changed`). The original has no such gap: the join 0x45DE90 puts any critter into the leader's follower array, whether it can talk or not. Verification: `QuestScenarioSpokenFollowerRealDataTests` (kit, scripts 1039 and 1961), `AreaLedMapNpcBodiesTests` (the shared function), native stage `follow-town` (the game).

## Documents

[Quest scenarios](../../workflow/quest-scenarios.md), [area map mode](../../rendering/area-map-mode.md)
