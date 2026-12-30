## ARC-DEV-6759 — no old HD archive in the trash of Google Drive (2026-12-30)

`./arcanum hd-archive --publish` now writes the new archive into the same file of Google Drive, so no old copy goes to the Drive's trash. The Mac cannot see the trash in the browser. This is a function of
the project; the original has none.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Before the next publish of the HD archive open Google Drive in the browser: note the used space (Storage) and empty the trash of old `steamwoven-hd.zip` files if any are there. After the publish, when the upload has ended, open the trash and Storage again. | The trash holds no new `steamwoven-hd.zip`, `steamwoven-hd.json` or `.tmp` of them, and the used space has grown by no more than the difference between the two archives, not by another 3.4 GB. | open |
