# [FR-COMBAT-013](../combat-magic-tech.md#fr-combat-013) — Kill log and injury history

Status: Partial — in the viewer

## Implemented

The "kills and injuries" tab of the hero's logbook (`L`, ARC-UI-082, checked against the exe, LB21) and the log in the session (schema 78, `RecordHeroKill`/`RecordHeroInjury`, slots and record order as in the original).

With ARC-UI-097 the attack steps of the hero and NPCs write it: an NPC's killing by the hero or a follower (0x4F5330, the name of the dead one by recognition 0x45F970, the level, alignment and aptitude of the dead one) and the hero's wounds in the damage step (0x4F5690: scar, blindness, arm, legs; reason 30286 for self-harm, otherwise the attacker's description).

The guard condition of 0x4F5690 is read in the exe: the victim is a PC, the attacker is a PC or an NPC (the F0 contradiction is resolved: a reconstruction slip, not a bug of the game).

With ARC-COMBAT-2873 every kill the hero or a critter it leads deals also runs the kill step's alignment step (0x45DC90, flag 1) after the award and before the log: the hero's stored alignment moves toward the dead NPC's by `−trunc(a / 20)` (a theft halves it again), bounded, none for a victim the hero summoned.

Kills by a spell or a trap reach the log (ARC-COMBAT-2874), and the death script's veto keeps a kill out of it (point 12, ARC-DEV-312).

## Left

The hero's own wounds from a spell, burning, a trap or a script are not written into the injury history (no issue, 0x4F5690).

Kills by another player belong to multiplayer: deferred ([#3868](https://github.com/Simarglok/arcanum-steamwoven/issues/3868)).

## Documents

[Logbook](../../rendering/terrain-viewer.md#logbook-arc-ui-008), [ledger LB22](../../research/ledger/ui-audio.md#logbook-arc-ui-008)
