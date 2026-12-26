# [FR-CHAR-005](../characters-skills.md#fr-char-005) — Choosing a permitted background

Status: Implemented

## Implemented

79 background blocks and the eligibility rule are researched (ARC-RES-025).

The `BackgroundTable` reader (ARC-DATA-044, checked against the exe BD1–BD8): `rules\backgrnd.mes` and `mes\gameback.mes` from the base sources, blocks, eligibility by race/gender/`ANY`/`NPC`, forward/backward search and creation buttons with wrapping, the description and effect number for `background_set`, the name and the description text;

on the installed data 79 blocks, 67 available to the PC, the count by race and gender = CC-06.

Setting and clearing the hero's background in the session (ARC-WORLD-097, schema 54, checked against the exe BD9–BD11): `SetHeroBackground` stores the background and description numbers and adds an effect with cause 1, `ClearHeroBackground` (test seam) zeroes both numbers and removes the first effect with cause 1;

a clear before a set does not accumulate the effect.

New-character window (ARC-UI-030, NW1, BD4, BD10): the background buttons cycle through the valid blocks with wrapping and set the block with the description number and the effect, a race or gender change resets it, the name and the description text from `mes\gameback.mes` are shown; Accept sets the chosen background with its effect in the new hero's session.

With ARC-UI-068 the description number (field 0x102) arrives in the session hero and for the pre-made hero (their backstory, 1039..1050), and the window in the original's layout shows the background's backstory or the race and gender text on hover (MW27–MW29).

The background's starting set (money and items) is given by the opening shop (ARC-UI-036, FR-CHAR-007), the shop map's merchant by ARC-UI-038.

Evidence: `HeroBackgroundChoiceTests` and `BackgroundStateTests`.

## Left

None.

## Documents

[Backgrounds](../../research/character-creation-evidence.md#backgrounds-and-starting-gold), [ledger BD1–BD8](../../research/ledger/character.md#background-table-arc-data-044), [BD9–BD11](../../research/ledger/character.md#hero-background-in-the-session-arc-world-097), [setting and clearing](../../world/equipment-runtime.md#setting-and-clearing-the-background-arc-world-097), [new-character window](../../rendering/terrain-viewer.md#new-character-window-arc-ui-030)
