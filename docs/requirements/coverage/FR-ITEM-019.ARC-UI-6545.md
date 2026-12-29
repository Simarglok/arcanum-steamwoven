# [FR-ITEM-019](FR-ITEM-019.md), ARC-UI-6545

A merchant's own coins on the bet box: under the Original rules they pass the gate at the price 0 and are staked by count, a win takes them for nothing and a loss costs nothing ([R6545-1](../../research/ledger/ARC-UI-6545.md)); in Steamwoven the merchant refuses them with its line for a thing it does not sell (`ItemRuleProfile.MerchantCoinsAreAFreeBet`).

Evidence: `AreaBarterGambleTests`, `MerchantCoinsBetCensusRealDataTests` (opt-in), smoke stage `menu`.
