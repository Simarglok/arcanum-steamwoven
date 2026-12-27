# [FR-CHAR-019](../characters-skills.md#fr-char-019) — Skill application check

Status: Partial — in the viewer

## Implemented

The shared skill check for all 16 skills is implemented and checked in the exe (ARC-SKILLS-003: effectiveness, opposition, difficulty from explicit facts, critical chances, forced success, fate, gambling stake; SC1–SC17, effectiveness at F3 through the oracle); the attack and dodge checks in the hero's attack go through it (ARC-COMBAT-005), as do healing with a healing item (ARC-SKILLS-005, in the viewer "use on self" in the inventory window, and since ARC-UI-1127 a heal kit aimed at another critter with the item cursor), lock picking with lockpicks (ARC-SKILLS-006, in the viewer "Pick a lock" in the inventory window and a press on the door or a container, ARC-UI-1127), repair of one's own item (ARC-SKILLS-007, in the viewer "Repair" in the inventory window), stealth (ARC-SKILLS-008, in the viewer "Prowl" in the palette), pick pocket (ARC-SKILLS-010, in the viewer "Pick pocket" in the palette and the theft window; an NPC thief's attempt — ARC-DEV-246; saving the hero's attempt — ARC-DEV-321), healing with an item on behalf of an NPC in the AI skill goal (ARC-WORLD-109, AK3: the healing handler does not check "player"), and an NPC as the user of lock picking and Disarm Traps (ARC-COMBAT-1776, PL4, PL5, SP3, SC12, SC14: its own skill, no local-PC term, no fate; session `PickLockByNpc` and `RollNpcDisarmTrap`, the AI host's pick-locks attempt);

ARC-COMBAT-1777 (Follower Skills slice 2, ledger PL5, SP3, OH4, the chooser 0x4C9050): with the Follower Skills option on (default on) and no Ctrl key held, the hero's lockpick use on a door, window or container and the skill bar's Disarm Traps press go to the follower with the strictly best effectiveness minus difficulty (`SkillCheckRules.Score`, `GameSessionOwner.QueryPickLockScore` and `QueryDisarmScore`, `FollowerSkillRules.Choose`, `AreaAiHost.ChooseSkillUser`), the hero scored first and ties keeping the earlier;

the hand-over line (4700..4799) floats over it; a lock pick is the follower's own skill goal with its own lockpicks, a disarm its roll at once (the hero's press pays the 4 action points); unit tests and the `disarm` smoke's hand-over step. followers of followers, the left and right Ctrl keys, the PC's first lockpicks as the score's item, the follower's goal 40 and its device in its own pack (ARC-COMBAT-1878);

the witnesses are built (ARC-AI-2084); haggle sets prices and the Expert/Master thresholds in the barter window (ARC-UI-050).

Gambling is built (ARC-UI-1740), a follower with the better score picks or disarms for the hero (ARC-COMBAT-1777), and NPCs attempt the skills too (ARC-AI-1854, -2622 to -2625).

An NPC's and a companion's body plays its own skill clip when it heals or uses another skill (the effect on the clip's action frame) and after a pick pocket that did not succeed (ARC-AI-5754, [R5754-1 to R5754-7](../../research/ledger/ARC-AI-5754.md)).

## Left

The hero's body plays the skill animation after a pick pocket that did not succeed, the one case found in the original (ARC-SKILLS-5753, [R5753-1 to R5753-8](../../research/ledger/ARC-SKILLS-5753.md)). As read, healing, lockpicks, an item used on a target, a pickup, disarming and repair have no body animation of the hero in the original: no gap.

An NPC's timed lock pick has no loops on its body; nothing in the installed game starts one ([#6283](https://github.com/Simarglok/arcanum-steamwoven/issues/6283)).

An NPC's heal with an item through goal 40 is not built; nothing in the installed game reaches it ([#6328](https://github.com/Simarglok/arcanum-steamwoven/issues/6328)).

## Documents

[Skill check](../../world/skill-check-runtime.md), [healing](../../world/heal-runtime.md), [skills](../../research/skills-evidence.md), [pick pocket](../../world/pick-pocket-runtime.md), skills task plan (S9–S15)
