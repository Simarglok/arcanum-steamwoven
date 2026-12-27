# Order of several effects on one object (ARC-RENDER-6439)

Source: [#6439](https://github.com/Simarglok/arcanum-steamwoven/issues/6439). It carries on [R6433-6](ARC-RENDER-6433.md). Prose and addresses only. Read on 2026-12-28 in the exports of the 1.0.7.4 executable (F1); no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6439-1 | object draw 0x43B390 | Per object: the underlays (field 8) are queued from place 0 to 3; then the places 6 down to 0, in each the foreground part (field 6) and the background part (field 7), each kind on its own counter. So the part in place 0 is drawn last of its kind, except the underlays, where it lies lowest. | Original (kept) |
| R6439-2 | begin node 0x4315B0 with the search 0x4CD7A0; add 0x4CCF70 | An effect that runs as a goal of its own takes its places at its first begin, not at the add: the first empty entry of each list its parts go to, each list for itself. The add only tests that there is one. A cast eye candy (no goal of its own) is written into its places by the add. | Original (kept) |
| R6439-3 | finish node 0x431A40 | The end empties the entries, so the next effect takes them; a later effect can thus lie over an older one. A looping effect keeps its places over its rounds. An effect queued under another takes its places at its own begin. | Original (kept) |
| R6439-4 | the goal's data (0x4315B0) | The places are part of the goal's data and are saved with it: the begun flag is kept, and a begin after a load searches no new ones. | Original; ours differs after a load, below |

**What the game draws.** `AreaEyeCandyPlaces` (World) keeps the places for `AreaEyeCandyHost`, the shown effects carry them, and `AreaPartOrder` orders the parts of one owner by them. There is no rule mode: both draw so.

**The one known difference.** The places are not saved. After a load the shown effects take places again in the order of the goal table. So two effects on one body can swap which lies on top after a load, when an older effect had ended before the save. The next task that changes the saved eye candy goal (`GoalEyeCandy`) for another reason can take the places along as a field.

**Where it shows.** Most light effects add their colour, and then the order cannot be seen among them. It shows when one of the two covers what is under it: the blood of a hit on a creature with a lasting spell lay over the spell's light and now lies under it.
