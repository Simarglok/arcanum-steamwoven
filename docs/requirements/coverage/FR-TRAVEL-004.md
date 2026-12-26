# [FR-TRAVEL-004](../world-travel-runtime.md#fr-travel-004) — Sleep and waiting have different conditions and effects

Status: Implemented

## Implemented

An explicit "+1 hour" wait in the palette; the rest healing rule and the NPC rest timer in the session (ARC-COMBAT-002).

ARC-WORLD-1160: the sleep and wait windows ([contract](../../world/sleep-window-runtime.md)): the original's open decision (a dead hero nothing, an unconscious hero refused, a town-map sector without the wait marker refused, combat mode left unless an NPC fights the hero or his party), the sleep window (heals the hero and his followers by the healing rate each hour) against the wait window of a town-map sector with the marker (no heal, no until-healed), the eight lengths, the key S and the bar button.

ARC-WORLD-1162 adds the hero's bed: a click on a bed (scenery art sub-type 0x16) runs the open decision without the town-map test, the bed's use script (no script or *run default* refuses, message 8; an occupied bed, message 10) and the kind-2 heal; census: 172 of 191 beds of the 80 whole maps have no script, and 243 of the main map's 275 (ARC-WORLD-1262).

ARC-WORLD-1162 slice 2 adds the NPCs' beds: the standpoint step seats an NPC in the bed on its standpoint tile (the latch, the seat's answer unread) and the hour switch, the waypoint step and an attack wake it (SWB16–SWB21; 51 of 2236 NPC rows of the 80 maps and 150 of 1556 of the main map stand on a bed tile).

ARC-WORLD-1162 slice 3: an NPC sleeper is not drawn (flag 0x100), a sleeper on the bed's tile is moved one tile (direction 4) and an occupied bed is drawn at the next frame of its ART; the frames are checked by number only, the picture is on the [owner re-check list](../../project/owner-recheck-list.md).

The HUD's clock window and the clock button's time and date line are built (ARC-UI-1111, issue #1111); NPC walking between day and night points only at map assembly and wake-up (E3-b..E3-d of the missing systems plan).

The original is read: the window's conditions, the three kinds of rest, bed use and the NPC day are the [ledger rows SWB1–SWB22](../../research/ledger/world.md#sleep-wait-and-beds-arc-res-1102) (ARC-RES-1102; the builds are issues #1160 and #1162).

A random encounter closes the window (ARC-WORLD-1159), NPCs sleep in their beds, and followers of followers heal too (ARC-WORLD-2596).

Evidence: the smoke stages `sleep` and `bed`.

## Left

None.

## Documents

[Clock](../../world/game-clock-runtime.md), [life](../../world/life-state-runtime.md)
