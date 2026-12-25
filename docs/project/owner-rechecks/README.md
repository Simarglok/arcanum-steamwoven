# Owner checks, one file per task

What the owner compares by hand with the original game. The owner reads every check in one place, `./arcanum qa`: it
shows the older [owner re-check list](../owner-recheck-list.md) and all files of this folder as one list.

A task that changes something the owner can see adds one file to [this folder](./), named by its code: `ARC-TYPE-NNN.md`. The file starts
with its section and needs no entry in any index:

```markdown
## ARC-TYPE-NNN — what the check is about (2026-12-31)

One or two sentences on what changed, in game terms.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | What to do, and on which map. | What the original does. | open |
```

A later step of the same task goes into the same file; a step of a section that still stands in the older list goes there.
The meaning of the columns and statuses: [owner checks](../../workflow/owner-checks.md#the-format).
