# The light of a broken scenery (ARC-RENDER-6293)

Read on 2026-12-27 by one Opus reader (F1, no oracle run) in the decompiled C of the retail 1.0.7.4 executable, over [OD10](combat.md), [LT4, LT5 and LT13](world.md#lights-on-all-maps-arc-res-069), [OT2 and OT10](scripts.md)
and [R5759-1 to R5759-5](ARC-RENDER-5759.md).

| ID | Function | What it does | Verdict |
| --- | --- | --- | --- |
| R6293-1 | break 0x43F1C0, respawning scenery (scenery flag 0x20) | After the BUST script and scenery flag 0x400 the object flag off (0x2) is written through the setter 0x43D0E0 (call 0x43F323), not raw. The setter gives the primary light and the four overlay lights their OFF bit (0x4DCEA0), in the built light and in the object's stored light flags, so the light goes with the object at once and is still off after a sector load (the light build 0x4D9590 reads the stored flags only). | in the original |
| R6293-2 | respawn 0x43F5F0 (event kind 33) | Clears scenery flag 0x400, then the off flag through 0x43D280 (call 0x43F616), which takes the OFF bit off the same lights (0x4DCF60). It tests neither the hour nor the tile. | in the original |
| R6293-3 | the other branches of 0x43F1C0; destroy 0x43CCA0 | The first break of a scenery without a respawn (busted: another art, invulnerable) and of a trap with a destroyed art touches no light: it stays lit. A destroyed object's lights are freed (0x43CCA0 → 0x443770 → 0x4D9A90). | in the original |
| R6293-4 | night scenery between its break and its respawn | (a) A sector loaded by day builds no light for a night lamp (LT4), and the refresh skips a broken one (R5759-3), so a lamp broken at night whose sector is loaded again by day respawns without its light until the next evening. (b) A respawn by day would show the lamp until the next hourly refresh. Steamwoven derives the light from the hour, so a respawned lamp burns at night and not by day. | (a) original (technical slip, fixed in both modes); (b) original, not reached: a lamp can be hit only at night, and every installed one respawns after one day |

Installed data (`RespawningSceneryLightCensusRealDataTests`, `DAT_ROOT`): 2,295 placed sceneries carry a light, respawn and can be damaged, 482 of them night scenery; the respawn field is 0 for all (one day and 1 ms). Examples on the main map are
the bridge lamps of Tarant: prototype 4032 (200 hit points, cell 62104,65590) and the night flame 4056 (1 hit point, cell 62042,65597).

Steamwoven: `AreaObjectTargets.SceneryOffStates` lists a scenery its break switched off, or that was destroyed, as off, night scenery included and over any toggle of a script; `AreaLocalLighting.WithObjectsOff` switches its lights. The session's record is the one the drawing
reads (`Gone`), so a load keeps the light off, and every way to break the object (a hit, a shot, a spell, a script) is the same. The lighting is made again once per change (about 10 ms for 256 object lights).
