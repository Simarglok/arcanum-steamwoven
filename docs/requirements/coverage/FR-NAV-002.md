# [FR-NAV-002](../world-travel-runtime.md#fr-nav-002) — Passability is computed for a specific step and actor state

Status: Partial — in the viewer

## Implemented

A directed step by the T0 step data of each map, doors by the player's attempt to open, windows, the live actor layer; containers and scenery destroyed or disabled by an attack no longer block the step of the hero and companions (ARC-WORLD-065, checked in the exe, FC1–FC3); the passability overlay.

A long walk route also reads removed objects (ARC-WORLD-060).

Outside combat, living creatures do not block the plan and steps of the PC (ARC-WORLD-073/074) and of a companion, the companion's combat mode is read from the session (ARC-WORLD-075, LR10–LR11).

A dead PC or NPC blocks no planned or admitted step of the hero, a companion or an NPC, in both rule modes (ARC-WORLD-4594, LR12, checked in the exe).

ARC-WORLD-121 picks the approach cell from the same source of estimates and executes in the cave regression only steps with the status Open.

## Left

None known; the pieces of Wall of Force and Wall of Stone block a step since ARC-MAGIC-5460 (FR-MAGIC-008).

## Documents

[Step data](../../world/area-step-assessment.md), [overlay](../../rendering/passability-overlay.md), [damage to objects](../../world/object-damage-runtime.md)
