# NPC dialog greeting

Status: **Implemented bounded component**, ARC-WORLD-058 (2026-10-21). R12 of the
[reaction study](../research/npc-reaction-reputation-evidence.md) (ARC-RES-028): an NPC node whose text is `g:` now says the
original's generated greeting in the [conversation runtime](dialog-conversation-runtime.md). It covers the order of the greeting
kinds and their slot overrides, the class, race and NPC-line generators over the
[generated dialog files](../formats/generated-dialog-files.md) (ARC-DATA-042), the NPC's own override lines, the reputation
greeting and the reaction line by category and met before. Universal: any module, any NPC.
Requirements: [FR-SOCIAL-002](../requirements/story-social-ai.md#fr-social-002) (the reputation greeting) and
[FR-DIALOG-003](../requirements/story-social-ai.md#fr-dialog-003) (generated NPC lines). The NPC markers `i:`, `m:` and `r:`
are the conversation runtime's; where they stay frontiers: [Not ready](#not-ready).

## Evidence

The retail 1.0.7.4 `Arcanum.exe`, read statically in two rounds by two independent readers each
([ledger "Reputation greetings"](../research/ledger/social.md#reputation-greetings-arc-world-058), RG1–RG12,
anomaly GD-A1; the files: [GD1–GD5](../research/ledger/data.md#generated-dialog-files-arc-data-042)). Local data:
the opt-in census below (counts only).

## Components

| Assembly | API | Original |
| --- | --- | --- |
| Arcanum.Simulation | `ReputationRules.GreetingCandidates(held, catalog, origin, faction, category)` | 0x4C1F80: the reputations a greeting may name (the pick is the caller's) |
| Arcanum.Scripting | `IDialogGreetingPort` (`DialogConversationPorts.Greeting`), `DialogGreetingFacts`, `DialogGreetingStates`, `DialogGreetingSources`, `DialogLineOrigin` (`DialogNpcLine.Origin`), `DialogRuleProfile` | 0x416840, 0x419260, 0x418480, 0x4185F0, 0x418780, 0x418870, 0x4C2100 |
| Arcanum.Session | `GameRules.Dialog` (the dialog profile of the mode, composed as every domain profile; no state, no schema) | — |
| AREA viewer Core | `AreaGreeting` (the port over the session and one speaker), `AreaGreetingTexts` (the texts of the module) | — |

## Behaviour

A `g:` node (the marker is case-insensitive, read from the record text whatever the PC's gender) runs its actions first,
then greets (RG1). Without a greeting port the node stays an `UnsupportedGeneratedText` frontier, as before.

**Slots** (RG2). The text after `g:` sets up to ten slots: `N 0` switches slot N off, `N M` continues at node M when slot N's
state holds, `N fl M` says node M as a floating line and ends. The parse is the original's (`DialogGreeting.ParseSlots`),
including its quirks: only a lowercase `fl` floats, an `f` without `l` ends the parse, an index without a value takes the
next entry's index as its value. An index of 10 or more is ignored (the original writes past its arrays; no-crash rule, both
settings). The nodes the slots name are planned with the `g:` node, before its actions: a missing node or a reply fails it
(`MissingTarget`, `WrongTargetRole`), a node that is itself a greeting or cannot run here stops it at a frontier, even when
its slot would never fire (the original follows a slot only when it fires; project policy, no installed slot text is
affected). The step's turn and effect budgets reserve one more turn and the largest slot node's action.

**Order** (RG4). The first kind whose state holds speaks:

| Slot | State (`DialogGreetingStates`) | Line |
| --- | --- | --- |
| 0 | `NpcDown`: the NPC's hit points are 0 or below | NPC lines 1500..1599 |
| — | `NpcSurrendered` (no slot can change it) | NPC lines 3000..3099, override 12029 |
| 1 | `BadAssociates`: a summoned party member that is no familiar or animal | class 18000, ends the talk unless the NPC's social class is 2 |
| 2 | `PcInvisible` | class 22000, ends as slot 1 |
| 3 | `PcElementalBody` | class 19000, ends as slot 1 |
| 4 | `PcPolymorphed` | class 20000, ends as slot 1 |
| 6 | `PcShrunk` | race 6000 |
| 7 | `PcArtCodeZero`: the code of the PC's art is 0 | class 16000 |
| 8 | `PcArtCodeSeven`: that code is 7 | class 17000 |
| 9 | always | off: no line (the line keeps this conversation's previous one, RG11); a node: RG3 |
| — | the reputation greeting (below) | |
| — | the reaction line | love 11000 met / 8000 not met; amiable, courteous 12000 / 9000; neutral 13000 / 10000 (class groups); suspicious, dislike 4000 / 2000; hatred 5000 / 3000 (race groups) |

Slot 5 is never read. A slot whose state holds and that names a node continues there as an ordinary node (its actions, its
line, its replies) or, floating, runs that node's actions, says its line and ends the talk (`DialogEndKind.NpcFinalLine`). A
line that does not end the talk keeps the `g:` node's replies.

**Generators** (RG6). A class line reads `gd_cls_*` from the group plus 50 × the NPC's social class, a dumb NPC
`gd_cls_dumb_*` from the group; a race line `gd_rce_*` from the group plus 50 × k (k = 0 for the PC's own race, else the PC's
race + 1), a dumb NPC `gd_rce_dumb_*`; an NPC line `gd_npc_*` in its range. The file is the NPC's gender to the PC's
(`GeneratedDialogFiles.NpcLineFile`). Each first tries the NPC's **override line** (RG7: 9999 + group / 1000, 10999 + group / 1000,
11999 + first / 100) in the DLG of the script at the NPC's point 31; an override line is raw (no name substitution) and has
its record's voice. A generated line has `@pcname@` and `@npcname@` substituted and any other `@…@` token dropped, and no voice.

**Line pick** (GD5, GD-A1; `DialogRuleProfile.GeneratedLinePickSpansGaps`, D8 switch, owner decision 2026-10-21, option a):

| Setting | Pick |
| --- | --- |
| Steamwoven (default) | uniformly among the entries stored in the range; none gives no line (`DialogLineOriginKind.Empty`) |
| Original | the range's first number plus a uniform roll from 0 to the run length less one (−1 or 0 without a first entry); a number the file lacks shows the project's text `[missing generated line N in mes\<file>.mes]` (`MissingLine`); the original shows its own static error message with the same number and path (RG9) |

A file the module lacks says nothing in both settings (the original exits the program).

**Reputation greeting** (RG8). A roll of 1..100, made even without reputations; at most 20, the candidates
(`ReputationRules.GreetingCandidates` over the PC's reputations, the NPC's origin and faction and its reaction category) and,
when there is one, a uniform pick among them. The line is the reputation's entry of `mes/game_rp_npc_{m2m,m2f,f2f,f2m}.mes` by
the NPC's gender then the PC's, raw and without voice. No candidate, a missing or an empty entry gives the reaction line.

**Rolls.** The port's rolls (`DialogGreetingRoll.Line`, `ReputationChance`, `ReputationPick`); a value outside its bounds or
a refused roll fails the conversation (`InvalidQueryResult`). The viewer rolls the session's labelled generator
(`dialog.greeting.line`, `dialog.greeting.reputation`, `dialog.greeting.pick`), so a restore replays the same greetings.
Since ARC-SCRIPT-043 the same port also gives the phrases of generated Player options
([generated phrases](dialog-conversation-runtime.md#generated-phrases-arc-script-043)): their roll is `DialogGreetingRoll.Phrase`
(`dialog.phrase.line`), and `DialogGreetingFacts.NpcLedByPc` (the viewer: the speaker follows the PC) chooses the barter phrase.

## AREA viewer

`AreaConversationHost` passes an `AreaGreeting` in every conversation once the module's texts load
(`AreaGreetingTexts.Load` over the script content's stack, at the host's first conversation); otherwise `g:` stays a frontier.

| Fact | Source |
| --- | --- |
| NPC gender, race | the NPC's stored base stats 26 and 27 with what a spell wrote (`AreaWrittenCritterFields.Read`); the original reads the effective stats (RG6), which differ only under an effect on them |
| NPC dumb | its effective intelligence now, 4 or less (0x45FC00 through 0x4B0490; `AreaWrittenCritterFields.Intelligence`, ARC-SCRIPT-6947): the stored or written value, a follower's advancement record over it, under the effect list (the session's, else the map data's, which holds the race's effect), clamped at the end. Every class and race line asks it: greeting, bark, a companion's comment |
| NPC social class | its NPC field 0x128 |
| PC gender and race | the conversation's PC (the session hero, else the diagnostic profile) |
| category, met before | the speaker's effective reaction (`ReactionRules.Category`) and the session's met before |
| `NpcDown` | the session's dead test (`GameSessionOwner.QueryNpcDeadByLife`, 0x45D8D0, ledger [LR12](../research/ledger/world.md)): the life record, and without one the map's data; a maximum that fell to or under the damage, by poison for example, counts too. The time of a death is not asked, because a raise keeps it. An unconscious NPC has hit points left and is not down |
| `NpcSurrendered` | the NPC's danger state is surrender (0x4AF210; ARC-SCRIPT-6390) |
| `BadAssociates` | the test the scripts' condition 11 asks too (0x45F460, `AreaUseScriptHost.HasBadAssociates` of the shown map, ledger CS12): anybody of the PC's follower tree with the summoned spell flag 0x4000, without the familiar's NPC flag 0x8000, the animal critter flag 0x8 and the object flags 0x102. A follower the host cannot read, and a talk without a use host of its map, count as none |
| `PcInvisible`, `PcElementalBody`, `PcPolymorphed`, `PcShrunk` | the PC's spell flags (field 0x14) as the session has them: 0x1, 0x3C, 0x20000, 0x80000. Who cast the spell is not asked |
| `PcArtCodeZero`, `PcArtCodeSeven` | the armour part of the art the PC is shown with (0x504030 of its current art, `AreaHeroWearArt.ArmorPart`): the worn body armour's, 0 without one and in a monster body, 7 the barbarian's armour. An armour whose facts do not read is neither |
| origin, faction | the NPC's fields 0x123 and 0x124 (`AreaConversationHost.Scope`) |
| override dialog | the DLG of the script at the NPC's point 31 (`ScriptContent.Dialog`, with the session's data-fix rules) |

**Which talks the states end** (ARC-SCRIPT-6903; `AreaGreeting.PlayerStates`, both rule modes). The builder asks nothing about who the NPC is, so
a merchant, a quest giver, a companion whose node says `g:` and a talk a script starts at such a node are treated alike; only the NPC's own node
decides, by its slot text. Before the player's states come `NpcDown` (a dead spirit speaks its own line) and the surrendered NPC. Of the 246 installed `g:` nodes
234 leave slots 1, 2 and 3 to the generated line, which ends the talk unless the NPC's social class is 2; 11 name a node for them (scripts 1061,
1067, 1068, 1072, 1079, 1087 with two nodes, 1096, 1108, 1115 and 1305) and one switches them off (1456). Slot 4: 241, 5 (two of them as a floating
line) and none. A talk whose node is no `g:` node asks for none of the states, and a quest that needs an NPC of the first kind waits until the creature is
gone or the spell has ended, as in the original. The generic greeting (below) of an NPC that follows the PC has slots 1 to 8 off.

A summoned creature that follows a companion counts too: the test walks the whole tree 0x441260 ([R6898-5](../research/ledger/ARC-AI-6898.md)).

The voice of an override line is its record's (`AreaConversationStart.VoiceIdentity`); generated and reputation lines are
silent.

## Generic greeting (ARC-DEV-324)

A talk request whose dialog point ran default (a dead NPC whose script file lacks the death-speech flag 0x8, an NPC with no dialog script, a
`run default` script) shows the **generic greeting** (0x57CC70 → 0x5681C0 → 0x4132A0, [GT220–GT222](../architecture/goal-table.md#the-b24-read-of-the-executable-arc-dev-304),
[SU20](../research/ledger/npc-ai.md)): the same builder (RG4) over the slot text at 0x5A0A60 (`DialogGenericGreeting.DefaultSlotText`, slots 1..8 off),
said as a floating line over the NPC; no dialog window opens (the slot text is passed only for an NPC whose chain of leaders ends at the PC, 0x45DDA0, `DialogGreetingFacts.NpcChainEndsAtPc`: a follower of the PC, or of a companion at any depth; any other NPC has every slot on). A corpse says an NPC line 1500..1599 (its own override record 12014 first), a
surrendered NPC 3000..3099, any other NPC the reputation greeting or its reaction line. `DialogGenericGreeting.Say` returns the line (or
`NoLine`, `FactsUnknown`, `Failed`); `AreaConversationHost` queues it on `AreaScriptHost.TakeFloats` and the viewer floats it. It has no voice, as in the original.
The flight of a surrendered NPC in 0x57CC70 is the network game's alone (R6938-12). The barter phrase and the directions ask the direct leader (0x45DE00, `NpcLedByPc`) instead, so a follower of a companion is a stranger to them, as in the original. The can-speak refusal of 0x4132A0
is built (ARC-SCRIPT-4156): the empty line replaces the bubble and turns an idle NPC.

**An NPC without a dialog script** (ARC-SCRIPT-6390). The original's click builds the talk goal for every living NPC, whatever scripts it has (0x54ED30, GT115), so the hero
walks up and the NPC says this greeting. `AreaGreeters` (`AreaConversationHost.Greeters`) holds these NPCs, listed when the pointer or a click first asks for one, each with a
dialog state of its own. They are not in `AreaConversationHost.Speakers`: what a script or a scripted dialog start answers about an NPC does not depend on whom the player has pointed at. A script's own talk
with such an NPC (ARC-SCRIPT-6421) lists it as a speaker until the host is replaced (`AreaConversationHost.ScriptedTalker`); a click on it still finds the greeter. When a change script gave the NPC a dialog script since it was loaded, the click runs it as that listed speaker (ARC-SCRIPT-6449, [R6449](../research/ledger/ARC-SCRIPT-6449.md)). The start is refused when it can come to an `lf` or `lc` (`DialogSlotUse`). The
refusals are the can-speak test's (asleep, mute, stunned, unconscious: the empty line; combat focus or flight too); a body is looted as before. The original has no test for an animal or a
monster. A monster speaks in both modes; an animal without a dialog script speaks under Original only (`DialogRuleProfile.AnimalsGreetInWords`).
Census of the placed NPCs of the installed maps (`GreeterCensusRealDataTests`, opt-in): 3792 NPCs, 27 of them monster generators, 808 with a dialog script; the other 2957 become talk targets
(449 people, 1510 monsters, 940 animals, 36 undead, 22 machines), under Steamwoven 2017.

## Census

Installed original (`DAT_ROOT`, opt-in `DialogGreetingRealDataTests`, counts only):

- 246 `g:` nodes in 215 DLGs; 13 carry slot texts, none switches slot 9 off, none has an index of 10 or more, no FL reply targets a `g:` node.
- 503 override-range records in 21 DLGs; none holds `@`.
- The four reputation greeting files hold the same 70 entries, each a reputation of the table; 27, 28, 28 and 27 are not empty.
- Every reaction-line block (social classes 0..10, PC races 0..7, the dumb files) holds an entry in all four gender pairs.
- Every installed `g:` node started with neutral, unmet facts: 57 say a generated reaction line and one continues at its
  slot-9 node in both settings; the rest stop at their own actions or replies under the census's minimal ports, none at the greeting.

AREA map census (`AreaMapConversationOriginalTests`, `DAT_ROOT`): the 35 conversations of the 34 interiors that stopped at a
`g:` greeting now greet; 19 offer replies (9 before) and 17 end (7 before); the other 25 stop later at an operation not admitted yet.

## Tests

- `Arcanum.Simulation.Tests/Reputation/ReputationRulesTests`: the candidates by scope, sign and category, held order, once each.
- `Arcanum.Scripting.Tests/Dialog/DialogGreetingTests`: the slot parse, every reaction cell with the offsets, the files by
  gender and dumbness, the gap pick in both settings, override lines, names, the order of the states with the end rule,
  jump and floating slots (slot 9 too), slot 9 off, the reputation greeting, the order of action and greeting, the slot
  nodes' turn and effect reservation, replies whose target is a greeting, failures and frontiers.
- `Arcanum.Scripting.Tests/Dialog/DialogGreetingRealDataTests`: the census above.
- `Arcanum.TerrainViewer.Tests/AreaGreetingTests`: the facts from the fields, the override script, candidates, rolls, rules,
  the text load and the voice of override and generated lines (the host's lazy load and its rebind are covered by the map census); `AreaMapConversationOriginalTests`: the map census.
- `Arcanum.World.Tests/GreetingPlayerStates6903Tests`: each state of the player through a talk, its line, whether it ends, the order, social class 2, a node with its slots off, a familiar, an
  animal and a companion. `DialogGreetingRealDataTests`: what the installed nodes do with slots 1 to 8. `Arcanum.Presentation.Tests/QuestScenarioGreetingStates6903RealDataTests`: a townsman of Shrouded Hills
  and the creatures the installed summonings make. The greeter part of the smoke stage `map`: the armour part is the drawn body's, and an invisible hero gets his line.
- `Arcanum.World.Tests/GreetingOfTheDead6912Tests`: the line of the dead for one killed and for a body of the map's data, at a `g:` node and as the generic greeting; a raised one and an unconscious one
  greet like the living. `Arcanum.Presentation.Tests/QuestScenarioGreetingOfTheDead6912RealDataTests`: the same for the townsmen of Shrouded Hills and the bodies of the Black Mountain Clan mines.
- `Arcanum.Session.Tests/RuleModeTests`: the dialog profile of each mode.

## Not ready

- The NPC markers `i:`, `m:` and `r:` are built, with cases that stay `UnsupportedGeneratedText` frontiers: see the
  [NPC price and rumor lines](dialog-conversation-runtime.md#npc-price-and-rumor-lines-arc-script-1535) and the
  [insulted line](dialog-conversation-runtime.md#insult-line-arc-script-1505).
- What the dialog start (0x412FD0) and the generic greeting (0x4132A0) leave out is in their [registry](../verification/functions.csv) rows.
- Floating lines are shown in the conversation panel with the conversation's end, not as speech over the NPC.
- The PC option files (`gd_pc*`, `gd_cls_pc*`), the story files (`gd_sto_*`) and the broadcast lines (0x4133B0) have no consumer.
- The logbook's reputation tab (FR-SOCIAL-008) is a later logbook task (owner decision 2026-10-21: greetings first).
