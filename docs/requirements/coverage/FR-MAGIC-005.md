# [FR-MAGIC-005](../combat-magic-tech.md#fr-magic-005) — Magical aptitude, resistance and Fate Points give a predictable outcome

Status: Implemented

## Implemented

The target's resistance and the saving throw (ARC-MAGIC-005): the stored Magick resistance (O9), the lift for a negative aptitude, d100 and the margin, the saving throw `Resist:` d20, invulnerability at an outstanding Willpower, the floor of 50 for damage, the fate "saving from magic" from the session's fate owner (MG13), the failure predictor with its own d20 (MG14), Technology records are skipped;

MG4 is fixed in Steamwoven (Original switch); the rolls are the session's marked rolls (checked against the exe, RS1–RS10; oracle F3 for the resistance and the predictor); the attack resolver accounts for Magick cancellation; fates are available through the session API (ARC-WORLD-054); the resistance on each target in a run is written by the run's margin, the anti-magic shell of the source and the target (ARC-MAGIC-011, PT1–PT10, oracle F3).

In the viewer the hero's cast target resists by these rules (ARC-MAGIC-015); the chance predictor is not shown in the original's UI (SU11).

ARC-DEV-303 (RS10, ER4–ER9, exe read F1): a repeated resistance of an entangled creature at each weapon hit (`SpellResistanceRules.ReResist`, 0x459C10: d100 by Magick resistance and a strength saving throw, a d20 not above `S` — it resists), "resisted" and the end of the run by the event; the original reads the saving-throw target type from a stale global of the run processing (after the first maintain tick entangle no longer breaks on hits), Steamwoven asks the type of the creature itself: the Original switch MG48.

The failure chance predictor for the AI is called by the AI host in the viewer (ARC-WORLD-102), it reads the "maximum by fate" flag of the last action as cleared; the repeated resistance is asked after a weapon hit, a spell's own damage and a native trap's damage (ARC-MAGIC-1143: the original's damage-dealt flag 0x200000 and the trap's attack end read, [RH1–RH5](../../research/ledger/magic.md#re-resistance-on-damage-that-is-not-a-weapon-hit-arc-magic-1143));

a burn, a knockback and a script's damage never ask it in the original; a weapon hit whose weapon's own hit effect plays asks nothing, as in the original (ARC-RENDER-1990).

The re-resistance is asked after the poison tick too (ARC-RENDER-1991).

Evidence: `SpellReResistanceTests`, `SpellResistanceSessionTests`, `SpellResistanceOriginalExeTests`.

## Left

None.

## Documents

[resistance and saving throw](../../world/spell-resistance-runtime.md), [per-target stage](../../world/spell-target-stage.md), [Magick research](../../research/magic-core-evidence.md), [Magick implementation plan](../../research/magic-implementation-plan.md), [cast in the viewer](../../world/spell-cast-host.md#the-viewer-arc-magic-015), [eye candy](../../world/spell-cast-host.md#eye-candy-arc-magic-017)
