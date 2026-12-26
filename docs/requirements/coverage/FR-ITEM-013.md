# [FR-ITEM-013](../items-economy.md#fr-item-013) — Trade, price valuation and payment

Status: Partial — in the viewer

## Implemented

The barter window (ARC-UI-050, checked against the exe BT1–BT10, the price at F3 through the oracle): sale and purchase price with the trader's multiplier, the haggle share, damage and the reaction scale; sale and purchase checks (the purchase scenario, the purchase list `InvenSourceBuy.mes`, stolen goods and the fence, "not for sale", worn items; Expert and Master thresholds);

the deal in the session: the item, then the money, shortage of money, payment no larger than the trader's gold, a stack whole; the reaction of a trader in love to a generous deal; free exchange with a follower; entry from a dialog by `b:`; the trader's stand-in chest and the identification flag (FR-ITEM-014);

a window in the original's look with the gambling frame in its disabled form (ARC-UI-064).

A no-drop item is not bought or sold: the remove check refuses the move before any coins change hands (ARC-WORLD-1283, NT2).

Stacks ask the quantity (ARC-UI-3343), the merchant's worn items are on its doll and it wears what it buys (ARC-UI-1926, -2159, -2570), a sale takes the weight and room test (ARC-UI-2571), the arrows switch the followers (ARC-UI-1120), and a healer's services are paid in the dialog (ARC-SCRIPT-1732).

## Left

**The merchant does not speak its own lines** for a quote or a refusal: the window prints its own text (no issue, `gd_npc_*` 800–1499 and 4600).

A merchant with a purchase script (point 17) refuses every sale below Expert Haggle instead of running it (no issue).

## Documents

[Barter](../../world/barter-runtime.md), [barter window](../../rendering/terrain-viewer.md#barter-window-arc-ui-050)
