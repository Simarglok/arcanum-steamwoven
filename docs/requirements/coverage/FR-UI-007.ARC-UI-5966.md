# [FR-UI-007](FR-UI-007.md), ARC-UI-5966

The ring and the dome of the menus' Back and Next stand on one point at 2560x1440, 1920x1080 and 1024x768, idle, hover and pressed (at most 0.011 units apart; `SteamwovenKitSeat`, #4287). `centring_check.py` measures the drawn dome and fails half a pixel between them. The status does not change.
