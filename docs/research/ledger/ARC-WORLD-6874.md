# The goods of a creature made as the hero leaves the map (ARC-WORLD-6874)

Source: [RK16 and RK17](items.md) (the creation finish 0x442260 runs the restock body 0x463C60 inside the creation). No new reading.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6874-1 | when the goods are made | In the original a creature has its goods before the call that made it returns, so no change of map can come between. Ours makes them on the next AI frame, and a frame that starts a change of map ends before that step. The creature of a script, or of a monster generator that ran in that very frame, stayed in the queue: every save was refused until the hero was back on its map. | Project fault, fixed: both rule modes, no switch, no save schema change |
| R6874-2 | the change of map | The goods are made in the step of the hero's change of place that ends the spells of the map he leaves, before anything of that map is written or closed. A script's teleport, a jump point, a landing from the world map and the pair of the Crash Site and its cave all run it. A creature that a script sends to another map in the run that made it gets them before it goes. | Project design |
| R6874-3 | the item data still load | They load in the background when the game's module opens. A change of map or a save waits for them when, and only when, a creature waits for its goods. | Project design |
| R6874-4 | what else waits for a frame and no save holds | A script's teleport of an NPC and a homecoming count for the shown map alone, so none left behind refuses a save; it is lost instead ([#3720](https://github.com/Simarglok/arcanum-steamwoven/issues/3720)). The tile scripts of made or moved creatures belong to the shown map's host and end with it. | Checked by reading |

Native stage: `waiting-inventory` (a creature made in the frame of the exit, on the way out and, with the item data still loading, on the way back; a save, a load and the way back each time). On the code before the fix it ends in "save refused: a created critter's inventory is not generated yet".
