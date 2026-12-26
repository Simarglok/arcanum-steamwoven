# [FR-CHAR-015](../characters-skills.md#fr-char-015) — Buying and returning attribute points

Status: Implemented

## Implemented

Automatic attribute purchases by the auto-level scheme from the base value (AL4); the shared path for spending and returning points in the session (ARC-WORLD-052): attributes, hit points and fatigue, the `StatCost` cost, a refusal at the maximum by the effective value, a return only while the editor is open down to the value at the time of opening (strict in both modes), a lowering guard by skills, spells and degrees (checked against the exe, CP1–CP12);

spell ranks through the same path (ARC-MAGIC-004, SB8, SB10).

The attribute page in the viewer sheet and in the creation-mode editor (ARC-UI-034, `AreaStatsPage`, checked against the exe CP3, CP4, CM8): hit points, fatigue and eight attributes in the original's order with the price of the next point, "+" and "−" through the shared session path down to the value when the sheet was opened.

At character creation the points stay free until the game starts, including after a return from the opening shop (owner decision 2026-10-28, CM4, OS6, both modes).

In the sheet in the original's layout a refusal writes the `charedit.mes` text with sound 3004 (ARC-UI-078, CHW23); the reason for a "−" refusal is taken by the original by the value minus two, Steamwoven names the one found by the pool.

Evidence: `PointPoolStateTests`.

## Left

Reservation: the reason text of a refused "−" differs from the original's by design.

## Documents

[point pool](../../world/character-point-pool.md), [spell book](../../world/spell-book-runtime.md), [Auto-level](../../world/advancement-runtime.md), [skills](../../research/skills-evidence.md), [character sheet](../../rendering/terrain-viewer.md#skills-page-arc-ui-009), [editor in creation mode](../../rendering/terrain-viewer.md#character-editor-in-creation-mode-arc-ui-034)
