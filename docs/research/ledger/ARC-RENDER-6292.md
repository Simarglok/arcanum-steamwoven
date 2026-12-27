# A broken night lamp at a load of its sector (ARC-RENDER-6292)

Read on 2026-12-27 by this task (one reader, F1, no oracle run) in the decompiled C of the retail 1.0.7.4 executable, over [R5759-1 to R5759-5](ARC-RENDER-5759.md),
[R6293-1, R6293-2](ARC-RENDER-6293.md) and [OD10](combat.md).

| ID | Function | What it does | Verdict |
| --- | --- | --- | --- |
| R6292-1 | sector fold 0x4F7940 | For each object of the loaded sector that is not in an inventory it reads the object's type, scenery flag 0x4 and the off flag, and never scenery flag 0x400. On an indoor tile, or outdoors in the hours 18 to 5, an off flag is cleared and the lights lose their OFF bit (0x4DCF60); outdoors by day the flag is set and the lights get it (0x4DCEA0). So a broken lamp stands again after a load by night, and one that stood again goes at a load by day. | in the original (a gameplay slip): Original keeps it, Steamwoven does not (`LifecycleRuleProfile.SectorLoadReturnsBrokenNightScenery`) |
| R6292-2 | hourly refresh 0x4DDD90 | It passes by every scenery with flag 0x400, in both directions. So a broken lamp that a load switched on is not switched off at 6:00: it is drawn and burns by day until its sector loads by day, it is broken again or it respawns. | in the original; Original keeps it |
| R6292-3 | break 0x43F1C0, respawn 0x43F5F0 | The lamp that came back has flag 0x400 and damage 0 and is an ordinary target. A second break switches it off again and queues a second event; the first event clears both flags, the second finds nothing to do. Our session keeps the one event it has (PF17). Two breaks end the same; a lamp broken a third time, after the first event and before the second, comes back at the second event in the original and waits a whole new delay here. | in the original |
| R6292-4 | save and load | Both flags are fields of the object and are saved; a load opens the map, so every sector is loaded and folded again at the saved hour. | in the original |

Reached by installed data: 482 placed night lamps respawn and can be damaged ([census](ARC-RENDER-6293.md)), most of them the street lamps of Tarant, such as the night flame 4056 (1 hit point, respawn field 0: one day and 1 ms) on the
main map at cell 62042,65597. Break it by night, walk away until its sector leaves the cache, or leave the map, and come back the same night. Only 373 of the 567 night lamps stand outdoors, so at least 109 of the 482 stand on indoor tiles, where a load brings them back at any hour.

In our code: the break writes the lamp's cell and whether its tile is outdoor into its condition word, because the session keeps no list of static objects; `GameSessionOwner.TouchSectors` hands the sectors it loaded to `BrokenNightScenery.Fold`, which writes
`SessionObjectCondition.StandsBroken` or `Off`. The respawn event stays in either state. Under Steamwoven a load writes `Off`, so a lamp that came back in a game changed over from Original goes at the next load of its sector. A lamp broken in a save from before
this change has no cell in its word and waits for its respawn in both settings.
