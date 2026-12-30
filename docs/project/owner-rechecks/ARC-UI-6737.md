## ARC-UI-6737 — the launcher opened with the gamepad alone (2026-12-30)

On the ROG Ally X, with the pad alone. A start that goes straight to the game now also looks for View, as it does for Shift; "Show this screen at every start" is off and the game folder is chosen already. Steps 4 to 6 (ARC-UI-6743) can be done on the Mac too.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Start the game from the Windows desktop or from Armoury Crate and hold View until something shows. | The launcher opens. | open |
| 2 | The same with View pressed only after the window of the game has come. | The launcher opens when View is held within the first second; else the game starts. | open |
| 3 | Start the game with A and keep A held. | The game starts; the launcher stays closed. | open |
| 4 | In the launcher press "Install from archive…", pick the archive, then Cancel. | A question "Stop the installation?" with the focus on "Go on". A goes on; Stop stops, and the HD from before is still there. | open |
| 5 | Press Cancel twice quickly. | The question comes and stays; nothing is stopped. | open |
| 6 | Change the rules or a check box, press Quit without Play, open the launcher again. Then Reset settings, Quit, and start the game. | The choice was kept. After Reset the game starts and does not ask for its folder. | open |
