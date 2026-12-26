# [FR-CONTENT-004](../content-product.md#fr-content-004) — Objects keep identity, type and inherited properties

Status: Implemented

## Implemented

Object identity, type and fields by prototype for all maps (263,902 objects, 12,723 mobile); session seeds refuse an id that repeats on two maps.

For an installation without `data/proto` the prototype files are built from the player's `Arcanum.exe` (ARC-DEV-069), and without map aggregates the mobile-object aggregates are built too (ARC-DEV-082; 81 files equal to the original's files by record fields).

The session's object directory gives every run-time object one identity: items, piles, blood, projectiles, scenery, eye candy and critters by prototype (ARC-DEV-084 to -091, -347, -359, -371), and a script's changed art, name and flags are its object fields (ARC-SCRIPT-1735, -2408, -2386).

Evidence: `SnapshotRestoreTests` and the smoke stages `created-scenery` and `created-critter`.

## Left

None.

## Documents

[Map catalog](../../world/map-catalog.md#prototypes), [data census](../../research/data-census.md), [object directory](../../architecture/object-directory.md)
