# The companions after their death: spirit, raise, offer (ARC-SCRIPT-6925)

Source: the installed scripts and dialogs, read by the kit's own readers, and one opt-in scenario over a table, `QuestScenarioCompanionsAfterDeathRealDataTests` (`DAT_ROOT`; 26 rows for the 24 companions of #6919, Virgil in three
states; since ARC-SCRIPT-6934 his three rows run in both rule modes, since ARC-SCRIPT-6935 those of Magnus, Raven, Waromon, Dante and Torian Kel too, since ARC-SCRIPT-6933 that of Loghaire). Nothing new was read in the executable: the raise 0x4B58C0 with its follow check is [R6500-1](ARC-COMBAT-6500.md), the float of a line FL4 in [scripts](scripts.md). Steamwoven rules; the rows below of Virgil, of the five of #6935 and of Loghaire are the installed behaviour, which is now that of the Original rules (what Steamwoven does: [Virgil](ARC-SCRIPT-6934.md), [the five](ARC-SCRIPT-6935.md), [Loghaire](ARC-SCRIPT-6933.md)). Ids only.

**What each row does.** The companion joins, dies in the party (its dying script gives it the dialog script of the dead), Conjure Spirit is cast and it is talked to twice; Resurrect is cast with room in the party, it follows, says its
thanks and has its own dialog again; it dies again and is raised when the hero may lead no more, so it stays behind and shows the offer; the reply is refused, the next talk begins at the second node; with room it joins, and
the reply after the join ends the talk. Both casts are the hero's own. Flags, quests, the count of the Void and the queued ending slides are compared when it lives, after each death and each raise, and after the offer.

All 26 rows run as the installed scripts have it: **no difference of ours was found**. "General" is the general line of the dead: the script has no death speech (flag 0x8); under Steamwoven those with a line 16 say it since [ARC-SCRIPT-6955](ARC-SCRIPT-6955.md). "a" is: refused in a full party, taken with room; the reply after the join then gives the companion its own dialog back at once, and no thanks are
said. "b" is: the same, but it keeps the dialog of the dead, and the thanks come at the next talk.

