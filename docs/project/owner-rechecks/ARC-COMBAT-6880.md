## ARC-COMBAT-6880 — the hero knocked down in real time (2026-12-31)

Outside a turn-based fight a foe's critical hit can throw a conscious hero to the ground too.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Rule mode Original, a real-time fight. Let a foe knock the hero down (not unconscious). | He lies a short moment (a fifth of a second) and then gets up with the animation. | open |
| 2 | Rule mode Original. A foe paralyses the hero while he falls. | A moment after the fall he stands at once, with no animation, still paralysed, as in the original. | open |
| 3 | Rule mode Steamwoven, steps 1 and 2. | In step 1 he gets up as soon as the fall ends; in step 2 he lies until the paralysis ends, and then gets up. | open |
