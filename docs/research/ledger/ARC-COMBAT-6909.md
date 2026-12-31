# A raised NPC that its map's data holds dead is drawn standing (ARC-COMBAT-6909)

Source: [R6321-1](ARC-COMBAT-6321.md) (the raise 0x4B58C0 writes the standing art at frame 0, whatever art was shown), [R6355-5](ARC-RENDER-6355.md) (it takes the flat flag back) and [LR12](world.md) (a tile
holds the critter while its dead test 0x45D8D0 says it lives); nothing new was read in the executable. Both rule modes, no switch, no save schema change.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6909-1 | the art | The map data of such an NPC stores the art of the fall (animation 7), often with the flat flag. Ours made its body of that art as long as the map was shown, so a raised one lay until it moved. Now its art is derived like that of changed body armour (`AreaNpcWornArt`): once raised, the stored art with animation 0 at frame 0, upright. Every reader of the art gets it: the body, the armed stand, the walk's and the attack's timing, the monster art of a polymorph, a companion's body on another map. | Project fault, fixed |
| R6909-2 | who was raised | The life record tells, no field was added: one with less than the damage of a death, or with the time of a death. A body nobody raised has no record, or one an effect or its load made, with the 32,000 and no time ([R6904-3](ARC-WORLD-6904.md)): it is drawn as the map has it. | Ours |
| R6909-3 | a new death, a faint | The list of the fallen bodies left out every NPC the inventory seed marks dead. It leaves out only those nobody raised, so a raised one falls and lies as any other, after a load too. | Project fault, fixed |
| R6909-4 | the cell | The step evidence of the map has the NPC as dead on its cell, so it blocked nobody until a mover held its cell. The AI host now lists it beside the created critters that have not moved (`StandingWithoutBlocker`), for the steps of the hero, the companions and the NPCs. Outside combat mode living critters are passed as before. | Project fault, fixed |

`RaisedBodyOfTheMap6909Tests` holds the rules, `QuestScenarioRaisedBodyOfTheMapRealDataTests` the eight bodies of the mines, the smoke stage `raised-body` the picture.

**Limits.** The blood the map's data placed under a body stays after its raise, where the original removes the first pool of the tile (0x4B5E90, BP10): [#6916](https://github.com/Simarglok/arcanum-steamwoven/issues/6916). A second death whose dying script stops the death processing writes no time of a death, so the NPC then lies in the art of the map's data. No installed body with such a script was looked for. One that joins the hero but stands outside the companion group before its first step holds no cell until it moves (by reading; no installed body that can do so is known).
