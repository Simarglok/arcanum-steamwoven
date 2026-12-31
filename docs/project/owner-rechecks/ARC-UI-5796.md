## ARC-UI-5796 — the launcher's monitor list has names on Windows (2026-12-31)

On the ROG Ally X with Windows 11 and one more monitor attached, the desktop extended over both (Win+P, "Extend").

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Open the launcher (hold Shift while the game starts) and open the list of monitors at the end of the HD row. | "The system's choice" and both monitors by name: the attached one by its model, as in the Windows display settings, the handheld's own by its model or as "Built-in display". No "Monitor 1", "Monitor 2". | open |
| 2 | Choose the attached monitor and press Play. | The game opens on that monitor, not on the other one: the names are not swapped. | open |
| 3 | Quit. In the Windows display settings drag the attached monitor to the other side of the handheld's, press Apply, and open the launcher again. | The attached monitor is still the chosen one, and Play opens the game on it. | open |
| 4 | Quit, give the two monitors different scales in the display settings (for example 150 % and 100 %) and open the launcher again. | Both names are still there and still right. | open |
| 5 | Quit, take the cable out and open the launcher; put it back and open the launcher again. | Without the cable there is no list; with it the monitor is chosen again. | open |
