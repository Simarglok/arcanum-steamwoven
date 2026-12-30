# [FR-COMBAT-007](FR-COMBAT-007.md), ARC-COMBAT-6245

The hero's throw at an item on the ground is launched at the item where it lies, whoever laid it there: the map's data, the hero (an item of the kit, of this map or of another one) or a script (0x54ED30, 0x4B3170; `AreaProjectileFlights.HeroThrowThing`, `PressedRow`). An item in a junk pile, held or in flight is no target. No click attacks an item: it is picked up, as in the original.

## Documents

[Ledger](../../research/ledger/ARC-COMBAT-6245.md), [object damage](../../world/object-damage-runtime.md)
