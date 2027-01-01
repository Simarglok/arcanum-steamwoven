# Stealth runtime (ARC-SKILLS-008)

Status: **Implemented bounded component**, ARC-SKILLS-008 (2026-10-21), task S12 of the skills plan:
the concealment toggle of the hero and its followers (saved), the prowling margin an observer's sight or hearing check uses, and
the stealth gait. The awareness functions take the margin as an input ([AI awareness](ai-awareness.md), ARC-WORLD-078, slice I2); their callers come with slice I4 and later. Rules: `StealthRules` in
[`Arcanum.Simulation.Skills`](../../src/Arcanum.Simulation/Skills/StealthRules.cs); session:
[`GameSessionStealth.cs`](../../src/Arcanum.Session/Skills/GameSessionStealth.cs); viewer: the palette's **Prowl (stealth) on/off**.
Snapshot schema 35. Requirements: [FR-AI-002](../requirements/story-social-ai.md#fr-ai-002) (perception and stealth),
[FR-CHAR-019](../requirements/characters-skills.md#fr-char-019) (a skill used).

## Evidence

- The retail 1.0.7.4 `Arcanum.exe`, read statically per the [original executable check](../research/original-executable-check.md)
  by two independent readers: rows ST1–ST6 of the [verification ledger](../research/ledger/skills.md#stealth-arc-skills-008).
  They agree on every row (ST1's hotkey refusal of a stunned or paralysed PC was read by one reader only). One rule-mode switch, for a body without a crouch ART (below).
- Sight, hearing and the margin's terms: [AW1–AW12](../research/ledger/npc-ai.md#npc-ai-awareness-arc-res-056).

## Rules

| Rule | Behaviour (original) | API |
| --- | --- | --- |
| Toggle (ST1) | The hero's concealment turns to the opposite and every follower in the follower list takes the new state; a waiting NPC has left that list and is not touched (HK2); no check, action points, fate or experience; refused for a dead or unconscious hero. | `ToggleHeroConcealment` |
| No crouch ART (ST1, R6478-3) | Original: a critter whose body has no crouch ART (a dog, an automaton, a hero in the shape of an animal), or none for the weapon and shield it shows, keeps its flag clear, able to act or not, each of the group asked for itself; a hero without one does not start to sneak while its followers do. Steamwoven conceals it (`MissingCrouchArtPreventsConcealment`, [rule modes](rule-modes.md)). | `AskCrouchArt`, answered by the AI host for the body the critter has now |
| Join, leave (ST2) | A new or unwaited follower takes the hero's state; one that leaves (dismissed or by loyalty) or begins waiting (the wait is a leave, ARC-COMBAT-4116) loses it, a waiter with its follower tree. A wait that runs out writes nothing (ARC-COMBAT-4126). | `JoinParty`, `ForceJoinParty`, `UnwaitParty`, `LeaveParty` |
| End (ST4) | A dialog that opens ends the hero's (with its followers') and that NPC's; a talk that ends at its start on the NPC's last line (an enemy's answer, a refusing greeting) ends nobody's ([R6945-1](../research/ledger/ARC-WORLD-6945.md)); an attack on the hero or on an NPC the hero leads (following or waiting) ends the hero's and the follower list's, even when it misses; a waiting victim's stays, and so does an attacker outside the victim's party (the hero attacking its own follower is in it and loses its own). Nothing else ends it (not a map change or a load). | `EndConcealmentForDialog`, `AttackCritter` |
| Gait (ST3) | Below expert the stealth walk and no run; an expert the ordinary walk and no run; a master runs while it has fatigue. | `StealthRules.Gait` |
| Margin (AW4, ST5) | Per observer at each check: `clamp(E − D, 0, 100)` of the shared check's prowling effectiveness (opposed by the observer's perception) and difficulty (sight or hearing); the observer's perception falls by `P × M / 100`. 0 while the hero is not concealed. | `HeroProwlingMargin`, `StealthRules.Margin`, `PerceptionAfterMargin`; the AI host asks it for each sight and hearing check of a hero ([AI awareness](ai-awareness.md), ARC-AI-1518); the session adds the hero's carried light and worn armour's silent-move adjustments |

## Snapshot schema 35

`"concealment":{"hero":bool,"npcs":[entity]}`: the hero's flag (false without a hero) and its concealed followers in strictly
ascending ordinal order. The decoder refuses a missing or unknown field, a repeated or unordered entity (`NotCanonical`); Restore
refuses the hero's flag without a hero and a concealed NPC without a hero (`InvalidConcealment`). It asks for no party link (ARC-COMBAT-4126): a leader handle
cleared without a leave keeps the bit on a critter nobody leads. At most 8,192 NPCs are concealed
(`SessionConcealmentState.MaxNpcs`, ARC-COMBAT-4129), far above the party's 64 records: the session adds no NPC to a full set, and
the decoder and Restore refuse a longer list (`BudgetExceeded`). Schema
34 is refused, not migrated ([game session](game-session-runtime.md#snapshot-schema-62)).

## Viewer

The palette's **Prowl (stealth) on/off** stands for the original's skill-bar prowling button and toggles the session hero's
concealment. While the hero is concealed, its steps follow the stealth gait: a run becomes a walk unless the hero is a master of
prowling with fatigue left; the movement status names it. Since ARC-RENDER-2539 a concealed hero below prowling expert steps the stealth walk
(`MovementGait.Sneak`, the gait function 0x42EDC0): the step is timed at the stealth rate (10 frames per second at Speed 8, research L6) and drawn with
the stealth ART (animation 3, `ActorDiagnosticAction.Sneak`; a body without it draws the walk), a run wanted is ignored, an expert walks, a master
runs while fatigue is left. The AI host gives a concealed follower or NPC below expert the same step (`AiExecutorRules.Sneaks`), drawn with the weapon and shield it shows (#6340). While it shows the crouch it neither enters nor leaves combat mode, and a step ends the crouch (0x4B3F80, 0x42E9B0; #6435). Standing, the hero, a companion or an NPC
that is concealed is drawn in the crouch (animation 5) with the weapon and shield it shows; a body without that ART stands ([R6478-1..R6478-4](../research/ledger/ARC-RENDER-6478.md)).

## Boundaries (NOT READY)

- The observers: the AI host's sight and hearing checks ask `HeroProwlingMargin` for a concealed hero (ARC-AI-1518, so the target scan, witnesses and the unseen master prowler rule see it); a concealed follower asks `NpcProwlingMargin` (ARC-AI-1560: its own prowling level and training from the sheet the session levelled it to, its own light and worn armour's silent-move terms, its blindness and crippled limbs; not the local PC's effectiveness) and carries the concealed and master-prowler facts (the original's 0x45EDE0 takes any critter); worn armour's silent-move adjustments are saved since schema 106 (ARC-AI-1578; a save of schema 105 or older restores them as 0, because the older save held none); the examine lines (ST6)
  and script condition 51 are not wired.
- Not modelled: the hotkey's refusal of a stunned or paralysed PC (ST1, one reader only), the stealth gait of a follower the AI host does not hold, summoned NPCs created concealed (ST2), the right-click and goal
  54 ends (ST4), NPC attacks on the hero (no NPC attack path yet), the 2 action points per step in a turn-based round and the light
  avoidance of the path search (ST3), the shadow (ST6), the multiplayer records.

## Checks

`tests/Arcanum.Simulation.Tests/Skills/StealthRulesTests.cs`, `tests/Arcanum.Session.Tests/StealthStateTests.cs` (toggle with
followers, join, unwait and leave, a waiting follower, dialog and attack ends (a miss, a stranger victim), the snapshot and its checks, the margin, refusals), the restore tests' schema
34 rows, the viewer self-test (the prowl toggle and the stealth gait) and the native smoke (`ARC-SKILLS-008 native-smoke prowl PASS`).
