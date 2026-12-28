## ARC-AI-6446 — a sneaking companion told to back off keeps its weapon in hand (2026-12-28)

A companion that fought while the hero sneaked put its weapon away at once when it was told to stop. Now it keeps the weapon in its hands while it stays in place, and puts it away soon after it walks again. The crouch itself is not drawn yet: it is seen standing.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Give Virgil a staff or a sword, turn sneaking on, let him attack an enemy, and order him to back off while he strikes or runs to it. Stand still. | He stops and stays there with the weapon still in his hands (he is drawn standing, not crouching). | open |
| 2 | Walk on, still sneaking. | He follows, and soon his hands are empty. | open |
| 3 | The same without sneaking. | He stops, stands, and his hands are empty at once. | open |
