# [FR-PRODUCT-006](../content-product.md#fr-product-006) — Compatibility and intentional fixes are distinguished

Status: Implemented

## Implemented

Steamwoven/Original rule modes with a switch register (ARC-WORLD-023); data fixes DF1–DF3 in the viewer's conversations; the verification ledger classifies anomalies; the mode is chosen on the launcher screen and in the settings window (where it is also switched in the game), stored in the `launcher` line of `arcanum.cfg`, and every new or loaded session takes it (ARC-UI-014).

Combat, AI, spells and the line of fire read the session's rule mode (`GameRules.Combat`, `CombatAnomalyProfile`; the hero's and NPC attack, ARC-COMBAT-001).

Evidence: the rule-mode switch register and its tests ([rule modes](../../world/rule-modes.md)).

## Left

Mixes of single switches chosen by the player are deferred (after the alpha).

## Documents

[Rule modes](../../world/rule-modes.md), [data fixes](../../formats/data-fixes.md), [verification ledger](../../research/original-verification-ledger.md)
