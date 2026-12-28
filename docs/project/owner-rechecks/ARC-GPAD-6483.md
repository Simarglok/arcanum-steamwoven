## ARC-GPAD-6483 — a gamepad behind the report windows (2026-12-28)

While the bug report (Ctrl+B) or the owner-checks window (Ctrl+Q) was open, a gamepad's buttons still worked the game or the menu behind it. Now they reach nothing behind it. The original has neither window, so `same` means "works as described".

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | In the game, press Ctrl+B, then the gamepad's Menu button; close the report with Escape. | No settings window opens, neither behind the report nor after it closes. | open |
| 2 | Press Escape for the game menu, then Ctrl+B. Press the cross up and down on the gamepad, then close the report with Escape. | The same menu with the same row marked as before the report. | open |
| 3 | Repeat steps 1 and 2 with Ctrl+Q instead of Ctrl+B (Ctrl+Q closes that window too). | The same as with the report. | open |
