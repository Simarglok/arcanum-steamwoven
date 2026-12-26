## ARC-UI-6091 — the menu strip's message frame has the play strip's iron (2026-12-26)

The frame round the message window of the menu screens' bottom strip (`hardware.menu_window`) is made of the same forged iron as the play screen's frame. Before [#5888](https://github.com/Simarglok/arcanum-steamwoven/issues/5888) the game covers it with the message picture (art 354) or, on New Character and Pick Character, does not draw it, so check it only after that.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | After #5888, with HD on: open New Character or Pick Character and look at the narrow iron round the brass of the message window; then load a game and look at the message window of the play screen. | The same worn grey iron on both, bright spots at the upper left and lower right. | open |
