# [FR-MAGIC-004](../combat-magic-tech.md#fr-magic-004) — Casting a spell or a tech effect spends the specified resource

Status: Implemented

## Implemented

The rules of `Arcanum.Simulation.Magic` (ARC-MAGIC-003): the original's three cost formulas (during BEGIN, the UI check, the UI and AI cost; MG2) and the check before the animation (MG1), the payment plan 0x450420 — the slot charges first through the Technology port, half for creatures with the Fatigue limit, first the mana stores of worn items (MG20), a refusal at Fatigue ≤ −15, a failure after payment for sustained and indefinite ones, item charges;

the store recharge amount; the BEGIN payment condition.

Verified in the executable by two readers (PC1–PC12), three functions compared by the oracle (F3).

In the viewer the hero's cast pays with Fatigue on the release frame; a shortage shows spell.mes 600 (ARC-MAGIC-015).

The NPC cast (ARC-WORLD-089, slice I8b AI): goals 26/82 pay 4 AP and pass the check before the animation through the cast host, a refusal frees the run (0x429CD0); on a cast from an item its Magick invocation and the consumption of food or a scroll is the world's (0x4AC250, AG14).

In the viewer the AI host (ARC-WORLD-102, slice I10) casts an NPC's spell through the map's cast host: goals 26/82 pay 4 AP in the round, the release charges the BEGIN cost, the AI cost counts the mastery from the NPC's fields; NPC items are not in the AI lists yet.

The hero's cast is goals 26 and 27 of the goal table with its queue, saved with it (ARC-DEV-183, -318), and worn mana stores pay (ARC-MAGIC-2398).

Evidence: `ManaStoreStateTests`, `ManaRechargeMapTests`, smoke stage `cast`.

## Left

None.

Goals 74 and 83 are not modelled for the hero (no issue; no player action known to need them).

## Documents

[Cost and payment](../../world/spell-cost-runtime.md), [Magick research](../../research/magic-core-evidence.md), [Magick implementation plan](../../research/magic-implementation-plan.md), [cast in the viewer](../../world/spell-cast-host.md#the-viewer-arc-magic-015), [eye candy](../../world/spell-cast-host.md#eye-candy-arc-magic-017), [AI action goals](../../world/ai-action-goals.md)
