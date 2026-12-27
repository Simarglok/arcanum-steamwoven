# [FR-TRAVEL-001](FR-TRAVEL-001.md), ARC-UI-6348

ARC-UI-6348: the world map opens off the start map too, around the location of the map's own area, with the known areas, the party and the continent view; no route point can be set and there is no Travel button ([WM5, WM7](../../research/ledger/ui-audio.md), `WorldMapStand`). A map without an area refuses with message 605. On the maps of area 0, in play the Void, Original opens the map with the party at the east edge and Steamwoven refuses with 605 (`TravelRuleProfile.MapWithoutAreaOpensWorldMap`).
