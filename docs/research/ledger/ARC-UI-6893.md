# The inventory of a follower that fights, flees or is busy (ARC-UI-6893)

2026-12-31, the functions read in the decompiled C; nothing run. A second reading of 0x575080 after [ARC-RES-6888](ARC-RES-6888.md) (R6888-3, G3), which agrees with it and with
[FP8, FP11](ui-audio.md#follower-panel-and-menu-arc-res-1107) and BW6. Source: [#6893](https://github.com/Simarglok/arcanum-steamwoven/issues/6893). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6893-1 | can-open test 0x575080, order menu 0x56A9D0, arrows 0x574FD0 | The follower whose window is open passes at once. Any other must pass the whole can-speak test 0x4AD800 with mode 0: a combat focus or flight refuses, then a run that refuses an interrupt of level 2 (an attack, a throw, a cast); a surrender does not refuse. Then the critter flags 0x20000008 and a summoned follower refuse. The menu asks at the release on the row, the arrows ask each follower they pass. The interrupt is made on the way, so a walk or a follow of the asked follower ends, also when a flag refuses after it. | Original, both modes: `AreaFollowerOpening.Open` |
| R6893-2 | menu draw 0x56B970, menu open 0x56AFD0 | The draw asks the same test for the row Inventory: once as the menu opens and again each time the pointer enters or leaves a row. So a row turns grey under the pointer when a fight begins, and the follower stops walking because the player looks at its menu. | The grey row as there. The stop is doubtful behaviour (owner rule 2026-12-27): `CompanionOrderRuleProfile.OrderMenuDrawStopsFollower`, on in Original; in Steamwoven looking at a menu is no act, only opening the inventory stops the follower |
| R6893-3 | window close 0x573440 and its callers | A window that is open when the fight begins stays open: the test is asked by the menu and the arrows alone, and no caller of the close belongs to the combat, danger or AI code. | The same here: nothing closes it, and its own follower always passes |

Project: the follower must also be a speaker that stands in the world, as before. The pad's pages of companions and belongings have no counterpart in the original; they show the same answer and stop nobody in either mode.
The conversation partner (answer 4 of 0x4AD800) is not asked here either: [#6900](https://github.com/Simarglok/arcanum-steamwoven/issues/6900).
