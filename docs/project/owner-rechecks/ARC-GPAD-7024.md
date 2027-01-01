## ARC-GPAD-7024 — a stick pushed all the way runs at once (2027-01-01)

A game is loaded on the Ally X, outside of a fight, Walk and Run on Tilt.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Stand, then push the left stick quickly all the way. | The hero runs at once; no walked tile first. | open |
| 2 | Stand, then push it lightly and hold. | He walks at once and keeps walking. | open |
| 3 | While he walks, push it all the way; then ease it back to a light push and hold. | He breaks into a run and falls back to a walk in the middle of a tile, without a jerk. | open |
| 4 | Let the stick go out of a run. | He runs to the end of his tile and stands; he does not slow down to a walk. | open |
