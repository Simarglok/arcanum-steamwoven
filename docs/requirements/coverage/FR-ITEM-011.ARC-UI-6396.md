# [FR-ITEM-011](FR-ITEM-011.md), ARC-UI-6396

The hero's grid item under a resting pointer has the dark red fill in the own, loot, steal, contents and barter windows too, not only in the identify and repair windows, as in the original: it stays while the pointer only moves and ends with a rest on no item or a placement (R6396-1 to R6396-5; `RequireRestedFillAsync` in the smoke stages `inv-ui`, `barter`, `pickpocket` and the loot window's check; `inv-ui` reads the pixels back). The status does not change.

## Documents

[Ledger](../../research/ledger/ARC-UI-6396.md)
