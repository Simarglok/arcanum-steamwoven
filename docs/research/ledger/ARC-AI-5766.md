# A follower ordered to attack an object (ARC-AI-5766)

2026-12-27, one Opus reader (`arc-exe-reader`), the decompiled exports and a few immediates of the disassembly, F1, no oracle run. Source: [#5766](https://github.com/Simarglok/arcanum-steamwoven/issues/5766).
Settled before and not read again: the order (FO1–FO20 of [npc-ai](npc-ai.md#npc-ai-followers-in-combat-arc-res-067)), the damage and the break (OD1–OD16 of [combat](combat.md)), an ended attack ([R6288-2](ARC-AI-6288.md)).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5766-1 | highlighted object (0x43C570, setter 0x43C270), hover pick (0x551F80, 0x4F2D20), order (0x4C377D), attack event (0x4A9650) | No step filters the type: a portal, container, scenery, item or trap can be highlighted and ordered; a wall too out of combat mode. The party filter (0x45DDA0) never refuses an object. The attack event leaves for target flags 0x400102 (invulnerable, not drawn, off) and for a wall; the stop is lifted all the same (FO9). There is no distance test. | Original |
| R5766-2 | follower rule (0x4A9C00), lock (0x4AFBD0), setter (0x4AABE0) | A non-critter goes straight to the lock: no upset test, no line, no reaction change. A second order replaces the first. | Original |
| R5766-3 | danger update (0x4A92D0), focus (0x4ABBC0), valid target (0x4AB990), busted (0x43F630) | Every pass keeps the locked object until it is destroyed, off, not drawn, invulnerable or busted (portal and container bit 0x80, scenery and trap bit 0x2, an item's broken art; a wall answers 0) or more than 20 tiles from the follower or its leader. Then unlock, the enemy scan, who hit it last, the enemy list; with none the state is NONE and the same pass (0x4AC380) follows the leader. So the first break ends the order for every type; a junk pile (its damage is set back to 0), an object its destroy script keeps and one whose material takes all the damage are struck for ever. | Original; Steamwoven gives such an order up |
| R5766-4 | attacked while locked (0x4AA620, 0x4AB0B0, 0x4AABE0) | The attacker is preferred to an object, but the setter returns for the lock: the follower goes on with the object unless it flees. The leader's combat mode changes nothing. | Original, both modes (as for an ordered critter) |
| R5766-5 | perform (0x4AC180, 0x4AC6E0), spell choice (0x4ABC20), goals 18 and 19 | No type test. Goal 18 on the object, one swing for each pass, 250 + 4750 × distance / 30 ms apart; in a round in the follower's own subturns. The hero's combat mode is not needed and is not entered; the swing puts the follower into its own. | Original |
| R5766-6 | dispatcher (0x4B3170), hit (0x4B2F60), damage step (0x4B4390), wear (0x4B5580) | An object is hit without a skill roll and never critically. OD1–OD5 with no test for the PC but the difficulty's factor, which is the PC's alone. The follower's melee weapon wears while the object stays whole; bare hands cost it hit points. | Original |
| R5766-7 | break (0x43F1C0), trap (0x4BCB00), scripts 23 and 30 | The follower is the triggerer of the taking-damage and the BUST script, also with a ranged weapon. The trap has it as the triggerer after a melee blow and none after a ranged one (range above 1, or throwing). | Original |
| R5766-8 | witnesses (0x4AEE50) | They hear a follower too (GW2); a reaction change goes to its PC leader, and one that turns hostile attacks the follower. | Original, built before |
| R5766-9 | tell followers (0x4A9B80) for the PC's own blow on an object | The PC's direct followers take the object as their focus, without the lock. | Original, both modes; built by [#6341](https://github.com/Simarglok/arcanum-steamwoven/issues/6341) |

Built: `AreaCompanionOrders.Target` names every object of the map by the id the AI host knows it by; `AreaAiObjects` and `AreaSpellCastMap.LyingTarget` add the items on the ground; `GameSessionOwner.AttackObjectByNpc` damages one, also one the session laid there (made or dropped);
`AreaObjectBreakHost.Run` and `AreaTraps.AttackByNpc` take the NPC as breaker and triggerer (any NPC whose blow breaks an object, not only an ordered follower).

Since an item on the ground is known to the AI host, it is also an attacker of the attack event, in both rule modes: a thrown grenade lies on the map and is the first attacker its explosion names (0x450A50, 0x453F20, 0x4A9650), so a
struck NPC first takes the grenade as its focus, its enter-combat script (slot 13) has the grenade as the other party, and the thrower, told next, replaces it (a critter is preferred to an object, R5766-4) or is fled from.

A map row with no identity of its own (`row:`, `sector:`) is named inside its map only. The original's handle never names another object, so a follower's links to such an object, and its lock, end when it travels to another map (`MapLocalNames`, both modes).

Doubtful for a player, split by the owner's rule of 2026-12-27 (`CombatAnomalyProfile.OrderedAttackOnUnbreakableNeverEnds`): Original strikes for ever; in Steamwoven the follower ends the order at once after a break that left the
object standing, or after ten blows in a row that did no damage (`FollowerRules.FutileBlows`, a project value), and follows its leader again. A new order begins afresh. The count is not saved.

The hero's own attack (R5766-9, [#6341](https://github.com/Simarglok/arcanum-steamwoven/issues/6341)): `AreaHeroAttackEvents` raises the event of a blow that does not fly from the dispatcher and of a shot at its strike (0x4B2690). A shot that meets another object on its way has the accidental bit (EX14)
and tells the followers nothing. A blow of a ranged weapon without a missile that struck an object in the line tells them of the aimed target in Original (EX15), of nothing in Steamwoven (`RangedBlockerHitNotifiesAimedTarget`). The event comes after the damage here, before it
in the original: a follower told of an object that broke at that blow drops it in its next pass either way. A joined follower has no lock, so an attacker takes its focus. The same switch ends its attack on an object it cannot break; the hero's further blows on that object
do not call it back, an order does (the host remembers one object for each follower and saves none, so blows on another object or a load make it forget). An item or a trap cannot be the target of the hero's click (OD14), so the followers join on a door, a window, a container and a scenery only.

Where a player meets it: any door, chest, wreckage or item, for instance at the Crash Site with Virgil (`QuestScenarioFollowerObjectAttackRealDataTests`: wreckage and an item break; a wooden chest takes five points off each blow, more than his bare hands do).

Bounds: a junk pile the session itself made has no hit points here, so an order on it only swings; the wall's order (R5766-1) lifts the stop and does nothing else.
