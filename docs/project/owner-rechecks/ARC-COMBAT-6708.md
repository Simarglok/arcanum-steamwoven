## ARC-COMBAT-6708 — a stun ends while a spell is kept up (2026-12-30)

In a turn-based fight a hero who kept up a spell with a glow (Strength of Earth) and was stunned lost every turn from then on. So it is in the original
too; here it is repaired with both rule settings.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Turn-based fight: cast Strength of Earth on the hero, keep it up and fight on until a blow or a critical miss stuns the hero. | The hero loses a few turns, then stands up and acts again; the spell still glows. | open |
| 2 | The same with a companion who has Strength of Earth on them. | The companion acts again after a few turns. | open |
