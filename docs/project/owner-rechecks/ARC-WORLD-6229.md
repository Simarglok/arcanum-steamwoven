## ARC-WORLD-6229 — a creature that walked before it joined you (2026-12-28)

A creature the game made while you play (a random encounter's, a script's) that walked or turned before it joined you jumped back to the tile it first appeared on. It now joins where it stands.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | In the wilderness meet a random encounter, let a creature walk up to you, then cast Dominate Will on it. | It becomes your follower on the tile where it stands, facing as it did. Before, it jumped to the tile where it had appeared. | open |
| 2 | Let the spell end, let the creature walk some tiles, and dominate it again. | It joins where it stands now, not where the first spell ended. | open |
