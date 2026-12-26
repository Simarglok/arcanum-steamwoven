# [FR-SOCIAL-001](../story-social-ai.md#fr-social-001) — NPC reaction to the PC

Status: Implemented

## Implemented

Reaction from the base, the race table, beauty, reputations and PC effects, seven categories, deltas, the conversation slot, PC hits (checked against the exe); `RE`, `ME`, insult and dialog quests in the viewer, the conversation slot is opened and closed by every conversation (ARC-WORLD-043); the hover window shows the NPC's reaction (ARC-UI-109);

an armed Fate Point "forced good reaction" raises the reaction to 100 and is spent when a conversation starts (ARC-WORLD-054, `BeginReactionConversation`).

The Fate Point window arms a point (ARC-UI-1112), and the conversation, barter and the loyalty step read the NPC's own base, race, aloof and monstrous facts as the AI does (ARC-AI-5567, `AreaReactionFacts`), and an NPC the hero mind-controls reacts at 50 or more and does not change (ARC-AI-5608).

A talk with an NPC that is kill-on-sight toward the hero ends at its start with the race line (ARC-AI-5477).

Evidence: `ReactionRulesTests`, `ReactionStateTests`, `AreaReactionConversationTests`, `AreaHostileConversationTests`.

## Left

None.

## Documents

[NPC reaction](../../world/npc-reaction-runtime.md), [research](../../research/npc-reaction-reputation-evidence.md)
