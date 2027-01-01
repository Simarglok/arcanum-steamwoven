# The test for the mastery of a college in Tulla (ARC-SCRIPT-6942)

2027-01-01. The installed dialogs, scripts and maps, read as data with the project's own readers; of the executable the way of a push to the tile's script (R6942-5) in the exports, no oracle run. Ids only. Colleges have their numbers 0 to 15.

The way, for the college *c*: the master (dialog script 1970 + c) gives the medallion (name 2832 + c) and sets global flag 2411, the test is pending. The tiles of the portal in `tulla interior` (map 5031) have script 2699: with 2411 set and 2615 not, a hero
who wears the medallion goes to the map 5042 + c. The last tiles of that map have script 2698: it sets 2615, clears 2411, sets flag 2412 + c for each medallion in the pack, gives for each flag the reputation 1026 + c and the mastery, and sends the hero back to 5031 at 507,221.

| College | How the hero comes to the end, the fights set up as won |
| --- | --- |
| 1, 13 | walks |
| 3, 4, 5, 8, 10, 11, 14, 15 | jump points and one key, from a container or a slain foe |
| 12 | one door, lock 20, by Unlocking Cantrip |
| 2, 6, 7 | doors of lock 100, 50 twice, 50; the hero of the scenario opens them by Unlocking Cantrip at aptitude 100 (more colleges learned); the last door of 7 has a key on the map |
| 9 | Shrink, then the use of the scenery at 114,75 |
| 0 | four stones (names 6688 to 6691) pushed by Unseen Force onto their tiles (scripts 2475 to 2478, flags 2543 to 2546), which opens the way |

| ID | Subject | Finding | Verdict |
| --- | --- | --- | --- |
| R6942-1 | the offer in the sixteen dialogs | The mastery asks for five ranks ([SB7](magic.md)). The replies that lead to the offer (101; 107 in 1979, 100 in 1984) ask that 2411 is clear and an aptitude of 30, or nothing; only the replies of the first meeting ask for the five spells. So a hero with fewer gets the medallion. The aptitude is the effective one, so worn items count, here and for the installed test alike; the mastery itself does not ask for it. All these replies ask for an intelligence of 5, so a dumb hero is never offered the test | in the original's data; fixed in both modes, DF12 |
| R6942-2 | the water master, 1975 | Replies 3 and 7, the only ways to its two offers (260 and 415), ask for the five spells of Divination, college 1, not of Water, college 5 | in the original's data; fixed in both modes, DF12 |
| R6942-3 | the end of the test, 2698 | It asks for the medallion only. A hero without the five spells gets the flag and the reputation, no mastery, and 2615 closes the portal for good | in the original's data; fixed in both modes, [script repairs](../../formats/data-fixes.md#scripts) |
| R6942-4 | a second medallion while a test is pending | In fifteen of the dialogs the three replies to the line of the unanswered offer (19, 38, 48 to 95; 19, 40, 52 to 101 in 1979; 19, 38, 48 to 94 in 1984) do not ask flag 2411; reply 125 of 1984 does, and 1975 has no such line. With two medallions the end gives both flags and both reputations, and the mastery of the lower college, whichever is worn | in the original's data; kept in Original, fixed in Steamwoven, DF13, switch `SecondMasteryTestWhilePending` (ARC-SCRIPT-6961) |
| R6942-5 | the stones of college 0 | They are dead critters in the map's data. The slide of a push (0x42FA50) moves its object by 0x43E770, whose notification (0x444270) runs the tile's script for type 15 or 16 with no life test. Ours dropped the notice of a dead one, so the way did not open | reconstruction slip, fixed |
| R6942-6 | after the test | 2411 is clear, so the masters, the hero's own too, offer their test again and give a medallion; 2615 keeps the portal closed, and the mastery refuses a second college | in the original's data, kept |
| R6942-7 | a lost medallion | The sixteen medallions have item flags 1: no no-drop flag, and a worth of 500, so one can be sold, or dropped and lost by decay. 2411 stays set and the own master gives none again (local flag 7). In Original a hero with a second college can go on by the replies of R6942-4; in Steamwoven DF13 closes that too. The reply of a hero with a pending test (21; 13 in 1975: local flag 7 set, flag 2412 + c clear, an intelligence of 5) leads to an answer that speaks of the medallion and does nothing (115; 410 in 1975, 121 in 1979, 114 in 1984) | in the original's data; kept in Original, fixed in Steamwoven, DF14, switch `LostTestMedallionStaysLost` (ARC-SCRIPT-7001) |

**Both rule modes** (owner decision 2027-01-01, no switch):

- Every reply that leads to an offer asks for the five spells of the master's college. The talk keeps another reply at each line.
- For a hero who already has the medallion without the spells (a save from before): the portal and the test stay open to it, and the end changes nothing. 2698 counts a college only with its medallion and its fifth spell; when it counts none, the hero is back in Tulla,
  the medallion and flag 2411 stay, 2615 is not set. After the fifth spell it goes through again and becomes a master. A hero who dropped the medallion on the way loses nothing either.
- A game in which 2615 is already set stays as it is: a save does not tell a wasted test from a passed one except by the missing mastery, and no installed script opens the portal again.
- No save field changes.

**Steamwoven only** (DF13): while a test is pending no master offers another. Each of the three lines keeps its other replies, the goodbye for everybody among them. A hero who already carries two medallions in a save from before keeps both, and the end of the test still gives both flags and the mastery of the lower college.

**Steamwoven only** (DF14, ARC-SCRIPT-7001): that answer hands the medallion over. While 2411 is set, a hero who has the medallion of that college, worn or not, himself or with a direct follower, gets none; else the master gives his own if he has it back, else
[one of ours](../../formats/own-prototypes.md#rows) that looks the same and is worth nothing. The reply asks for local flag 7, so only a master who gave a medallion answers.
One that lies in a chest is not searched for: when the hero fetches it he has two of one college. 2698 asks for each college once whether the hero has its medallion, so the end gives one flag, one reputation and one mastery, and 2615 closes the portal for the copy too.
Limits: a hero who cannot carry it finds it on his tile, where it does not count as held, so the same reply lays another, worth nothing, until he picks one up. In a save with two pending tests (two medallions, possible in Original) each of the two masters gives his own again.

Tests: `QuestScenarioTullaMasteryRealDataTests` (opt-in: the whole way of each college with four spells in both modes and then five; a medallion without the spells, over a save, in both modes; what a master pays; two medallions in Original, the second refused in Steamwoven; a companion on the way; a lost medallion for each college in both modes, none for who has one, the first one fetched later from another holder, as from a chest),
`DataFixTests`, `DataFixRealDataTests` (no way through any of the sixteen talks to the medallion without the five spells; in Steamwoven none to a second one while a test is pending), `ScrRepairsTests`, `AreaAiRouteTests`.

Set up by hand: the hero's level and spells, the fights (every foe is slain at the start), rest before each cast and casts without cost, the hero set beside a stone before each push. The walk, the keys, the doors, the jumps, the pushes and the scripts are the game's own.
