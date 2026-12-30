## ARC-GPAD-6707 — picking folders in the launcher with the gamepad (2026-12-30)

On the ROG Ally X, in the launcher (hold Shift while the game starts), with the pad alone unless a step says otherwise.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Focus on "Choose folder…", A. | A list in the launcher, not the window of Windows. It begins at the game folder in use, or at the places when none is known. The text is easy to read, and the row in focus is seen at a glance. The game folder begins on "Use this folder". | open |
| 2 | B again and again. | One folder up each time, the focus on the folder you came from; then the places: home, downloads, every drive; then the launcher again, nothing changed. | open |
| 3 | From the places open drive C: (and the memory card, if there is one), go to the game's folder, "Use this folder". | The launcher shows the folder and checks it as it does after the system's window. | open |
| 4 | In a long folder: LB and RB, the D-pad and the left stick. | Ten rows at once, or one; the row in focus is always seen. | open |
| 5 | Open a folder Windows does not let you read (`C:\System Volume Information` is not shown; try another user's folder in `C:\Users`). | A red line says that it cannot be read, the list stays. | open |
| 6 | "Install from GOG installer…", if `innoextract` is there. | Only folders and `.exe` files; after the file the list asks for the folder to unpack into and offers a new one. | open |
| 7 | "Install from Steam…", then "Change…" and "My download is somewhere else…". | The same list; the picked folder stands in the line "Copy into". | open |
| 8 | In the list tap a row with the finger, drag the list, tap Cancel. | The row opens, the list moves, Cancel closes it. | open |
| 9 | Tap "Choose folder…" with the finger, then the same with a mouse if there is one. | The window of Windows, as before. | open |
