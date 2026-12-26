# [FR-MAGIC-011](../combat-magic-tech.md#fr-magic-011) — Magical and technological items trigger on an event

Status: Partial — in the viewer

## Implemented

Item charges are researched; the executors of item triggers (ARC-MAGIC-020): the rules of walking the five slots, the event mask, the chance flag (10/20/40/66 %) and the target (0x4CB830), removal and dropping with the stop of the first suitable run and the restart on the holder (0x4CBFF0), the masks of all event wrappers, read in the exe by two readers (IT1–IT10, F2);

in the session the cast host knows the holder's items (the source is the item, payment by the hero's charges and slots), putting on and taking off start the item's spells through the trigger host, equipment without a host still refuses; the session saves the spent charges of an item (field 0x69) together with the magical item flag 0x4 and the worn mark through the item host, which only the host clears (ARC-MAGIC-022, snapshot schema 49);

a spell payment of a critter drains the mana store (field 92) of the worn items first, slot by slot, the session keeps each store, saves it and restores it with the recharge event of kind 0x17 (merged per item, 480 game seconds, saved, parked per map and carried with the party's items at a map change; ARC-MAGIC-2371 and ARC-MAGIC-2400, snapshot schema 104; the store and the pending amount are full 32-bit values since ARC-MAGIC-2401, an emptied store drops the AI list cache slot since ARC-AI-2402, a payment always writes the worn item's store and a second payment of a pass is planned again since ARC-MAGIC-2403, an item source's charge spend is always written with a budget of its own since ARC-MAGIC-2434 and the Recharge component's write needs no tracked item since ARC-MAGIC-2443, [BC10](../../research/ledger/spell-runs.md#bottom-strip-counters-3-and-4-arc-ui-2311));

the hero's use of an item goes by the spell branch (a cast of slot 0 through activation with the item as the source, `Item_Used` on the target, consumption of scrolls and food; IU1–IU10, F2); pickup, search and taking from an NPC start the pickup executor, handing to an NPC the removal steps (ending the runs from the item, dropping);

the combat and life wrappers and all their call sites are read in the exe by two readers (IC1–IC6, F2): the hero's damage step on an NPC starts through the trigger host "stunned", "loses consciousness", "target loses consciousness", "dies" (with the killer), "the parent was hit" (the melee bit) and "the parent wounds the opponent / target is hit / with a weapon" by the worn items of both sides in the exe's order (ARC-MAGIC-023);

outside the hero's attack (ARC-MAGIC-024, IC7–IC9, F2, two readers): each life step of the session hands out item events — "loses consciousness" without a second object when Fatigue drops to zero (spell payment, running, overexertion, exhaustion from weight, scripts), the damage step by a spell with an attacking parent and a damage source (other or the parent), "dies" at the end of the death animation;

the cast host starts them after the pass of the runs; the chain "item damage fires the item again" (MG46) is left in Original behind the switch `ItemRunDamageFiresHooks`, in Steamwoven by the owner's decision a narrow fix: each item fires in the chain not more than once, the answers of other items remain (ARC-MAGIC-025), a general technical limit of 64 walks;

the start of an attack and projectiles (ARC-MAGIC-025, IC10–IC15, F2, two readers): "attacks the opponent" at each swing after the action points are charged (the first worn item carries the attacker as the run's second object), "attacks a location" at the end of a projectile's flight (the hit place, the destination, the end of range) with the projectile's item, the run of an item on the map gets the item itself as the parent, and an attacking item starts its own "target hit";

a critical hit on oneself hands out the life step events; in the viewer (ARC-UI-031) the cast host knows the items that the NPCs of the shown map hold now (the holder is the NPC, a carried item stands at the holder), and through its `ItemTriggers` starts the item events of its spell-damage, payment and pass steps (checked in the native smoke);

census: three weapons and an armor fire in the damage step, 14 throwable items at a location; census of the installation: 4 armors with put-on spells (records 168, 182), pickup and drop are used by no record; the Technology carriers and the trigger executor are read in the exe (ARC-RES-062); the catalogue of Technology devices and records that reach the engine, and what each pays (ARC-TECHNOLOGY-008, DV1–DV7, F2; census: 70 slots, 65 records);

the engine's MAINTAIN (ARC-MAGIC-009) charges slots for a sustained tech record through the source ARC-TECHNOLOGY-007 in both TC1 modes, an empty source ends the launch (a rules-level test).

ARC-DEV-140 (B14): the viewer starts the flight-end event "attacks a location" for the hero's shots and throws (a hit, the end of range, the destination; the goal's own end does not, GT53) through the cast host, and the host's item search knows a taken item that the hero threw (it lies on the map, the holder is the item itself, 0x450A50).

ARC-DEV-259 (B14, a real grenade from the installation data, items 15152 and 15172): the cast host's object for an item lying on the ground is taken from the session's record about it (the kind and the cell), not from the flags of the map row, so the flight-end event starts the grenade's spell (`Refused` is gone), the spell deals damage in a radius and the grenade disappears after the explosion (the Destroy component, see FR-MAGIC-007).

Since ARC-MAGIC-3592 a dead critter's worn items get their dying event when its dying animation ends in play (an NPC's and the hero's dying goal, 0x42FF40).

Of the 83 Technology records 81 were taken at the census of ARC-DEV-363, and the two others (183, a creature Summon with AIRedirect, and 222, the permanent polymorph) since (ARC-MAGIC-1169, ARC-MAGIC-047).

The worn items of NPC attackers fire their combat events (ARC-MAGIC-1188), pickup and drop scripts run on every move, and the start and end of a shot call the item events.

## Left

An item with spells that is sold or thrown while it sources a running spell is refused or keeps the run (no issue); a crafted item in an NPC's hands and an item of a companion from another map are unknown to the cast host, so their spells do not fire (no issue).

## Documents

[item triggers](../../world/item-spell-triggers.md), [devices](../../world/tech-devices-runtime.md), [Magick research](../../research/magic-core-evidence.md), [Technology research](../../research/technology-evidence.md), [equipment](../../world/equipment-runtime.md), [Magick plan, outside the plan](../../research/magic-implementation-plan.md#outside-this-plan), [item scripts of Technology (ARC-RES-112)](../../research/ledger/technology.md)
