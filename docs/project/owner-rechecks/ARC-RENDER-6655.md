## ARC-RENDER-6655 — the separate drawing thread is not applied on Windows (2026-12-31)

On the ROG Ally X with Windows 11.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Open the launcher (hold Shift or View while the game starts), go to Advanced and to the line "Drawing thread". | The help at the right says "Separate is not applied where the game draws with OpenGL, as on Windows: it would crash. The game draws the safe way and keeps the choice." | open |
| 2 | Choose "Separate" and press Play. | The game goes on into the main menu in the same window; it does not close and start again. | open |
| 3 | Load a save, open the inventory and the character window, quit and start again. | No crash. "Drawing thread" still says "Separate". Put it back to "Safe" if you like; it changes nothing on this device. | open |
