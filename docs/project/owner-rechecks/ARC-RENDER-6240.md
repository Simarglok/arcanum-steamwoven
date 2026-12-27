## ARC-RENDER-6240 — spell effects on a creature that stands in water (2026-12-27)

A creature that wades had the effects of spells drawn 15 pixels too high. Now they are as low as in the original.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | In the Tarant sewers cast a spell with a visible effect (Harm, for example) on a creature that stands in the water. | The effect lies on the creature, a little lower than on one that stands on dry floor. | open |
| 2 | Cast the same spell on a creature on dry floor. | The effect stands as it did before. | open |
