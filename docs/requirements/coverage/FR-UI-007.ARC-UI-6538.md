# [FR-UI-007](FR-UI-007.md), ARC-UI-6538

The launcher's tab "HD effects", shown with HD On, holds the player's settings of the strip's glow (switch, strength, lamps, health column, fatigue column, smooth levels) and of the light of the world in its three groups (`HdEffects`, unit tests of the settings lines, the launcher self-test, the `launcher` smoke stage). With them HD Off in the launcher is final (ARC-UI-6534, `HdStart`): nothing of HD is read and nothing in the game switches it on; with HD On the H key switches the look for that run only. The status does not change.
