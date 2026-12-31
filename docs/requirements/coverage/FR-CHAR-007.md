# [FR-CHAR-007](../characters-skills.md#fr-char-007) — Starting kit by background

Status: Partial — in the viewer

## Implemented

The gold and items of the pre-made hero's `InvenSource` set in the session inventory, the best items equipped from the start (ARC-WORLD-034).

New character: the opening shop (window 15, ARC-UI-036, checked against the exe OS1–OS6) gives the background's money and items, clothing by gender and armor size (a jacket if the wear check refuses; neither when the background gives body armour, ARC-WORLD-6850; ammunition is one pile with its units, ARC-WORLD-6857), lockpicks and bandages for points invested; the start equips the best weapon and armor into empty slots;

the set is made anew each time the shop opens, so going back and choosing again does not double it.

Barter with the shop map's merchant (ARC-UI-038, checked against the exe OS7–OS10): the character session is created at the start of ShopMap, the merchant (the first NPC of the map) forgets the hero, their inventory is cleared, the chest is restocked, the barter window opens over the shop; Accept continues the game on this session with the purchases (best weapon and armor, then teleport to the starting map), Back discards it.

With ARC-UI-069 the shop window and barter in the original's layout (strips, Accept and Back buttons, the barter window at (0, 41); MW30).

## Left

An item of the starting set with a get script makes the opening shop refuse it (no issue; no installed set is known to hold one).

The random sets of pre-made heroes are not read ([#5783](https://github.com/Simarglok/arcanum-steamwoven/issues/5783), parked: no installed hero has one; the original gives a hero no purchase list).

## Documents

[Starting hero](../../world/starting-hero-runtime.md), [research](../../research/starting-hero-evidence.md#pre-made-heroes-at-the-start), [opening shop](../../rendering/terrain-viewer.md#opening-shop-arc-ui-036)
