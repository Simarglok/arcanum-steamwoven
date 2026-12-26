# [FR-MAGIC-003](../combat-magic-tech.md#fr-magic-003) — The target of a magical action is chosen by the definition's parameters

Status: Implemented

## Implemented

ARC-MAGIC-1230: the area test "weight below 5" (`Tgt_Obj_Weight_Below_5`, Unseen Force) now reads the weight of an item lying on the map (the cast map filled none before, so every item passed).

The invocation check (ARC-MAGIC-006): the turn, the spell number, range by Chebyshev distance (an item in the inventory is always in range), line of fire through the port, forbidden flags, Bonds of Magick, the NPC's fallback cell within radius 2, aptitude, Intelligence 5, the teleport ban — with a typed refusal at each step (checked against the exe, IV1–IV12; oracle F3 for range and flags);

the target areas (ARC-MAGIC-007): the area test of each bit, the target list of the action (self, source, object, summoned, cells, objects and cells in a radius, wall, "cone" — a square, the run's list, party, item owner), the component's filter and redirection, the AI notification (checked against the exe, TA1–TA16; oracle F3 for the test, the list, the redirection and the notification);

MG18, MG21–MG23 are the original's intent; MG24, MG26 are fixed in both modes, MG25 with the Original switch; the target-selection data is read (ARC-MAGIC-002). ; the cast host (ARC-MAGIC-014): the AREA map world answers target questions (objects by cell, session entities, NPCs with their fields and life, the hero on the hero's cell), the line of fire is the original's (ARC-COMBAT-012), the first windowless cast on the installed game.

The hero's cast in the AREA viewer (ARC-MAGIC-015): the `M` panel, activation and the target cursor as in the original's UI (SU1–SU14), a cast on a target through the host, the spell.mes feedback lines; a native smoke of the first cast.

Target selection by cursor (ARC-MAGIC-021): the original's order (0x4F28A0) — the object under the cursor, then the objects on the cell under the cursor, then the cell itself; without self, without party and without the dead by the mask bits the cursor looks through them; a scenery with an occupant means the occupant;

an object that did not pass the test is tried as its own cell (checked against the exe, SU15–SU19; MG45 is a latent technical error of the original, fixed in both modes without a switch).

The caster's turn toward an object target at the start of the cast's target (ARC-MAGIC-018, 0x42C850): instant, without animation; a stunned, paralyzed or petrified caster refuses (the goal ends); a cast on a cell does not turn; checked against the exe (SM7).

A spell can target an item in the hero's own inventory, in an open loot window and in a junk pile (ARC-MAGIC-1128, -1336, -2556).

Evidence: smoke stages `cast` and `item-aim`.

## Left

None.

Reservation: the order of several objects on one cell is the host's, not the original's sector list.

## Documents

[target areas](../../world/spell-target-areas.md), [invocation check](../../world/spell-invocation-runtime.md), [Record format](../../formats/spell-records.md#target-areas-line-0), [Magick research](../../research/magic-core-evidence.md), [Magick implementation plan](../../research/magic-implementation-plan.md), [cast in the viewer](../../world/spell-cast-host.md#the-viewer-arc-magic-015), [eye candy](../../world/spell-cast-host.md#eye-candy-arc-magic-017), [missile and turn](../../world/spell-cast-host.md#the-missile-arc-magic-018), [hotkeys](../../world/spell-cast-host.md#the-hotkey-bar-arc-ui-022)
