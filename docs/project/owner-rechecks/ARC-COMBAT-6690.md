## ARC-COMBAT-6690 — clicks while a spell effect plays on the hero (2026-12-30)

In a turn-based fight a hero with a lasting effect on them (a foe's Entangle, their own Strength of Earth) ignored every click on a foe or a thing, turn
after turn. The effect no longer counts as an action of the hero.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Turn-based fight, with the mouse: cast Strength of Earth on the hero, and on the next turn click a foe beside the hero. | The hero strikes at once, and the effect plays on. | open |
| 2 | The same fight, the effect still there: on a turn click a chest or a door nearby, on another an item on the ground. | The hero opens it, and picks the item up. | open |
| 3 | The same with the gamepad: attack, open, pick up while the effect plays. | Each press works as without the effect. | open |
| 4 | On the Crash Site let a Kite Shaman cast on the hero in a turn-based fight, and attack on the next turn. | The hero attacks. | open |
