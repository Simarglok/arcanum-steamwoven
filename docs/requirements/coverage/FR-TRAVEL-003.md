# [FR-TRAVEL-003](../world-travel-runtime.md#fr-travel-003) — A random encounter depends on the route, area and time

Status: Partial — in the viewer

## Implemented

ARC-WORLD-1159 (E2-c, [random encounters](../../world/random-encounters-runtime.md), [ledger PO13–PO19, EN1–EN5](../../research/ledger/npc-ai.md#random-encounters-built-arc-world-1159)): the tables of `rules/wmap_rnd.mes` are read as the module loads them; the Random Encounters event (kind 34, 300..700 game minutes, re-armed first, saved) rolls the chance (the rest window times five), power, town-map sector, terrain, table override, the weighted row (level, global flag, use cap) and the group sizes from the session's seeded generator, and makes created critters on the ring spots;

a fired roll closes the open world map (a journey lands where the marker stood, the opener refuses for 4 s) or the rest window; the use counts are saved (schema 95).

Native stage `encounters` observes the four cases.

[Regional audit](../../world/encounter-regions.md) found missed remote town sectors.

ARC-WORLD-4604 checks the marker sector independently of the hero area, verified at two installed Dernholm approach markers.

ARC-WORLD-4603 corrected creature IDs (+20 once per group), verified on installed rows 53600, 53700, 53801 and 53802.

The journey starts, holds and ends as in the original (ARC-WORLD-3753); headless: `QuestScenarioEncountersRealDataTests`.

## Left

The creatures of an encounter do not turn toward the hero and a tile beyond the shown window is not tested for blocking (no issue).

The developer switch `-norandom` is not read.

The event is armed at the first event pass, not at the new game's start (no issue).

## Documents

[World-map travel](../../research/world-map-travel.md), [missing systems plan](../../project/missing-systems-plan.md#e2-population-generators-respawn-decay-encounters)
