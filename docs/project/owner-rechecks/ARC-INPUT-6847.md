## ARC-INPUT-6847 — a click while the stick is held (2026-12-31)

A click made while the stick was held got lost: the hero went on by the stick and stood still when it was let go. Now the last thing you asked wins. The original has no gamepad, so there is nothing to compare.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Ally X, Crash Site. Hold the stick, tap the ground to the side of the hero, go on holding. | He turns off to the place you tapped and stands there; the stick does nothing meanwhile. | open |
| 2 | The same, but let the stick go right after the tap. | He walks on to the place you tapped. | open |
| 3 | Hold the stick, tap the ground, then turn the held stick to another direction. | He goes with the stick again at once. | open |
| 4 | Hold the stick and press A for somebody or something that has the ring (talk, pick up, open). Let the stick go on the way. | He walks up and does it; letting go does not stop him. | open |
| 5 | In a fight, in real time and in turns, hold the stick and tap an enemy. | He attacks. | open |
| 6 | A pad and a mouse: hold the stick and click the ground, then hold the mouse button down and push the stick. | First he goes to the click, then with the stick; he does not go back and forth between the two. | open |
