## ARC-DEV-6658 — the HD from one archive, on the Ally X (2026-12-29)

The launcher installs the whole HD from the file `steamwoven-hd.zip` that the Mac puts into Google Drive and iCloud Drive. This is a new function of
the project; the original has none.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | On the Ally X make `steamwoven-hd.zip` available offline in Google Drive and wait for the download. Start the launcher with the gamepad, go to the row "HD pack" and press "Install from archive…"; choose the file. | The row shows a bar and the gigabytes, and the window goes on answering. At the end a green sentence says that the HD of the archive's date is installed and HD is On; the date stands beside the button. | open |
| 2 | Press Play. | The game shows the HD interface at once, without another start. | open |
| 3 | Press the button again with the same file and press Cancel half way. Then Play. | "The install was cancelled. Nothing was changed."; the HD is the one from before. | open |
| 4 | Choose the file while Google Drive still has it only in the cloud. | A sentence says that the file is only in the cloud or gives no data, and Cancel works. | open |
