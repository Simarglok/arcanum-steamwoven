# Hero skills runtime (ARC-SKILLS-002)

Status: **Implemented bounded component**, ARC-SKILLS-002 (2026-10-20), task S2 of the
skills plan. The session answers the hero's sixteen skill levels and training, and the levelled
followers' from their saved sheets, through the [skill rules](skill-rules-runtime.md) (ARC-SKILLS-001), and every reader of
a hero's skill uses them: its attack, dodge and backstab, the weapon speed, the best-items choice and the follow check. The
race and gender effects' skill changes of a pre-made hero (ledger SH-09) are kept as the hero's innate skill changes and
applied whenever a level is read, never written into the stored points. Snapshot schema 21. Requirements:
[FR-CHAR-016](../requirements/characters-skills.md#fr-char-016), [FR-CHAR-017](../requirements/characters-skills.md#fr-char-017),
[FR-CHAR-009](../requirements/characters-skills.md#fr-char-009) (race effects on skills),
[FR-CHAR-022](../requirements/characters-skills.md#fr-char-022) (effects on skills), and the skill inputs of
[FR-COMBAT-005](../requirements/combat-magic-tech.md#fr-combat-005) and [FR-COMBAT-012](../requirements/combat-magic-tech.md#fr-combat-012).

## Evidence

- The rules read are at F2 or F3 already (levels, training, points: [skill rules](skill-rules-runtime.md); weapon speed
  0x465CF0, weapon skill 0x465D80, best items 0x465170; the follow check and max followers, ledger AP3, AP4). The persuasion
  facts the task makes live were read by two readers ([ledger HK1, HK2](../research/ledger/skills.md#hero-skills-arc-skills-002)):
  a master persuader passes the leader check at once, and any persuasion training of the leader lengthens a follower's
  wait by one step; neither has a runtime yet. No rule-mode switch.
- Installed original (opt-in, [below](#checks)): all twelve pre-made heroes start with the skill levels their scheme and their
  race and gender effects give; 28 innate skill changes over ten heroes; eight attack bare-handed
  with a melee level above 0 (first observation 2026-10-20).

## Session API

| Entry | Contract |
| --- | --- |
| `SessionHeroDefinition.InnateSkills` | The race and gender effects' skill changes (`SessionInnateSkillChange`: cause `Race` or `Gender`, skill, operator, value in level units); null: none. At most seven per effect, the race's before the gender's (the effects' order, which the aggregation of bounds reads), a magnitude within 1000, no divide by 0; anything else is `InvalidHero`. |
| `SessionHeroState.InnateSkills` | The same list, saved. |
| `QueryHeroSkills()` | `SessionSkills` (sixteen `SessionSkill`: stored value, points, effective level, training) or null without a hero. The level reads the hero's stored points, its effective key stat (stat effects and poison included), the innate skill changes and the skill changes of its durable effects; training is the stored tier (a PC is never monstrous). |
| `QueryNpcSkills(entity, modifiers)` | The same from an NPC's saved advancement sheet (a levelled follower, [auto-level schemes](advancement-runtime.md)) under the caller's modifiers (its effects now, as `LevelFollower` takes them), with the monstrous melee tiers; null while the session holds no record. A host that has the NPC's fields asks `QueryNpcSkills(loaded, modifiers)`, which takes the monstrous test from them ([advancement](advancement-runtime.md#session-gamesessionowner)). |
| `QueryHeroAttack()` | The weapon skill's level and training (melee bare-handed, firearms a tech skill), dodge and backstab level and training in the `Combatant`, and the weapon speed with that training (an apprentice +5, 0x465CF0). |
| `QueryHeroEquipmentCombat(training?)` | Null training reads the hero's training in the wielded weapon's skill; an explicit value still overrides. |
| `SetHeroSkillTraining(version, skill, tier)` | ARC-SKILLS-004 (the dialog action `TR`): the hero's training through `SkillRules.SetTraining` with the skill's effective level now; a tier the rules refuse or the same tier is `NoChange` with the rules' answer; after an accepted tier the dialog port runs [the Educator's lesson](#the-educator-background). Refused: no hero (`SkillsUnavailable`), an undefined skill or tier (`InvalidSkill`), the version, the revision. Saved with the hero's stored skills (schema 21, no new field). |
| Best items | The chooser scores melee, bow, throwing and firearms with the hero's levels. |
| Follow check | With a hero the session supplies the PC's persuasion training, effective charisma, level and max followers (charisma / 4, +1 from expert persuasion, then the hero's effects on the stat, clamped to 1..7, ledger AP4; the character sheet's Max followers line is the same value, ARC-COMBAT-5702) in place of the caller's `PartyConsentFacts`; without a hero the caller's values stand. The alignment is the hero's under its effects (ARC-WORLD-067, ARC-COMBAT-5721). |
| Attack on a levelled follower | `AttackCritter` reads the defender's dodge and backstab (level and training, under the sheet's own stats, as `QueryNpcSkills` reads them without effects) and its level from the session's advancement record when it has one, its map data otherwise. |

The hero's auto-level purchases (creation and level-up) read the innate skill changes too, so a race bonus makes a scheme buy
fewer points for the same target, as in the original, where the race effect is in the critter's effect list.

## The Educator background

A hero with background 51 teaches its followers (0x4C2950, [ledger SR11](../research/ledger/skills.md); ARC-SKILLS-5772), the same in both rule modes.

| Question | Answer |
| --- | --- |
| Who | The hero's direct followers in the party array, a dead one included. A waiting follower is not in the array; the followers of a follower are not taught |
| What | In each skill in which the hero is an expert or a master, the tiers up to one below the hero's, one after another. Each needs the follower's own effective level (apprentice 1, expert 9). An apprentice hero teaches nothing, and nothing is lowered (except the stored melee tier of a monstrous follower, which no reader uses: its tier comes from its character level) |
| When | At once after each training a dialog gives the hero (`tr`, `t:`; the same tier again counts), after a trainer's offer of a first tier, and after each new level of the hero, once the followers have made their own level step. Joining, a new day and a load teach nothing |
| A follower that leaves | Keeps what it learned: it is its own stored training |
| Save | The follower's advancement record (`npcs` of the advancement section), as a level step writes it. No field was added; an older save gets the lesson at the hero's next training or level |

`EducatorRules.Teach` is the rule for one skill, `GameSessionOwner.TeachFollower(version, loaded, modifiers)` the lesson of one follower (Refused, in order: `InvalidAdvancement`,
`NotInParty`, the version, `BudgetExceeded`, the revision; `NoChange` when nothing is learned) and `AreaEducator.Teach` the round over the party.
The dialog port and `AreaAdvancement.LevelFollowers` call it. A follower whose map data cannot be read then is passed over until the next lesson.
The headless quest kit (`QuestWorld`, `DialogStage`) gives its talks no sheets of NPCs, so a training there teaches nobody.

## Snapshot (schema 21)

The hero gains `"innateSkills":[{"cause","skill","operator","value"}]` (cause `Race` or `Gender`, the `Skill` name, the effect
operator name); the decoder checks the shape and at most 14 entries, the import every value. Schema 20 is refused like the
earlier ones, not migrated ([game session](game-session-runtime.md#snapshot-schema-62)).

## Viewer host

`AreaStartingHero.Definition` maps a pre-made hero's race and gender effect changes on basic and tech skills into
`InnateSkills` instead of dropping them; `DroppedChanges` now counts only the attributes the session does not model
(resistances, tech disciplines, special values, age …).

## Not ready

- The skill page and point buying are ARC-UI-009 and ARC-WORLD-052 ([viewer](../rendering/terrain-viewer.md#skills-page-arc-ui-009)); trainers: the dialog's `t:` reply sells the first tier for gold (ARC-SCRIPT-1150, [trainer reply](../scripting/dialog-conversation-runtime.md#trainer-reply-arc-script-1150)), the dialog gates and `tr` are ARC-SKILLS-004 ([skill gates](../scripting/dialog-conversation-runtime.md#skill-gates-arc-skills-004)); the shared skill check is S3.
- The leader check (HK1) and the wait timer (HK2) have no runtime, so the persuasion training reaches only the follow check.
- A levelled follower defends with its sheet read without effects (its current stat effects and poison do not change its
  dodge); the map path reads poison.
- Backstab and thrown attacks of the hero are not modelled (since ARC-COMBAT-015 the hero attacks in melee and with bows and
  firearms, [ranged hero attack](hero-attack-runtime.md#ranged-hero-attack-arc-combat-015)), so the backstab and throwing skills are
  read but unused; NPCs read map skills except a levelled follower's.

## Checks

- `tests/Arcanum.Session.Tests/HeroSkillsTests.cs`: levels, training and innate changes; attack, dodge and weapon speed; the
  best-items levels; the follow check with persuasion master and the expert follower bonus; the snapshot round trip and its
  refusals and the innate order; the creation scheme with an innate change; a durable effect's skill change; the hero's
  effects on max followers; a levelled follower's skills and the dodge it defends with in the session's attack.
- Opt-in `tests/Arcanum.World.Tests/AreaAdvancementOriginalTests.cs` (`DAT_ROOT`): every pre-made hero's skills (only
  levels and counts printed), and `StartingHeroTests` (`ARC_AREA_CONVERSATION_GAME_ROOT`): the half-elf's four tech skill
  changes are kept, only age is dropped.
