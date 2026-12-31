# The merchant's figure in the opening shop (ARC-UI-6767)

2026-12-31, F1: the decompiled C of the functions below searched for the main menu test for [#6767](https://github.com/Simarglok/arcanum-steamwoven/issues/6767), nothing run. It continues
[R6760-1](ARC-UI-6760.md), [IW35](ui-audio.md) and [OS8](character.md). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6767-1 | sale 0x575360, move 0x5788C0, executor 0x578EA0, 0x461CA0, wear 0x466640, insert check 0x466510, wear test 0x464D20, main menu test 0x541680 | None of these functions calls the main menu test, and the handler 0x573850 does not ask it for a release on a slot (R6760-1). So in the opening shop the hero's thing released on a slot of the merchant's figure takes the path of IW35: the wear test with the merchant as the wearer and the empty slot, else it goes back silently; then the sale rules, the merchant's carry weight without room, the payment, and the merchant wears it. | Original, built (`AreaShopWearer`, `AreaBarter.SellOnSlot`), the same in both rule modes. The merchant's facts come from the shop map's rows and the shop's session, as no map is shown and no AI host runs. Installed data (`DAT_ROOT`): the merchant wears wares sold back onto it; others it refuses by size or gender, and some it can wear it does not deal in, which it says; among these are the two wares with item scripts that fit it (8071, 8072), so no item script runs in such a sale |
