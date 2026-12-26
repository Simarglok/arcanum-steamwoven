# [FR-WORLD-010](../world.md#fr-world-010) — Portable actor links survive a cross-map transfer

Status: Implemented

## Implemented

Companions following the PC go with it to the arrival cell, waiting ones stay: Virgil into the cave (ARC-WORLD-017), any companion in map mode (ARC-WORLD-037); one atomic session change.

Move list (ARC-DEV-073, MIG10; FM1, FM2, FM6): an unconscious companion is ordered to wait and stays, a following companion that carries the WAIT bit stays on its map with its place in the follower array (ARC-WORLD-2969, ledger TQ30a), the others go; focus, last hitter, enemy list and "flee from" are cleared for those who go (state bits stay);

on another map those who go leave combat mode, and their events and AI tick travel with them.

A conversation with a guesting companion happens on the map where it stands, through the state of its home map (ARC-WORLD-048; since ARC-DEV-081 through the single dialog host).

Evidence: `QuestScenarioCompanionCarryRealDataTests` and the smoke stage `follower-home`.

A companion's list travels with it, map NPCs led by a companion and followers of followers travel too (ARC-WORLD-2132, -2161, ARC-WORLD-1840), and its item scripts, gives and wields run over its home map's record (ARC-SCRIPT-3530, ARC-WORLD-3215, -4186).

## Left

Reservation: companions named by two windows of one map and a leader who stayed on another map are parked ([#4271](https://github.com/Simarglok/arcanum-steamwoven/issues/4271), [#2145](https://github.com/Simarglok/arcanum-steamwoven/issues/2145)).

## Documents

[Companion transition](../../world/companion-follow-runtime.md#map-change-arc-world-017), [companions in map mode](../../rendering/area-map-mode.md#companions-arc-world-037), [OL31–OL33 research](../../research/companion-orders-loyalty-evidence.md#7-followers-across-maps-q7-companion-o7), [record resolver](../../world/record-resolver.md)
