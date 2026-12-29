# A merchant's coins on the bet box (ARC-UI-6545)

2026-12-29, F1: the decompiled C of the gate, the price, the bet and the transfer read for [#6545](https://github.com/Simarglok/arcanum-steamwoven/issues/6545), nothing run. It continues
[GB1 to GB6](items.md#gambling-bets-arc-ui-1740), [R6453-1, R6453-2](ARC-UI-6453.md) and [R6496-1](ARC-SCRIPT-6496.md). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6545-1 | gate 0x579840, price 0x461F80, bet 0x579B60, transfer 0x5788C0 and 0x578EA0, coins 0x464830 | The gate asks whose side the item was lifted from, not what it is, so the other party's coins are its item. Their price is 0 before any other test, which passes the limit and the coins test of any hero; a partner without Gambling points still refuses. The confirm line names 0. A pile of more than one coin asks how many. A win moves the count from that pile to the hero without a payment, says the won line and costs the partner reaction for the worth of a coin (at least 2, 0x461F20) times the count; a loss pays 0, says the lost line with 0 and moves nothing. | In the original. Doubtful: Original keeps it (`ItemRuleProfile.MerchantCoinsAreAFreeBet`, `AreaBarter.BetGate`, `GameSessionOwner.Gamble`); in Steamwoven the partner refuses with its line for a thing it does not sell (900 to 999), after the test of its Gambling points |

Where a player meets it (`MerchantCoinsBetCensusRealDataTests`): of 86 placed speakers whose dialog opens the window 49 have Gambling points, and two of them, on the main map (prototypes 17088 and 17190), have no
substitute container. They hold no coins as placed, so theirs are the ones the hero paid them. Three of the installed companions have Gambling points; their window shows the coins they carry.
