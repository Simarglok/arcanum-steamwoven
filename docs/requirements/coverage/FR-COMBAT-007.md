# [FR-COMBAT-007](../combat-magic-tech.md#fr-combat-007) — Projectiles, throws and ammunition are resolved by weapon type

Status: Partial — in the viewer

## Implemented

Weapon and ammunition fields are read (ARC-DATA-021); combat research (ARC-RES-030); ammunition stacks in the session (ARC-WORLD-066); the critical miss "destroy ammunition" (the whole stock of the weapon type) and "lose ammunition" (five shots, all or nothing) charges the hero's ammunition (ARC-COMBAT-013, checked in the exe by two readers, CR15);

a shot charges the hero's ammunition after the hit location roll, all or nothing, a shortage is a refusal without further rolls; a melee weapon with a range greater than 1 takes the original's ranged-attack path without range penalties and with wear; the line of fire is ported (ARC-COMBAT-012, checked in the exe by two readers, RA1–RA10, CW10 closed);

the hero fires a bow and a firearm: range, penalty, cover and line-of-fire blocking in the check, ammunition spent per shot in the game, a shot into a wall spends a round without damage (ARC-COMBAT-015, checked in the exe by two readers, RH1–RH7); a projectile in flight: a weapon with projectile art (field 127) resolves the shot at once and deals the damage on arrival at the target cell, an arrow flies along the line of fire in 35 ms ticks and is drawn by direction, a miss flies on and with a 1 in 3 chance hits another living creature or an obstacle beyond the destination, without a skill roll and without a crit (ARC-COMBAT-016, checked in the exe by two readers, PF1–PF14);

a throwing dagger (the flag "throw by default") leaves the hand on an attack, is checked with the Throwing skill with the throw range by strength and weight, flies hidden and lands on the cell where the projectile ended, without decay; it does not pick the weapon up again by itself (ARC-COMBAT-017, checked in the exe, TW1–TW7);

a bow shot with training "Expert" and above flies as two projectiles per arrow, each hitting on its own; a missed throw scatters from the target point by `min((20 − throwing level) / 5 + 1, distance)` cells in a random one of 8 directions, flies without a target and lands there if it hit nothing on the way (ARC-COMBAT-018, checked in the exe by two readers, PS1–PS6);

a boomerang stays in the hand, is checked by the throw range by its own weight from the session, while it is in flight the hero does not start a new attack, at the first end (a hit, the end of the range) it turns to the hero's cell, flies back hitting nothing and returns to the hand, after which the hero responds to the aimed target as to an attacker, under the same gates (ARC-COMBAT-019, ARC-COMBAT-3666, checked in the exe, BR1–BR10);

an NPC's boomerang flies, turns, returns and keeps the NPC from attacking while away, and its return runs the NPC's response (combat mode, the round turn, the player's auto-attack option, the attack starter; the player's dialog ends only in the Original setting, ARC-COMBAT-3848, NB1–NB6); the hero throws any item from the backpack or a worn one at a cell (session and rules): the item leaves the hero at the throw, the check is the Throwing skill with the range by weight from the session against the creature the line of fire named, the item's damage without flag 0x10 is by weight `(W + 99) / 100 .. (W + 49) / 50`, a miss scatters, the item lands without decay;

in turn-based combat a throw costs 2 (in Original mode the hero throws for free, as in the original) (ARC-COMBAT-023, checked in the exe, TT1–TT5).

In the viewer an item is lifted from the inventory window onto the game cursor and thrown by a press in the game window, the flight and fall of the item are visible, the throw of a weapon "thrown by default" and a throw from the cursor in turn-based combat cost the throw cost (ARC-UI-063, checked in the exe, TT6, TT7, CU7).

ARC-DEV-182 (MIG13 S12b): the throw of an item from the cursor is goal 37 of the goal table (the press clears the cursor, throw animation 14, the item leaves on the action frame, the end after the rest of the animation; a cancel leaves the item in the backpack); the repeated return of the item after a failed throw (GT19) is not reproduced.

ARC-DEV-140 (MIG13 S8b): the hero's projectile is a start of goal 36 on the created object `projectile:n`: the run builds the line with path nodes and flies in 35 ms ticks by the animation clock, so it stops together with the Esc pause, and the start of a round does not cut it off (priority 5); a hit, the end of range and the destination start the item event "attacks a location" (0x4CBDB0), so a thrown grenade explodes with the item's own spell (B14; GT53, GT55, GT62, GT63), while the goal's own end (flying off the map, a throw into one's own cell) gives no event, as in the original.

ARC-COMBAT-1223 (PS5, 0x4B2870, 0x4201C0): a throw that misses its NPC scatters and its end at the destination tile starts the item event and the item's hit script (point 7, not the miss point 8), so a missed grenade explodes where it lands; the one miss with no event is the scatter back onto the hero's own tile (the projectile already stands on its destination: the goal pops at node 3 and ends without a context, GT53), where the grenade just lies;

