# [FR-UI-007](FR-UI-007.md), ARC-UI-6067

With HD on the sleep window and the Fate Point window are drawn at the scale of the strips they hang from, at the original's place in units ((573, 42) and (0, 41)): panel, text, row buttons and hit areas together. Before, they kept a whole scale of their own (1.0 beside strips at 1.8 at 1920x1080). With HD off nothing changed. The self-test clicks every row of both at 1024x768, 1920x1080 and 2560x1440. The status does not change.
