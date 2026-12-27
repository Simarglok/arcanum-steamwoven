# [FR-LIGHT-009](../lighting-time.md#fr-light-009) — Object, overlay and carried sources

Status: Partial — in the viewer

## Implemented

The light of worn items by effective power levels and the largest size (equipment rules, ARC-WORLD-028).

Object light is read in the data (ARC-DATA-039, `ObjectLightReader`: the main one and 4 overlays; 6 809 lights on the interiors and two windows of the main map) and since ARC-RENDER-030 is drawn in map mode together with the stationary light (the shadow of trees and buildings is DARK; the smoke runs k'na tha, caladon-castle and the Crash Site windows).

Data census (ARC-RES-069): 13 809 lights on scenery, 60 on mobiles, 0 overlays.

Read in the exe (ARC-RES-069): the build at sector load, the move and switch-off together with the object, and the creature's carried light (light ART 1, color by size).

Animated object light steps through frames (ARC-RENDER-031).

The light of the hero's worn items is drawn and follows the hero (ARC-DEV-335, V7d, stage `worn-light`); the saved light of companions and NPCs follows them (ARC-DEV-353, stage `critter-light`).

The light of an NPC whose worn items the session recalculated follows them (ARC-MAGIC-1561), also on the body of a companion that died away from its home map, and a visitor's saved light comes along with it (ARC-RENDER-5795), a toggled scenery's lights follow its off flag (ARC-SCRIPT-2585) and a moved body is lit at its present cell and step offset (ARC-RENDER-4188, -4992).

An AI-walked NPC changes its light tile at the half-step (ARC-RENDER-5143, merged after the recheck's main commit).

An NPC that walked is drawn and lit without its map data's pixel offset (ARC-RENDER-5144, stage `walked-offset`), and the eye candy on a walking NPC or companion slides with its body (ARC-RENDER-5382, the same stage), as does the eye candy on the walking hero (ARC-RENDER-5421); an action's end drops that offset too, a companion's as an NPC's, and it is saved (ARC-RENDER-5384, schema 113);

a knockback interrupted half way leaves an NPC or a companion at its last pixel offset (ARC-RENDER-5551), from which a flight first steps opposite to the facing under Original (ARC-RENDER-5552); the hero's push leaves it the same way (ARC-RENDER-5593), the offset is saved (ARC-WORLD-5697, schema 115) and forces the first step of its next walk along its facing (ARC-WORLD-5698).

A walking body and the hero are lit once a tile, at the edge they enter by, and inside it only when a light near them or the ambient changes (ARC-RENDER-5680, stage `walked-offset`).

A companion is drawn in its own facing after a map change and a load, before it moves (ARC-RENDER-5871, stage `follower-home`).

An NPC with a dialog that walked or was turned by its greeting joins, and is drawn, where it stood in its own facing (ARC-WORLD-5873, stages `transfer` and, in the town, `follow-town`).

## Left

The pinned regression profiles have no object light.

## Documents

[Object light in map mode](../../rendering/area-lighting.md#object-lights-in-map-mode-arc-render-030), [equipment](../../world/equipment-runtime.md), [light on all maps](../../rendering/area-lighting.md)
