# Spell runs that name an object that stays behind (ARC-MAGIC-6993)

Source: [#6993](https://github.com/Simarglok/arcanum-steamwoven/issues/6993), found by the function audit V2. It continues [MX1 to MX6](spell-runs.md#spell-runs-at-the-players-change-of-map-arc-magic-058) and [TA17](spell-runs.md#spell-target-areas-arc-magic-007). Prose and addresses only. Read on 2027-01-01 in the exports of the 1.0.7.4 executable, one reader (F1); MX2 itself has two (F2).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6993-1 | spell runs at the teleport 0x44F7A0, the lists | After the source, the parent and the target it walks the list at +0x130 and then the one at +0x134, node by node; a zero handle passes, and the first handle that is not on the travel list ends the run at once (0x457270), before the next slot is read. | Original; `SpellRunTravelRules.Goes`, both modes |
| R6993-2 | travel list 0x4D3760, its test 0x4D3420 | The list holds the mover, its followers (without one told to wait) with theirs, and each item of their inventories as an entry of its own; the test compares the asked handle alone. So an item passes by who holds it, whatever the run's parent is. | Original; the session's place of the item (`HeldByTravellers`), both modes |

Installed records: 76 alone takes an effect off by the run's list at its END (`QuestScenarioCongealTimeTravelRealDataTests`); 202, the other record with the list bit, has an object flag, an eye candy and a destroy there.
