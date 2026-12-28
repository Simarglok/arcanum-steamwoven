# A transform inside a thrown item's run (ARC-SCRIPT-6116)

2026-12-28: nothing new was read in the executable; the original's side stands on earlier rows. The scripts and maps were read from the installed data (`DAT_ROOT`).

| ID | Subject | Finding | Verdict |
| --- | --- | --- | --- |
| R6116-1 | transform (40) in a script that another script's damage or kill raised (0x447220) | The executor has no set of its own per point ([TZ46](scripts.md)) and makes the transform inside the action, whoever raised the script; the callers' side is [TZ51](scripts.md). So an NPC hurt or killed by a thrown item's script becomes its new critter as it does for any other damage. | Original; built. Before, the run was taken for the thrown item's own, and the NPC was switched off with no new critter |
| R6116-2 | who reaches it (installed data) | Hit scripts of installed weapons damage the throw's target: 1175 on every hit, 30041 by chance (weapon prototype 6051 lies in the Wheel Clan, 6150 in Caladon's sewers). Any weapon can be thrown from the inventory. The scripts that then transform their NPC: dying 1528 (prototype 17132, in the same sewers as 6150), dying 2339, and Kerghan's taking damage 3087 at 50 hit points or fewer ([R6309-5](ARC-SCRIPT-6309.md)). | Reached; the three run inside a thrown 1175 in `AreaTransformScriptsRealDataTests` |
| R6116-3 | a transform no host planned | The item's own transform is the thrown-item host's, a run's transform of its own object the use host's. Any other is refused by name ("transform of X into prototype N was planned by no host") and changes nothing. | Steamwoven limit; before, it was planned as a toggle state |
