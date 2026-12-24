# Inventory of quests, dialogs and scripted scenes (ARC-RES-4342)

Status: **Research**, work item ARC-RES-4342 (issue #4342), layer 1 of the completability epic [#4341](https://github.com/Simarglok/arcanum-steamwoven/issues/4341).
It counts the installed game's quests, quest states, dialog files, scene-driving scripts and maps, marks the main story chain, ranks the rest by risk and sizes layers 2-4
of the epic. It adds one read-only probe mode (`--quest-inventory`, `tools/research/Arcanum.CrashSiteProbe/QuestInventoryProbe.cs`) and a real-data test that pins the
counts (`tests/Arcanum.Scripting.Tests/Scr/QuestInventoryRealDataTests.cs`); it changes no production API, viewer, session or launcher. Ids, counts and map names only (a map is named by its folder name in the content stack, as in the other census notes): no game text,
no object, quest or dialog names enter this document.

Requirements: [FR-SCRIPT-001](../requirements/story-social-ai.md#fr-script-001), [FR-SCRIPT-002](../requirements/story-social-ai.md#fr-script-002),
[FR-SCRIPT-003](../requirements/story-social-ai.md#fr-script-003). No requirement's coverage changes.

## Answer

All numbers are for the installed 1.0.7.4 `Arcanum` module (the default module of the content stack).

- **Quests (D).** 156 quest numbers occur in installed data (the session's quest range is 1000..1999 and every one is in it; two more numbers, 10361 and 10961, occur only in dialog `qu` actions with no state operand and are not counted, see "Data anomalies"). 117 are set by a script, 155 by a dialog file, 117 by both; 1 only read. The writes carry the states 1, 2, 3, 4, 5 and 6 (see [Quest states](#quest-states)).
- **Dialogs (D).** 709 dialog files; 38 are refused by the strict reader and read by the original-mode reader. 610 have an entry: a holder (an object, tile or sector) whose attached script bears the file's number (or the dialog-override slot names the file), on at least one map.
- **Scripts (D).** 2399 scripts; 1809 are attached somewhere and run from line 0 on 7766 placed sites on 81 maps (the same numbers as the [script refusal census](script-refusal-census.md)). 605 scripts have at least one scene-driving action (the eight kinds under Method; not dialog, item, clock or map-mark) on a line a root reaches; 61 combine two or more kinds of scene mechanic and 2 three or more (table in "Scenes"); the other 544 have one kind.
- **Main story (D).** The story state (script action 43, dialog operation `ss`) steps through 1..22; every value 1..22 is written by at least one script a root reaches or dialog file with an entry. Section "Main story chain" lists the order, the writers and the maps; the end-game action stands in script 2862 (placed on one map) and in two scripts reached only through calls.
- **Risk (H).** 8 quests are ranked high, 20 medium, 128 low (section "Quest ranking"). The ranking is a heuristic of this document, not a measurement.
- **Size (H).** Layer 2 is about 4 slices, layer 3 about 19 scenarios (12 maps plus 7 branch variants), layer 4 about 30-35 scenarios; the kit lacks time skips, the world map and a few effects (section "Size of layers 2-4").

Evidence labels: **D** data read by the probe, **H** heuristic of this document.

## Method

- **Source and reader.** The probe mounts the installed module with the production content stack (`ContentMountPlan`, `ContentStack`), the same as the other census probes, and reads every `scr/<number>*.scr` winner (decoded with the probe's world decoder and, for admission, the production `ScrProgram`), every `dlg/<number>*.dlg` winner (production `DlgReader`, strict first, original mode where strict refuses) and the placed sites of the shared attachment walk (`SaWalk`: every object, tile and sector holding a script, prototypes and aggregates not counted as sites).
- **Live lines.** A line counts only when a root (an attached script run from line 0) can reach it, calls followed, and each arm of a line (true, false) counts only when that arm is reached (`CsLiveSet`, the same set as [ARC-RES-045](scr-census.md)). Scripts no root reaches are read only to name what stays unreachable (quest numbers, story values, end-game); they are left out of every count and table and listed under "Data anomalies".
- **Quest numbers.** Literal operands of condition 6 (pc quest state), action 16 (set pc quest state), condition 7 (global quest state), action 17 (set global quest state) and the dialog operations `qu` (set, in the action field; and the condition), `qa` and `qb` (conditions). A non-literal operand is not counted. A dialog `qu` action counts as a setter only with a state operand 0..6 (the form of `DialogConversationGrammar`). The probe finds dialog operations with a pattern over the condition and action fields, because the production grammar refuses a whole field on one unsupported operation and so cannot be used to scan every installed field.
- **Story state.** Action 43 (set story state) literal value, and the dialog operation `ss`.
- **Scene mechanics** (action types on live lines): timed events (54 call script in, 55 call script at, 125 remove script call), fights (36 attack, 109 stop attacking, 58 kill, 134 set faction), followers (21 make follow, 22 disband), teleports (44, 102), walking (69, 74 and the day and night standpoints 45, 46, 140, 141), spawning (52 create object, 110 toggle monster generator, 40 transform), media (131 queue slide, 132 end game, 85 queue newspaper, 103 fade, 102), spells (the cast actions), items (41, 66, 126), the clock (96, 97, 98, 105), map marks (49, 113) and dialog (4).
- **Where.** A script's maps are the maps of the placed sites of every root whose live set reaches it. A dialog file's maps are the maps of the sites holding the script of the same number (the script's own dialog action opens the file of its number) plus the sites that name it in the dialog-override slot.
- **Blocked.** A script is blocked when a root that reaches it uses a condition or action type outside the widest admitted set (S65; [script refusal census](script-refusal-census.md) method).
- **Reproduction.** `DAT_ROOT` = the installed game folder:

```sh
dotnet build tools/research/Arcanum.CrashSiteProbe -v q --nologo
./arcanum run --kind dotnet -- dotnet tools/research/Arcanum.CrashSiteProbe/bin/Debug/net10.0/Arcanum.CrashSiteProbe.dll \
  --quest-inventory --game-root "$DAT_ROOT" --out quest-inventory.json
```

The probe prints the counts and writes the id tables as JSON. The tables below are cut from that file by a script that is not kept in git (the test pins the counts that do not depend on reach, below).

## What the test pins

`QuestInventoryRealDataTests` (opt-in, `DAT_ROOT`) reads every script and dialog file and pins what does not depend on which lines a root reaches: 2,399 scripts with 0 decode failures; 124 quests set and 109 quests read by a script on any line (the live counts in this note are lower, because scripts no root reaches are left out); the story values and end-game scripts on any line; 709 dialog files, 38 refused by the strict reader, 155 quests set and 146 read by dialog operations; the two quest numbers with no state operand; the dialog story values; 81 maps. A change in the installed data moves one of these first; then run the probe and refresh the tables.

## Counts

| What | Count | How found |
|---|---|---|
| Scripts | 2399 | `scr/<number>.scr` winners of the content stack; 0 decode failures |
| Root scripts | 1809 | scripts attached to an object, tile or sector (not the dialog-override slot, not trap scripts) |
| Placed script sites | 7766 | `SaWalk` over every map |
| Maps with a placed site | 81 | maps walked: 81 |
| Quest numbers | 156 | literal operands of the quest conditions and actions of scripts and dialog files |
| Quests set by a script | 117 | actions 16 and 17 on live lines |
| Quests set by a dialog file | 155 | dialog operation `qu` in an action field |
| Quest state writes in scripts | 161 | (quest, state, script) triples |
| Scripts that read or set a quest | 192 | on lines a root reaches (29 more name a quest and no root reaches them, listed under Data anomalies) |
| Dialog files | 709 | `dlg/<number>*.dlg` winners |
| Dialog files with an entry | 610 | a holder of the script of the same number, or the override slot |
| Scene-driving scripts | 605 | at least one scene action on a live line; per kind below |
| Story-state setters | 16 scripts, 15 values | action 43 |
| End-game scripts | 3 | action 132 on a line a root reaches: 2862 (placed on one map), 2863 and 3061 (reached through calls); script 1105 also holds it and no root reaches it |

Scene-driving scripts by kind (a script can be in several):

| Kind | Scripts |
|---|---|
| timed | 125 |
| fight | 84 |
| follow | 26 |
| teleport | 297 |
| walk | 48 |
| spawn | 37 |
| media | 12 |
| spell | 39 |
| item | 14 |
| clock | 11 |
| map-mark | 18 |
| dialog | 419 |

## Quest states

Quest states written by scripts and dialog files are the numbers 1..6 (the state numbers the dialog grammar admits are 0..6, [dialog runtime](../scripting/dialog-conversation-runtime.md)). Writes by value over all quests (script writes plus dialog `qu` writes): state 1: 134, state 2: 161, state 3: 29, state 4: 175, state 5: 3, state 6: 138. Counts are (quest, state, writer) triples: script arms a root reaches plus every valid dialog action scanned (dialog records are not checked for reach). Every script write has a literal state. The two dialog `qu` actions with no state operand are typos and are not counted (Data anomalies).

## Main story chain

The story state is the original's main-story progress counter (script action 43, dialog operation `ss`; read by 35 scripts). The data's writers run through 1..22 in numeric order (the order of play is pending route verification in layer 3); a value with a script writer and a dialog writer may be one step (a dialog response and the script it starts; inferred from the ids, not checked against the dialog trees, which layer 3 does), a value with two writers of one kind is a candidate branch (below).

| Story value | Script writers (maps) | Dialog files writing it (their maps) | Quests also set by those dialog files |
|---|---|---|---|
| 1 | 1241 (`arcanum1-024-fixed`) | 1039 (`arcanum1-024-fixed`); 1040 (`arcanum1-024-fixed`) | 1011, 1032, 1035, 1037 |
| 2 | 1120 (`pschuylers lev 3-fixed`) | 1054 (`pschuylers lev 3-fixed`) | 1010, 1011 |
| 3 | 1037 (`bates mansion lev 2`) | - | - |
| 4 | 1038 (`bates mansion lev 2`) | 1047 (`bates mansion lev 2`) | 1012, 1013, 1015 |
| 5 | - | 1168 (`bmc`) | 1014, 1015 |
| 6 | - | 1061 (`arcanum1-024-fixed`) | - |
| 7 | 2646 (`arcanum1-024-fixed`) | 1066 (`arcanum1-024-fixed`) | 1015, 1017, 1042 |
| 8 | 1123 (`wheel clan`) | 1071 (`wheel clan`) | 1016, 1017, 1018 |
| 9 | - | 1076 (`arcanum1-024-fixed`); 2816 (`arcanum1-024-fixed`) | 1018, 1043, 1160 |
| 10 | 1155 (`qintarra`) | 1074 (`qintarra`) | 1019, 1020, 1021, 1046 |
| 11 | 2483 (`tarant-city hall downstairs`) | 1078 (`tarant-city hall downstairs`) | 1021, 1022 |
| 12 | 2426 (`arcanum1-024-fixed`) | - | - |
| 13 | 2785 (`arcanum1-024-fixed`) | 1083 (`arcanum1-024-fixed`); 1098 (`arcanum1-024-fixed`); 1749 (`arcanum1-024-fixed`) | 1048, 1052 |
| 14 | 1102 (`arcanum1-024-fixed`) | - | - |
| 15 | 1146 (`t'sen-ang`) | 1087 (`t'sen-ang`); 1092 (`caladon-panarrii temple`) | 1016, 1025, 1026, 1027, 1050 |
| 16 | - | 1073 (`qintarra-queens chambers`) | 1024 |
| 17 | 1126 (`caladon-panarrii temple`) | 1091 (`caladon-panarrii temple`) | - |
| 18 | - | 1092 (`caladon-panarrii temple`); 1108 (`arcanum1-024-fixed`) | 1016, 1024, 1026, 1027, 1050, 1051, 1053 |
| 19 | 1094 (`vendigroth underground`) | 1092 (`caladon-panarrii temple`); 1108 (`arcanum1-024-fixed`) | 1016, 1024, 1026, 1027, 1050, 1051, 1053 |
| 20 | 1095, 1252 (`arcanum1-024-fixed`, `caladon-panarrii temple`) | 1171 (`arcanum1-024-fixed`); 1172 (`arcanum1-024-fixed`) | 1027, 1029, 1051, 1111 |
| 21 | - | 1116 (`void - arronax's interior`) | 1029, 1030, 1057, 1111 |
| 22 | - | 1116 (`void - arronax's interior`) | 1029, 1030, 1057, 1111 |

End: script 2862 (action 132, end game) stands on `vendigroth underground`; scripts 2863 and 3061 hold the action too and have no holder of their own (they are reached through calls from attached scripts; which of the three paths ends a game is for layer 3 to read).

Candidate branches (D: values with two or more writers of one kind; whether each writer is a separate path in play or a repeat of the same step is for layer 3 to settle): 1 (dialog files 1039, 1040); 9 (dialog files 1076, 2816); 13 (dialog files 1083, 1098, 1749); 15 (dialog files 1087, 1092); 18 (dialog files 1092, 1108); 19 (dialog files 1092, 1108); 20 (scripts 1095, 1252 and dialog files 1171, 1172). Layer 3 takes each writer of these values at least once.

## Quest ranking

Score (H) = number of scene kinds among its setter scripts and the scripts of its setter dialog files (timed, fight, follow, teleport, walk, spawn, media, spell) + 2 when a setter is blocked under S65 + 1 for two or more maps + 1 for four or more setters (scripts plus dialog files) + 1 when two or more doc lines of the research, verification, scripting or world areas name it (an earlier census or defect touched it) - 1 when a test already names it. High is a score of 3 or more, medium 2, low 1 or less. A test or doc mention is a text match of the quest number next to the word quest or the `qu`, `qa`, `qb` operation: an under-count is possible.

| Quest | Tier | Score | States written | Scene kinds | Maps | Script setters | Dialog setters | Blocked setters | Doc lines | Test lines |
|---|---|---|---|---|---|---|---|---|---|---|
| 1100 | high | 5 | 1,2,4,6 | media,spawn,timed | 2 | 4 | 1 | 0 | 0 | 0 |
| 1018 | high | 4 | 2,4 | fight,teleport | 3 | 2 | 3 | 0 | 0 | 0 |
| 1009 | high | 3 | 1,2,3,4,6 | fight | 1 | 1 | 3 | 0 | 2 | 0 |
| 1016 | high | 3 | 2,4 | fight | 3 | 2 | 3 | 0 | 2 | 1 |
| 1026 | high | 3 | 2,4,6 | fight,teleport | 3 | 1 | 2 | 0 | 0 | 0 |
| 1027 | high | 3 | 1,2,4,6 | fight,teleport | 2 | 1 | 2 | 0 | 0 | 0 |
| 1099 | high | 3 | 1,2,3,4,6 | teleport | 2 | 3 | 1 | 0 | 0 | 0 |
| 1137 | high | 3 | 1,2,3,4 | fight,spawn | 1 | 3 | 1 | 0 | 0 | 0 |
| 1000 | medium | 2 | 1,2,3,4,6 | - | 2 | 2 | 4 | 0 | 14 | 7 |
| 1010 | medium | 2 | 2,4 | - | 3 | 1 | 3 | 0 | 0 | 0 |
| 1011 | medium | 2 | 2,4 | - | 2 | 2 | 2 | 0 | 0 | 0 |
| 1014 | medium | 2 | 2,4 | timed | 2 | 2 | 1 | 0 | 0 | 0 |
| 1015 | medium | 2 | 1,2,4 | - | 3 | 1 | 3 | 0 | 0 | 0 |
| 1017 | medium | 2 | 1,2,4 | - | 2 | 2 | 2 | 0 | 0 | 0 |
| 1021 | medium | 2 | 1,2,4 | - | 2 | 2 | 2 | 0 | 0 | 0 |
| 1022 | medium | 2 | 2,4 | - | 2 | 3 | 1 | 0 | 0 | 0 |
| 1025 | medium | 2 | 1,2,4,6 | fight | 1 | 1 | 1 | 0 | 8 | 0 |
| 1039 | medium | 2 | 1,2,4,6 | media | 1 | 2 | 1 | 0 | 2 | 0 |
| 1041 | medium | 2 | 1,2,4,6 | media | 1 | 2 | 2 | 0 | 0 | 0 |
| 1050 | medium | 2 | 1,2,4 | fight | 2 | 0 | 2 | 0 | 0 | 0 |
| 1074 | medium | 2 | 1,2,4,6 | follow,walk | 1 | 2 | 1 | 0 | 0 | 0 |
| 1078 | medium | 2 | 1,2,4,6 | follow,timed | 1 | 2 | 1 | 0 | 0 | 0 |
| 1079 | medium | 2 | 1,2,4,6 | - | 2 | 2 | 2 | 0 | 0 | 0 |
| 1098 | medium | 2 | 1,2,4,6 | - | 2 | 2 | 2 | 0 | 0 | 0 |
| 1103 | medium | 2 | 1,2,4 | - | 2 | 3 | 1 | 0 | 2 | 2 |
| 1115 | medium | 2 | 1,2,4,5,6 | follow | 1 | 1 | 3 | 0 | 0 | 0 |
| 1138 | medium | 2 | 1,2,4,6 | fight,spawn | 1 | 1 | 1 | 0 | 0 | 0 |
| 1157 | medium | 2 | 1,2,4,6 | - | 3 | 3 | 3 | 0 | 0 | 0 |
| 1005 | low | 1 | 1,2,3,4,6 | fight | 1 | 1 | 2 | 0 | 3 | 27 |
| 1006 | low | 1 | 1,2,4,6 | fight | 1 | 1 | 1 | 0 | 0 | 0 |
| 1007 | low | 1 | 1,2,4,6 | fight | 1 | 1 | 1 | 0 | 0 | 0 |
| 1013 | low | 1 | 1,2,4,6 | timed | 1 | 1 | 1 | 0 | 0 | 0 |
| 1019 | low | 1 | 1,2,4,6 | - | 2 | 1 | 2 | 0 | 0 | 0 |
| 1020 | low | 1 | 1,2,4 | - | 2 | 1 | 1 | 0 | 0 | 0 |
| 1024 | low | 1 | 2,4 | - | 2 | 0 | 2 | 0 | 0 | 0 |
| 1029 | low | 1 | 1,2,4 | - | 2 | 0 | 2 | 0 | 0 | 0 |
| 1042 | low | 1 | 2,4,6 | - | 2 | 1 | 2 | 0 | 0 | 0 |
| 1046 | low | 1 | 1,2,4,6 | fight | 2 | 1 | 2 | 0 | 1 | 1 |
| 1051 | low | 1 | 1,2,4,6 | teleport | 1 | 1 | 2 | 0 | 0 | 0 |
| 1053 | low | 1 | 1,2,4,6 | teleport | 1 | 1 | 1 | 0 | 0 | 0 |
| 1055 | low | 1 | 1,2,4,6 | - | 1 | 2 | 2 | 0 | 0 | 0 |
| 1056 | low | 1 | 1,2,4,6 | - | 2 | 2 | 1 | 0 | 0 | 0 |
| 1057 | low | 1 | 1,2,4 | fight | 1 | 1 | 1 | 0 | 0 | 0 |
| 1061 | low | 1 | 1,2,4,6 | - | 1 | 2 | 2 | 0 | 0 | 0 |
| 1062 | low | 1 | 1,2,4,6 | fight | 1 | 1 | 2 | 0 | 0 | 0 |
| 1072 | low | 1 | 1,2,4,6 | - | 1 | 2 | 2 | 0 | 0 | 0 |
| 1075 | low | 1 | 1,2,4,6 | - | 3 | 1 | 1 | 0 | 0 | 0 |
| 1076 | low | 1 | 1,2,3,4,6 | timed | 1 | 1 | 1 | 0 | 0 | 0 |
| 1090 | low | 1 | 1,2,4,6 | fight | 1 | 1 | 1 | 0 | 0 | 0 |
| 1091 | low | 1 | 1,2,4,6 | - | 2 | 1 | 2 | 0 | 0 | 0 |
| 1096 | low | 1 | 1,2,4,6 | - | 2 | 2 | 1 | 0 | 0 | 0 |
| 1111 | low | 1 | 2,4 | - | 2 | 1 | 2 | 0 | 0 | 0 |
| 1112 | low | 1 | 1,2,4 | - | 2 | 0 | 2 | 0 | 0 | 0 |
| 1114 | low | 1 | 1,2,3,4,6 | follow | 1 | 1 | 2 | 0 | 0 | 0 |
| 1120 | low | 1 | 1,2,4 | spawn | 1 | 2 | 1 | 0 | 0 | 0 |
| 1136 | low | 1 | 1,2,3,4,6 | - | 1 | 2 | 2 | 0 | 0 | 0 |
| 1139 | low | 1 | 1,2,4 | - | 2 | 0 | 2 | 0 | 0 | 0 |
| 1158 | low | 1 | 1,2,4,6 | fight | 1 | 0 | 1 | 0 | 2 | 8 |
| 1163 | low | 1 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 2 | 0 |
| 1001 | low | 0 | 1,2,3,4,6 | - | 2 | 2 | 1 | 0 | 0 | 6 |
| 1002 | low | 0 | 2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1003 | low | 0 | 1,2,4,6 | - | 1 | 0 | 1 | 0 | 6 | 16 |
| 1004 | low | 0 | 2,4,6 | walk | 1 | 1 | 1 | 0 | 0 | 6 |
| 1008 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1012 | low | 0 | 2,4 | - | 2 | 2 | 1 | 0 | 0 | 2 |
| 1030 | low | 0 | 2 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1031 | low | 0 | 1,2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1032 | low | 0 | 1,2,4,6 | - | 1 | 2 | 1 | 0 | 0 | 0 |
| 1033 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1034 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1035 | low | 0 | 1,2,4,6 | - | 1 | 2 | 1 | 0 | 0 | 0 |
| 1036 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1040 | low | 0 | 1,2,4,6 | - | 1 | 1 | 2 | 0 | 0 | 0 |
| 1044 | low | 0 | 1,2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1047 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1048 | low | 0 | 2,4 | - | 1 | 2 | 1 | 0 | 0 | 0 |
| 1049 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1052 | low | 0 | 1,2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1054 | low | 0 | 1,2,4,6 | - | 1 | 1 | 2 | 0 | 0 | 0 |
| 1058 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 2 | 4 |
| 1060 | low | 0 | 1,4,6 | - | 1 | 1 | 1 | 0 | 2 | 2 |
| 1063 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1064 | low | 0 | 1,2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1065 | low | 0 | 1,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1066 | low | 0 | - | - | 0 | 0 | 0 | 0 | 0 | 0 |
| 1067 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1068 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1069 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1070 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1071 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1073 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1077 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1080 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1081 | low | 0 | 1,2,4,6 | - | 1 | 1 | 2 | 0 | 0 | 0 |
| 1082 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1083 | low | 0 | 1,2,3,4,6 | - | 1 | 1 | 2 | 0 | 0 | 0 |
| 1084 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1085 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1086 | low | 0 | 1,2,4,6 | - | 1 | 2 | 1 | 0 | 0 | 0 |
| 1087 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1089 | low | 0 | 1,2,4,6 | - | 1 | 1 | 2 | 0 | 0 | 0 |
| 1092 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1093 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1094 | low | 0 | 1,2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1095 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1097 | low | 0 | 1,2,4,5 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1101 | low | 0 | 1,2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1104 | low | 0 | 1,2,4,6 | - | 1 | 1 | 2 | 0 | 0 | 0 |
| 1105 | low | 0 | 1,2,3,4 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1106 | low | 0 | 1,2,3,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1107 | low | 0 | 2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1108 | low | 0 | 1,2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1109 | low | 0 | 1,2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1110 | low | 0 | 1,4,6 | - | 1 | 1 | 2 | 0 | 0 | 0 |
| 1113 | low | 0 | 1,2,3,4,6 | - | 1 | 2 | 1 | 0 | 0 | 0 |
| 1116 | low | 0 | 1,2,3,4 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1117 | low | 0 | 1,2,3,4 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1118 | low | 0 | 1,2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1119 | low | 0 | 1,2,3,4 | - | 1 | 2 | 1 | 0 | 0 | 0 |
| 1121 | low | 0 | 1,2,3,4 | - | 1 | 0 | 2 | 0 | 0 | 0 |
| 1122 | low | 0 | 1,2,4,6 | - | 1 | 2 | 1 | 0 | 0 | 0 |
| 1123 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1124 | low | 0 | 1,2,4 | - | 1 | 0 | 2 | 0 | 0 | 0 |
| 1125 | low | 0 | 2,3,4 | - | 1 | 0 | 2 | 0 | 0 | 0 |
| 1126 | low | 0 | 2,3,4 | - | 1 | 0 | 2 | 0 | 0 | 0 |
| 1127 | low | 0 | 2,3,4 | - | 1 | 0 | 2 | 0 | 0 | 0 |
| 1128 | low | 0 | 2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1129 | low | 0 | 2,3,4,5 | - | 1 | 0 | 2 | 0 | 0 | 0 |
| 1130 | low | 0 | 1,2,4,6 | - | 1 | 1 | 2 | 0 | 0 | 0 |
| 1131 | low | 0 | 1,2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1132 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1133 | low | 0 | 1,2,4,6 | - | 1 | 1 | 2 | 0 | 0 | 0 |
| 1134 | low | 0 | 2,3,4 | - | 1 | 0 | 2 | 0 | 0 | 0 |
| 1135 | low | 0 | 1,2,3,4,6 | - | 1 | 2 | 1 | 0 | 0 | 0 |
| 1140 | low | 0 | 1,2 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1141 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1142 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1143 | low | 0 | 1,2,4 | - | 1 | 1 | 1 | 0 | 2 | 4 |
| 1144 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1145 | low | 0 | 1,2,4,6 | - | 1 | 1 | 2 | 0 | 0 | 0 |
| 1150 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1151 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1153 | low | 0 | 2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1154 | low | 0 | 1,2,4 | - | 0 | 0 | 1 | 0 | 0 | 0 |
| 1155 | low | 0 | 1,2,4 | - | 1 | 0 | 2 | 0 | 0 | 0 |
| 1156 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1159 | low | 0 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 0 |
| 1160 | low | 0 | 1,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1161 | low | 0 | 1,2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1162 | low | 0 | 1,2,4 | - | 1 | 0 | 1 | 0 | 0 | 0 |
| 1164 | low | 0 | 1,2,4 | - | 1 | 0 | 2 | 0 | 0 | 0 |
| 1037 | low | -1 | 1,2,4,6 | - | 1 | 1 | 1 | 0 | 0 | 4 |
| 1043 | low | -1 | 2,4 | - | 1 | 0 | 1 | 0 | 1 | 1 |
| 1059 | low | -1 | 1,2,4,6 | - | 1 | 1 | 2 | 0 | 0 | 2 |
| 1146 | low | -1 | 2,4,6 | - | 1 | 1 | 2 | 0 | 0 | 4 |
| 1152 | low | -1 | 1,2,4 | - | 1 | 0 | 2 | 0 | 0 | 4 |

## Scenes

Scripts that combine three or more scene kinds (2, ordered by kinds then number):

| Script | Kinds | Sites | Maps | Blocked | Quests set |
|---|---|---|---|---|---|
| 2712 | timed,fight,spell | 1 | 1 | - | - |
| 3087 | fight,spawn,spell | 0 | 0 | - | - |

Scripts that combine exactly two scene kinds (59):

| Script | Kinds | Sites | Maps | Blocked | Quests set |
|---|---|---|---|---|---|
| 1022 | follow,spawn | 0 | 0 | - | - |
| 1023 | follow,spawn | 0 | 0 | - | - |
| 1165 | fight,follow | 1 | 1 | - | - |
| 1174 | timed,fight | 1 | 1 | - | - |
| 1181 | timed,fight | 1 | 1 | - | - |
| 1198 | fight,spawn | 1 | 1 | - | - |
| 1296 | fight,follow | 1 | 1 | - | - |
| 1314 | timed,teleport | 1 | 1 | - | - |
| 1332 | timed,teleport | 1 | 1 | - | - |
| 1333 | timed,teleport | 1 | 1 | - | - |
| 1343 | follow,spawn | 0 | 0 | - | - |
| 1344 | follow,spawn | 0 | 0 | - | - |
| 1352 | follow,walk | 3 | 1 | - | - |
| 1362 | follow,spawn | 39 | 1 | - | - |
| 1385 | teleport,walk | 1 | 1 | - | - |
| 1424 | timed,follow | 1 | 1 | - | 1078 |
| 1462 | fight,walk | 7 | 1 | - | - |
| 1488 | fight,walk | 1 | 1 | - | - |
| 1525 | timed,media | 1 | 1 | - | - |
| 1528 | timed,spawn | 1 | 1 | - | 1100 |
| 1629 | timed,spawn | 217 | 1 | - | - |
| 1642 | teleport,media | 1 | 1 | - | - |
| 1709 | follow,walk | 23 | 1 | - | - |
| 1759 | fight,follow | 1 | 1 | - | - |
| 1763 | timed,walk | 5 | 1 | - | - |
| 1764 | timed,walk | 5 | 1 | - | - |
| 1765 | timed,walk | 5 | 1 | - | - |
| 1766 | timed,walk | 5 | 1 | - | - |
| 1803 | timed,walk | 5 | 1 | - | - |
| 1827 | timed,walk | 1 | 1 | yes | - |
| 1927 | timed,walk | 1 | 1 | yes | - |
| 2023 | teleport,walk | 4 | 1 | - | - |
| 2080 | follow,walk | 70 | 1 | - | - |
| 2103 | timed,spawn | 1 | 1 | - | - |
| 2151 | timed,fight | 4 | 1 | - | - |
| 2339 | fight,spawn | 1 | 1 | - | 1137,1138 |
| 2340 | fight,walk | 4 | 1 | - | - |
| 2341 | timed,teleport | 7 | 1 | - | - |
| 2346 | timed,teleport | 6 | 1 | - | - |
| 2351 | timed,spell | 38 | 1 | - | - |
| 2729 | fight,spell | 13 | 1 | - | - |
| 2799 | timed,spell | 1 | 1 | - | - |
| 2827 | timed,fight | 1 | 1 | - | - |
| 2854 | timed,teleport | 1 | 1 | - | - |
| 2855 | timed,teleport | 1 | 1 | - | - |
| 2856 | timed,teleport | 1 | 1 | - | - |
| 2862 | timed,media | 1 | 1 | - | - |
| 2863 | timed,media | 0 | 0 | - | - |
| 2988 | spawn,spell | 1 | 1 | - | - |
| 3022 | timed,spell | 1 | 1 | - | - |
| 3046 | teleport,spawn | 3 | 1 | - | - |
| 3092 | timed,walk | 4 | 1 | - | - |
| 29017 | fight,spawn | 0 | 0 | - | - |
| 30008 | follow,spawn | 0 | 0 | - | - |
| 30009 | follow,spawn | 25 | 4 | - | - |
| 30055 | timed,spell | 1 | 1 | - | - |
| 30070 | fight,spell | 1 | 1 | - | - |
| 30300 | follow,spawn | 4 | 1 | - | - |
| 30301 | follow,spawn | 0 | 0 | - | - |

Scripts with exactly one scene kind (544: fight 67, follow 10, media 8, spawn 19, spell 30, teleport 285, timed 93, walk 32) are ranked **low** as a class: one mechanic is what the scenario of the quest they belong to covers. The exception is ranked **medium**: the 10 single-kind scripts that a root reaches through a condition or action type outside the widest admitted set (blocked), which a scenario would find refused:

| Script | Kind | Sites | Maps |
|---|---|---|---|
| 1657 | walk | 1 | 1 |
| 1659 | walk | 8 | 1 |
| 1664 | walk | 1 | 1 |
| 1825 | timed | 2 | 1 |
| 1922 | timed | 3 | 1 |
| 1924 | timed | 2 | 1 |
| 1926 | walk | 1 | 1 |
| 2035 | walk | 1 | 1 |
| 2146 | timed | 1 | 1 |
| 2938 | spell | 4 | 1 |

A single-kind script that sets a quest is covered by that quest's row in "Quest ranking".

## Data anomalies

- Quest numbers 10361 and 10961 occur only in dialog `qu` actions with no state operand (dialog files 1140 and 1481): data typos, neither a setter nor a quest.
- 29 scripts name a quest literal but no attached root reaches them (unattached, or reached only through a dialog response; 28 quest numbers, all of which also occur in reached scripts or dialog files): 1019, 1020, 1024, 1025, 1026, 1032, 1301, 1477, 1501, 1517, 1678, 1729, 1772, 1969, 2069, 2116, 2133, 2153, 2185, 2241, 2246, 2672, 2705, 2923, 2924, 2925, 2927, 2928, 3090. Script 1105 holds an end-game action, and scripts 2358 and 2517 write story values 7 and 9; no root reaches them either.
- 38 dialog files are refused by the strict dialog reader (the original-mode reader reads them).

## Size of layers 2-4

Slice 1 of layer 2 is built: [completability checks](../workflow/completability-checks.md) (ARC-SCRIPT-5362), which also explains where its counts differ from this note. Slice 2, the dialog walk, is there too (ARC-SCRIPT-5363), and so is slice 3, the dead-end report (ARC-SCRIPT-5364). Slice 4 runs them, with the quest scenarios, every day ([the regular run](../workflow/completability-checks.md#the-regular-run-arc-dev-5365), ARC-DEV-5365).

The kit ([quest scenarios](../workflow/quest-scenarios.md)) already has: map change by jump point or teleport, window moves on the main map, companions (join, carry, follow, leave), AI fights, hero attacks, shots, spells and throws, turn-based rounds, encounters, traps, containers, save and load, conversation and a heartbeat talk. It has no clock jump (the kit advances frames only), no world-map travel, no rest or wait, no newspaper or slide display and no game end.

- **Layer 2, generated breadth (H): 4 slices.** (1) Quest state reachability: for each of the 156 quests, each written state is set by a setter that a root can reach (generated from this inventory: the table above is the expected list; no hand-written expectations). (2) Dialog walk: all 709 files, every response of every record followed with the dialog host on installed data, reporting refused effects and log watchdog hits; the 99 files without an entry are walked through a synthetic holder. (3) Dead-end report: quests that are only read, states never written, dialog records with no way out. (4) The merge-gate or scheduled run. Kit features needed: none for 1 and 3, a dialog host that takes a file without a map for 2.
- **Layer 3, main story (H): about 19 scenarios.** The 22 story values fall on 12 maps (chain order above): the opening map holds the writers of values 1, 6, 7, 9, 12, 13, 14, 18, 19 and 20, so it is visited more than once. At least one scenario per map is 12 scenarios, each starting from the save the previous one leaves (the kit has save and load); the 7 candidate-branch values add about 7 short variants if their writers prove to be separate paths. Kit features still missing: the clock jump (11 scripts read the clock), travel between maps on the world map (the kit changes map by jump point or teleport only), the end-game slides and newspapers (media: 12 scripts), and fights beyond the set the kit already covers.
- **Layer 4, risk-ranked scenes (H): about 30-35 scenarios.** 8 high and 20 medium quests (28), the 2 scripts that combine three scene kinds and the 10 blocked single-kind scripts, with scenes that share a map merged. Missing features by kind: timed events (125 scripts) need the clock jump; escorts and companions (26 scripts), fights (84 scripts, with the limits of [quest scenarios](../workflow/quest-scenarios.md)) and teleports (297 scripts) are in the kit.

Open items this inventory found but does not decide: none that is a defect (the anomalies above are data facts).
