# [FR-COMBAT-010](../combat-magic-tech.md#fr-combat-010) — Fatigue, knockout and death stay different outcomes

Status: Partial — in the viewer

## Implemented

Death at HP ≤ 0, knockout by Fatigue without death, injuries and poison in the rules; in the viewer an NPC dies or falls unconscious; running in combat mode spends Fatigue; a spell's lethal flag kills by current HP with a plain death animation, `Full` by Fatigue knocks out, resurrection asks the target's resurrection script (port, ARC-MAGIC-012).

The hero in the viewer (ARC-COMBAT-021; checked against the exe, UC1–UC5) falls unconscious at Fatigue ≤ 0 (the fall animation of the hero's body), lies, accepts no clicks on the world and no walking, and after recovery stands up (the rise animation; in a turn-based round only on the hero's own turn for 5 AP);

a dead hero plays the dying animation its dying goal names by the killing blow (ARC-COMBAT-1793: the plain fall 7, or the bloody 17 decapitation, 18 blown-out chunk, 19 severed leg, which the human bodies carry as optional ARTs; the Violence Filter forces 7; a missing ART falls plain; a hero in a monster body reads the species' own optional bloody ARTs too, ARC-COMBAT-1865: 21 species have at least one) and lies on its last frame; one killed while it falls lies on the fall's last frame at once, and the death's 5 s count from there (ARC-COMBAT-6322; checked against the exe, R5781-1).

A killed NPC plays the death animation, and an unconscious NPC the fall animation, and stays on the last frame (ARC-RENDER-040; checked against the exe, DA1–DA6); an NPC killed while it lies in its fall or still falls does not replay it on death: it lies at once on the fall's last frame, while one killed as it gets up or before its fall starts plays the kill's animation (ARC-COMBAT-5781; checked against the exe, R5781-1).

The death of an NPC or the hero on the map leaves a pool of blood after the death animation (ARC-RENDER-041; checked against the exe, BP1–BP9): the scenery prototype 4048 on the cell and offset of the dead one, the frames play once and the last stays; there is no pool for the undead, machines, elementals, the petrified and on a blocking tile;

after two game days the pool disappears; pools are stored in the session (schema 58).

The fall, rise, stun and death of an NPC are goals 62, 63, 57 and 31 in the session's goal table (ARC-DEV-137, MIG13 S6; checked against the exe, GT26–GT37): the session starts them from the NPC's life step, the AI host steps frames by ART (fall 7, rise 8, death animation 7/17–19), the viewer reads the goal's pose, the pool waits for the end of goal 31;

in a turn-based round an NPC's rise out of its turn is refused, as in the original (GT37 a); Recovery timers are pumped by the viewer's event pump (ARC-WORLD-039) and in a turn-based round: each end of a round moves the clock by a second, and the timers that have come due fire (ARC-COMBAT-020, the smoke checks Fatigue recovery).

The blood of a hit (ARC-RENDER-1794), the decay of a body after a game day (ARC-WORLD-1158) and the hero's bloody dying animations (ARC-COMBAT-1793) are built.

An NPC or the hero raised from the dead stands at once, whatever animation it died in (ARC-COMBAT-6321, the hero ARC-COMBAT-6345; checked against the exe, R6321-1).

A companion that dies on a map it was carried to and a created critter leave their pool of blood too (ARC-RENDER-5824, ARC-WORLD-5877).

## Left

The death sounds beside the dying line do not play (no issue); a hero raised from the dead gets up instead of standing at once (#6345).

## Documents

[Life](../../world/life-state-runtime.md), [event queue](../../world/game-event-queue-runtime.md#session-wiring-arc-world-024), [spell damage and healing](../../world/spell-damage-heal.md), [hero faint](../../world/hero-attack-runtime.md#hero-knockdown-arc-combat-021), [pool of blood](../../world/hero-attack-runtime.md#pool-of-blood-arc-render-041), [death animation](../../world/hero-attack-runtime.md#dying-animation-arc-render-040)
