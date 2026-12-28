# [FR-COMBAT-007](FR-COMBAT-007.md), ARC-COMBAT-6465

A throw at a door, window, container, scenery, trap, wall or item on the ground hits without a skill roll, whether it was pressed or stops the line of fire, for the hero and for an NPC; it takes the thrown item's damage and the item lies on its tile (0x4B3170; `AreaProjectileFlights.HeroThrowThing`, `AreaAiHost.StruckThingAt`, `SessionThrowObject`). So such a throw reads no light ([FR-LIGHT-011](FR-LIGHT-011.md)).

## Documents

[Ledger](../../research/ledger/ARC-COMBAT-6465.md), [inventory throw](../../world/hero-attack-runtime.md#inventory-throw-arc-combat-023)
