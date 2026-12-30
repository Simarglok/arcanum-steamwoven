# What a kept spell's glow hides from the readers of the first run (ARC-COMBAT-6709)

Sources: the readings of the retail 1.0.7.4 executable already in the ledger ([R6708-2](ARC-COMBAT-6708.md), GT3, GT7, GS4, WM108, VJ2, VI1, ATB3, ATB10, ATB24); nothing was read again
(F1). An **overlay** is a run whose bottom goal has the no-interrupt flag: an eye candy, the hover, a spread out.

| ID | Reader in the original | With the glow of a kept spell in a lower slot, Original | Steamwoven |
|---|---|---|---|
| R6709-1 | a further waypoint of the town route (0x433A00, 0x434030 over 0x44E830) | The hero's walk is not found, each further waypoint starts a fresh walk, and the hero goes straight to the last one. | The waypoint goes to the bottom of the walk: the hero walks the whole route. |
| R6709-2 | a press on an attacker out of combat mode (0x54ED30 over 0x44E940) | The attack on the hero is not seen: the press does not enter combat mode. | It does. |
| R6709-3 | the idle test of the blow back (0x4A9AD0 over 0x423470), for the hero and for an NPC whose boomerang is back | A critter that holds a fidget has a main run, so it is asked whether it is idle, and the glow is not: no blow back. The wine fidget's art test of Steamwoven (ATB24) reads the same run. | It strikes back. |
| R6709-4 | the leave of combat mode (0x4B3F80 over 0x4234F0, 0x44E830) | The held fidget is not found and plays on. | It ends; the glow plays on. |

Verdict: doubtful behaviour of the original. The table gives a run the lowest free slot, so whether a glow hides anything hangs on which slot was free when it began; a player sees the same order work or
fail without a reason. One switch for the four, as they are one rule: `CombatAnomalyProfile.OverlayHidesRun`. Steamwoven asks the main run (0x423300) instead, `GoalRunTable.ReadRunOf`.

**How it comes about.** A spell cast by the hero has its cast run in the lower slot, and that slot is free again when the cast ends: a walk started then may stand before the glow. The walk stands behind
it when another critter took the free slot, or when the glow began with no run of the hero (a spell of a companion or a foe, an item's effect). An NPC's glow stands before its attack in the same way.

The other readers of the first run are listed in [R6708](ARC-COMBAT-6708.md#the-other-readers-of-the-first-run) and stay as they are. One of them a player can
notice: a click on the ground during the town route changes the last waypoint, but with a glow in front it starts a fresh walk, so the hero goes straight to the click and the view no longer follows.

Tests: `KeptSpellGlowTests` (each of the four, both settings, with a looping eye candy played as a spell plays it), `TimedFidgetRulesTests`, `GoalRunTableTests`; the town route in the client in the
smoke stage `worldmap`.
