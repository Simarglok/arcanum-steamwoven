# A background that speaks like an idiot (ARC-SCRIPT-6943)

Read on 2027-01-01 from the exports of the retail 1.0.7.4 `Arcanum.exe` in `research-private/` (level F1), beside [BG5](character.md) and [R6927-1 to R6927-5](ARC-SCRIPT-6927.md). Both rule modes, no switch, no save schema change.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6943-1 | dumb test (0x45FC00) | For a critter: yes when the effective intelligence is below 5, or when the background (0x4C2690) is 55, 74 or 75. | Original. `QueryHeroDialogFacts` always said "not dumb"; fixed |
| R6943-2 | its callers | Six: the reply lister (0x414F50), the PC's phrases (0x4182D0) and class phrases (0x418390), the NPC's class and race lines (0x418480, 0x4185F0), which ask about the NPC, and the script's stat (0x447220), which asks about the object its line names. | Original. The first three ask about the hero; ours do the same, and the script's stat asks for the background of the hero only, since an NPC has none |
| R6943-3 | who does not ask | Everything else that reads the PC's intelligence reads the plain number: the quest reply (0x4C4C00) and the logbook's choice of the texts for a low intelligence. A clever hero with such a background gets the normal quest replies and a normal logbook. | Original; ours already did, a test holds the quest reply |

Installed: dialog 1727, node 134, a hero of intelligence 8. Backgrounds 54 and 56 are offered reply 135 (intelligence 5 and up), backgrounds 55, 74 and 75 reply 136 (4 and below).
