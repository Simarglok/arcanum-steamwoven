# A new character starts whole (ARC-WORLD-6849)

Sources: 0x5597C0, 0x55A150, 0x43D530, 0x45D5A0, 0x4E9F70, 0x545DF0 and 0x545C60 read again in the exports of the retail 1.0.7.4 executable on 2026-12-31, on top of [CM1 to CM4](character.md#character-editor-in-creation-mode-arc-ui-034) and of the finding
R6848-17 of the characters audit ([#6849](https://github.com/Simarglok/arcanum-steamwoven/issues/6849)).

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6849-1 | damage of a new character (0x4E9F70; 0x5597C0, 0x55A150) | The effect add reads both maxima before and after the effect enters the list and adds the difference to the damage, so a background that raises a maximum leaves the character in window 12 wounded or tired. The editor writes 0 into both damage fields when it opens in mode 0 and again when it closes in mode 0. | in the original; both modes |
| R6849-2 | the second pass (0x545DF0, CM1) | The refresh of window 14 sets the held mode to 3 after every opening, and only window 11 sets it back to 0. After Cancel to window 12, which makes a new character, a background and another Accept, the editor is in mode 3 and clears nothing, so the character starts wounded or tired. Nothing tells the player, and the same choices made at the first pass start whole. | technical bug of the original: fixed in both modes, no switch (coordinator's decision, 2026-12-31) |

How ours does it: `AreaNewCharacter.ApplyChoices` sets both to 0 right after the background, for the editor's draft, the direct start and the opening shop's session alike. The presses of the editor add no damage, so the original's second clear has nothing left to do.
A pre-made hero (0x545B60) does not pass here, and neither does a loaded save or the sheet of a running game.

On the installed data the window offers 504 different starts (race, gender, background); the background's effect alone would leave 139 of them with damage. The audit's 663 is this number plus 159, the starts of a dwarf, gnome, halfling and half-ogre man once more.
The 20 backgrounds (hit points/fatigue, for the first race that meets them): 2 Apprenticed to a Blacksmith 2/0, 9 Disenfranchised Gnome 2/0, 17 Factory Escapee 2/0, 20 Bully 2/0, 21 Wild Half-Ogre 1/1, 26 Army Training 2/0, 28 Sheltered Childhood 0/2,
29 Troll Offspring 4/4, 30 Ran Away with the Circus 9/0, 31 Raised in the Pits 4/0, 34 Beat with an Ugly Stick 4/0, 37 Raised by Orcs 4/0, 56 Tomboy 2/0, 57 and 58 Barbarian 4/2, 60 Dark Elf Follower 2/2, 72 Technophobia 2/2, 73 Only Child 6/6,
74 Frankenstein Monster 8/8, 75 Bride of Frankenstein 0/8.

Tests: `AreaNewCharacterWholeTests`; its opt-in part (`DAT_ROOT`) makes every one of the 504 starts, and one of each of the 20 backgrounds through the editor, the shop and the start from it.
