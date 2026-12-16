# ARC-SCRIPT-4600 dialog triage: Vollinger recruitment (#4586) and final lines with a transfer (#2981)

Evidence record for the owner's Ctrl+B report of 2026-12-13 12:21:02 (#4586), read together with #2981 on one
diagnostic pass. Identifier-only: script, record, response and node numbers; no original text, saves or
screenshots (the reports stay in the main checkout's ignored `artifacts/packages/macos/reports/`).
Production fixes are not part of this task.

## Inputs, build and limits

| | |
| --- | --- |
| Reports | `2026-12-13_12-21-02` (the log of the talk, 08:20:04 to 08:21:00 UTC), `2026-12-13_12-17-35` (save used for the replay, 3.5 minutes before the talk) |
| Build of the reports | Steamwoven alpha, main `a03c5fac95`, Steamwoven rules, map `arcanum1-024-fixed` |
| Triage checkout | main `a16557c9e` |
| Data | retail 1.0.7.4 installed game (`DAT_ROOT`), read-only |
| Probe | `tests/Arcanum.TerrainViewer.Tests/DialogTriage4600RealDataTests.cs` (opt-in `RealData`; needs `DAT_ROOT` and `ARC_REPORT_ROOT`); the census `DialogFinalLineCensusRealDataTests` (`DAT_ROOT`) |

Replay method: as in [the 4601 triage](dialog-triage-4601.md): the quest kit loads the report's `slot0000.json`
through the real quick load, with invented world, module and clock ids. Differences from the owner's run: the
save is from before the talk, so 600 frames let Virgil walk to the hero (13 tiles away in the save; the script
looks for Virgil among everyone in the vicinity); the replies of the control without Virgil use the same save
with the follower list emptied; #2981 starts the node with a scripted dialog start, without the reaction
condition that leads to Vollinger's node 230 (`re -20`). The kit replays dialog start, offers and replies, not
mouse input. The generated greeting and price lines are random, so the owner's path is matched by nodes and the
logged NPC lines, not by every bark; the probe uses the shortest path to the same offer.

```sh
DAT_ROOT=/Applications/Arcanum ARC_REPORT_ROOT=<main checkout>/artifacts/packages/macos/reports \
  ./arcanum run --kind dotnet -- dotnet test tests/Arcanum.TerrainViewer.Tests \
  --filter "FullyQualifiedName~DialogTriage4600RealDataTests" -v q --nologo --logger "console;verbosity=minimal"
```

Result on the triage checkout: 4 of 4 pass (they assert that checkout's behaviour). Since ARC-SCRIPT-4639 the two refused
join asserts expect the refusal line and the one reply that leads to node 137; the refusal routine and its override are
read in [ledger RF1-RF3](ledger/social.md#refused-join-arc-script-4639) (0x413A90 reaches 0x418870 through the line picker
0x418780, not directly).

## Map: source issue to classification

| Source | First divergent node | Classification | Confidence | Canonical fix issue |
| --- | --- | --- | --- | --- |
| #4586 Vollinger's offer | script 1650 node 121, reply 122 (`jo 0 129`): the join is refused (level rule) and our dialog stops at a `JoinRefused` frontier | independent cause, reconstruction slip in the handling of a refusal; the refusal itself is original behaviour | high (log, replay and executable agree) | #4639 (new) |
| #2981 final lines with a transfer (4 replies) | reply offer: blocked `TargetUnsupported` on record 246 (`jo`) or 256 (`fl`) | independent cause, reconstruction gap | high for the block, medium-high for the original's outcome (export read, no oracle run) | #2981 (reused) |

**The two do not share a cause.** #4586 never reaches record 246: the owner's replies go from node 109 through
Virgil's interruption to node 121, and replies 234 and 237 (node 230, offered only after `re -20` replies) are
not on the path. Both involve a `jo`, which is the only link.

## #4586: trace

Owner's run (log of `12-21-02`) and replay agree:

| Time UTC | Step | Party |
| --- | --- | --- |
| 08:20:04 | talk with Vollinger (1650), node 1 | Virgil (1324) following |
| to 08:20:31 | replies to node 109, the offer | unchanged |
| 08:20:31 | reply 110 (`pa 6409`: Virgil in the party; response -11) returns to the script at line 11 | unchanged |
| 08:20:31 | script 1650 lines 11 to 14: over everyone in the vicinity, the critter named 6409 gets dialog script 1651 and it is called: Virgil, node 1 (**interruption**) | unchanged |
| 08:20:57 | Virgil's replies 3 then 14 (replay); the Virgil talk returns, Virgil's script 1651 resumes at line 6 and calls script 1650 line 16, which opens Vollinger's node 121 (**resumed node**) | unchanged |
| 08:21:00 | node 121 offers 122 (`jo 0 129`, response 137) and 123 (`lf2 1, fl 127`, leave); the owner's reply ends `phase=AtFrontier effects=1` | unchanged |

The replay asserts both replies: 122 ends `AtFrontier turns=1 effects=1` (the one effect is the recorded rejected
join), 123 ends normally with `turns=2 effects=1`. The owner's close line has `AtFrontier turns=1 effects=1`, which
identifies the choice as 122; the log does not print the reply.

Refusal: `FollowConsent.LowLevel`. The hero is level 8 with charisma 8 and a follower limit of 2 and one
follower (Virgil), so neither the limit nor Virgil's presence is the reason.

**Controlled path without the interruption** (follower list empty): node 109 offers reply 111 (`pa -6409`,
`jo 0 129`, response 137) instead of 110; it is refused with the same frontier and reason at node 109. The
interruption changes only which reply carries the join (node 109 or node 121), not the join's prerequisites
(party size differs, but the level check comes before the follower limit).

### What the original does with a refused join

Read from the exports, F0, not run in the oracle:

- Action `jo X Y` (0x415BA0, case 0xF) calls the follow check 0x4AD950. X other than 0 skips the follower-limit
  checks and marks the follower forced. The check order: already led by this PC, accept; then (PC persuasion
  below 3) another leader's charisma; the forced mark; reaction; alignment; level (reason 7); and, with X = 0, the
  limit (reasons 6 and 5).
- Success: the join, then node Y is built; the reply's own response is skipped (0x413130).
- Refusal (0x413A90): a random line of the generated dialog file for the reason (level: 2900 to 2999; a per-NPC
  override tried first through 0x418870, **not read**) is shown, the reply list becomes exactly one generic reply
  (600 to 699, 0x4182D0) with the clicked reply's response kind and target, and no message window opens. Y is not
  used; continuing leads to the clicked reply's response (137 here, `lf2 1`).
- The rest of the action string runs after success or refusal.

So in the original this offer also refuses a level 8 hero, but the talk goes on: a refusal line, one reply, then
node 137. Our engine plans the refusal as an unsupported result and closes the window, which is the report.
The exact level gate value is taken from our existing follow rules (`FollowConsentRules`), not re-read here.

## #2981: final lines whose Player record holds a transfer

| Reply | Script, node | Condition on offer | Record | Record's action | Replay |
| --- | --- | --- | --- | --- | --- |
| 234 (IQ 5) | 1650 node 230 | `re -5, fl 246` | 246 (Player) | `jo 0 298` | blocked `TargetUnsupported`, source 246 |
| 237 (IQ -4) | 1650 node 230 | `re -5, fl 246` | 246 | `jo 0 298` | blocked, source 246 |
| 195 (IQ -4) | 1110 node 190 | `fl 256` after quest writes | 256 (Player) | `fl 206` | blocked, source 256 |
| 196 (IQ -4) | 1110 node 190 | `fl 256` (`lf9 1`) | 256 | `fl 206` | not replayed (the census pins the same record) |

The census test still reports 14 final lines naming a Player record, 4 of them refused (these four).

Original (F0, `fl`: 0x415BA0 case 3, 0x413A30, builder 0x416840): the builder runs the Player record's action
first and writes the record's own text afterwards, then the case sets the final-line state.

- `jo 0 298` inside record 246: the join is checked and performed if accepted (node 298 is built and its action
  runs, then its line and replies are overwritten or unused); refused, the refusal line is overwritten too. The
  shown line is record 246's text in both cases and the dialog ends. There is no refusal message.
- `fl 206` inside record 256: node 206 is built and its action runs, the shown line is record 256's text.
- One exception read but not reached by these records: for a record whose text starts with `g:`, the builder writes a
  generated line (0x419260) instead of the record text.
- Unread: the record lookup 0x416AB0 (whether record 246's text pointer survives the nested load, inferred yes)
  and the screen side of the final-line state (inferred: the dialog ends on the next click).

Fixed by ARC-SCRIPT-2981 ([FLM4](ledger/scripts.md#final-line-to-a-node-the-dlg-lacks-arc-script-2790)): the second reading confirms the outcome above and
adds that the voice id left is the nested node's (not modelled).

The Stringy Pete cases are kept as their own acceptance coverage: they need a nested `fl`, the Vollinger records
a nested `jo`.

## Handoffs

| Cause | Issue | Fix, components, regression | Dependencies |
| --- | --- | --- | --- |
| Refused join ends the talk | #4639 (new) | refusal line, one reply with the clicked reply's response, rest of the string runs; `Arcanum.Scripting`, `Arcanum.World`, viewer; synthetic tests and the flipped opt-in asserts | none |
| Player-record final line with a nested transfer | #2981 (reused) | run the record's action with `jo`/`fl` inside a final line, record text shown, nested node change discarded, dialog ends; `Arcanum.Scripting`; synthetic tests, the census split 14/0 and the flipped `Final_lines_with_a_transfer_in_the_record_are_blocked` | the nested refused `jo` of 246 shows no refusal, so it does not need #4639 |

#4586 is proposed as a duplicate of #4639 once the coordinator has moved its repro there. No source issue is
closed by this PR. Unresolved: whether the owner can recruit Vollinger at all before gaining levels is the
level rule, not a defect; the next check, if the owner doubts it, is the oracle on 0x4AD950 with this save's
stats.
