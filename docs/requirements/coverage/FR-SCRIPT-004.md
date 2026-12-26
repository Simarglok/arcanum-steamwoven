# [FR-SCRIPT-004](../story-social-ai.md#fr-script-004) — Quest states and the story journal

Status: Implemented

## Implemented

Quest states and rumors in the session, dialog `QU`/`RU`/`RQ`, the dialog conditions `qu`/`qa`/`qb` read the hero's quest state from the same journal (ARC-DEV-180), experience for completion, the journal on `L`: the original's book with seven tabs (rumors and quests, ARC-UI-008, ARC-UI-074; reputations, background, blessings and curses, keys, kills and injuries, ARC-UI-079..082);

script actions for quest state, rumor, map mark and reputation and the condition "quest state" are admitted (set S13, ARC-SCRIPT-019).

ARC-SCRIPT-1165 (E5-c, [SQ1–SQ14](../../research/ledger/scripts.md#story-and-time-commands-arc-script-1165-e5-c)): scripts also read the quest's game-wide state and a PC's rumors (known, quelled), set the game-wide state (4 or 6 only, final), quell a rumor, give the experience of a quest level and a fate point, and undo a botched quest (set S34).

Alignment for a quest (ARC-SCRIPT-2956, item-script move ARC-SCRIPT-5100), the quest giver's reaction in scripts (ARC-SCRIPT-5099, an NPC attachee of the shown map; the item host passes no giver) and the quest sound (the viewer, on completion) are applied; the global quest state condition and action are admitted (set S34, ARC-SCRIPT-1165, E5-c).

Evidence: `LogbookStateTests`, `AreaQuestGiverReactionScriptTests`.

## Left

None.

Whether every installed quest can be completed is checked by [#4341](https://github.com/Simarglok/arcanum-steamwoven/issues/4341).

## Documents

[Story domain of the session](../../world/game-session-runtime.md#story-domain), [journal](../../rendering/terrain-viewer.md#logbook-arc-ui-008)
