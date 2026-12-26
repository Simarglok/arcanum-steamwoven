# [FR-SOCIAL-002](../story-social-ai.md#fr-social-002) — Reputations, origin and faction links

Status: Partial — in the viewer

## Implemented

The module's reputation table by the original's parsing rules (76 reputations, 93 effects; D1), the PC list in the session with time (snapshot 30), the sum in the NPC's reaction by its origin and faction, faction membership and faction-same for AI, dialog `RP` and the script condition 33 in the viewer (ARC-WORLD-044, checked against the exe RP1–RP8);

the greeting by reputation in a dialog: a 20 % roll, candidates by area and effect sign, a line by the NPC's and the PC's gender, an empty one means the ordinary greeting (ARC-WORLD-058, RG8).

The logbook's tab, the script actions and the dialog action `OR` are built (ARC-UI-079, ARC-SCRIPT-019, ARC-DEV-230).

A reputation that grants a faction makes the hero its member for the AI: attack on sight, help and witnesses, refusing to attack, a stray shot (ARC-AI-5461).

A guard protects an NPC of its own origin and an NPC refuses to attack one (ARC-AI-5474).

The AI's hostile reaction counts the reputation effects tied to an origin, by the dialog's own read (ARC-AI-5475).

## Left

`RP` outside 1000..1999 and a removal follow the owner's decisions of 2026-10-21.

## Documents

[Reputations](../../world/reputation-runtime.md), [greeting](../../scripting/dialog-greeting.md), [research](../../research/npc-reaction-reputation-evidence.md)
