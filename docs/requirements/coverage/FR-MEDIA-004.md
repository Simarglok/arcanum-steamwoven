# [FR-MEDIA-004](../ui-media-lifecycle.md#fr-media-004) — Ambient/positional sound and sector scheme transition

Status: Partial — in the viewer

## Implemented

The original's scheme slots in the session, the map and sector scheme, combat music (ARC-WORLD-040); a new game opens the starting map with the schemes of the map and the arrival sector (ARC-DEV-332); the scheme player (ARC-UI-041); positional sounds by the original's rules (ARC-UI-042); looping scenery sounds (ARC-RENDER-1126); sound actions of scripts (ARC-SCRIPT-040).

The journey over the world map plays the original's one looping song and the landing's schemes follow it (ARC-UI-5757, [travel music](../../audio/viewer-audio.md#travel-music)).

Combat music and its stinger follow the original's lock rules (ARC-WORLD-3650, -3809).

## Left

A scenery with one frame or made by the session has no loop sound (no issue).

Reservation: the change of scheme is not checked by ear.

## Documents

[Session sound](../../world/session-sound-runtime.md), [scheme player](../../audio/scheme-player.md), [positional sound](../../audio/positional-sound.md)
