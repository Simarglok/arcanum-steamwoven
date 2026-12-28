# The stealth walk and combat mode (ARC-RENDER-6340)

2026-12-27: read from the exports of the retail 1.0.7.4 executable for
[#6340](https://github.com/Simarglok/arcanum-steamwoven/issues/6340) by one reader; F1, nothing run. It continues [MA1, MA2](data.md) and [VBG19](npc-ai.md). The installed file names were listed from the archives.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6340-1 | step start 0x42E9B0, gait 0x42EDC0, animation setter 0x503E50 | A step replaces only the animation of the current art (field 1), its rotation and, for another animation, its frame. The weapon part and the shield bit stay, so the stealth walk shows them; only the file name turns weapon 1 into 0 (0x41D510, MA2). | Original |
| R6340-2 | wielded art 0x465020 | Its callers, which store its answer, are the item handlers of the weapon and shield slots (0x4677B0, 0x467CB0) and the combat-mode toggle 0x4B3F80: weapon 0 and no shield out of combat mode, the wielded weapon (1 without one) and an armour item's shield in it. The concealment writer 0x45EE30, 0x45EE90 and the end nodes 0x42AFB0, 0x42B090 write no weapon part. | Original |
| R6340-3 | combat-mode toggle 0x4B3F80, concealment 0x45EE30, 0x45EE90, gait 0x42EDC0 | **A concealed critter can be in combat mode and step the stealth walk with its weapon in hand.** The toggle refuses, both ways and silently, a living critter other than the local PC that *shows* the crouch (animation 5); it does not read the concealment flag. Setting the concealment neither tests nor ends combat mode (clearing it tests the mode, 0x4B3D50, only to start the combat fidget 0x435BD0), and the gait function reads the flag and the prowling training, not combat mode. | Original |
| R6340-4 | missing art 0x41CE60, 0x41DA40, 0x51AA90 | One file per body answers for its stealth walk: the bare one without a shield. Without it the stealth walk is the walk for every weapon. With it, a missing ART of the shown weapon is not repaired: the art cache loads `art\badart.art`. | Original |

How play reaches R6340-3: the player turns sneaking on while a follower fights, or attacks while sneaking. The follower's next goal stands it up (goal 54, VBG19) and keeps its flag under the concealed leader, so its
steps are stealth walks, in the first case with the weapon already in hand, in the second after its first attack (0x42B9C0 enters combat mode). An attack on the party (0x4A9650) or a dialog (0x567460) ends it.
How soon the goals resume after the concealment's interrupt was not traced.
