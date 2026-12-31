# The name on an NPC's character sheet (ARC-UI-6867)

2026-12-31, F1: the three functions read in the decompiled C; nothing run. Source: [#6867](https://github.com/Simarglok/arcanum-steamwoven/issues/6867).
It details [CHW2 and CHW24](character.md#character-sheet-original-look-arc-ui-075). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6867-1 | 0x55A240, name function 0x441B60, 0x45F970 | The sheet asks the name of the shown critter with the same critter as the viewer. For an NPC the name function takes the description number from 0x45F970, which reads the known description (field 0x17) at once when the object and the viewer are equal and asks for a meeting (0x4C0C40) only of another viewer. So the sheet of a follower, a speaker or a critter under a spell prints the NPC's own name, met or not, while the pointer still shows the unknown description (field 0xF0) of one not met. | Original, built in both rule modes (`AreaNpcSheet.NameOf`) |
