# [FR-SOCIAL-009](../story-social-ai.md#fr-social-009) — Newspaper issue queue

Status: Implemented

## Implemented

The original's issue queue in the session (ARC-DEV-230, schema 74, section `newspaper`: 25 words and a counter, a new game puts 5000 at the head of the queue; ledger NQ1–NQ5): the dialog action `np` puts an issue behind the head of the queue, the queue is saved and checked on loading.

ARC-UI-1739 (ledger NP1–NP8): the daily event (kind 27) pops the head and takes the default issue when nothing is left; the vendor's `p:` reply greets, tells the headline, lists the back issues, quotes the price and gives a printed newspaper item that the reading window reads.

ARC-SCRIPT-1764 (set S59, ledger NP9–NP12): the script action a85 `queue_newspaper` writes the queue by the same rule as `np`, and a86 `float_newspaper_headline` floats the head issue's headline over its object (operand slot 1, anomaly X9) in the dialog and use hosts (tile, sector, heartbeat, dying and combat-point scripts included).

Evidence: `NewspaperStateTests`, `NewspaperEventTests`, `AreaNewspaperConversationTests`, `AreaScriptNewspaperTests`.

## Left

None that a player notices: the first event is armed at the first event pass, not at the start, and the alternate newspaper (14092) is not handed out (no issue).

## Documents

[Dialog: `np` and `or`](../../scripting/dialog-conversation-runtime.md#newspaper-and-origin-actions-arc-dev-230), [vendor reply](../../scripting/dialog-conversation-runtime.md#newspaper-vendor-reply-arc-ui-1739), [daily event](../../world/game-event-queue-runtime.md#daily-newspaper-event-arc-ui-1739), [script actions](../../scripting/scr-dispatcher-runtime.md#newspaper-commands-arc-script-1764-set-s59)
