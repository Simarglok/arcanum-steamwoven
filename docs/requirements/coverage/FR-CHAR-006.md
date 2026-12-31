# [FR-CHAR-006](../characters-skills.md#fr-char-006) — Contextual background effects

Status: Partial — in the viewer

## Implemented

14 context backgrounds and the effects of all blocks (ARC-RES-027, F0); the hero's background id in the session (ARC-WORLD-069, schema 36, checked against the exe BG1–BG8): "Magick Allergy" does not let the hero equip a magickal item, "Technophobia" does not let the hero take a technological one (pickup, search, `IN`, an assembly product, taking off what is worn);

an NPC has no background.

A created item keeps its complexity on drop, pickup, transfer to an NPC and in the save (ARC-WORLD-083, schema 41, checked against the exe MC1), so an assembly product refused to a Technophobia stays unavailable to them on the ground.

The background can be chosen at creation and the session sets its effect; the mage backgrounds 62 to 65 move magick points (ARC-MAGIC-028) and 66 to 68 the four primary stats by the tile and light at the hero (ARC-SKILLS-4006, BG6); every reader of the hero's stats sees it: the fight, the maxima, the skills, the dialogs, the buying of points and the creation (ARC-SKILLS-6861).

The Educator background (51) teaches the followers (ARC-SKILLS-5772, [FR-CHAR-018](FR-CHAR-018.md)).

A hero with background 55, 74 or 75 speaks like an idiot in every talk, at any intelligence (ARC-SCRIPT-6943, [ledger](../../research/ledger/ARC-SCRIPT-6943.md)). Tests: `AreaDumbBackgroundTalkTests`, `HeroStateTests`; opt-in `QuestScenarioDumbBackgroundRealDataTests`.

## Left

Background 78 gives no dark sight (BG5; no issue).

## Documents

[Backgrounds](../../world/equipment-runtime.md#backgrounds-arc-world-069), [Context backgrounds](../../research/starting-hero-evidence.md#context-backgrounds-fr-char-006)
