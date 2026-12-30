# What gives up the hero's walk in a round (ARC-COMBAT-6692)

Sources: the decompiled exports of the retail 1.0.7.4 executable, read 2026-12-30, after [R6690-5](ARC-COMBAT-6690.md); one reader, no oracle (F1).

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6692-1 | the throw starter 0x434F80 | The start gate with cost 0, the equal test, the level-3 interrupt, the goal 37. It reads neither the auto attack option nor the main run. | Original (confirms R6690-5, VA5) |
| R6692-2 | the item use starters 0x435450 and 0x4355F0 | The start gate with cost 4, which holds back only an NPC, then the generic start, whose interrupt has the goal's own priority 3. Neither asks for an equal goal. | Original (confirms R6690-5, VA6) |
| R6692-3 | the equal test 0x44E6F0 (over 0x44E710) | Compares the goal and the first five of the frame's six values, so not the sixth, the tile: a second throw of the same item at a tile is equal whichever tile it is. The second value is the target, which 0x54ED30 fills with the pressed object and 0x434F80 leaves empty: a throw pressed on an object is equal only to one pressed on the same object. | Original |
| R6692-4 | which press takes which way (0x54DE50) | The pick found an object: 0x54ED30 and its start branch. It found only a tile: 0x434F80. A weapon that is thrown by default goes to 0x434F80 from inside 0x54ED30, before the start branch. | Original (confirms IAT42, TW1) |
| R6692-5 | what Steamwoven builds | `HeroRequestHost` starts the two item uses and the throw at a tile over the hero's walk, in a round too, and refuses an equal throw at a tile whatever the option says. `ThrowRequest.Pressed` tells the two presses apart, and `HeroAdapter` keeps the object of the throw under way for the equal test; it is not saved, so a restored throw counts as one at a tile. The client dropped the hero's walk, attack and queued throw before it asked, so its press on an object never met the start branch; now they are dropped when the throw starts, and a refused press leaves them. | Reconstruction slip, fixed |
| R6692-6 | a refused press on an object | The original has emptied the cursor by then. Steamwoven keeps the item on the cursor, as before, and does not turn the walk under way into a run (the request does not carry the keys). | Deliberate, in both modes |

The walk that is given up: the body ends the step it has paid, no other step is paid, and nothing is given back. Tests: `HeroRequestsTests`, `HeroWalkGivenUpTests` (the part of `PadTurnTests`
over the grid and the round host); the client's press in the smoke stage `turn-based`.