| Companion | Dialog | Dying script | Dialog of the dead | Spirit's line | Thanks in the party | Offer: first, next node | Reply | Marks, quests, slides |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Virgil | 1324 | 1801 | 1849 | 20 | 30 (no such line, #6934) | 1, 25 | a, with line 30 again | — |
| Virgil, embittered (flag 2444) | 1324 | 1801 | 1841 | 20 | 35 | 1, 26 | a | has 1842 then |
| Virgil after Caladon (flag 2449) | 1712 | 1801 | 1849 | 20 | 30 (no such line) | 1, 25 | a, with line 30 again | gets 1324, not 1712 (#6934) |
| Magnus | 1046 | 1053 | 1869 | 16 | 17 | 1, 1 (#6935) | b | flag 1021 off; slides 34 living, 33 dead |
| Gar | 1605 | 2268 | 1837 | 20 | 30 | 1, 21 | a | — |
| Dante | 1013 | 2462 | 2461 | 20 | 34 | 1, 25 | b | the reply after the join opens node 25 again (#6935) |
| Thorvald | 1066 | 2378 | 2377 | 20 | 34 | 1, 25 | a | quest 1042 fails and comes back; flag 1052 off |
| Chukka | 1166 | 2397 | 2395 | 20 | 34 | 1, 25 | a | — |
| Torian Kel | 1661 | 2279 | 1844 | 20 | 34 (over him and everybody near, #6935) | 1, 25 | a | — |
| Weldo Rubin | 1077 | 2123 | 3083 | 20 | 30 | 1, 21 | a | quest 1047 stays failed |
| The Bane of Kree | 1115 | 2396 | 2394 | 20 | 34 | 1, 25 | a | flag 2695 off; slide 5 living only; the Void's count |
| Arronax | 1116 | 1637 | 2393 | 20 | 34 | 1 | a, but joins a full party (forced); node 25 not visited | flag 2043 off; slide 39 living only |
| Loghaire | 1758 | 2263 | 1839 | general | 17 | 1, 7 | a | flag 2690 stays on; slide 32, not 31 (#6933) |
| Franklin Payne | 1677 | 2270 | 1855 | general | 17 | 1, 7 | a | — |
| Geoffrey Tarellond-Ashe | 1358 | 2161 | 1858 | general | 17 | 1, 7 | a | quest 1075 stays failed |
| Raven | 1074 | 2175 | 1874 | general | 17 | 1, 1 (#6935) | a | quests 1046, 1019 stay failed |
| Z'an Al'urin | 1649 | 2264 | 1886 | general | 17 | 1, 7 | a | — |
| Perriman Smythe | 1646 | 2266 | 2265 | general | 17 | 1, 7 | a | — |
| Tollo Underhill | 1647 | 2276 | 2275 | general | 17 | 1, 7 | a | — |
| Waromon | 1645 | 2278 | 2277 | general | 17 | none (#6935) | — | behind he says 17 too |
| Sebastian | 2834 | 2836 | 2835 | general | 17 | 1, 7 | a | — |
| Kraka-tur | 1114 | 2868 | 2871 | general | 17 | 1, 7 | a | the Void's count; no slide |
| Gorgoth | 1113 | 2870 | 2872 | general | 17 | 1, 7 | a | the Void's count; no slide |
| Jayna Stiles | 2886 | 2888 | 2887 | general | 17 | 1, 7 | a | — |
| Jormund | 1381 | 2128 | 3095 | general | 17 | 1, 7 | a | quest 1081 stays failed |
| The dog | 2911 | 1830 | 3091 | none (an animal) | 12 | 1 | b, joins a full party (forced) | flag 2368 stays on |

## Where the list of #6919 was wrong

- **Gorgoth and Kraka-tur have no ending slide.** Their raise scripts 3076 and 3077 clear flags 2753 and 2752, which no installed script sets or reads. What counts is variable 1088: each death of the three of the Void adds 1, at 3
  flag 2048 is set, which Kerghan's talk 1105 reads; a raise takes 1 off and clears the flag. The Bane of Kree counts with them and has flag 2695 besides.
- **Waromon never shows his offer**: his script asks whether he has met the hero. **The dog** has no spirit: Conjure Spirit takes no animal.
- **Quests.** Only Thorvald's comes back. Those of Geoffrey, Raven, Weldo Rubin and Jormund stay failed: they have no raise script.
- **Staying behind** has more causes than room and alignment: the raise asks the whole follow check, the level too, so a companion of a much higher level than the hero's stays behind (seen with a hero of level 16).

## Doubtful in the original, to be split by rule mode

Each has its issue: Loghaire's mark ([split by ARC-SCRIPT-6933](ARC-SCRIPT-6933.md)), Virgil's thanks and his return after Caladon ([split by ARC-SCRIPT-6934](ARC-SCRIPT-6934.md)), the slips of Magnus, Raven, Waromon, Dante and Torian Kel ([split by ARC-SCRIPT-6935](ARC-SCRIPT-6935.md)).

## How the stages are set

- Shown by their own heartbeat scripts: Raven, Franklin Payne and Weldo Rubin (story state above 17; Weldo by his first heartbeat, point 10, run once by the test), Torian Kel (flag 2559), Waromon (2158), Loghaire (1050, 2616),
  Sebastian (rumour 2139), Perriman (2209, by day). Flag 2091 takes Arronax's invulnerability off.
- Every companion joins by a set-up and not by his story talk, with a hero of level 50 who shares his alignment and is liked. Neither death has a killer.
- Weldo Rubin lives alone: he stays behind for the hero's alignment. For Gorgoth the beasts of the Void are dead but two.
- Perriman comes with the hero to another place: at his own in Tarant a hidden critter stopped the frame before #6929 was fixed.
- Virgil after Caladon has flag 2449 and dialog 1712 set by hand. The way there is read, not run: script 2023 sends him away with that dialog and the first heartbeat script
  3092, which has him killed by script 3093 in the cellar of map 5023. He does not follow the hero then, so that death keeps dialog 1712; the row begins with him raised.
- Each time one stays behind the reason is checked: the full party, for Weldo Rubin the alignment.
- Not run: quest 1111, which Arronax's dying script 1637 sets for a killer; it is read in the script.
