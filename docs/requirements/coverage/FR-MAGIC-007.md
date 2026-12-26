# [FR-MAGIC-007](../combat-magic-tech.md#fr-magic-007) — Spell effects cover damage, healing, buffs and states

Status: Partial — in the viewer

## Implemented

Effect types are researched; effect components are read as data (ARC-MAGIC-002): 25 types with typed data (damage and healing, effects, object flags, summon, relocation, branching), a census of the installation; durable effects of the hero exist in the session (ARC-WORLD-029); the damage and healing components are executed (ARC-MAGIC-012, checked against the exe DH1–DH10, oracle F3 for damage, healing and acid): typed damage, `Scaled` by the parent's ability, `Full`, the margin share and the cancellation of the lethal flag, acid on worn items, damage goes through the same damage step as an attack;

healing of HP, poison and Fatigue, full healing, scars, healing of injuries, resurrection and reanimation with the veto of the resurrection script as a port; data fix DF4; MG35–MG38 fixed with Original switches (owner decision 2026-10-21).

In the viewer the damage and healing of the hero's cast apply to NPCs and the hero (ARC-MAGIC-015).

ARC-MAGIC-1232 (DW2 of ARC-RES-1109, XR15): a Damage component with the dropped-weapon flag (Disarm) takes the target's wielded weapon through the session's critical drop (the cast host's damage step, `SpellWeaponDrop`; CR14's drop place, the hero's weapon joins its placed items, an NPC's lies loose; the zero amount is no exit) and floats message 19;

the arm-hit drops of a crippling spell and the PC's weapon auto-switch are not ready.

ARC-DEV-141 (MIG13 S8c): the AGoal component with goal 43 (knockback, spells and Technology) is executed: the cast host records a request (the source is the position of the source object, otherwise the start position of the launch, GT59), and the viewer host puts a run of goal 43 on the goal table with a level 5 interrupt and pushes the target four tiles from the source (sliding by goal 64 in 35 ms ticks, a living critter or a wall in the way stops it and deals collision damage 1..remaining steps as normal and Fatigue damage, GT60–GT62);

