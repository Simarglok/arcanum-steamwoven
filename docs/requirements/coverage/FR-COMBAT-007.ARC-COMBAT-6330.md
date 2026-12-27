# [FR-COMBAT-007](FR-COMBAT-007.md), ARC-COMBAT-6330

The hero's shot flies whatever its weapon came from: a taken, bought or made bow, gun or boomerang uses its own projectile art as a starting-kit weapon does, and one without an art strikes at the action frame (PF1, PF2: 0x4B39B0 reads field 127 of the weapon itself; `AreaDefaultThrow.MissileArt`, `AreaHeroShotOriginTests`, the opt-in `QuestScenarioHeroShotOriginRealDataTests` over the installed weapons).

## Documents

[Projectiles in flight](../../world/hero-attack-runtime.md#projectiles-in-flight-arc-combat-016)
