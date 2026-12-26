# [FR-WORLD-015](../world.md#fr-world-015) — Optional effects and transition time

Status: Partial — in the viewer

## Implemented

The order of the request's effects (fade out, sound, two movies, time advance on the old map, then fade back in only after a transition that ran to the end) is decided as pure rules (ARC-DEV-112, MIG11 S1, by 0x4D3460).

With ARC-DEV-113 a script's fade-and-teleport sets the flags of action 102 (re-read at 0x449A85), and the session advances game time by its seconds on the old map before the transfer.

With ARC-DEV-115 the start of a new game asks for flags 0x45 (both movies and the fade back in; the start procedure runs the fade-out itself), and a world-map landing for flag 0x20.

With ARC-DEV-204 (B16) the viewer shows: a 2 s fade-out that holds the hero's transition (flag 0x2), a fade back in at the end of the transition (0x4), a sound on the hero at the departure point (0x10), a black screen with a clock (art 601, top right corner) while another map loads, a quick load that opens another map included (ARC-UI-1362, [LS4](../../research/ledger/world.md#load-screen-and-transition-presentation-arc-dev-204); ARC-UI-1504: the same-map load shows it too, for at least one drawn frame before the session is adopted);

ARC-UI-3503 ([LS5, LS6](../../research/ledger/world.md#load-screen-and-transition-presentation-arc-dev-204)): "Last Save" writes "Loading Save Game..." on the black screen in the original's font, and a load chosen in the load window keeps that window's frame under the clock ([CP17](../../architecture/change-of-place.md#the-b16-read-of-the-executable)).

Movies play through the package's FFmpeg program (ARC-RENDER-1170, ARC-DEV-5788), among them the new-game movies and action 103's (FR-MEDIA-001).

## Left

The movie numbers a teleport itself carries are only logged: the installed scripts always give 0 (no issue).

A transition ends combat mode, except a teleport on the same map (ARC-COMBAT-3632).

## Documents

[Change-of-place request](../../architecture/change-of-place.md), [Transitions in map mode](../../rendering/area-map-mode.md#map-transitions-arc-world-031)
