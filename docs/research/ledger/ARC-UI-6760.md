# The hero's doll in the opening shop (ARC-UI-6760)

2026-12-30, F1: the decompiled C of the inventory window's handler read for [#6760](https://github.com/Simarglok/arcanum-steamwoven/issues/6760), nothing run. It continues
[R6514-1](ARC-UI-6514.md), [IW35](ui-audio.md) and [OS2](character.md). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6760-1 | shop refresh 0x545E80, handler 0x573850, slot release 0x574BF7, wear test 0x464D20, main menu test 0x541680 | The opening shop is the barter window (mode 1) with the same handler. The handler asks whether the main menu is open in one place only, for a release that hits nothing of the window; the release on a slot does not ask. So in the shop the wear test answers, the hero's own thing is worn or changes places with the occupant, a ware is bought into an empty slot, and a ware over a taken slot goes back silently, as in play. | Original, built (`AreaHeroDoll`, `AreaShopSession.HeroDoll`), the same in both rule modes. Installed data (`DAT_ROOT`): no ware of the shop and no kit item a hero can wear has an item spell, so the shop runs none; three wares (8071, 8072, 8156) carry item scripts, which run |
