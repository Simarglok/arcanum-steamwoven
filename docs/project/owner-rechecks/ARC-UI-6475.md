## ARC-UI-6475 — a menu button's letter sounds (2026-12-28)

A menu button chosen by its letter now plays the same press sound as a mouse click on it. Before, the letter was silent.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | In the main menu press S, then N. | Each letter plays the sound of a pressed button once and opens the next window. | open |
| 2 | In play press Esc, then O, then S, then D. | Each of the three letters plays the sound once; the Escape does not. | open |
| 3 | In the main menu press a letter that no button has (Z). In play press Esc, then Q, then N in the question. | The Z and the N are silent; the Q sounds. | open |
