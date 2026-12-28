# [FR-AI-003](../story-social-ai.md#fr-ai-003) — Doors and portals as NPC interaction

Status: Partial — in the viewer

## Implemented

Since ARC-DEV-209 (MIG14 S3) an NPC walking through a closed door opens it with the same goals 11 → 12 → 70 as the hero (GT49), and pays 2 action points in a round if it is the current participant; a refusal in the attempt ends the turn.

Since ARC-AI-4169 (both rule modes, ledger [DN1-DN3](../../research/ledger/world.md#npc-walks-through-doors-arc-ai-4169)) a free NPC plans and walks through every door but an always locked, jammed or held one, an NPC whose AI row denies portals meets closed ones as walls, and a follower walks over the live doors as the hero does and opens them on its way.

Since ARC-AI-4170 the hero's own click on a locked, not always locked door from inside a building opens it as the original does (LV2, LV4), in both rule modes.

A free NPC's own key items (and its leader's and followers') open an always locked door as the original's key search does (ARC-AI-4171, [census](../../research/ledger/world.md#a-free-npcs-keys-at-an-always-locked-portal-arc-ai-4171)); the census saw starting placements only. A follower of the hero walks through the doors the party's keys open, its own included (ARC-WORLD-5755).

Guards near a portal or container see or hear an attack, a pick or a lock spell on it and react (0x4AEE50, ARC-AI-2084, ledger [GW1-GW8](../../research/ledger/npc-ai.md#guard-witnesses-built-arc-ai-2084)); the hero's or a follower's spell damage on a portal, container or scenery calls them too, a damage of 0 on an object that stays whole included (ARC-AI-2112, ARC-AI-2123, ledger [GW10](../../research/ledger/npc-ai.md#guard-witnesses-built-arc-ai-2084)); script, burn and trap damage never does in the original (no attacker).

An NPC jumps a window as its body allows, a calm one under Steamwoven only when no door leads there or the way by it burns ([R5777](../../research/ledger/ARC-AI-5777.md), [#6364](https://github.com/Simarglok/arcanum-steamwoven/issues/6364)).

## Left

Key rings are not read ([#6249](https://github.com/Simarglok/arcanum-steamwoven/issues/6249), FR-ITEM-004).

## Documents

[Dispatcher research](../../research/scr-event-dispatcher.md)
