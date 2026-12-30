## ARC-DEV-6659 — the launcher finds a newer HD archive, on the Ally X (2026-12-30)

The launcher looks into one folder for a newer `steamwoven-hd.zip`. This is a new function of the project; the original has none.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Open the launcher (hold Shift at the start). With the gamepad go to the row "HD archives", press "Choose folder…" and choose the folder `Steamwoven` of Google Drive. The folder window is the one of Windows: use touch there. | The row names the folder and what is in it; no box appears, and Play can be pressed at once. | open |
| 2 | Look at the line while the archive in that folder is newer than the installed HD. | Google Drive in mirror mode (an ordinary folder): a green line "newer HD of" the date. Streaming mode (a disk of its own, often G:): the same with "may still be in the cloud". The button reads "Install HD of" that date. Please say which of the two it is. | open |
| 3 | Make the file available offline, press the button and wait for the end. | The HD of that date is installed; the line says "no newer HD", at the next start too. | open |
| 4 | Streaming mode only: with a newer HD that is not available offline press the button, then Cancel. | The row counts the gigabytes slowly or says that it waits; Cancel ends it and nothing is changed. | open |
| 5 | With the gamepad press "Forget", then close and open the launcher. | The row has no folder and offers nothing. | open |
| 6 | Choose the folder again, close Google Drive (its disk goes away) and open the launcher. | "the folder is not there"; the launcher opens as fast as before. | open |
