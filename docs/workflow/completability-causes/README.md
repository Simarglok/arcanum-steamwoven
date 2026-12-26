# Why a finding is known, one file per task

The [completability checks](../completability-checks.md) pin every finding by its identifiers. The causes known before
2026-12-26 stand in that page. A later cause goes into a file of [this folder](./), so that two branches never write to
the same place:

- **A defect of Steamwoven**: `ARC-TYPE-NNN.md`, named by the issue that will mend it. The PR that mends it deletes the file.
- **A fact of the data or a limit of the check**: a file named by the task that found it. It stays.

One line per cause, with a blank line between two of them and no totals, since the pins files hold the numbers:

```markdown
# ARC-SCRIPT-5410 — the forced join and unwait are not admitted

`response-blocked` ... `jo` or `uw`: defect; the dialog flow refuses both operations.
```

No index names the files. `grep -rn 'response-blocked' docs/workflow/completability-c*` searches the page and all of them.
