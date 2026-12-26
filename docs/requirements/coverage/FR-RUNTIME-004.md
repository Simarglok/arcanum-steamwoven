# [FR-RUNTIME-004](../world-travel-runtime.md#fr-runtime-004) — An actor's appearance is resolved from race, gender, body and equipment

Status: Partial — in the viewer

## Implemented

The hero is drawn with the body of their race and gender (ARC-UI-039, HB1–HB4: stand, walk, run, jump, attack without a weapon, body step and tempo); NPCs are drawn by their T0 frames, the lying ones by the last fall frame; walking companions and AI NPCs by their walk and run ART with a turn and a stand after a step (ARC-WORLD-111).

The hero wears armor (ARC-WORLD-112, BA1–BA6), and in combat mode a weapon and shield (ARC-RENDER-037, `WeaponArtRules`, WA1–WA8; low attack and boomerang — ARC-RENDER-039); an NPC plays the attack ART with its own weapon and shield (ARC-RENDER-038, `AreaAiAttackArt`), NPC fall, get-up and dying are drawn from table runs (ARC-DEV-137, ARC-RENDER-040).

A companion and an NPC show the body armour, weapon and shield they wear now (ARC-RENDER-4174, -4176, -1485, -1544, -5123), an NPC's attack plays at its weapon speed, and fidgets, the stealth walk and monster bodies are drawn (ARC-COMBAT-4061, ARC-RENDER-2539, ARC-MAGIC-1219).

## Left

No body plays the skill, use, pickup, healing or lock-picking animation (no issue, FR-CHAR-019), and an NPC that casts shows no casting eye candy (no issue, FR-MAGIC-012).

The Speed value does not change the walk (no issue, FR-CHAR-011).

## Documents

[Actor visual contract](../../rendering/actor-visual-contract.md), [walking and running](../../world/gait-runtime.md)
