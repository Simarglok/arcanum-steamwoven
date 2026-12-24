# PC reputation runtime

Status: **Implemented bounded component**, ARC-WORLD-044 (2026-10-21). Slice 4 of the
[reaction research](../research/npc-reaction-reputation-evidence.md#proposed-implementation-slices-project-policy-not-accepted)
(ARC-RES-028): the module's reputation table (Data), the reputation rules (Simulation), the PC's reputation list in the
[game session](game-session-runtime.md) (snapshot schema 30), the dialog `RP` condition and action, the script condition
"has reputation" and the reputation term of the [NPC reaction](npc-reaction-runtime.md). Requirements:
[FR-SOCIAL-002](../requirements/story-social-ai.md#fr-social-002) and
[FR-SOCIAL-001](../requirements/story-social-ai.md#fr-social-001). The reputation greeting is ARC-WORLD-058
([dialog greeting](../scripting/dialog-greeting.md)); the logbook's reputation tab and the AI consumers are not part of it
([Not ready](#not-ready)).

## Evidence

The retail 1.0.7.4 `Arcanum.exe`, read statically by two independent readers that saw only the questions
([ledger "Reputations"](../research/ledger/social.md#reputations-arc-world-044), RP1–RP8, RM1, A9); they agree
on every row. Local data: the opt-in census below (counts only).

## Table (`Arcanum.Data.Reputations.ReputationTable`)

`ReputationTable.Load(ContentStack)` reads, from each file's winner at module load:

1. `rules\gamerep.mes`, entries 1000..1999 by number (an absent entry is skipped; other numbers are never read). Each
   entry is split on commas, empty pieces skipped. The first piece holds three faction numbers, each further piece one
   effect: adjustment, origin, faction (0 = any), up to five; more are ignored. The numbers are scanned as the original does:
   `atoi`, then before each further number skip spaces (the space character only) and a run of digits, `+` and `-`; so a
   trailing space reads a last 0 and a tab stalls the scan (a number is read again). An effect with fewer than three numbers
   keeps 0 for the rest and counts. An entry whose first piece ends before its third faction number stops the table there:
   it is kept with the numbers already read (`Complete` false) and `Aborted` names it. Every effect keeps the origin and
   faction it is written with, signed or not (decision D1).
2. `mes\gamereplog.mes`, the logbook names (`Name(number)`, numbers ≥ 1000), only when the table did not stop.
3. `mes\game_rp_npc_{m2m,m2f,f2f,f2m}.mes`, the greeting files, only when the names file exists; a missing one is skipped.
   The [dialog greeting](../scripting/dialog-greeting.md) reads them (ARC-WORLD-058).

No `gamerep.mes` gives an empty table without names and greetings. A file that cannot be read or parsed as MES refuses the
whole load (`ReadFailed`, `ParseFailed`), and so does a number beyond 32 bits (`OutOfRange`; the original would wrap):
project policy. The original never clears its 1000 records between module loads; one table here is one load.

Installed original (`DAT_ROOT`, opt-in `ReputationTableTests` RealData): 76 reputations, 93 effects, none stopped, 5 with a
membership faction, all 76 named, all four greeting files (ARC-RES-028 L1, L2).

## Rules (`Arcanum.Simulation.Reputation`)

| API | Behaviour |
| --- | --- |
| `ReputationCatalog.Create(definitions)` | The session's view of a table; null for a number outside 1000..1999, a repeat, more than three factions or five effects, or an adjustment beyond ±1,000,000 (project bounds). |
| `ReputationRules.ReactionSum(held, catalog, origin, faction)` | 0x4C1AC0: every effect of every held reputation whose origin is 0 or the NPC's and whose faction is 0 or the NPC's adds its adjustment; all stack. A number without a record adds nothing. |
| `ReputationRules.GrantsFaction(held, catalog, faction)` | 0x4C21E0: never for faction 0; else when one of a held reputation's three factions is it. |
| `ReputationRules.FactionSame(a, b, pcReputations, catalog)` | 0x45D110 over `FactionMember(Id, IsPc, Faction, Leader, PcLeader)`: two PCs never; a PC and a non-PC when the non-PC's PC leader is that PC or its non-zero faction is granted by the PC's reputations; two non-PCs when they share a non-null PC leader, one leads the other, they share a non-null leader, or they have the same non-zero faction. Single PC: the PC side reads the session PC's list. The AI slices consume this one function. |
| `ReputationRules.OriginSame(a, b)` | 0x45D320: equal and non-zero. |
| `ReputationRules.GreetingCandidates(held, catalog, origin, faction, category)` | 0x4C1F80 (ARC-WORLD-058): in held order, each held reputation with an effect in the NPC's scope (origin and faction 0 or the NPC's) whose adjustment is negative for a category above neutral or positive for one below; once each. The [greeting](../scripting/dialog-greeting.md) picks one uniformly. |

## Session domain (`Arcanum.Session`)

The story domain holds the PC's reputations in the order gained, each with the game time it was first gained
(`SessionReputation`), as the original's two PC fields do. The table is data: `GameSessionDescriptor.Reputations` and
`GameSessionRestoreOptions.Reputations` (never saved; without one a held reputation has no effect).

| API | Behaviour |
| --- | --- |
| `HeroHasReputation(n)` | 0x4C1CB0: whether the PC holds `n`; a number outside 1000..1999 is never held. |
| `AddReputation(version, n)` | 0x4C1D20: appends `n` at the current game time; held already: NoChange (the first time stays). |
| `RemoveReputation(version, n)` | 0x4C1E10: removes `n`, the later entries move up with their times; not held: NoChange. |
| `QueryReputations()` | 0x4C1C30: the list in order with times (the logbook's order). |
| `QueryReputationReaction(origin, faction)`, `HeroGrantedFaction(faction)`, `HeldReputations()` | The rules above over the session's list and table. |
| `QueryHeroReactionFacts(origin, faction)` | The hero's reaction facts with the reputation sum for that NPC; the parameterless form is origin 0, faction 0. A sum beyond ±1,000,000 makes every reaction query and change refuse the facts. |

Refusals in order: the number (`InvalidReputation` outside 1000..1999), the version (`StaleVersion`), then NoChange, then
the revision capacity. One revision per change. No record budget beyond the range: the list holds at most 1000 numbers.

## Rule modes and anomalies

| Ledger ID | Original | Steamwoven | Switch |
| --- | --- | --- | --- |
| A5 | any number is stored (and read outside the table) | only 1000..1999 are admitted; a dialog `RP` action outside is skipped (`ReputationRangePolicy.Skip`, recorded as `Skipped`, the dialog goes on), a condition on it is "not held" | none: owner decision 2026-10-21 (option b), skip in both settings; `ReputationRangePolicy.Refuse` remains a host option, unused |
| RM1 | removal copies entry 2·i into i (original bug) | a correct shift in both settings | none: owner decision 2026-10-21 (option a) |
| A9 | the greeting pick returns the reputation's own number | the same (ARC-WORLD-058, ledger RG8) | reconstruction slip of the earlier reading |

## Snapshot schema 30

`story.reputations`: `[{"reputation":1001,"timestampMs":54000000}, …]` in the order gained. The codec refuses a number
outside 1000..1999 (`OutOfRange`), a repeated number or a time below the previous entry's (`NotCanonical`), more than 1000
entries; restore refuses a time after the saved clock (`InvalidSnapshot`). **Migration decision: none.** Schemas 1..29 are
refused, so a quick save of schema 29 loads as written by an incompatible version.

## Dialog and scripts

- `IDialogReputationPort` (Scripting) admits `RP n` as a Player condition and as an action of either side (without the port
  `RP` stays unadmitted): the condition holds n for n > 0 and lacks −n for n ≤ 0; the action adds n or removes −n (0x4150D0,
  0x415BA0). `SessionDialogReputationPort` binds it to the session; a reputation already held or not held is applied with no
  change, and the receipt of a skipped number is `DialogCommandAttemptOutcome.Skipped`.
- The AREA viewer passes the port in every conversation; the SCR condition 33 (`AreaUseScriptHost.HasReputation`) is
  `IsPc(obj) && HeroHasReputation(n)` (SG5).
- The viewer's dialog reaction reads the PC's facts per speaker with the speaker's origin and faction (its NPC fields
  0x123 and 0x124, slots 80 and 81; `AreaConversationHost.Scope`), so a held reputation's effects reach the right NPCs; the
  diagnostic PC without a hero reads the same sum. The viewer loads the module's table when it creates the area session
  (`AreaReputations.Load`, `ARC-WORLD-044 reputations status=… detail=…` in the log); a quick load keeps it.

## Faction membership in the AI (ARC-AI-5461)

The same-faction test 0x45D110 has six call sites in five functions, and the grant 0x4C21E0 is called only by it (read in the
exports, one reading, 2026-12-23). `AreaAiHost.FactionSame` answers it for every decision; the hero and an NPC are of one
faction when the NPC's player leader is the hero or a held reputation grants the NPC's faction now (a script's set faction
included). Two NPCs never ask the hero's reputations, the hero's companions included.

| Original | Decision | With the hero a member |
| --- | --- | --- |
| kill-on-sight 0x4AE120 (scan 0x4AB460, dialog reply 0x413130) | an NPC with the kill-on-sight flag attacks one of another faction | spares the hero for this reason; a bad reaction or the alignment gap still turns it on the hero |
| protect 0x4AE3A0 (kill-on-sight's guard reason, witnesses 0x4A9F10) | whom an NPC helps | helps the hero who is attacked, or who attacks an outsider; the victim's side is asked first, so a member still defends another member against the hero |
| protect in the grenade check 0x4AC910 | whom a thrower spares | in the Steamwoven setting also the hero (the original asks NPCs only) |
| protect in the scan's ally help (0x4AB460) and in avenging (0x4AE450) | whose side the scanner takes | asks about an NPC, never the hero |
| upset 0x4ADCC0 (scan, followers 0x4A9C00) | whom an NPC refuses to attack | does not join an ally's or its leader's fight against the hero |
| attack event 0x4A9650, accidental only | a stray hit between one faction | the hero's stray shot writes no last attacker and the NPC answers with neither an attack nor flight (its reaction toward the hero still falls by 10); a deliberate attack always does |
| kill notification 0x4AA1B0 | the dead NPC's side backs off | never asks the hero |

Guards of a door or a chest (0x4AEE50), fleeing and target validity (0x4AB990) do not ask it. Gaining
or losing a reputation (0x4C1D20, 0x4C1E10) touches no fight: a running focus on the hero stays, the next question reads the
new list. In the Original setting two NPCs without a leader count as one party (HS9), so there a leaderless member does not
join through the scan.

Installed (opt-in `ReputationFactionCensusRealDataTests`): five reputations grant a faction (1024: 7, 1068 and 1073: 51,
1070: 53, 1071: 54). Placed NPCs of these factions: two of 7 on the main map and three of 53 in one map, all with the
kill-on-sight flag, one of 51 without it, none of 54 (one prototype).

The hostile check at a dialog's start asks the same answer (ARC-AI-5477,
[DSH1](../research/ledger/social.md#hostile-answer-at-the-dialog-start-arc-ai-5477)). Open: followers told of a stray hit
([#5476](https://github.com/Simarglok/arcanum-steamwoven/issues/5476)).

## Origin in the AI (ARC-AI-5474)

`AreaAiHost.Find` gives the hostility rules each NPC's origin (the getter 0x45D290: field 0x123 of an NPC, 0 of the hero): the one a
dialog's `or` wrote (`npc.origin`, found by the NPC on any map), else its data's (`CombatNpcFields.Origin`). Origin-same
(0x45D320) is asked by two functions, in both rule modes alike:

| Original | Decision | With one origin |
| --- | --- | --- |
| protect 0x4AE3A0, only a guard (social class 5) as the protector, after the faction test | whom a guard helps: the scan's ally help and avenging, kill-on-sight's guard reason, witnesses 0x4A9F10, the grenade check 0x4AC910 | the guard fights the one who attacks its townsman; it asks the victim's side first, then the attacker's, so it also joins a townsman's attack on an outsider, the hero included; it throws no grenade where a townsman stands in the blast |
| upset 0x4ADCC0, any NPC | whom an NPC refuses to attack for its leader or an ally (the scan, followers 0x4A9C00) | it does not join; when the hero attacks one that is not in combat mode, a follower of its origin may say a line of 5000–5099 and its reaction falls by 5 |

A direct attack on an NPC is answered whatever its origin: neither function is asked there. In the Original
setting two NPCs without a leader count as one party in upset (HS9), before the origin is asked: there a leaderless guard joins
against a leaderless attacker only as a witness or an avenger.

Installed (opt-in `NpcOriginCensusRealDataTests`): 796 of the 3792 placed NPCs have one of 20 origins, among them 302 of the 349
guards. 277 guards have a neighbour of their origin, in the same town or map, whom their faction alone does not make them protect:
Tarant 69 (and one in the city hall), Caladon 34 and its castle 36, the Wheel Clan 30, Black Root 23, Ashbury 16, Dernholm 16,
T'sen-Ang 11, Shrouded Hills 10, the Isle of Despair 9, Qintarra 6, Roseborough 6, the Stonecutter Clan 5, Stillwater 4, Tulla 1.
Only one dialog writes an origin (four `or` actions).

## Origin in the hostile reaction (ARC-AI-5475)

The original has one reaction term (0x4C1500), so the AI's variant (0x4C0CE0) and the dialog's (0x4C0CC0) both add the reputation
sum 0x4C1AC0 for the NPC's origin and faction as they are now (read in the exports, 2026-12-24). `AreaAiHost.ReactionFacts` and
`AreaConversationState.PcFactsFor` take both from `AreaConversationHost.ScopeNow`: what a dialog's `or` (`npc.origin`) or a script's
set faction (`npc.faction`) wrote, found by the NPC on any map, else its data's. A talk reads them at every question. Both rule modes
alike, no switch. Every reaction the AI host reads or changes uses the sum: kill-on-sight, the reaction to a hit, the witness of a pick or a
theft, a script's or spell's reaction change, the hovered critter's window.

Installed (opt-in `ReputationOriginCensusRealDataTests`, a game folder with `data/proto`; a human hero of reaction modifier 0 whom the NPC has not met, one
reputation held at a time): 35 reputations carry 46 effects tied to an origin. Without a reputation the NPCs with an origin react at 20..85, and
the line (parameter 10) is 0 (−1000 for one NPC), so none is hostile. The rises (2 to 20) turn nobody back, and the drops of 10 to 35 turn only the
NPCs named below. A drop of 100 or more turns the whole origin, which is what these reputations say of themselves: the enemy of a town.

| Reputation | Adjustment | Origin | NPCs | Now hostile on sight | Given by |
| --- | --- | --- | --- | --- | --- |
| 1023 | −100 | 6 Qintarra | 20 | 20 | nothing installed |
| 1025 | −25 (−35 for origin 6) | 21, 3, 6, 8, 13 | 354 | 1, in Tarant (base 25) | a dialog, scripts |
| 1043 | −100 | 21 Tarant, 4 Caladon | 332 | 332 | a dialog (the riots) |
| 1045 | −100 | 11 Tulla | 57 | 57 | a dialog, scripts |
| 1046 | −100 | 16 T'sen-Ang | 25 | 25 | scripts |
| 1050 | −500 | 1 Shrouded Hills | 44 | 44 | a dialog, a script (the bank) |
| 1055 | −150 | 4 Caladon | 152 | 152 | a script (the king's death) |
| 1062, 1063, 1064 | −150 | 1 Shrouded Hills, 21 Tarant, 8 Ashbury | 44, 180, 63 | 44, 180, 63 | scripts (killings in the town) |
| 1065, 1066, 1067 | −150 | 3 Black Root, 4 Caladon, 5 Dernholm | 53, 152, 38 | 52, 152, 38 | scripts (killings in the town) |
| 1070 | −25 | 16 T'sen-Ang | 25 | 9 | a script |
| 1072 | −100 | 9 Wheel Clan | 40 | 40 | a dialog |

Townspeople with a dialog are among them. A hero of another race or beauty, or an NPC that remembers the hero, starts from another number.

## Tests

- `Arcanum.Data.Tests/Reputations/ReputationTableTests`: entries, signed scopes, the number scan (empty pieces, trailing
  space, tab stall, non-numeric separator), the stop and its skips, names and greetings gating, module precedence, parse
  refusals, the 32-bit bound; opt-in census.
- `Arcanum.Simulation.Tests/Reputation/ReputationRulesTests`: the sum by origin and faction, stacking, grants, every row of
  faction-same in both orders, origin-same, catalogue bounds.
- `Arcanum.Session.Tests/ReputationStateTests`: add, remove and has with times, refusals, the hero's facts with the sum,
  snapshot round trip, decode and restore refusals, the dialog port's policies, the revision limit.
- `Arcanum.Scripting.Tests/Dialog/DialogReputationTests`: `RP` conditions and actions, skips, refusals, the missing port.
- `Arcanum.TerrainViewer.Tests/AreaReputationTests` and `AreaUseScriptHostTests`: the speaker scope and the script condition.

## Not ready

- The logbook's reputation tab (FR-SOCIAL-008; a later logbook task, owner decision 2026-10-21), network messages (the logbook button lights since ARC-UI-1364, from the viewer). (Greetings: ARC-WORLD-058.)
- The dialog's reaction takes the speaker for a human with base 50, the AI reads the NPC's own base, race and flags ([#5567](https://github.com/Simarglok/arcanum-steamwoven/issues/5567)); the hero's reputation sum is one read for both (ARC-AI-5475).
