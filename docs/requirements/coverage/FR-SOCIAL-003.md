# [FR-SOCIAL-003](../story-social-ai.md#fr-social-003) — Conditions for an NPC joining the group

Status: Implemented

## Implemented

Consent check by the exe and the AI parameter table of any NPC (ARC-DATA-033); joining the session's group; Virgil joins outdoors, any NPC with follow data — in map mode (ARC-WORLD-037).

The PC side of the follow check is the session hero with `--hero` (Charisma with effects, level, alignment, Persuasion training, companion limit; ARC-WORLD-067); without a hero — a marked diagnostic profile.

ARC-WORLD-1840: an NPC leads followers as in the original (the session's NPC-led followers beside the hero's party, saved in schema 102; a join under one leader leaves the other; the AI host's leader, chain and follower queries answer NPC leaders, and an NPC-led follower follows its leader); mind control and summons under an NPC caster join under that caster (ARC-MAGIC-1841), and script action 21 makes an NPC follow another NPC in the heartbeat, dying and thrown item scripts (ARC-SCRIPT-1842).

ARC-WORLD-1864: the session's PC-leader sites read the chain up to the hero (danger enemy and team add, peace head, turn order, kill award).

ARC-WORLD-2119 adds the follow check of an NPC-led follower (the link's forced bit, the other leader's charisma), the NO_ATTACK orders over the hero's follower tree, the drop trap and ammunition gates, the spell party and the script stop on the chain, and a merchant an NPC leads gets no substitute container.

ARC-WORLD-2116: the AI host's catch-up moves an NPC led through another leader onto the hero, a follower of an NPC waits outside its leader's array and keeps the leader (timer, expiry, forced unwait), and the host tells the followers of any leader.

ARC-WORLD-2127: the wait timer reads the NPC leader's charisma and Persuasion, and the unforced unwait of such a follower runs the follow check against that leader twice (the unwait and its join).

ARC-WORLD-2148: the dialog's UW of such a speaker first runs the follow check with the hero as the player (the leader's charisma against the hero's), and the host reads an NPC's alignment in the follow checks through the stat getter with effects.

ARC-WORLD-2118 (0x4D3760, 0x45EE30, 0x45DE90, 0x45E040): the followers of a companion travel with the hero when the viewer can move them (created critters, critters of the companion group; ARC-WORLD-2132: map NPCs a companion leads get a body template of their map row, are group companions the group drives toward their NPC leader, and arrive with a placement edit; ARC-WORLD-2161: one whose follow facts or home row do not read is carried by placement edits alone, as a visitor, instead of staying behind; ARC-WORLD-2177: one the scene draws nothing for is an undrawn companion of the group, so it follows its leader on the destination), and the hero's concealment (toggle, attack, join, leave, save) covers the whole follower tree.

ARC-WORLD-2130: an NPC-led follower runs the original's loyalty step in the host (the follow check against its NPC leader, an unforced leave with the leader's charisma, JILTED and the refusal line, said to that leader, ARC-AI-6890); a leader of another map gives no step (NOT READY).

An NPC leader's charisma is ARC-WORLD-2117;

ARC-WORLD-2135: the dialog join of an NPC-led NPC carries the leader's charisma into the follow check (the AI host reads it; a leader this host cannot read still refuses the facts).

ARC-WORLD-2144: the AI host reads the mind-control controller record of an NPC (the parent of the spell run that sets the flag and holds it, exe 0x459040): the NPC-led follow check accepts a controller equal to the leader, an unforced leave of a controlled NPC is refused; the hero-led path still passes none (#2543).

ARC-AI-2155: the AI host's hostility facts (kill-on-sight and good-follower alignment, target-choice and morale levels) and the NPC-led follow check read an NPC's level and alignment through the stat getter, effects included (the hero's level and alignment read its effect list too, ARC-AI-2750).

ARC-SCRIPT-4639: a refused dialog join is explained by the NPC's line of the reason and the talk goes on.

ARC-WORLD-2543: the hero-led loyalty step, hit check, orders and wait facts read the mind-control controller record (accepted for the hero as controller or a chain to it; any record refuses an unforced leave); the dialog's own facts still pass false (Found (open): #5233).

Evidence: `PartyStateTests`, `VirgilPartyTests`, `DialogPartyTests`, smoke stage `follower-home`.

## Left

None in a game with a hero; only the diagnostic start without `--hero` uses a stand-in character.

## Documents

[Group](../../world/party-runtime.md), [AI parameters](../../world/ai-parameters.md), [companions in map mode](../../rendering/area-map-mode.md#companions-arc-world-037) ARC-WORLD-5233 (0x4AD950, 0x4AA7A0, NLD8, NLD3): the dialog's own follow facts (join and unwait of a speaker) and its wait timer read the mind-control record through the AI host as the loop does; a mind-controlled speaker gets no timer.
