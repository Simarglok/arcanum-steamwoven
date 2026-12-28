# A stack in a bet (ARC-SCRIPT-6496)

Source: [#6496](https://github.com/Simarglok/arcanum-steamwoven/issues/6496). It continues [GB1 to GB6](items.md#gambling-bets-arc-ui-1740); the right release of the same task is [R6261-4](ARC-SCRIPT-6261.md). Prose and addresses only.
Read on 2026-12-28 in the exports of the 1.0.7.4 executable by one reader (F1; the count branch and the executor in the listing); no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6496-1 | stack in a bet 0x579B60, 0x578AEA to 0x578B69, 0x578FAE to 0x579003, 0x57973E | The gate knows the price of one unit alone. The roll comes next, then the quantity question of a stack above one unit; Cancel and 0 move and pay nothing. The mask 0x18 means a bet, won or lost: for both the unit price is computed again, multiplied by the count and compared with the hero's coins; equal passes. Too few: line category 4 with the total, no item, coins, reaction or sound. The roll is used up in every case. | Original: the coins test for both outcomes: `GameSessionOwner.Gamble`, `AreaBarter.Gamble`. PROJECT: the whole stack is staked without the question, and the test comes before the roll, so a refused bet keeps the roll and an armed fate point ([#6516](https://github.com/Simarglok/arcanum-steamwoven/issues/6516)) |
