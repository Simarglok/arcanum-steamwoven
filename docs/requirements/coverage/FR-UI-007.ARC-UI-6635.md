# [FR-UI-007](FR-UI-007.md), ARC-UI-6635

The HD pack import refuses an item picture whose edge it would cut to a visible step, `item_batch.py edge` brings such an edge inside the original's outline, and `hd_pack.py items-missing` names every used item picture the installed pack does not hold ([how](../../workflow/hd-pack.md#item-pictures-arc-ui-6180)). Five installed pictures (inventory 9096, 2171, 2026 and 2029, worn 2074) have an even edge. Of 1015 used pictures 1013 are in the pack. The status does not change.

## Left

The two exceptions known then were the idol 9095, in the pack since [ARC-UI-6651](FR-UI-007.ARC-UI-6651.md), and the goddess 9124, which the owner installed from a picture of their own. The list of exceptions ([`item-pictures-missing.tsv`](../../ui/item-pictures-missing.tsv)) is empty since then.
