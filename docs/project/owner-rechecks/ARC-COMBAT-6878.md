## ARC-COMBAT-6878 — the hero knocked down on another's turn (2026-12-31)

In a turn-based fight a foe's critical hit can throw a conscious hero to the ground. How he gets up then differs by the rule mode.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Rule mode Steamwoven, a turn-based fight. Let a foe knock the hero down (not unconscious) while several foes still have to act. | He lies until his own turn, gets up there with the animation, and 5 action points are gone. | open |
| 2 | Rule mode Original, the same. | A moment after the fall he stands at once, with no animation, and has all his action points on his turn, as in the original. When his own turn has begun before that moment, he gets up with the animation and pays 5. | open |
