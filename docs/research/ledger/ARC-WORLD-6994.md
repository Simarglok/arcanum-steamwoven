# Where a journey an encounter stops ends (ARC-WORLD-6994)

2027-01-01: read from the exports of the retail 1.0.7.4 executable (the decompiled C) by one Opus reader for
[#6994](https://github.com/Simarglok/arcanum-steamwoven/issues/6994); F1, nothing run. It continues WT12 ([world-map travel](world.md#world-map-travel-arc-res-068))
and EN3 ([random encounters](npc-ai.md#random-encounters-built-arc-world-1159)).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6994-1 | the landing of a stopped journey (0x5595B0 → 0x560F40 → 0x561520 → 0x5615D0 → 0x561860, 0x5649F0) | The hook closes the map after the creatures are made. Leaving travel asks for the landing at the map position first, then for the one with the area snap, which is refused while the first is pending. So the party lands on the marker the roll was made with. | Original, both modes. Steamwoven's snap (`CancelSkipsAreaSnap`) is for the player's own cancel alone |
| R6994-2 | a roll at the step that arrives (0x564C20, 0x566CC0) | The step that ends a segment adds no game time, and the arrival's landing, the end of the travel state and the map's close are in the same call. So no roll falls between the arrival and its landing. | In Steamwoven the last step takes its hours (`SegmentEndAddsNoTime`), so a roll can fall there: it is made at the place of arrival, and the party lands there |

**Built:** `WorldJourney.StopForEncounter` with `JourneyEnd` (simulation), `AreaWorldMap.StopForEncounter` and `PartyOnTheWay` (world), used by the viewer and the quest kit.
Before, in Steamwoven: a marker inside an area's radius put the party on the area's place, away from the creatures; and a roll at the arriving step
was made round the tile the party had left, closed the map and dropped the landing, so the party stayed where the journey began.

**Kept:** a marker's tile is not tested for standing, as in the original: the landing takes the tile as any journey stopped in the wild does.
