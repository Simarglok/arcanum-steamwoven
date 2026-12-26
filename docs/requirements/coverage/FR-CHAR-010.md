# [FR-CHAR-010](../characters-skills.md#fr-char-010) — Racial attribute limits

Status: Implemented

## Implemented

Race limits when a value is set, clamping of the effective value; the auto-level scheme purchases respect them; the player's purchases on the attribute page go through the shared point path with a refusal at the maximum (ARC-WORLD-052, ARC-UI-034, FR-CHAR-015), the refusal shows `charedit.mes` 17 (ARC-UI-078).

Evidence: `PointPoolStateTests`; the refusal at the maximum reads the race's range through the effective value.

## Left

None.

## Documents

[Attributes](../../world/character-stats-runtime.md), [auto-level](../../world/advancement-runtime.md)
