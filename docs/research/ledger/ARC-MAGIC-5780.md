# Who is credited for a burn (ARC-MAGIC-5780)

2026-12-27, F1: the decompiled C read, nothing run. Source: [#5780](https://github.com/Simarglok/arcanum-steamwoven/issues/5780). It continues GT94 of the [goal table](../../architecture/goal-table.md), [SUM4 and SUM13](spell-runs.md) and [XP9, XP10 and XP13](character.md).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5780-1 | fire damage 0x42A720, packet builder 0x4B2210 | The builder writes the burning object as the attacker (+0x08) and as the damage source (+0x30); the fire damage then overwrites the damage source with the goal's source (slot 4), also with none. So a piece of a summoned fire has its summoner as the damage source and itself as the attacker, and a fire of the map has no damage source | Original |
| R5780-2 | damage step 0x4B4390 | With a damage source an NPC that is not stoned loses the share of its pool, and a PC source gets it. A death hands the damage source to the death function as the killer. The injury writer 0x4F5690 gets the attacker, the burning object, which is no critter: a burn writes no injury | Original |
| R5780-3 | death function 0x45DA20 | The killer triggers the dying script, becomes the victim's combat focus and goes to the kill notification 0x4AA1B0 (the faction near a PC killer backs off). The killer when it is a PC, else its PC leader, gets a fifth of the worth, which then is 0, the alignment step 0x45DC90, the kill log 0x4F5330 and the followers' leader-killing scripts. A dead victim never comes here again: the damage step leaves before | Original |
| R5780-4 | fire damage 0x42A720 | The summoner and the followers of a PC summoner are spared before the damage step, so the hero's wall never hurts a companion. An NPC's wall burns the hero and gives the NPC nothing. The follower's own wall spares only itself: it burns the hero and the other followers | Original |
| R5780-5 | attack event 0x4A9650 in 0x42A720 | Runs for each victim with the source as the attacker, at every burn, before the damage: the reaction of the victim and of those around is the summoner's (built by ARC-DEV-352) | Original |
