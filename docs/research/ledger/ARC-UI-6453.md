# Coins in the barter window (ARC-UI-6453)

Source: [#6453](https://github.com/Simarglok/arcanum-steamwoven/issues/6453). It continues [BT5, BT6](items.md), [QW1 to QW6](ui-audio.md) and [R5773-1, R5773-4](ARC-UI-5773.md). Prose and addresses only. Read on
2026-12-28 in the decompiled exports of the 1.0.7.4 executable by one reader (F1); no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6453-1 | price 0x461F80, drops 0x575360 (the hero's) and 0x575200 (the other's) | The price of coins is always 0. With a merchant they go back in both directions, one coin or many, without a question; the quote's line stays. In a companion's window (flag 0x6810FC: its direct leader is the PC) the test of 0 is skipped and the move 0x5788C0 runs: one coin at once, more ask how many (QW1). The most is the whole pile (0x551461); Accept moves the count, 0 and Cancel nothing, and the window stays open. | Original; `AreaBarter.Offered`, `Sell`, `Buy` |
| R6453-2 | redraw 0x576520, hit test 0x575CB0 | The other party's own coins are drawn and lifted like any item. A merchant with a substitute container shows the container, whose coins moved onto the merchant at the open (BT11), so none are seen. The cell of the release plays no part. On a doll slot coins fail the wear test and go back. | Original |
| R6453-3 | transfer 0x578EA0, 0x464830 | No payment, no reaction change, no line; the sound 8158. The receiver's pile grows without a test; without one a new pile meets the insert check 0x466510, and a refused one lies on the receiver's tile while the move counts (NT1). | Original; `GiveGoldToNpc`, `TakeGoldFromNpc` |
| R6453-4 | right release 0x574262 to 0x574430 | The receiver's insert check runs first; a refusal moves nothing and is shown only for the hero's own coins. Coins weigh nothing, so it refuses only a receiver that is overloaded already, or that has no pile and no free cell. | Original, the right release since ARC-SCRIPT-6496 ([R6261-4](ARC-SCRIPT-6261.md)); a drag still moves the coins in those two cases (a new pile lies on the tile) |

Where a player meets it: the Inventory row of a companion's menu. Right click the coins, or drag them onto the other grid.
