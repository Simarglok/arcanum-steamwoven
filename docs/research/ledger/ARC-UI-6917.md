# The right button on the game bar with no target cursor open (ARC-UI-6917)

2027-01-01, F1: one reader, the functions read in the decompiled C of the retail 1.0.7.4 executable; nothing run. Source: [#6917](https://github.com/Simarglok/arcanum-steamwoven/issues/6917), found by [R6913-1](ARC-UI-6913.md).
Prose and addresses only. The release itself is [RR1 to RR5](combat.md#right-release-arc-combat-022).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6917-1 | main loop 0x401560, button module 0x538220, window filters 0x51E790, bar handler 0x54C8E0, 0x57E8D0; game view 0x54DE50, mode 0 | Nothing on the bar consumes the release ([R6913-1](ARC-UI-6913.md)), so the game view runs the same branch as over the world. In order: nothing on another participant's turn (RR1) or for a hero who cannot act or lies (RR2); in combat mode the toggle, else the end of concealment (RR3, RR4); then the interrupt at level 3, which ends the walk; then a fidget begins again (0x4B4320); an item on the cursor goes back last. | Original, built in both rule modes: the bar hands the release to the function the world uses (`GameViewRightRelease`) |
| R6917-2 | the turn: 0x4B8730, 0x5517A0, 0x51E690, global 0x64C52C (set by 0x54A330 and 0x549F60) | **Over the bar the hero does not turn.** A tile under the pointer is worked out by arithmetic there too (0x4B8730 asks for no window), but the turn also needs the topmost shown window under the pointer to be the game view's. The bar's strips, the portraits and the small windows of the hidden bar are windows of their own. So no tile is turned to. It corrects the issue, which expected a turn toward the pointer. | Original, built: no tile under any window above the view |
| R6917-3 | right press 0x54C8E0 at 0x54CAF9, mode change 0x551A80 | A right press on the bar closes the world map, logbook, character sheet, schematic or reading window at once, and sets nothing that the release asks for. The release then finds mode 0 and acts in full: over the bar without the turn, over the world with it. | Original, built. Before, the release after such a press did nothing |
| R6917-4 | follower strip 0x56A9D0 | A release on a portrait with no menu open reaches the game view and opens the menu ([RB4](ui-audio.md)); one on the show/hide button or an arrow is not consumed either. No turn (R6917-2). An open menu takes the release. | Original, built: answers the open viewer fact of RB5 |
| R6917-5 | end of a hotkey drag 0x57E8D0 | A drag's end on a slot, and the end of a spell's or a skill's drag anywhere, is consumed. An item let go off the slots is not, so over the bar the game view acts too, and a target cursor closes. The same holds for an item held on the cursor. | Original, built; the PROJECT difference of [R6913-2](ARC-UI-6913.md) is gone |

What a right click on the bar does with no target cursor open:

| When | What happens |
| --- | --- |
| Turn-based, the hero's turn | combat mode ends, or is refused with line 24 when an enemy fights the hero; the hero stops; no turn; no action points |
| Turn-based, another's turn | nothing |
| Real time, combat mode, the hero idle | combat mode ends; no turn |
| Real time, combat mode, the hero walks | the walk ends, combat mode stays (RR3); a second click ends it |
| Out of combat, the hero concealed and idle | the concealment of the hero and the followers ends |
| Out of combat, the hero walks | the walk ends, a concealed hero stays concealed (RR4) |
| A window is open that the press closes (R6917-3) | the window closes, then the row above that fits |
| Another window is open (inventory, barter, dialog) | nothing: only modes 0, 1, 2, 16 and 18 act on the release |

Not read: 0x5317C0, the gate that hands a record out before the windows ([RB1](ui-audio.md)). The clicks were not seen in a running original.
