# A right release in the steal window (ARC-UI-6503)

2026-12-28, F1: the decompiled C read, nothing run. Source: [#6503](https://github.com/Simarglok/arcanum-steamwoven/issues/6503). It continues [R6260-2](ARC-UI-6260.md) and is the steal window's case of
[R5773-4](ARC-UI-5773.md) and [R6490-2](ARC-UI-6490.md): the three windows with two sides share the branch. Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6503-1 | right release 0x573850 (window modes 1 to 3), check 0x57431D (0x466510), message 0x574334 (0x4673F0), attempts 0x575180, 0x575100 | The receiver is the hero for a thing of the victim and the victim for a thing of the hero. Its insert check comes first, with the whole stack: weight 1, Technophobia 15, room 2. After a refusal the handler returns: nothing is lifted, no steal or plant starts, no item sound plays (the hero's own line has the message sound 3004, [R6252-4](ARC-UI-6252.md)). The refusal is told to the item's owner, so the hero reads why its own item cannot be planted and nothing for the victim's. Only an item that passes goes on to the attempt. The no-drop flag is not asked here. A drag starts its attempt without this check. | Original, built (`AreaPickPocket.RefusedBeforeLift`). The silence about the victim's item is doubtful behaviour: Steamwoven gives the line (`ItemRuleProfile.RefusedRightReleaseStealIsSilent`), as the loot and barter windows do |
