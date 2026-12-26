# [FR-MAGIC-010](../combat-magic-tech.md#fr-magic-010) — Explicit counteraction rules apply to magic and technology

Status: Implemented

## Implemented

Magick resistance: Technology records do not pass it, a negative (tech) aptitude of the target raises its resistance by the original's formula (ARC-MAGIC-005, checked against the exe and the oracle); shields and reflection are researched; the strength of a tech item for a mage and the maintenance of tech records are read in the exe (ARC-RES-062);

a mage's technological device does not refuse out of combat, a rule and a session query (ARC-TECHNOLOGY-008, DV2–DV5: the failure of a tech weapon in combat and the cancellation by Magick are confirmed); the source of slot charges (ARC-TECHNOLOGY-007, CC1–CC8, F2): a creature pays the cost from its one stack of slots (type 2), an item `2 × cost − adjustment` from the parent's stack, switch TC1, a check without "apply" answers as the original and writes nothing, an overflow is rejected in both modes;

the invocation check (ARC-MAGIC-006, IV7–IV10): a technologist does not apply a magical item without strength, the tech-target test (MG5) as in the original in both modes, the item holder gate (oracle F3); the anti-magic shell and full reflection with the exchange of source and target and the reflector's payment (MG15 — with the Original switch), as in the original (ARC-MAGIC-011, oracle F3);

MG34 is fixed with the Original switch: the source is restored also after a target that held after a reflection (ARC-MAGIC-013, owner decision 2026-10-21);

ARC-MAGIC-027 (RE2, O9): the original's saving throw reads the stored Magick resistance without effects, so Resist Magick does not affect its saving throws — this is a bug of the game; owner decision D6c (2026-11-11), ARC-MAGIC-033: the saving throw, the repeated resistance of the bonds and the AI's failure-chance predictor read the Magick resistance with the changes of effects (`resistmagic`) on the hero and NPCs in both modes, without a switch.

The hero's cast in the viewer (ARC-MAGIC-015) passes these rules, as does the NPC cast through the AI host (ARC-WORLD-102) and item spells (ARC-MAGIC-020, ARC-UI-031); the hero's slots are charged from the hero's stack in the session (ARC-WORLD-066, `HeroCellSource`); a device in a container pays with the container's slots in Steamwoven (switch AMA5, ARC-TECHNOLOGY-009, `ContainerCellSource` (test seam)), in Original the search does not find the stack;

a check without "apply" charges nothing in both modes (CCA1 decided by the owner 2026-10-21).

Dispel runs (ARC-MAGIC-034), and the anti-magic shell, full reflection and the other spell flags are written by the ObjFlag and EnvFlag components (ARC-DEV-358, ARC-MAGIC-1146).

Evidence: `SpellResistanceRulesTests`, smoke stage `cast`.

## Left

None.

The payment of a device in a container is a rule mode switch (AMA5).

## Documents

[slot source](../../world/charge-cell-runtime.md), [devices](../../world/tech-devices-runtime.md), [per-target stage](../../world/spell-target-stage.md), [resistance and saving throw](../../world/spell-resistance-runtime.md), [invocation check](../../world/spell-invocation-runtime.md), [Magick research](../../research/magic-core-evidence.md), [Technology research](../../research/technology-evidence.md), [Magick implementation plan](../../research/magic-implementation-plan.md)
