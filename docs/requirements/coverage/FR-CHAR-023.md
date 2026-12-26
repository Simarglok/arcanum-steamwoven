# [FR-CHAR-023](../characters-skills.md#fr-char-023) — Blessing and curse records

Status: Implemented

## Implemented

Lists of the hero's blessings and curses with the time of receipt and the effect (checked against the exe, BC1–BC6), the module tables.

The journal tab "blessings and curses" shows them (ARC-UI-080, LB19), the SCR actions add and remove them, and every add posts the receipt message (line 1000, BC7, ARC-UI-3873).

Evidence: `BlessingStateTests` and `AreaBlessingMessagesTests`.

## Left

Parked ([#3875](https://github.com/Simarglok/arcanum-steamwoven/issues/3875)): the blessing changes no installed script reaches in an NPC wearer's item run or together with an effect action (TZ36).

## Documents

[Blessings and curses](../../world/durable-effects-runtime.md#blessings-and-curses-arc-world-035)
