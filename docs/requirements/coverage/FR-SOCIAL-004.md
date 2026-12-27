# [FR-SOCIAL-004](../story-social-ai.md#fr-social-004) — Companion control and command distance

Status: Partial — in the viewer

## Implemented

Out-of-combat orders per the exe (ARC-WORLD-046, OL1–OL16): one session entry point for all companions of the array within 10 cells (Chebyshev) or one from the portrait; leave (forced, a farewell by reaction), waiting with the ARC-WORLD-045 timer, "follow" (follow check, confirmation or "can't", the state does not change), "move over", stay close / spread out, come here;

lines as gd_npc ranges.

Typed orders (ARC-UI-2305): Enter opens the bottom strip's order line (bar mode 7), the text goes through the keywords of the player's `broadcast.mes` to the follower it names or to all with `#`; an unconscious or sleeping hero's text is first transformed by the sleeping speech filter (ARC-WORLD-2310).

Combat orders through the same entry point (ARC-WORLD-091, slice I9, FO1–FO19): "attack" (host target, filter of the own group outside combat mode, removal of the attack ban, the ordered attack event and the companion rule: target capture or a complaint with −5 to the reaction toward the hero), "back/stop" (confirmation and ending the attack), "curse" (leave without compulsion, an insult and the hero's attack event for the host);

one AI pass for each companion after an order, if the host is given.

Decisions D1–D4 are separate rule switches (owner decision of 2026-10-21: Steamwoven fixes, Original keeps the original).

Viewer: F1–F6 with the cell under the cursor, a portrait strip with the companion's order menu, "come here" targets and the spread-out step.

Follow distances, stopping, step and run are checked (ARC-RES-024, ARC-RES-066); combat orders, the attack ban flag, the AI pass after an order and the cleanup after combat were read in the exe (ARC-RES-067, FO1–FO17).

Orders read the session hero as the PC side (ARC-WORLD-067).

Out of combat a companion walks through living creatures, as in the exe: its approach builds a path with flag 0x10, the steps pass the PC, other companions and NPCs; in Original mode, in front of a creature at the end of a segment it stops and builds the path again (ARC-WORLD-075, LR10–LR11).

The hero's companions fight in the viewer (ARC-WORLD-115, host I9): the AI host drives their ticks, passes and targets, every attack event is reported to the companions of the attacker and the victim (the companion rule: joining by the reaction to the attack, capture, complaint), steps go through the companion's own walk, following only in the state NONE.

Out of danger a companion with a healing item heals the wounded hero with the healing skill through goals 33/34 and the session (ARC-WORLD-116, HI1–HI2).

Viewer orders go through the AI host (ARC-WORLD-117): the target of an attack order is the highlighted object (F2 — the hovered one at the release, whatever set it: the pointer, a follower's portrait or a maintain slot, [R6319](../../research/ledger/ARC-UI-6319.md), the portrait menu — the object of the next press), the companion's combat facts and the world of the attack event are the host's, after an order each companion gets an AI pass, the "back" interruption comes before the pass, as in the exe.

ARC-WORLD-119: free (released and cursed) companions are driven by the host as ordinary NPCs without a leader, leaving the party removes the departed one's run (FO20), the attack event of a curse is executed by the host before the AI pass.

Portrait strip: the right button opens the order menu, the left one — a conversation (ARC-DEV-280, B33; stage `companion-click`, ARC-DEV-263); the health and fatigue bars on the portraits are also read after the main map window changes, by the record around the companion's cell (ARC-DEV-337, B52), the fatigue bar is checked against the exe (ARC-DEV-360);

the hero's companions are drawn on the town map (ARC-UI-093).

The typed order line sends every order, the curse word included (ARC-UI-2305, -2310), companions comment in combat (ARC-AI-1527, -1639), the menu's Inventory and Character Sheet rows open the follower's windows, the panel scrolls past six, and spread out and move over are goal 69 (ARC-SCRIPT-1421, -1423).

Evidence: smoke stages `companion-click`, `please-move`, `follower-far`, `AreaFollowerMenuTextsTests`.

## Left

Nothing known of the attack order; the hero's own blow on an object does not call the followers to it ([#6341](https://github.com/Simarglok/arcanum-steamwoven/issues/6341)).

## Documents

[Companion orders](../../world/companion-orders-runtime.md), [Companions in combat](../../world/ai-followers.md), [Companion research](../../research/companion-follow-evidence.md), [Orders and loyalty](../../research/companion-orders-loyalty-evidence.md), [AI action execution](../../research/npc-ai-execution.md#5-following)
