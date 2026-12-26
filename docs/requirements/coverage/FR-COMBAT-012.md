# [FR-COMBAT-012](../combat-magic-tech.md#fr-combat-012) — Auto-attack and weapon selection follow the mode and settings

Status: Partial — in the viewer

## Implemented

Auto-attack is on by default, as in the original (RT6), repeat after 5 ms; the hero hits until the target dies; best-weapon choice (ARC-WORLD-034) with the levels of the hero's skills and the weapon speed with its training (ARC-SKILLS-002).

An attacked hero with auto attack on (the Options setting) and no main run or an idle one attacks back outside a round, not aimed (ARC-COMBAT-3609, ATB1–ATB6; Steamwoven never attacks back at an own follower); the hero's returning boomerang goes through the same gates (ARC-COMBAT-3666, BR8), and so does an NPC's with the player's auto-attack option (ARC-COMBAT-3848).

Behind the throw branch that start follows the attack starter: a refusal (Body of Air, an equal attack queued, the interrupt or run start) steps the critters on the hero's tile apart, and a tile sharer is asked to move only by a hero without its combat-mode fidget (ARC-COMBAT-3667, ATB9–ATB12).

The combat-mode, idle-restart and auto-animator fidgets are held goal-2 runs that are drawn (ARC-COMBAT-4061, ATB32–ATB34), and they and the timed one are saved and restored by a load (ARC-COMBAT-4099).

The right release restarts the hero's fidget after its interrupt and writes the facing over it (ARC-COMBAT-4100, ATB35).

A change of the hero's concealment interrupts the runs of the hero and its followers at level 5, and a PC or NPC cleared in combat mode starts its fidget (ARC-COMBAT-4101, ATB36).

The unconceal's end node, a dialog's partner, a join and a leave make the same interrupt, and every concealment change is answered at its write (ARC-COMBAT-4112, ATB37).

The wait of a hero's follower is such a leave too and ends a concealed waiter's concealment (ARC-COMBAT-4116).

A wait that runs out and an unwait whose join refuses make no leave and end no run of the former waiter (ARC-COMBAT-4118, ATB38).

The timed random fidget runs live (ARC-COMBAT-3861, ARC-COMBAT-3979, ATB20–ATB24, ATB29–ATB30): every 4 s one idle critter of the 800 x 400 rectangle plays goal 2, drawn, with the stunned animation under a Wine run and the fidget sound at the step leaving frame 1, for the hero from a sound base its race and gender give (ARC-COMBAT-4060, ATB31), whose attack-back the Original setting refuses (`WineFidgetRefusesAttackBack`);

the Original chain dies for good in a round or behind the Esc menu (`TimedFidgetChainNeverRestarts`).

A taken default-throw branch ends the hero's attack-back and attack click: a throw that does not start leaves no melee attack, and only a weapon the remove check refuses goes on to the attack (ARC-COMBAT-3862, ARC-COMBAT-3981; ARC-COMBAT-3982: the attack-back and the returned boomerang's response throw the wielded weapon itself, never a spare).

ARC-DEV-181: the hero's attack is goals 18/19 of the goal table (approach by the hero's walk, windup, the hit on the action frame, repeat by RT7 after 5 ms);

ARC-DEV-270: Shift+left-click on a living target is goal 19 with start flag 0x100 (the hero hits from where the hero stands, without an approach and without running; from a zone out of reach the attack ends).

The click's start branch (auto attack, an equal goal, the queued repeat) follows the original (ARC-COMBAT-1949).

## Left

A pistol, rifle or bow does not repeat its shot within one attack in real time as in the original (no issue, `AttackClip`).

## Documents

[Real time](../../world/real-time-combat-runtime.md), [equipment](../../world/equipment-runtime.md), [hero skills](../../world/hero-skills-runtime.md)