the knocked back one is an NPC of the map, a companion led by the AI host (a companion jump per tile, ARC-DEV-285) and the hero (ARC-DEV-287: the grid actor is moved to each tile of the line, the face and stealth do not change, the transition point and the tile script fire, no trap, the hero's walk ends, the camera does not follow until the hero's next step, the collision damage goes into the hero's life);

the schema stays 70.

ARC-MAGIC-5394: the collision damage credits the caster (the hero's damage experience and kill award, a follower's kill for the hero, the killer; ledger [KC1–KC5](../../research/ledger/npc-ai.md#knockback-credit-arc-magic-5394));

ARC-MAGIC-5528: it floats its number and fires the worn-item events (KC6, KC7).

ARC-MAGIC-1230 (UO5–UO9 of the spell-runs ledger): an item lying on the ground is pushed too (Unseen Force, spells 2 and 133, the original's second BEGIN pair): the push is the NPC's goal run on the item's ground cell in the session (`GameSessionOwner.MoveGroundItem`; a map-data item keeps the cell as the object field `item.moved`, no schema step, the schema stays 91; a placed or NPC-dropped item moves in its own record), the block test is the walker's, a blocked step bumps the item through the no-attacker damage and an item of 1 hit point breaks;

scenery, portals and containers are never pushed; the smoke stage `ai` casts spell 2 at real ground items.

The hover AGoal 44 with AGoalTerminate 44 start and end the hover run (ARC-DEV-143); the other AGoal goals (0, 24, 32, 62) are still not ready.

ARC-DEV-259 (B14): the Destroy component (0x451AF0, component table 0x5B0BA8, DS1–DS3, F1) deletes an item lying on the ground (a thrown grenade destroys itself in its own BEGIN after the damage): the target is deleted through the session, a run with a resistant margin (+0x144) does not touch a non-summoned object;

the runs of the destroyed object hear of it after the external action (0x459740, DS4): a run with it among its parents ends by the event, with it among its sources loses the source, with it as the "other" object ends.

ARC-DEV-262: the same for a grenade thrown by an NPC: an item from the NPC's list lying where it was thrown or knocked out (the map change `item.dropped`), the cast host knows as an item on a cell and reads its spells with the NPC holder, so the explosion and self-destruction go as with the hero's grenade.

ARC-RES-101 (exe read F1, [SUM1–SUM16](../../research/ledger/spell-runs.md#summon-component-and-the-objects-it-creates-arc-res-101)): the Summon component for objects is read (what it creates, how the created object lives and is removed);

ARC-DEV-352 (E1-b) built it for scenery and the eye candy callbacks (EC11), see FR-MAGIC-008; the E1-a base (creating and destroying objects, ARC-DEV-347, #924) exists, a created object carries the summon facts (spell flags, summoner, run), and the run's object list is removed in one step.

ARC-DEV-338 (B53, F7; exe read 0x448AB7, 0x455AC0, 0x455C30, GT224, F1): a run without a parent (a script spell without a caster, action 61) has no cast target and starts by a magic-tech event after 2 ms, its BEGIN components (the flag "speak with the dead" and the two eye candies of spell 216, the picture of Bregos's ghost) write the cast host's log without calling the viewer, and the log did not reach the screen;

the viewer now outputs new log records on each world frame (`ProcessAreaSpells`), the ghost's eye candy plays and is drawn; the stage `tile-ghost` checks the flag and the drawing.

ARC-DEV-356 (MA-0 of the ARC-RES-103 audit): the spell census is the opt-in test `SpellCensusRealDataTests` (`DAT_ROOT`), which applies every component of records 0..139 by the cast host to the hero and to an NPC and compares the set of unready components with the table in the test; as of 2026-11-11, for 18 of the 80 college spells all components are taken by the host on both targets;

after ARC-MAGIC-027 the Effect component is taken on an NPC too (the Effect rows for NPCs are gone).

This is a check of component parsing, not of casting.

**ARC-MAGIC-1229:** Illuminate (65) keeps a live light on its target while the maintained spell runs (light art 1, colour 226 60 236, an overlay light slot of the object; a target with all four slots in use gets no eye candy; the viewer draws the glow and the darkness sampler reads it; stage `eye-light`), [IW6](../../research/ledger/spell-runs.md#small-executable-reads-illuminate-unseen-force-on-objects-disarm-arc-res-1109).

Every component type has a handler: Summon of creatures (E1-e), AIRedirect (ARC-MAGIC-1169) and the damage-received and destruction scripts included; Interrupt does nothing, as in the original.

The slices are in the [spell cast host](../../world/spell-cast-host.md); Body of Air, Fire and Water and the summoned fire, water and air elementals are drawn additive and unlit, checked against the exe (ARC-RENDER-5610, EB1–EB6); a translucent or seen invisible body is lit alike standing and moving (ARC-RENDER-5619, OD3);

Disintegrate destroys its target with everything it carries at the end of its effect (goal 32 under the eye candy, ARC-MAGIC-5821, DZ1–DZ11; MG49–MG51 with Original switches)

## Left

An object that is not a creature is not pushed by a knockback: not reached by the installed data (ARC-AI-2125).

A spell that cripples an arm does not make its victim drop what the arm held, and the hero's weapon does not switch after a spell takes it (no issue).

The goals 0, 24, 32 and 62 of an `AGoal` component are not run (no issue; only 43 and 44 are).

What an ended water walking does to a creature on water is not read (no issue, 0x435D70).

The conditions of `TestNBranch` that no installed record uses are not built (no issue).

## Documents

[Record format](../../formats/spell-records.md#components-lines-5-onward), [hold](../../world/spell-cast-host.md#hold-flags-arc-dev-302), [speak with the dead](../../world/spell-cast-host.md#spoken-with-dead-arc-dev-304), [spell damage and healing](../../world/spell-damage-heal.md), [Magick research](../../research/magic-core-evidence.md), [durable effects](../../world/durable-effects-runtime.md), [NPC effects](../../world/durable-effects-runtime.md#npc-effect-lists-arc-dev-348), [Magick implementation plan](../../research/magic-implementation-plan.md), [cast in the viewer](../../world/spell-cast-host.md#the-viewer-arc-magic-015), [eye candy](../../world/spell-cast-host.md#eye-candy-arc-magic-017), [Summon: what is created (ARC-RES-101)](../../research/ledger/spell-runs.md), [Magick audit of the 80 spells (ARC-RES-103)](../../research/magic-audit-res-103.md), [spell census (ARC-DEV-356)](../../research/magic-audit-res-103.md#spell-census-ma-0), [exe reads for the audit: Identify, Tempus Fugit, flags, speed, Disarm (ARC-DEV-357)](../../research/ledger/spell-runs.md#magic-audit-executable-reads-arc-dev-357), [Identify (ARC-MAGIC-032)](../../world/spell-cast-host.md#identify-arc-magic-032), [Dispel (ARC-MAGIC-034)](../../world/spell-cast-host.md#dispel-arc-magic-034), [locks and holds (ARC-MAGIC-037)](../../world/spell-cast-host.md#locks-and-holds-on-portals-and-containers-arc-magic-037), [Tempus Fugit speed (ARC-MAGIC-056)](../../world/character-stats-runtime.md#tempus-fugit-speed-arc-magic-056)
