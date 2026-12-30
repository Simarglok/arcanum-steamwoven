# [FR-UI-007](FR-UI-007.md), ARC-UI-5807

Behind a switch that is on by default since [ARC-UI-6780](FR-UI-007.ARC-UI-6780.md) (the settings line `strip glow`, the launcher's tab "HD effects"): in the HD look the liquid of the health and fatigue columns and the burning experience lamps light the kit's strip around them, and their levels move in 0.3 s (`StripGlowRules`, `LevelGlide`, unit tests; the `bar` stage checks the switch and the final level). The Original look and the HD look with the switch off are unchanged. The status does not change.