smoke `tech-products` (a missed-grenade leg in the dark cave).

ARC-DEV-273: an NPC's shot from a bow or a firearm (a check with the line of fire as cover, without spending the NPC's ammunition) is resolved and applied at once.

ARC-DEV-282 (MIG13 T4b): if the NPC's weapon has projectile art (field 127) and the scene can fly it, the check is resolved at the shot and the damage is dealt on arrival: an arrow is a run of goal 36 of the created object `projectile:n` (an expert's bow — two projectiles), the own target gets the resolved hit, another creature on the way a forced hit, a miss does not hit the own target, an obstacle (wall, door; a closed portal stops a missed shot flying free whether or not it shoots through, PF7, ARC-COMBAT-1725) stops the arrow without a hit;

the attack on the target is announced at the shot, on a random victim at the hit; a real archer in the smoke `npc-shot` (city).

ARC-DEV-283 (RA3, AM4, CR15): an NPC led by a PC (a companion) spends the ammunition of its weapon from its own stack at the shot (before the other rolls, all or nothing, once per attack), on a shortage the shot is refused, the critical miss "destroy/lose ammunition" takes the same stack; an NPC without a PC leader does not spend;

the AI's reaction to the refusal is ARC-AI-1139's: the refusal sets NPC field 280 bits 0x0A000080 (LOOK_FOR_AMMO, LOOK_FOR_WEAPON, CHECK_WEAPON), the NPC's next pass re-wields (a bow with too few arrows goes to the pack, the best weapon it can use or fists is wielded) and runs the item search, which since ARC-AI-1309 finds the nearest loose weapon, ammunition or armour of the shown map (or the first of the kind in a junk pile) and picks it up (the NPC walks onto its tile and the item moves into its list; ammunition merges into its stack).

ARC-DEV-284 (RA4, RH7): if another living creature of the host blocks the NPC's line of fire (the target is farther than one cell), the attack goes into it (the check, distance, line, arrow flight and attack event are the blocker's); a block by the hero (the hero's line map holds none) leaves the target, whose check the closed line fails.

ARC-COMBAT-1140 (RA4, RH5, PF3, PF8): a door, window, container, scenery, trap or wall that blocks the line takes the NPC's shot in place of the target (a hit without the skill roll, the arrow flies and strikes it, its break runs the trap and BUST script), and an arrow that flies on past its destination strikes the first object in its way;

the witnesses of the damage and the NPC as the trap's triggerer and the BUST script's breaker are not modelled.

ARC-DEV-288 (MIG14, SV5, SV6): a projectile in flight is saved, as in the original (section `flights`, schema 80): the object `projectile:n` with the flight (line, position, shot flags), its run of goal 36 and the shot (the hero's weapon and skill, the outcome resolved at the shot; for an NPC's arrow, the archer's values), after a load it flies on and hits with the same outcome;

a boomerang in flight and a thrown item too (the item stays hidden until it lands); `QuestScenarioHeroShotRealDataTests` saves an arrow in flight and after the load compares the hit with the live one.

ARC-DEV-364 (T-h): an NPC chooses and throws a grenade itself — the grenade step of combat execution (0x4AC910) now works in the viewer: the first generic-type item with flag 0x10 from the NPC's list, the throwing points, the blast radius, the line of fire and "friendlies" in the square; the throw is goal 37 and the flying shot of ARC-DEV-258.

In Original mode the blast radius is read as in the exe (an inverted slot test, TH1: for all installed grenades it is 0), in Steamwoven it is the Begin radius of the grenade's spell.

The item weight for the throw range is given by the host (the weight in the session is ARC-WORLD-085); the aimed critter's attack event of a flying shot or throw is raised at the shot only when the check decided a hit (the original raises it at the arrival) and not at all for a decided miss, and every non-accidental attack event of a weapon carries the weapon's loud or silent flag as its noise (ARC-COMBAT-1930);

an attack that does not fly whose line of fire a critter blocked notifies the aimed target in the Original setting and the blocker with the accidental bit in Steamwoven (EX15, switch `RangedBlockerHitNotifiesAimedTarget`, ARC-COMBAT-2164); a restored shot has no check of its own in the hit report (only the resolved flags are saved, like field 77 of the original) in the [hero attack](../../world/hero-attack-runtime.md#thrown-weapons-arc-combat-017).

The boomerang's return runs the hit script and the item event (`BoomerangTurnEnd.EndsWithScripts`).

## Left

The critical weapon's script (point 34) does not run at the end of a scatter (no issue, PS5); a flight that after a load no longer finds its rows on the shown map ends without a hit (no issue).

## Documents

[Combat fields](../../formats/combat-fields.md), [combat research](../../research/combat-core-evidence.md), [hero attack](../../world/hero-attack-runtime.md)
