# The hero's teleport of a dying script (ARC-SCRIPT-6932)

Source: [DY1 to DY3](scripts.md#creature-dying-script-point-12-arc-dev-312-b21-follow-up), [TT20](technology.md), [TZ76, IV58 to IV59](scripts.md), and
the exports of the retail 1.0.7.4 executable read again for 0x45DA20, 0x4D3380, 0x4D3330, 0x4D3460, 0x4D3E20 and the script actions 44, 58 and 99 of 0x447220.
Both rule modes, no switch, no save schema change.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6932-1 | order of the kill and the teleport | 0x45DA20 calls the dispatcher first. The script's action 44 only fills the one request slot (0x4D3380), so the kill goes on to its end, or stops if the script answers "skip default". The ping 0x4D3330 of a later frame changes the map. In ours `RunDying` queues the request as the bust, item and talk points do, and the script's answer still decides the death. | Project fault, fixed: the teleport was refused |
| R6932-2 | who is sent | The scripts 1095 and 1252 name the player (focus 21), not the killer. So it does not matter whether the hero, a companion, a bystander or nobody struck. | In the original; the same |
| R6932-3 | the fight | The hero and every follower that travels leave combat mode on the way to another map (0x4D3E20 over 0x4B3F20), which ends a turn-based fight. The viewer did so already; the scenario kit does so too now. | The same |
| R6932-4 | the kill without a journey | When the hero sided with both (flags 2088 and 2089), script 1174 first writes 0 into Kan Hua's slot 12 (action 99) and then kills him (action 58). His dying script does not run, so nobody is sent. | In the original; the same |
| R6932-5 | a hero who walks meanwhile | The preparation of every moved object, 0x4D3D60, interrupts what it does (0x424070, level 5). In ours a script's teleport waited until the hero had walked his route to its end, which a companion's kill makes possible; now it ends the walk with the step he is in. The same holds for the item, bust and talk points. | Project fault, fixed |

## Who carries the scripts

| Place | Dialog | Dying script | In play when |
|---|---|---|---|
| Ring of Brodgar, 111985,96783 | 1172, Kan Hua | 1095 | flags 2027 and 2088 |
| Ring of Brodgar, 111981,96786 | 1171, his counterpart | 1252 | flags 2027 and 2089 |
| 46190,120878 | 1108, the counterpart | 1252 | from the start |
| Panarii temple of Caladon, 101,145 | 1092, Kan Hua | 1095 | quest 1026 accepted (heartbeat 2509) |
| Panarii temple of Caladon, 99,97 | none | 1095 | flag 2093 (heartbeat 1182) |

Both scripts send the player with no condition. A hero who kills Kan Hua in the temple, or the counterpart at his home, long before the ring goes to the Void too, with the story state 20. The data have it so.

## Checked

- `QuestScenarioVoidByKillRealDataTests` (opt-in): all five places; for Kan Hua at the ring a blow, a spell and a companion's attack, each in real time and in turns. The victim is dead, the hero stands on map 5007 at (1055,1180) with the
  story state 20, no fight is left, the companion came along, and a save made at once loads there. The case of R6932-4 is a test too.
- Smoke stage `talk-teleport`, last step: in the client the hero kills a townsman who was given script 1095, with his own attack in a turn-based fight; before that one dies by another's hand while the hero walks.
- `AreaDyingScriptTests`: the lines after the teleport apply, "skip default" still stops the death, a refused teleport queues nothing.

## Limits

- A second request while one waits is dropped (TR4), as at the other points.
- A hero who dies in the same moment is not modelled apart: the death screen of the viewer holds the teleport.
