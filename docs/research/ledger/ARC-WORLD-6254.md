# An item given to a junk pile of the map's data (ARC-WORLD-6254)

2026-12-28, F1: the decompiled C read by one reader, nothing run. Source: [#6254](https://github.com/Simarglok/arcanum-steamwoven/issues/6254). It continues [ID2, ID4](items.md) and
[R5773-3](ARC-UI-5773.md). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6254-1 | item transfer 0x461CA0 → 0x466640, 0x468110, 0x468090 (0x468010) | After the insertion every transfer out of a holder cancels the item's decay event if it no longer decays, then schedules one 172,800,000 ms on if it does. The test asks only the item's flag 0x20000 and whether its holder is described as 3023; no step asks who made the pile. | Original, built for the piles of the map's data (`MapPileDecay`): in both modes a given item goes after two days, a taken one loses the event, a chest or a body schedules none |

Coins and ammunition are given by another function (R5773-2), so the pile of the map's data follows `StackGivenToPileStays` as the session's piles do: no event in Original, two days in Steamwoven.
A stack that grows follows `MergedStackKeepsOldDecay`. What the map's data put into the pile has no event until someone takes it and gives it back.

Not built: the pile does not dissolve at once when a decay leaves one item or none, and a pile with a given item in it does not dissolve when its window closes ([#6495](https://github.com/Simarglok/arcanum-steamwoven/issues/6495)).
An item given before this change, in an older save, keeps lying there: it has no event until it is moved.

Where a player meets it: 15 junk piles lie on 10 interiors, the Crash Site cave's among them.
