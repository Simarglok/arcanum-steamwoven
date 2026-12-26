# [FR-TRAVEL-005](../world-travel-runtime.md#fr-travel-005) — The teleport ban is checked by the source and destination area

Status: Partial — in the viewer

## Implemented

ARC-MAGIC-038 ([TP1–TP2](../../research/ledger/spell-runs.md#teleport-types-and-the-anti-teleport-test-arc-magic-038)): the table `Rules\AntiTeleport.mes` (areas with a radius and maps where teleport does not work) is read (`AntiTeleportTable`), the check 0x4BDD30 (`AntiTeleportRules`) is complete; it is asked by the Teleportation cast check (for the caster), the relocation component (for the run's parent), the area portal helper and the area choice on the world map in teleport mode (for the area's place).

Related: the teleportation spell cast rule refuses (`SpellInvocationRefusal.AntiTeleport`) if the cast carries `TeleportAllowed = false` (`SpellInvocationRules`).

The teleport mode has no town map, route points or Travel button, as in the original (ARC-MAGIC-1147), and the party lands with the hero (stage `teleport-follow`).

## Left

The refusal is shown with an English caption instead of the game's message 640 (no issue).

The network host branch is deferred.

## Documents

[Missing systems plan](../../project/missing-systems-plan.md)
