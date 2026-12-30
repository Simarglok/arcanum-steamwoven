# The result line of an attempt at a pocket (ARC-UI-6758)

2026-12-30, F1: the callbacks, their caller and the two item sounds read in the decompiled C and the listing by one reader, nothing run. Source: [#6758](https://github.com/Simarglok/arcanum-steamwoven/issues/6758).
It details [R6645-4](ARC-UI-6645.md). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6758-1 | 0x57A7F0 (steal), 0x57A8C0 (plant), registered by 0x579E80, called at the end of the pick pocket case of 0x4C7160 | The two are the same code. The last argument is the outcome after the move: a won check whose thing did not move is a failure. Success takes line 500, failure 501. For the local PC the text goes to the message window (0x550750) as an entry of type 6, a hover text: never stored, without a sound, and not drawn within 3 s of the last stored entry (ML2). Then it floats over the thief (0x4D5450), white after a success and red after a failure. No test of a window and none of the "text floaters" level; at level 0 the draw hides this line as every floater (CH10). The call stands after the move and after the scripts and the attack of a noticed failure, and is made for a PC thief alone. | Original, built in both rule modes (`AreaPickPocket.ResultLine`). PROJECT: an attempt ordered with the gamepad is told by the pad's own notice, which says more, and by nothing else on the screen |
| R6758-2 | right release 0x573850, lift 0x5754C0 with 0x5755A0, put back 0x575770 | After the receiver's insert check the right release lifts the item with its pickup sound, and the starter puts it back with its drop sound, as after a drag: one lift and one drop sound for either way. | Original, built (`ViewerSound.Release`) |
