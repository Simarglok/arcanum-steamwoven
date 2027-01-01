# A talk refused at its start leaves the hidden hero hidden (ARC-WORLD-6945)

Read in the decompiled export (0x567460, 0x412FD0, 0x416840, 0x419260, 0x45EDE0, 0x45EE30); nothing was run. It completes [ST4](skills.md) and [DSH1, DSH2](social.md). Both rule modes, no switch, no save schema change.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6945-1 | who is uncovered by a talk (0x567460) | After 0x412FD0 returns, state 4 says the line, ends the reaction conversation (0x413280) and returns. The level-3 interrupt of the hero, his turn and the uncovering of both sides (0x45EDE0, 0x45EE30 with its level-5 interrupts) stand behind that return, so they happen only for a talk that opens. Ours uncovered both sides in the reaction conversation's begin, before the hostile answer. Now `AreaConversationHost.Open` asks `EndConcealmentForDialog` after the conversation's start, and not when that ended on the NPC's last line. | Project fault, fixed |
| R6945-2 | which starts end in state 4 | The hostile answer (0x412FD0), and the first node's greeting (0x419260 inside 0x414E60): the generated lines of its slots 1 to 4 (bad company, an invisible, elemental or polymorphed hero; not from an NPC of social class 2; [RG4](social.md)), a slot that only floats a line ([RG3](social.md)), and an `fl` in the first node's own action string (0x415BA0, called from 0x416840). All of them leave everybody hidden. | Original; ours the same but for the last: our grammar takes no `fl` in an NPC node's action, so that talk stops at a frontier and uncovers. No installed dialog has one: all 5,211 filled action fields of NPC nodes read whole in our grammar (`DialogCodeCensusRealDataTests`, 2027-01-01) |
| R6945-3 | the order at a talk that opens | The first node is walked inside 0x412FD0, so its action string runs while both sides are still hidden, and the uncovering follows. Ours follows that order now. In the original this shows for an action that changes the concealment: an NPC that joins there (`jo`) joins hidden and stands up with the hero's tree. Our grammar takes no `jo` in an NPC node's action. | Original; ours the same order |

What the hostile NPC does afterwards is its own: it attacks when it notices the hidden hero, not because the talk uncovered him. A script's talk, a talk the NPC asks for and a resumed one pass the same start.
Barter and a companion's order open no reaction conversation of their own.

Checks: `AreaHostileConversationTests` (hero, follower and speaker; no interrupt told), `StealthStateTests`, and on the installed data `QuestScenarioHostileTalkRealDataTests` (the giver of quest 1157 in the Thieves Cave, a sneaking hero of four races).
