## ARC-AI-6481 — a fight goes on after a summoned follower is gone (2026-12-28)

When a summoned follower was gone (its spell ended), the AI could keep it as a creature of the map. An attack near its last place
then asked for a creature that was no more.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | With a hero who knows a Summon spell, summon a creature near a few enemies and let it fight. End the spell (click it off on the maintain bar). As soon as the creature has vanished, attack an enemy near the place where the creature stood. | The creature is gone and leaves no empty place that blocks the way. The enemies go on fighting and answer your attack. | open |
