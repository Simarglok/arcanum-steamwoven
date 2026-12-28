# [FR-COMBAT-007](FR-COMBAT-007.md), ARC-COMBAT-6487

The hero's combat press on an occupied bed attacks the sleeper as a pressed critter, with no -30 of the bed (0x4F2C60; `AreaProjectileFlights.PressedSleeper`). A blow that does not fly takes the sleeper out of a bed at one of its standpoints before the check; a flying shot, and a blow at a sleeper in any other bed, is checked with the sleeper's -50 (`AreaAiHost.WokenBeforeHeroCheck`).

## Documents

[Ledger](../../research/ledger/ARC-COMBAT-6487.md)
