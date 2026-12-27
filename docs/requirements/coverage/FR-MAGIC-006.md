# [FR-MAGIC-006](../combat-magic-tech.md#fr-magic-006) — Maintained spells have a life cycle and interruption rules

Status: Partial — in the viewer

## Implemented

The run rules (ARC-MAGIC-009): the run table (512 slots), creation with the invocation check (MT7) before the slot, the BEGIN/MAINTAIN stage with payment through MT5 (tech records skip the checks and the payment only at BEGIN, MAINTAIN checks the tech records too), the duration intervals (`DurationStatInfo:`, the trigger counter) and maintain intervals (mastery ×2, × 8), the maintain limit `INT / 4`;

MG3, MG11, MG19 with Original switches, MG6 as in the original, MG28 fixed in both modes, MG29 with the Original switch (owner decision 2026-10-21, ARC-MAGIC-010) (checked against the exe, RN1–RN14; oracle F3 for the time, the stage and the limit); action processing, the scheduler, magic-tech events in the session queue and interruptions (ARC-MAGIC-010, RP1–RP14; oracle F3 for the scheduler and the interruption action; MG30–MG32 decided by the owner 2026-10-21: MG30 and MG32 fixed with switches, MG31 as in the original);

the stacking ban and cancels by `Cancels_SF:`/`Cancels_EnvSF:` (ARC-MAGIC-011, oracle F3; MG30 and MG32 fixed with switches, MG33 as in the original — owner decision 2026-10-21).

The cast in the viewer (ARC-MAGIC-015) also creates sustained runs; the maintain strip of the top panel (ARC-MAGIC-026, MT20b) shows them in five slots (INT / 4 open, not more than 5; MG12 fixed in both modes) and a click on a slot interrupts the spell (checked against the exe, MB1–MB9, F2; smoke L2); pointing at a slot describes its spell and marks the spell's object on the map: the target, else what it summoned, else the caster (ARC-UI-5769, MB6);

runs with BEGIN done and the strip are saved (ARC-DEV-210, schema 73; runs before BEGIN with a saved cast or missile — ARC-DEV-289, ARC-DEV-318), a run waiting for a callback stands in Begin or End and is saved with the others.

Going to rest ends the hero's maintained spells too (ARC-MAGIC-1161).

Evidence: `SessionSpellRunEndTests`, `SessionSpellRunListTests`, `QuestScenarioSpellEndRealDataTests`.

## Left

The hover of a maintain slot ignores whose turn it is, and the object it marks is no target of a follower's attack order ([#6319](https://github.com/Simarglok/arcanum-steamwoven/issues/6319)).

## Documents

[run rules](../../world/spell-run-rules.md), [processing and scheduler](../../world/spell-run-rules.md#processing-and-scheduling-arc-magic-010), [per-target stage](../../world/spell-target-stage.md), [maintain strip](../../world/spell-cast-host.md#the-maintain-bar-arc-magic-026), [Magick research](../../research/magic-core-evidence.md), [Magick implementation plan](../../research/magic-implementation-plan.md)
