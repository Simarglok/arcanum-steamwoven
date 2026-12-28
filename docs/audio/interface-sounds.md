# Interface sounds and volume settings (ARC-UI-044)

Status: **Implemented bounded component**, task 10 of the
[audio plan](../research/audio-evidence.md#task-plan) (the last one). The AREA viewer's windows and
messages play the original's interface sounds, and the palette holds the original's three volume
settings, applied at once.

## Interface sounds

Checked in the 1.0.7.4 executable ([audio study](../research/audio-evidence.md) SN31, SN37). Every
interface sound is non-positional at the plain volume (127, centre) through the effects channel:

| Event in the viewer | Sound |
| --- | --- |
| Logbook opens (`L`) | 3011 (book switch), 3010 (page) and 3008 (book open), in that order: opening selects the tab |
| Logbook tab pressed (button or `Tab`) | 3010 (page) |
| The player closes the logbook | 3009 (book close); closing it on a map change or reload is silent |
| The hero gains a level | 3005 (level up), with each level's message-window entry since [ARC-UI-046](../rendering/terrain-viewer.md#level-up-messages-arc-ui-046): one per level written, as the original plays it when it draws each entry |
| The hero's encumbrance level changes; the same message posted again while it is the newest (ARC-UI-023) | 3004 (message), as the original's message log plays it when it draws a message entry ([ML5](../research/ledger/ui-audio.md#message-log-arc-ui-023)); scrolling the log and button names play nothing |
| A quest becomes completed for the PC (also by un-botching) | 3028 (quest completed) |
| An item is pressed in the inventory, loot, steal or barter window and goes onto the cursor (ARC-UI-6260) | its pickup sound ([sound cues](sound-cues.md)) |
| The held item is released, on a place of its holder, of the other side, on the drop or use icon, on the bet box, outside all, or on a hotkey slot; or the window closes over it | its drop sound, once, also when the move is refused; a place of its own holder that is taken or too small is silent; a swap on the doll adds the pickup sound of the item that comes onto the cursor ([R5762-1, R5762-2](../research/ledger/ARC-UI-5762.md), [R6260-1 to R6260-4](../research/ledger/ARC-UI-6260.md)) |
| Coins or ammunition land on the ground, or go onto the cursor through the round view, after their count | gold's drop sound; the ammunition's pickup sound |
| A bet wins an item | its drop sound a second time |
| A right click moves an item to the other side | its pickup sound, then its drop sound; nothing when the other side has no room |
| The list's Take button; Take all | one pickup sound; one drop sound (the first item's) |
| An item is used by a right click, an item to throw goes onto the cursor | nothing |
| A button of the [interface bars](../rendering/terrain-viewer.md#interface-bars-arc-ui-018) is pressed; released over it (ARC-UI-018) | 3000; 3001. A toggle (Spells, Skills) plays 3000 turning on and 3001 turning off. The pointer entering or leaving plays nothing ([GB6](../research/ledger/ui-audio.md#interface-bars-arc-ui-018)) |
| The pointer enters a button of the main menu, in-play menu or options window; a press on it (ARC-UI-018) or its letter typed (ARC-UI-6475) | 3026; 3027, for the letter before the button acts. The release plays nothing ([GB7](../research/ledger/ui-audio.md#interface-bars-arc-ui-018)); a letter of no button, of the name field or of the quit box is silent |

The viewer's logbook has no pages to turn, so the page sound plays only for the tab. The original's Take all
asks for one drop sound per item in the same frame; Steamwoven plays the first one alone. Quest completed is noticed once per session revision; the original plays
3028 on every set to completed, which the session does not report, so a quest already completed
that is set again stays silent here.

## Volume settings

The palette (Ctrl+Shift+F9 / Start) has **Effects volume**, **Voice volume** and **Music volume**,
0–10 each (the original's three bars, SN9), after the sound test. A change (SN7, SN8):

- is saved at once to the volume lines of `user://arcanum.cfg` (outside game saves; an automated run saves only
  to `AUDIO_VOLUMES_TEST_PATH`);
- sets every live sound of that channel to the bare channel volume (the original's flattening,
  which loses per-song volume until the next scheme load);
- for effects, also moves the listener to the PC and recalculates every positional sound (an
  original quirk kept in both settings); the listener goes back to the view centre's tile when that
  tile next changes.

## Checks

Native smoke `ARC-UI-044 native-smoke interface PASS` (exterior AREA and map mode, after the audio
smokes): with a logbook, the production hooks open it (three sounds), press a tab (one) and close it
(one); the level and quest sounds start; the palette's own Effects volume control flattens a plain
effect to the new channel volume, moves the listener to the PC and recalculates a positional effect
from there; the setting is restored. The level and quest detection and the loot hook are not driven
by the smoke. The palette self-test counts 26 navigable controls and 8 number fields.

## NOT READY

- The inventory window's own sounds (container open, close and locked by the container's formula,
  3007), the character sheet's and the conversation's buttons: the viewer's windows
  are diagnostic panels without the original's buttons, so they play nothing yet.
- Interface sounds of windows the viewer does not have or draws without the original's buttons (schematics, written
  items, barter with its sound 8158 (asked for after a trade, in no installed list), the options window's arrows), the bless, curse, poison and exclamation messages, the
  hot-key equip slot sound (switch candidate SN31).
- Nothing was compared by ear with the running original.
