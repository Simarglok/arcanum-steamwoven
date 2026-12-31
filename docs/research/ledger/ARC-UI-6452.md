# The pointer's rest over the interface bars (ARC-UI-6452)

Source: [#6452](https://github.com/Simarglok/arcanum-steamwoven/issues/6452). It closes the differences left by [R6445-5](ARC-UI-6445.md). Read on 2026-12-28 in the exports (decompiled C, no oracle). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6452-1 | polled mouse 0x4FF5A0 | A poll that finds the mouse moved keeps the time and sends event 6. A poll without a move sends event 7 when 36 ms or more have passed since that time, once; only another move makes the next one possible. The poll that finds a move never sends event 7, however long after the last poll it comes (read again for [#6511](https://github.com/Simarglok/arcanum-steamwoven/issues/6511)). A press, a release or a held button does not begin the wait again. | F0, original (implemented: `PointerRest`) |
| R6452-2 | in-game filter 0x54B5D0 and its twin 0x54C8E0, event 7 | In this order: the name of the button under the pointer is posted (0x550750), then the pointer's place gives the window to the log or to the pane ([ML8](ui-audio.md#interface-bars-arc-ui-018)). So the rest that takes the window from an open pane has lost the name to that pane (the post shows nothing in a pane mode); the next rest shows it. | F0, original in both rule modes (implemented: `GameBarPointerRested`) |
| R6452-3 | the tests before it | An open dialog's hook takes the event ([DB2](ui-audio.md)), and on another's turn or under the menu the filter leaves before it: no name, no change of the pane, and nothing is made up for later. | F0, original (implemented; the bars are not drawn under the menu) |
| R6452-4 | button library 0x538220 | A pointer dragged with a held button onto another one enters that one with the first move after the release ([R6445-1](ARC-UI-6445.md)). | F0, original (implemented: `AreaGameBar.Moved`) |
