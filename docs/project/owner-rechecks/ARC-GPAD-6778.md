## ARC-GPAD-6778 — no press of the D-pad is lost when the thumb rolls (2026-12-31)

A direction pressed while another one was still held did nothing. Now the one pressed last counts, on every page of the pad's interface.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Open the bag with the pad, press the right stick on a thing, then roll quickly over the D-pad: down, right, down, right. | The thing moves one cell for every press. | open |
| 2 | Hold down on the D-pad in a long list and tap right or left on the way. | The list does not jump by an extra row when you let go of the side; held on, it runs again after a short moment. | open |
