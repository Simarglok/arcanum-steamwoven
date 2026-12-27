# The line of a spell at a target beside the caster (ARC-AI-6294)

2026-12-27, one reader, the decompiled exports only, F1, no oracle run. Source: [#6294](https://github.com/Simarglok/arcanum-steamwoven/issues/6294). It goes on from [R6288-3](ARC-AI-6288.md).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6294-1 | AI spell or item use check (0x4AE720) | For a target other than the caster the line goes from the caster to the target's location field through 0x4ADE00, the same function an attack uses; the distance is not asked, so a target beside the caster is no special case. 0x4ADE00 marks the step into the target's tile as the last one, and on a last corner step what stands on the two side tiles is skipped (AW14, R6288-3). A cost of 100 or more, or a blocker other than the target, refuses with 5 (SP7, SP8). | Original, in both modes for an adjacent target |
| R6294-2 | the cast's own line of fire (0x456BC0, asked by the invocation check 0x4564E0) | The same 0x4ADE00 to the target tile or the target's location; a blocker that is shoot-through or the target passes (IV4). So a spell the AI's check lets through at a target beside the caster is not stopped here by a side tile either. Every cast with a parent other than the target comes through it: the AI, the player character, and a script that names a caster. | Original, in both modes for an adjacent target |

Only our Steamwoven correction of AW13 and AW14 let a thing on a side tile stop these two lines. Both now read a tile beside the caster as an attack does (`LineOfFireRules.ReachTrace`; `AreaAiHost.LineOfFire`, `AreaSpellCastMap.LineOfFire`).
With the first alone the AI would choose the spell and the cast would refuse it. A longer line keeps the correction. The screen-left diagonal (x + 1, y − 1) goes over a side tile, so a thing there stops a spell in both modes, as it stops an attack.
The AI's grenade (0x4AC910) keeps the plain line: in our port it is thrown only at a distance above the blast radius, in both modes (TH3), so not at a target beside the thrower.
