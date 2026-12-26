# [FR-MAGIC-002](../combat-magic-tech.md#fr-magic-002) — The spell book and prerequisites follow the college sequence

Status: Implemented

## Implemented

One spell book rule (ARC-MAGIC-004): learning the next rank by the minimums of level, Intelligence and Willpower, forced learning, removing the senior rank, mastery once at five ranks, ±1 Magick point per rank, a repeat check of the ranks when Intelligence or Willpower drops; the auto-level scheme buys with it too (ARC-WORLD-036);

the mastery of the hero and NPCs is saved (schema 25); the NPC books come from the creature fields of any map; learning and removal by the hero go through the common points path with the editor floor (checked against the exe, SB1–SB11; learning is oracle F3); the spells page of the character sheet in the viewer (ARC-MAGIC-008): 16 colleges, ranks, hints, `+` learns the next rank, `−` removes the senior rank above the editor floor, a refusal names the check that was not passed (checked against the exe, SG1–SG8).

Evidence: `SpellBookRulesTests`, `SpellBookStateTests`, `SpellBookOriginalExeTests`.

## Left

None that a player notices: a spell removed by a script stays on its hotkey (no issue, MT20).

## Documents

[Spell book](../../world/spell-book-runtime.md), [Magick research](../../research/magic-core-evidence.md), [auto-level](../../world/advancement-runtime.md), [spells page](../../rendering/terrain-viewer.md#spells-page-arc-magic-008), [Magick implementation plan](../../research/magic-implementation-plan.md)
