# [FR-COMBAT-001](FR-COMBAT-001.md), ARC-COMBAT-6692

In a round a hero who still walks gives up the walk for an item used from the item cursor, on a target or a tile, and for a held item thrown at a tile; the steps already taken stay paid and none is paid twice. A held item pressed on an object waits for the walk's end, as an attack does ([R6692](../../research/ledger/ARC-COMBAT-6692.md)). Tests: `HeroRequestsTests`, `HeroWalkGivenUpTests`; the smoke stage `turn-based`. The status does not change.
