# [FR-UI-007](FR-UI-007.md), ARC-UI-5807

A trial behind a switch that is off by default (the settings line `strip glow`, the launcher's "Glowing lamps and columns"): in the HD look the liquid of the health and fatigue columns and the burning experience lamps light the kit's strip around them, and their levels move in 0.3 s (`StripGlowRules`, `LevelGlide`, unit tests; the `bar` stage checks the switch and the final level). The Original look and the HD look with the switch off are unchanged. The status does not change.
