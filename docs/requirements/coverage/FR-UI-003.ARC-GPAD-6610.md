# [FR-UI-003](FR-UI-003.md), ARC-GPAD-6610

The pad's choice of a target shows, under the Steamwoven rules, the chance of the act at the meant one (a throw, healing, a lock, a trap, a spell being resisted in whole or in part) and what would refuse it: reach, line of sight, strength (`SessionSpellCaster.ForecastCast`, which asks what the cast asks and spends nothing). The Original rules show neither.

Evidence: `SessionSpellCasterTests`, `PadChoicePageTests`, the smoke stage `pad-choice`.
