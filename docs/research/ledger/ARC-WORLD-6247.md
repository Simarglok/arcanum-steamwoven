# The insert-item script of an item that enters a junk pile (ARC-WORLD-6247)

2026-12-28. The function's behaviour is [R5774-1](ARC-WORLD-5774.md) (one reading, 2026-12-27), read no further here; this page adds what the installed scripts do there. Source:
[#6247](https://github.com/Simarglok/arcanum-steamwoven/issues/6247). The data: every script of the installed game at point 21 ([IV6](scripts.md)), decoded from the archives, and the prototype file of the junk pile.

| ID | What | Finding | Verdict |
| --- | --- | --- | --- |
| R6247-1 | the 41 scripts at point 21 (74 placed items, 12 prototypes) with a junk pile as the triggerer | **They ask for the triggerer by type or name** (1021, 1027, 1029, 1494, 1721, 2390, 2631, 2760, 2910, 2947, 2999, 3056, 30283): a pile is a container (type 2) named 1200 (prototype 3043), which none of them names, so their first branch is not taken; no item is destroyed in a pile (68 waits for a named NPC). **They act on the triggerer**: a rumour (1103, 1566), experience (1191) and an effect (30017) do nothing on an object that is no critter. **They do not look at it**: flags, a toggle of the item, the art of a case nearby. A pile thus never moves a quest back and gives no experience twice: 2722, 2734 and 1191 take themselves off the item at the first insertion, the hero's own pickup as a rule, and 2109 only raises its quest to 3, as every pickup does. 1239 turns into 2910, which clears flag 2683 for a pile as it does for the hero. | Data |
