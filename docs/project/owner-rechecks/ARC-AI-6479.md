## ARC-AI-6479 — a sneaking companion crouches when it has caught up (2026-12-28)

The game knew a wrong list of actions after which a sneaking companion crouches again: after walking up to the hero it stayed upright. The crouch is seen only in a build that also holds [#6478](https://github.com/Simarglok/arcanum-steamwoven/issues/6478), which draws it.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | With Virgil in the party turn sneaking on, walk about ten tiles and stop. | He sneaks after the hero, stops near and crouches. | open |
| 2 | Walk on. | He gets up and follows; he does not duck again and again on the way. | open |
| 3 | Turn sneaking off. | He stands. | open |
