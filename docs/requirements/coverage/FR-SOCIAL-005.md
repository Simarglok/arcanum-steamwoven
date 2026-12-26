# [FR-SOCIAL-005](../story-social-ai.md#fr-social-005) — Waiting, return and companion loyalty

Status: Implemented

## Implemented

Waiting with a saved leader, return `UW`, leaving and jilted (ARC-WORLD-013); a waiting companion stands in place, its cell is in the session; a companion staying on another map can be talked to there, with the same dialog state of its home map and the same group port (ARC-WORLD-048).

Wait timer and loyalty per the exe (ARC-WORLD-045, OL17–OL26): a wait event on the NPC's map with a duration by field 300 and a persuasion step, expiry with the reaction `2 × (Charisma − 20)` and jilted, cancellation on leaving the wait and on death; marks from a drop of the leader's reaction and a change of alignment, the loyalty step with leaving (lines 1600–2999 by reason) and a warning (5200–5499), snapshot of schema 27.

Viewer: a step on the companion's AI tick (250 + 4750 × d / 30 ms) only without a live follow target, expiry and the step in the `ARC-WORLD-045` journal and on the HUD by range numbers.

The loyalty step, the wait timer (Persuasion tier, Charisma cutoff 20) and the leave ban (Charisma ≥ 20) read the session hero (ARC-WORLD-067); dialog `AL` writes the hero's alignment; a former companion who went to another map returns home when it is opened, the teleport mark and the arrival cell are stored in the session (ARC-DEV-351, schema 86), the session accounts for the death of a companion carried over from another map (ARC-DEV-328).

The dialog action `wa` on an NPC outside the party is a refusal (there is no waiting NPC without a party, ARC-DEV-195; for a companion `wa` works, the "wait" order exists since ARC-WORLD-046); the loyalty step's warning line (5200–5499) is floated over an active follower through `AreaAiHost.SayLoyaltyWarning` as well as shown on the HUD (ARC-AI-1685).

Evidence: `CompanionLoyaltyRulesTests`, `CompanionLoyaltyStateTests`, `AreaCompanionLoyaltyTests`, smoke stage `follower-home`.

## Left

None.

## Documents

[Group](../../world/party-runtime.md), [timer and loyalty](../../world/party-runtime.md#wait-timer-and-loyalty-arc-world-045), [following](../../world/companion-follow-runtime.md), [Orders and loyalty](../../research/companion-orders-loyalty-evidence.md), [companions in map mode](../../rendering/area-map-mode.md#companions-arc-world-037)
