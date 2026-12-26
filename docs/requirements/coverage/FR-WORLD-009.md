# [FR-WORLD-009](../world.md#fr-world-009) — Transition between maps as a single lifecycle

Status: Implemented

## Implemented

A transition loads the destination map by the ordinary load path and moves the session in one step; if loading fails before publication, the source map is returned; main-map transitions go the same way since ARC-RENDER-024 (smoke round-trip).

One change-of-place request of the original (the slot, the order of steps for the player, a non-player, the same and a different map) is ready as pure rules (ARC-DEV-112, MIG11 S1); with ARC-DEV-113 (MIG11 S2) the session owns the slot and executes the plan for hero transitions (jump points, script teleports, the Crash Site cave): time advance, move list and transfer in the session, loading the scene of the other map waits before the travelers are written.

With ARC-DEV-114 (MIG11 S3) the session also executes the request of a non-hero object: the destination map is not opened, the hero stays, the object loses its goals and (on another map) combat mode and AI tick, and takes its own timers with it (in Original mode they are lost, `NonPlayerMoveDropsEvents`);

a teleport spell clears the sector cache before the request, and after a change of the hero's place on the open map 3 × 3 sectors are preloaded.

With ARC-DEV-116 (MIG11 S5) a caller for a non-hero exists: a former companion on a foreign map goes home by a change-of-place request (caller NpcWaypoint, flags 0) when the forced pass of a revived sector finds a free NPC on a map that does not match its teleport map (field `npc.teleport`, schema 69; written by the change-of-place preparation and the first step of the route);

two such NPCs in one pass both leave (in Original mode the last one overwrites the first, `NonPlayerRequestsOverwriteEachOther`); smoke `follower-home`.

With ARC-DEV-115 (MIG11 S4) the same request carries the landing from the world map (caller WorldMapLanding, screen-fade flag 0x20, by 0x561860) and the start of a new game (caller NewGame, flags 0x45, by 0x5412E0).

Evidence: `QuestScenarioMapChangeRealDataTests`, the smoke stages `transfer` and `follower-home`.

The movies of a transition play since ARC-RENDER-1170.

## Left

Reservation: the original's flush and unload of the old map are replaced by the session's state (project design); the order of the travellers' Teleported events is parked ([#2970](https://github.com/Simarglok/arcanum-steamwoven/issues/2970)).

## Documents

[Change-of-place request](../../architecture/change-of-place.md), [Transitions in map mode](../../rendering/area-map-mode.md#map-transitions-arc-world-031), [cave](../../rendering/terrain-viewer.md#crash-site-cave-and-return-arc-world-009)
