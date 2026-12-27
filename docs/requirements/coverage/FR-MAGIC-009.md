# [FR-MAGIC-009](../combat-magic-tech.md#fr-magic-009) — Teleportation and environment effects respect world restrictions

Status: Partial — in the viewer

## Implemented

A teleport refusal in the invocation check (ARC-MAGIC-006, checked against the exe, IV9): Teleportation where the parent cannot be teleported is rejected, a message is shown to the player; the teleport components are researched.

The session part for the "area" path is ready (ARC-DEV-114, MIG11 S3): a place-change request with flags 0x120, clearing the sector cache before it and a 3 × 3 preload after; the request also works for a target that is not the hero.

ARC-MAGIC-038 (MA-5, second half; exe read F1, [TP1–TP5](../../research/ledger/spell-runs.md#teleport-types-and-the-anti-teleport-test-arc-magic-038)): the ban table `Rules\AntiTeleport.mes` (2 areas and 5 maps in the installation) and the check 0x4BDD30 are ready (`AntiTeleportTable`, `AntiTeleportRules`), the invocation check and the component ask it for the caster;

Teleportation (spell 4) opens the world map in teleport mode, the choice of a known area (up to 320) is checked by the same check, paid for and lands the hero; an area portal (record 218) sends the hero to the start map at the area's place; type 1 (a random tile) rolls a direction and places by the roll placement;

tile scripts run before the placement (ARC-MAGIC-036: the target tile, spell 3, the roll's search path, not more than 8 tiles).

ARC-MAGIC-1147 (MT16; [TP6–TP9](../../research/ledger/spell-runs.md#teleport-types-and-the-anti-teleport-test-arc-magic-038)): the original's teleport mode has no town map and no route points (the town map is unreachable, a click only picks, the Travel button is hidden), and the viewer matches it; the party goes with the hero through the world map's change of place (smoke stage `teleport-follow`).

A pick of an area in a banned region is refused with the game's own message 640 of `mes\WorldMap.mes` in the message window (ARC-MAGIC-5761).

Evidence: smoke stages `teleport-follow` and `talk-teleport`.

## Left

An object that is no creature is no portal target (no issue).

The multiplayer branch: deferred ([#3868](https://github.com/Simarglok/arcanum-steamwoven/issues/3868)).

## Documents

[invocation check](../../world/spell-invocation-runtime.md), [Magick research](../../research/magic-core-evidence.md), [Magick implementation plan](../../research/magic-implementation-plan.md)
