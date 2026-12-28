## ARC-UI-6445 — the clock tells the time under the pointer (2026-12-28)

The clock on the top bar writes the time and the date when the pointer comes onto it, as in the original, and no longer on a click. Both rule modes do the same.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Wait a few seconds after the last message, with no spells or skills open, and move the pointer onto the clock. | The message window shows "Current Time: …   Current Date: …" at once, without a click. | open |
| 2 | Keep the pointer there, then click the clock. | The line stays as it was, with the same second; no sound, nothing opens. | open |
| 3 | Move the pointer off the clock. | The line goes. | open |
| 4 | In a turn-based fight move the pointer onto the clock during an enemy's turn. | No line. On your own turn it comes when the pointer enters again. | open |
