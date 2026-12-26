# [FR-DIALOG-003](../story-social-ai.md#fr-dialog-003) — Text variants, contextual answers and NPC lines

Status: Implemented

## Implemented

Windows-1252 text, male and female lines, `@pcname@`/`@npcname@` (the hero's player name and the speaker's shown name, ARC-SCRIPT-2787, [NM1–NM5](../../research/ledger/social.md#names-in-dialog-lines-arc-script-2787); a printed line names the run's triggerer and attachee: an NPC triggerer by its not-yet-met description, an item attachee by its shown name, the shop merchant's bet lines by its recognized description, ARC-SCRIPT-2811, NM4, NM6, NM7);

voice of recorded lines (ARC-UI-043), of a script float line, action 23, by its DLG line (ARC-SCRIPT-3124), and of a follower comment or order line from the speaker's override dialog (ARC-AI-1640); 32 files of generic phrases `gd_*` are loaded through the content stack, the count and the line pick as in the exe (ARC-DATA-042, GD1–GD5);

NPC greeting `g:` per the exe: slots, order of kinds, generators of the class, the race and NPCs with override lines of the NPC dialog, a line by reaction category and acquaintance, a greeting by reputation (ARC-WORLD-058, RG1–RG12; in the viewer 35 map conversations now greet); phrases of generated PC lines per the exe: the exact markers `a b e f h i k l n p s w y` and a farewell without a suitable line take a line from `gd_pc*`/`gd_cls_pc*` by the NPC's gender, the PC's stupidity, the NPC's class and the PC's leadership (ARC-SCRIPT-043, GP1–GP7; the menu of the companion Virgil shows the text);

the PC's followers' comment lines (the combat taunt, the upset and near-death lines, 0x413F50, 0x414370, 0x414490) read an NPC line of their range through the same generators and float over the follower (ARC-AI-1527, ARC-AI-1638, VB4-1, VB4-2, VB4-4; the stray-hit taunt of the hero's critical-miss self-hit, ARC-AI-1639, VB4-5);

a follower that left (the hero's hit or the loyalty step) says the refusal line of its reason and one that stays after a hit the accidental line, drawn in the exe's order (the one-in-three roll, then the pick), when it is active and can speak (ARC-AI-1585, ARC-AI-1677, 0x413A90, 0x413DF0, 0x4AD800);

a follower that stays through the loyalty step with a leader warning says the warning line of 5200-5499 (too good, too evil, low reaction) the same way (ARC-AI-1685, 0x414290).

The NPC markers `m:` and `r:` (ARC-SCRIPT-1535), the comment lines' voices (ARC-AI-1640) and the taunt of a self-hit (ARC-AI-1683) are built, the NPC's line floats over it as a bubble (ARC-UI-2027), and the dialog reads surrender, mind control and the shapes (ARC-SCRIPT-2464, -1734).

## Left

None.

The block break (GD-A1) is a rule mode switch.

Evidence: `TextBubblesTests`, smoke stage `floaters`.

## Documents

[Conversation](../../scripting/dialog-conversation-runtime.md), [greeting](../../scripting/dialog-greeting.md), [voice](../../audio/dialogue-voice.md), [`gd_*` files](../../formats/generated-dialog-files.md)
