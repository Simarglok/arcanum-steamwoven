# Function audit V2, party, reaction and reputation slice 3 (ARC-RES-6889)

Source: V2 of the [function audit plan](../function-audit-plan.md#5-recommendation), issue
[#6889](https://github.com/Simarglok/arcanum-steamwoven/issues/6889), slice 3 of the ranking
[`triage/v2-party.csv`](../../verification/triage/v2-party.csv) that ARC-RES-6887 made: the 12 rows with the lowest scores (2 and 3), tables that
load and lines that are spoken. The question is that of the [characters slices](ARC-RES-6848.md): does the registry's reason name every
difference, and is each one deliberate? Classes: **N** network or multiplayer branch, **S** a session bound or policy, **H** done by a host or another method,
**A** a detail with no effect on state, **G** a gap. The rows serve the party, reaction and reputation groups of the coverage matrix (FR-SOCIAL) and the
spoken lines of FR-DIALOG-003; no requirement changes its status.

**Readings**, 2026-12-31. One fresh agent read the four F1 rows in the exports of the retail 1.0.7.4 executable (not their `names/` folder), with the
can-speak test 0x4AD800 and the line picker 0x418780 behind them, and saw no registry reason, ledger row or code (method step 6). The other eight hold
two independent readings already and were not read again: the table names the ledger rows. Then each function was compared with today's code, and the
installed files, dialogs, scripts and placed NPCs were counted (`DAT_ROOT`, numbers only, with a throw-away test).

| ID | Function (address) | Readings of the original 1.0.7.4 | Steamwoven against the original, verdict |
| --- | --- | --- | --- |
| R6889-1 | AI init (0x4A8320) | Not read again: [AP1 and AP6](npc-ai.md#ai-parameters-and-follow-consent-arc-data-033), two readers. | `AiParameterTable.FillBase`: the same start at entry 0, positional fill, separators and number scan. A file that cannot be read or parsed is a typed failure (S); the two other values are other AI state (H). Installed: 41 rows, 17 numbers each. The module's file has one row, 100, with 14 numbers; the last three stay 0 in both. F2; partial |
| R6889-2 | reputation module load (0x4C1620) | Not read again: [RP1](social.md#reputations-arc-world-044), two readers. | `ReputationTable.Load`: the same order and the same skips. A fresh table for each load, and a file that is no MES refused (S). Installed: all six files are there. F2; partial |
| R6889-3 | reputation table parse (0x4C1730) | Not read again: [RP2](social.md#reputations-arc-world-044), two readers. | `ReputationTable.Parse`: the same scan. A number past 32 bits is refused, a short effect keeps 0 (S). Installed: 76 records, all in 1000 to 1999, 93 effects, at most five to a record, none short; the parse never stops. F2; partial |
| R6889-4 | leave farewell line (0x4133B0) | Not read again: [OL13](social.md#companion-orders-and-loyalty-arc-res-064), two readers, and [RG12](social.md#reputation-greetings-arc-world-058). | `CompanionOrderRules.Farewell`: reaction 40 or less takes 1900 to 1999, above it 2000 to 2099; Steamwoven the other way round (switch `FarewellRangesSwapped`). Test, file and pick by the host (H), see below; refused line: A1. F2; partial |
| R6889-5 | follower leave refusal line (0x413A90) | The second reading agrees with the [first](census-triage-a.md#executable-triage-of-0x40-0x41-arc-res-117) and [RF2](social.md#refused-join-arc-script-4639): can-speak flag 1, seven reasons, seven ranges. It adds: any other value gives an empty line without a draw (the trainer action passes 34 and overwrites the text at once with its own line, 6200 to 6399); the hit and the loyalty step can pass 1, 2, 3, 4 and 7 only, as the follower limit is not tested there; the caller sets the jilted mark first. | `CompanionLoyaltyRules.RefusalLines`: the same table. The hit, the loyalty step and the dialog say it (H); the dialog without the can-speak test, its partner is talking (A). **G1**, closed by ARC-AI-6890: under an NPC leader the listener was the hero, now it is that leader. Refused line: A1. F1 to F2; partial |
| R6889-6 | follower acknowledgement line (0x413BE0) | The second reading agrees with the first: flag 1, 2100 to 2199. It adds the callers: seven places of the order handler (wait, follow, move, stay close, spread out, walk here, back off) and **four** dialog actions, `su` too, which the first left out. | `CompanionOrderRules.Lines` with `AreaFollowerSpeech`: the same orders and flag (H). The four dialog actions open a window that clears the text ([WN2, WN3](scripts.md)), so the line is not composed and its draw not made (A). Refused line: A1. F1 to F2; partial |
| R6889-7 | follower cannot do line (0x413C90) | **Disagreement.** The first reading's table has the can-speak flag 1, the registry had 0. The second reading, in the code and the listing, has 0, as [TB28](ui-audio.md) has it: a fighting or fleeing follower says nothing, and the test interrupts its runs. The range 2200 to 2299 agrees. Two callers: a refused follow, whatever the reason, and a move whose goal did not start. | `CompanionOrderRules.Lines` with `AreaFollowerSpeech`: flag 0, the same two callers (H). Refused line: A1. F1 to F2; partial |
| R6889-8 | follower leader warning line (0x414290) | The second reading agrees with the first: flag 1, too good 5200, too evil 5300, low reaction 5400, any other value an empty line without a draw. One caller, the loyalty step, after the active test. | `CompanionLoyaltyRules.WarningLines` with `AreaAiHost.SayLoyaltyWarning`: the same (H). Only a hero's follower gets the mark (the two setters need a PC leader), so the hero is the right listener. No code read clears the mark at a join or a leave, so in the original a marked follower that passes to an NPC leader could warn that one; ours runs no warning step there (A). Refused line: A1. F1 to F2; partial |
| R6889-9 | reputation name (0x4C1BD0) | Not read again: [RP3](social.md#reputations-arc-world-044), two readers, and [LB18](ui-audio.md). | `ReputationTable.Name`: the same bound of 1000 and none above; decoding is the logbook's (H). Installed: 76 names for 76 records. F2; partial |
| R6889-10 | reputation greeting pick (0x4C1F80) | Not read again: [A9](social.md#reputations-arc-world-044) and [RG8](social.md#reputation-greetings-arc-world-058), two pairs of readers. | `ReputationRules.GreetingCandidates`: held order, the first effect that fits, each reputation once, nobody at a neutral reaction or for an adjustment of 0. So of several reputations none has a priority: the greeting rolls evenly among those that fit (H). F2; partial |
| R6889-11 | reputation greeting line (0x4C2100) | Not read again: A9 and RG8. | `DialogGreeting.ReputationLine`: 20 %, the pick, the file by the NPC's gender and then the hero's, raw and without voice, no race in it. No candidate, or a candidate without a line, gives the reaction line. Installed: 20 reputations with an effect have no line in any of the four files and 1001 none from a man to a man; the draw still counts them, as the original's does. F2; partial |
| R6889-12 | spoken orders table load (0x4C2C10) | Not read again: [OL3](social.md#companion-orders-and-loyalty-arc-res-064), two readers, and [BM5f](ui-audio.md). | `BroadcastKeywords.Build`: the same words and types. The presets are held by meaning (S), the multiplayer table is N, a missing file is reported (S). Installed: 18 words, each with a type; the last, `follow` again, is never reached. F2; partial |

**Which line is picked** (R6889-4 to R6889-8; 0x418780, 0x418870, `DialogGreeting.NpcLine`). Both take the speaker's own override record first, 11999 +
first / 100, without a draw: the text for the listener's gender, copied raw. Without a script, a dialog or the record, both take the `gd_npc` file by
the speaker's gender and then the listener's; race, class and wits play no part. The line is even among the entries from the first number up to
the first gap (`GeneratedLinePickSpansGaps`; Steamwoven takes the stored ones). Installed, all four files hold every one of the 14 ranges without a
gap, from 2 to 30 lines, none empty, so the "missing line" text and the draw over an empty range cannot be met and the two rule modes pick
alike. 20 placed NPCs carry an override script; all 240 records of these numbers have both texts and no name token.
The override script is read from the map's object, not from a slot a script may have written since: none of the 140 change script actions in
the installed scripts holds the number 31, the attachment point of the override.

**A1, a refused line.** When the can-speak test refuses, the original still hands an empty text to the speech display (0x568540), which turns the speaker, drops its
bubble and stores an empty one. Ours turns the speaker and leaves an earlier bubble until its time ends. Bubbles are not saved and nothing reads them (A).
The store has eight places: when other speakers hold them all, the empty bubble takes one of theirs. Met when a follower that has
just spoken is given an order it answers with silence, for example "leave" in a fight; the refusal and warning lines can meet it too, as the
can-speak test refuses states that the active test before them lets through (mute, asleep, the spell 58).

**Gap (class G) as an issue.**

- **G1** [#6890](https://github.com/Simarglok/arcanum-steamwoven/issues/6890): a follower that leaves an NPC leader says the refusal to the hero (R6889-5): the
  hero's gender and name in the line, and the turn to the hero. The upset line had the same fault (#2367). Both rule modes, by reading, not played.
  Closed by ARC-AI-6890: the line goes to the leader (`AiBarks`), and `@pcname@` of any generated follower or race line to an NPC is that NPC's not-yet-met description (`AreaConversationHost.NamesFor`), where the
  listener path had still printed the hero's name.
  A link that a script's make follow, a mind control or a summon makes is forced, and the check accepts a forced follower before it tests reaction, alignment and
  level. Two routes make an unforced one, in the original and in ours: the hero raises the dead follower ([R6497-1](ARC-COMBAT-6497.md),
  `RaisedFollowers`), or a dialog ends its wait ([NLD5](npc-ai.md)). A later step then refuses when a test has turned since, for example when the leader has come onto the follower's
  enemy list. Installed: no placed NPC stores a leader (92 of 3,792 hold the field, all empty); eight get one from their own script, three on the main map
  (script 2201) and five in the Cave of the Bangellian Scourge (30119, whose heartbeat forces the link again). So a player can meet it, rarely: raise one
  of these after its death and let its leader strike it.

Four rows move from F1 to F2: 0x413A90, 0x413BE0, 0x413C90 and 0x414290. No row became `full`.

**Not read.** What the empty bubble draws (0x4D5FE0 renders the empty text; nothing was run). The name of the spell 58 whose run silences a speaker in 0x4AD800.
