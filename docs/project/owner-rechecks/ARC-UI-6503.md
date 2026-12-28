## ARC-UI-6503 — no theft of a thing you have no room for (2026-12-28)

A right-click in the pickpocket window used to start the theft even when there was no room for the thing, so you could be caught for nothing. Now nothing happens.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Fill your bag, pick someone's pocket and right-click a large thing of theirs. | No attempt, no pick-up or put-down sound, nobody notices; the thing stays. Steamwoven rules: the message window says there is no room, with its own sound. Original rules: no message, as in the original. | open |
| 2 | Right-click a thing of your own that the other person has no room or strength for. | No attempt, no pick-up or put-down sound; the message window says why, with its own sound, under both rules. | open |
| 3 | Drag the thing from step 1 onto your bag. | The attempt is made as before and may be noticed. | open |
