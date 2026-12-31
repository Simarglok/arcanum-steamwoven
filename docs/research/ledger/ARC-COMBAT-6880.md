# The get-up of a critter felled outside a round (ARC-COMBAT-6880)

2026-12-31, F1: follows from [R6878-1 to R6878-3](ARC-COMBAT-6878.md); no new reading, nothing run.
Source: [#6880](https://github.com/Simarglok/arcanum-steamwoven/issues/6880). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6880-1 | goal 62 node 4 0x42E460, get-up begin 0x42E590, end node 0x42B090 | The same outside a round: the get-up begins 200 ms after the fall ends, unpaid, and a critter that cannot act by then (paralysed, stunned, stoned) is refused and stands at once. | From R6878-1 to R6878-3, no new reading. The same switch, on in Original (ARC-COMBAT-6880); in Steamwoven the hero gets up at once, or lies until he can act |
