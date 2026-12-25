# Durable effects runtime (ARC-WORLD-029)

Status: **Implemented bounded component**, ARC-WORLD-029 (2026-10-17), top-20 item 17. The hero's effect list in the
[game session](game-session-runtime.md): numbered effects with a cause that stay until something removes them (a
blessing, a curse, an item or spell effect, a script's effect), and what an effect does to the hero's stats, its two maxima
(hit points and fatigue) and its reaction effects. The list is saved (snapshot schema 13; blessings and curses, schema 17,
[below](#blessings-and-curses-arc-world-035)).
Requirements: [FR-CHAR-022](../requirements/characters-skills.md#fr-char-022) (effects, their causes and removal) and the
effect part of [FR-MAGIC-006](../requirements/combat-magic-tech.md#fr-magic-006) and
[FR-MAGIC-007](../requirements/combat-magic-tech.md#fr-magic-007) (a timed run whose components add and remove an effect).
Poison is not an effect: its level and ticks are the [life state](life-state-runtime.md)'s (ARC-COMBAT-002, ARC-WORLD-024).
Not wired into the viewer ([Not ready](#not-ready)).

## Evidence

- The original's functions, read first: the effect functions (add, the four removals, count, the internal removal,
  the aggregation), the hit-point damage setter and maximum (0x43D530, 0x43D5A0), the fatigue damage setter and maximum
  (0x45D5A0, 0x45D670), the magick and tech Effect component and death hooks, and the script add-effect and
  remove-effect actions.
- The retail 1.0.7.4 `Arcanum.exe` (SHA-256 `9bd80511…78d52`), read statically per the
  [original executable check](../research/original-executable-check.md) by two independent readers; rows EF1–EF10 in the
  [verification ledger](../research/ledger/character.md#durable-effects-arc-world-029). **The original does what
  that first reading describes** in every row; it adds only a network branch before the critter test of add and typed removal, which a single
  player game never takes. The one oddity of the original that a player could meet (EF10: an effect that lowers a maximum
  far enough leaves the critter at no fatigue or no hit points without the faint or death handling) has no session effect
  beyond the values themselves, so **no rule-mode switch**: both modes follow the original.
- Installed original (opt-in, below): 305 of the 310 effect rules parse; all of them but the fixture hero's own race
  effect are admitted.

## The list (source facts, EF1–EF5)

A critter's effects are two parallel arrays: the effect number and its cause (race 0, background 1, class 2, bless 3,
curse 4, item 5, spell 6, injury 7, tech 8, gender 9). The source puts no bound on the number, the cause or the length.

| Operation | Original |
| --- | --- |
| Add (0x4E9F70) | Appends number and cause. Before and after it reads strength, the encumbrance level, maximum hit points and maximum fatigue: a strength change recalculates encumbrance; a change of either maximum is **added to that damage** through its setter, which clamps at 0. Then the animation speed. |
| Remove one typed (0x4EA100) | The **first** entry with the number, whatever its cause; then the animation speed, also when nothing matched. |
| Remove all typed, one or all caused by (0x4EA200, 0x4EA2E0, 0x4EA3C0) | Every entry with the number; the first or every entry with the cause. No animation speed. |
| Internal removal (0x4EA520) | Shifts the later entries up in both arrays and shortens them; the same strength and maxima handling as add. |
| Count (0x4EA4A0) | Entries with the number. |

Consequences: current hit points and fatigue stay when a maximum rises (the damage grows with it: a buff does not heal), and
fall only to the new maximum when it sinks below them; each entry is its own step, so a removal of several entries can
leave less than one combined step would (see the tests). The hit-point setter schedules the resting timer on a positive
write, the fatigue setter the 80-second recovery on a non-zero one; the faint consequences run only when a non-zero write
makes the critter unconscious, which a shift that keeps the current value never does (EF7, EF10).

The aggregation (0x4EA6C0, EF6) sums the percent changes, multiplies the multiply and divide factors,
sums the adds, takes the highest minimum and the lowest maximum, and applies them in that order; −1 is the "unset" mark of
both bounds, so a bound of −1 is never applied and a −1 met after a lower minimum or a higher maximum clears it (no
installed rule uses −1); its "ignore innate" variant skips race, background, class and gender. Maximum hit points and maximum fatigue apply their effects to the whole
sum of points, adjustment and stat part (the hit-point maximum 0x43D5A0, the fatigue maximum 0x45D670, EF8).

A timed spell is a magick or tech run: its Effect component (0x451F20, EF9) adds `Count` entries
(plus `Scaled × parent aptitude / 100` for a critter parent) at BEGIN and removes as many with the typed removal at END,
which the run's duration schedules ([magic core](../research/magic-core-evidence.md#duration-maintenance-and-ending-fr-magic-006)).
The END therefore removes the first entries of the number, which may be an item's or a curse's (ledger row "Effect remove
risk", Original).

The effect list stores no duration, and no time-event kind carries an effect number: outside a run's END nothing in the
original ends an effect after a time (ARC-DEV-3605; read from the exports at the callers of 0x4EA100, 0x4EA200, 0x4EA2E0
and 0x4EA3C0, not run in the oracle). The session therefore has no timed effect of its own; the former `effect.hero.end`
event kind (ARC-WORLD-029) is removed with snapshot schema 107, whose upgrade step drops a pending one from a schema 106
save. Nothing in the game ever scheduled it.

## Session domain (`Arcanum.Session`)

The hero's list starts with its innate entries, the race effect `64 + race` and, for a woman, the female effect 330, as
every pre-made hero's prototype does (ARC-RES-027 SH-03); their stat changes are the hero's saved `RaceEffect` and
`GenderEffect` (ARC-WORLD-015). The durable entries follow them in list order.

| Entry | Contract |
| --- | --- |
| `QueryHeroEffects()` | The innate entries, the durable entries and the rule of each number in use; `Count(number)` counts the whole list. Null without a hero. |
| `AddHeroEffect(expected, definition, cause, count = 1)` | The add (0x4E9F70) `count` times. Refusals in order: no hero (`EffectsUnavailable`); a rule the session does not admit, a cause of the race and gender setters or the life domain's scars (injury), a count below 1 (`InvalidEffect`); an innate number (`InnateEffect`: its typed removal would meet the innate entry first); a number in use with other changes (`EffectMismatch`); the version; more than 1024 durable entries (`SessionEffectLimits.MaxHeroEffects`, 64 before ARC-DEV-366; `EffectCapacityExceeded`); entries that could leave the consumers' bounds once some of them are removed (`InvalidEffect`, below); the event budget and revision. One revision. |
| `RemoveHeroEffect(expected, number, count = 1)` | The typed removal (0x4EA100) `count` times; an innate number is `InnateEffect`; NoChange when nothing matches. |
| `RemoveHeroEffect(expected, number, int.MaxValue)`, `RemoveHeroEffectsCausedBy(expected, cause, all)` (test seam) | The other three removals (every entry of a number; the first or every entry of a cause); race, gender and injury causes are `InvalidEffect`. |

**Bounds that no removal can break.** An add is admitted only when every subset of the resulting entries stays within the
bounds of their consumers: at most 64 changes of each reaction value (the reaction rules' limit), and each maximum below
32 000 in either direction even if the minimum and maximum changes that hold it and the changes that pull it the other way
were removed (a hero's maximum before effects is at most 406: no pools, every stat and the level at their life limits).
So a removal never meets a refusal. Real data is far inside these bounds.

Each change runs its steps on a trial character owner first; for each step the hero's life facts are rebuilt and each
maximum's difference moves its damage (clamped at 0, saturating at the life limit), then the fatigue recovery timer is
set if the fatigue damage became positive (the session's "set on change" rule, ARC-WORLD-024). Nothing is written before
every check passed. `SessionEffectResult.Life` is the new life record when it changed.

**What an effect does in the session.** `SessionEffectDefinition` keeps every change of the rule
(`SessionEffectDefinition.FromRule(EffectRule)`, the ARC-RES-027 effect reader), also those not modelled yet. Modelled:
the stats of `CharacterStatsOwner` (source stats 0..16, 22, 23: the primary and derived stats and the magick and tech
points), the maximum hit points and maximum fatigue (`LifeFacts.MaxHitPointEffects`, `MaxFatigueEffects`), and the
reaction, good and bad reaction adjustments (`QueryHeroReactionFacts`, which the [NPC reaction](npc-reaction-runtime.md)
rules read). Admitted: numbers 0..399 (the source's tables; a larger one would read past them), at most seven changes per
collection, each naming an attribute of its collection with nine digits at most, every modelled change within ±1000.
The `xpgain` special changes every experience award after the difficulty (ARC-WORLD-030,
[experience](experience-runtime.md)); its changes are modelled since then (±1000; one installed rule uses it, within that bound).
The tech-discipline changes are live since ARC-TECHNOLOGY-002: the hero's effective expertise reads them ([tech degrees](tech-degrees-runtime.md)).
The resistance changes (the five of `resistdamage`, `resistfire`, `resistelectrical`, `resistpoison`, `resistmagic`) are modelled since ARC-MAGIC-027
([consumers](#consumers-of-resistance-and-stat-changes-arc-magic-027)); their values are held to ±1000 like the stats'.
Inert until their owners exist: skills, tech skills, the critical-hit specials,
level, age, gender, race, alignment, poison level.

## Simulation (`Arcanum.Simulation`)

`EffectModifier(Operator, Value)` and `EffectModifiers.Apply` are the aggregation for a single value, with the −1 mark;
the character owner's stats and the reaction effects now aggregate through it too, so the three cannot drift. `LifeFacts` gains
`MaxHitPointEffects` and `MaxFatigueEffects` (empty by default); `LifeRules.MaxHitPoints` and `MaxFatigue` apply them to
the whole sum, and `LifeRules.IsValid` refuses facts whose maxima reach 32 000 (the pinned death damage) in either
direction, so a pinned corpse still reads as dead.

## Snapshot schema 13

`GameSessionSnapshot.Effects`, JSON between `equipment` and `random`; the ENDs are events in `events`:

```json
"effects":{"hero":[{"effect":120,"cause":"Item"},{"effect":122,"cause":"Spell"}],
  "definitions":[{"effect":120,"changes":[{"kind":"Stat","attribute":0,"operator":"Add","value":2}]},
                 {"effect":122,"changes":[{"kind":"Special","attribute":0,"operator":"Add","value":10}]}]}
```

(The synthetic test's values.) An END event has no entities and the values `[scheduledAt, durationMs, number, count]`; the
kind joins registry version 1 without a new version, as the deferred SCR call did. The codec checks shapes, names, ranges
and definitions by strictly ascending number; `Restore` refuses effects without a hero (`InvalidSnapshot`), an entry of a
cause the domain does not own (since ARC-SCRIPT-3760 an item script's race-cause entry of a rule without stat changes is
admitted, ledger [TZ33](../research/ledger/scripts.md#the-race-cause-of-an-items-add-effect-arc-script-3760)), without its rule or of an innate number, a rule no entry uses or one the session does not
admit, and maxima the life rules refuse (`InvalidEffect`), and an END without a hero, of an innate number or whose deadline
is not its duration after its start (`InvalidEvents`). **Migration decision: none.** Schema 12 and older are refused; a
quick save of schema 12 loads as "written by an incompatible version" and the next F7 overwrites it (the viewer adds no
effect).

## Tests

- `Arcanum.Simulation.Tests/Character/EffectModifiersTests`: the order, the bounds and their −1 mark, truncation, validity.
- `Arcanum.Simulation.Tests/Combat/LifeRulesTests`: effects over the whole maximum, under poison, the 32 000 bound.
- `Arcanum.Session.Tests/EffectStateTests`: list order and the four removals whatever the cause, the damage shift of each
  maximum (an unharmed hero who grows stronger keeps 30 of 34 hit points), step-by-step removal, every refusal, the bounds no removal can break (a capped maximum, 64
  reaction changes), a hero left without hit points by an effect with no death step (EF10; removing the effect adds the
  maximum back to the damage, so the hero stays at none), the reaction effects, the canonical text
  after a restore, decode and restore refusals.
- Real data (opt-in `RealData`, `DAT_ROOT`): `EffectRealDataTests`. Of the 309 `effect.mes` entries and the module's one,
  all 310 parse, 5 of them with `*` or `/` (read as the original reads them since ARC-WORLD-035, decision 7; none on a
  maximum); all but the fixture half-elf's race effect 67 are added and removed; 194 change a modelled stat, 7 the maximum
  hit points, 7 the maximum fatigue, 5 the reaction, 7 the bad and 5 the good reaction adjustment.

## Blessings and curses (ARC-WORLD-035)

The hero's blessings and curses: two PC lists of a number and the game time it was received (the logbook's date), each
of which adds one effect entry with the bless or curse cause. Requirement
[FR-CHAR-023](../requirements/characters-skills.md#fr-char-023). Evidence: the retail executable, read by two independent
readers at the blessing and curse functions (ledger rows BC1–BC6). The original also has a network branch (never taken
in single player) and copies a blessing's text without a length limit (BC1).

| Source (bless / curse) | Original |
| --- | --- |
| Table entry (0x4C4170 / 0x4C3CC0) | The module's `mes\gamebless.mes` / `mes\gamecurse.mes`: entry `number × 10 + field`, field 0 the name, 1 the effect number, 2 the description; a number below 50 reads nothing, a missing entry gives an empty text. |
| Effect (0x4C4420 / 0x4C3F70) | `atoi` of the effect entry: an empty or non-numeric text is effect 0, the module's `gameeffect.mes` effect 0. |
| Has (0x4C4280 / 0x4C3DD0) | A PC only; the number in its list. |
| Add (0x4C42F0 / 0x4C3E40) | A PC only; nothing when held. Appends the number and the current game time, adds the effect with cause bless (3) or curse (4), and for the local PC shows message 1000 and lights the logbook button. |
| Remove (0x4C4450 / 0x4C3FA0) | A PC only; nothing when not held. Removes the first entry (later entries and their times move up), then the first effect entry of the effect number (the typed removal 0x4EA100, whatever caused it), and lights the logbook button. |

**Data.** `Arcanum.Data.Characters.BlessingRules` reads a table: `EffectOf(table, number)` gives the source's effect number
and how it was read (`Number`, `BelowRange`, `Missing`, `Prefix`, `NotANumber`; a number outside 32 bits is refused as
`Overflow`, where the original's `atol` would wrap; no installed entry is near it); `Numbers(table)` lists the numbers with
an effect entry. The tables hold effects 0..399 as the original reads them (0..49 from the module's
`rules\gameeffect.mes`, 50..399 from `effect.mes`; the world hosts read both through `EffectRules.ReadLoaded`,
each number once when the tables are loaded and kept in `LoadedEffectRules`, ARC-DEV-5576; the
real-data checks through the test fixture `EffectTablesFixture`). Installed original: 18 blessings (50..67) and 17 curses (50..66).
Blessings 50 and 51 name module effects 4 and 8, which the module does not define (no changes). **Curses 52, 53 and 54
hold a placeholder that is no number, so the original adds the module's effect 0** (strength +6, beauty −6, intelligence −6,
prowling −3, age +20, ARC-RES-027 SH-08) with the curse. They are unused placeholder slots: their name and description are
a placeholder too, and nothing in the installed game gives them (BC6). Ten scripts give curses: two by a literal number
(curses 50 and 51, on two deaths) and eight altar scripts by their attachment's second counter, which the eight altars placed
in the installed maps set to 55–58 and 60–63 (the same values as the scripts' own initial counters). So both modes follow the
original, and no switch is needed (owner decision 2026-10-20).

**Session.** `QueryHeroBlessings(kind)`, `AddHeroBlessing(expected, kind, number, effect)` and
`RemoveHeroBlessing(expected, kind, number)` with `SessionBlessingKind` `Blessing` or `Curse`. Add: the hero, the version,
NoChange when held (the effect is not looked at), at most 64 entries per list (`SessionEffectLimits.MaxBlessings`, `EffectCapacityExceeded`), then
`AddHeroEffect`'s checks and step with the bless or curse cause; the host passes the effect rule it read for the number
(`BlessingRules.EffectOf`, then the number's rule as above, `SessionEffectDefinition.FromRule`) and a change leaves a receipt
(`TakeBlessingReceipts`, ARC-UI-3873) that the host shows in the message window (BC7). Remove: NoChange when not held; else the entry leaves the list and the first effect entry of the effect number it
added is removed (none may be left). Each change is one revision; the entry keeps the effect number it added, which is what
the source reads again at removal. Both modes behave as the original, the unreachable placeholder curses included (BC6).

**Snapshot schema 17.** `SessionEffectState.Blessings` and `Curses`, in `effects` after `definitions`:
`"blessings":[{"number":55,"effect":120,"timeMs":54000000}],"curses":[]` (list order). `Restore` refuses them without a hero
(`InvalidSnapshot`), and a number held twice, a time after the saved clock, or an effect number outside 0..399 or innate
(`InvalidEffect`). Schema 16 and older are refused, not migrated.

**Tests.** `Arcanum.Data.Tests/Characters/BlessingRulesTests` (the `atoi` cases, below 50, missing, the module's numbers);
`Arcanum.Session.Tests/BlessingStateTests` (held once with its time, curses apart, removal of the first effect of its number
whatever its cause, a blessing whose effect is already gone, refusals, the canonical text and restore refusals); real data
(`DAT_ROOT`): `BlessingRealDataTests` (the tables, their effect numbers and the literal SCR numbers) and
`EffectRealDataTests.Installed_blessings_and_curses_are_received_and_taken_back` (all 35 given and taken back).

**Received message (ARC-UI-3873, BC7).** Every add of a script host (use, dialog and the other hosts through the shared applier,
and the item runs of the session) leaves a `SessionBlessingReceipt`; the viewer takes them each frame and posts
`AreaBlessingMessages.Entry`: line 1000 of the blessing or curse table, the number's line 2, the type's icon (441, 440) and
sound (3002, 3003). The receipts are not saved. Native check: a step of the message-log smoke.

**Not ready.** The deferred blessings of FR-CHAR-024 are not part of this.

## Not ready

- **No host.** Nothing in the viewer adds an effect yet: no spell casting, no item spells (wearing such an item is still
  refused), no SCR add-effect, remove-effect, blessing or curse action or has-blessing/has-curse condition (the dispatcher
  admits none of them), no effect shown on a character sheet, no logbook page of blessings and curses.
- **NPCs (ARC-DEV-348, ARC-MAGIC-027).** The session keeps an effect list per NPC [below](#npc-effect-lists-arc-dev-348); the Effect component takes it and the stat and resistance changes reach the NPC's combat values (ARC-MAGIC-027, [consumers](#consumers-of-resistance-and-stat-changes-arc-magic-027), which also lists what is left).
- **Spell runs (ARC-DEV-303).** The cast host's Effect component ([spell cast host](spell-cast-host.md#effect-component-and-the-entangle-re-resistance-arc-dev-303)) adds and removes these entries on the hero
  (`AddHeroEffect` with the spell cause, `RemoveHeroEffect`); Entangle's effect 62 (speed −5) is the first. Since ARC-MAGIC-027 it reaches an NPC's list too.
- **Runs.** The session ends no effect by itself on death, unconsciousness, rest or travel; maintenance and every
  ending trigger of a spell belong to the spell runs.
- **Dead without a death time.** An effect that takes the hero's hit points to none (EF10) runs no death step: the hero
  reads as dead with no death time, and removing the effect leaves it there (the maximum returns to the damage). Hosts must
  not take a death time as the only sign of death.
- **Not modelled:** encumbrance (a strength change does not recalculate it), the animation speed, the injury cause (the
  life domain counts scars; their effect 50 changes nothing in the session), the innate effects' non-stat changes (the
  gnome's bad-reaction adjustment, the halfling's critical-hit chance: ARC-WORLD-015 keeps only stats), background and class
  effects of a new character. A multiply or divide change on a maximum is refused (`InvalidEffect`): no installed rule has
  one, and the bounds that keep removals admissible assume none.

## NPC effect lists (ARC-DEV-348)

Slice E1-d of the [missing-systems plan](../project/missing-systems-plan.md) (magic plan P1); requirements
[FR-CHAR-022](../requirements/characters-skills.md#fr-char-022) and [FR-MAGIC-007](../requirements/combat-magic-tech.md#fr-magic-007). The original keeps one list per PC or NPC
(`effect_add` takes either, ledger EF1), so an NPC's list works as the hero's, over the NPC's own life record. Code: `GameSessionNpcEffects.cs`; tests `NpcEffectStateTests`.

- **Loaded list.** The map or prototype data stores the list (the two effect arrays, `CombatCritterFields.Effects`); `SessionCritterCombat.StoredEffects` and
  `SessionLifeTarget.LoadedEffects` carry it. The host that reads the effect tables sets `GameSessionOwner.NpcEffectRules` (number to `SessionEffectDefinition`); without it a
  loaded entry has no changes (the source reads a number with no table entry as none).
- **Session list.** `AddNpcEffect`, `RemoveNpcEffect` (the first entry of the number, whatever its cause, EF2), `RemoveAllNpcEffects` and `RemoveNpcEffectsCausedBy` (EF3) take the
  NPC's `SessionLifeTarget`. The first call that changes a list adopts the loaded list whole; from then on the session's list wins, as an NPC's life record does. `QueryNpcEffects`
  answers the session's list, else the loaded one. NPC causes are the source's ten; no cause is refused (the race and gender setters own no NPC entry). One revision per call.
- **Maxima and damage.** The entries' maximum-hit-point and maximum-fatigue changes replace the host's (`LifeFacts.MaxHitPointEffects`, `MaxFatigueEffects`) wherever the session
  reads an NPC's life (`WithWrittenHolds`); each entry added or removed moves the NPC's hit-point and fatigue damage by the change of the maximum, clamped at no damage (EF1, EF5),
  and sets the timers a damage write sets (fatigue recovery, the NPC's resting). A maximum pushed to nothing leaves the NPC at no points with no faint and no death step (EF10, both modes).
- **Saved.** The `effects` section's `critters` (schema 87, upgrade step 84→85 adds the empty list): per NPC its entries, causes and the rule of each number in use.
- **Spell flags.** The written flags (`WriteObjectFlag`, `spells.objectFlags`, schema 83) already hold any bit of the spell and critter flag fields for any mobile NPC; the hosts read
  the stored field from the map data (slot 19) and the session's change over it. Which bits a spell component writes is the caster's.
- **Limits** (project policy, the source has none, EF11): 1024 entries per NPC, the hero's capacity (it was 64 until ARC-RES-127, which refused the 80 entries record 214 adds), 4096 lists (an add or a removal that adopts a loaded list counts). The entries are checked at each change (`Bounded`) against
  the largest base maximum the NPC's own facts give, so no removal of them is refused for the maxima; a removal is still refused when the loaded list itself is not admitted (more than 1024
  entries, an undefined cause, a rule the session refuses). A restore does not know the NPC's facts, so it does not check that bound: where the list laid over the facts is refused by the life
  rules (a level-up after the add), the host's maxima stand instead of the list's. An NPC's timers stay on one map: a change on another map takes its pending timers along, and is refused during an event pass.
- **Not ready.** No timed NPC effect (an END event of its own) and no
  cleanup of the list of a destroyed NPC; the ObjFlag component's other bits on an NPC (`SessionSpellCaster*`) are the next slices (E4-a).
  What the stat and resistance changes of an NPC's list reach, and what not, is [below](#consumers-of-resistance-and-stat-changes-arc-magic-027).

## Stored NPC effects (ARC-WORLD-5360)

- **Rules.** `AreaSpellCasterHost.AttachNpcEffectRules` sets `GameSessionOwner.NpcEffectRules` from the hero's effect tables (`effect.mes`, the module's `gameeffect.mes`): the viewer wherever it takes a session
  (beside the encumbrance and innate rules), the quest kit at its start and after a load. Not saved.
- **From the start.** A stored effect counts before the session holds the list, as in the original, where the list is a field of the critter and the stat getter (0x4B0490, ledger GS5) and the maxima (0x43D5A0, 0x43D630, 0x45D670) read it
  with no cause filter. The life facts take the loaded list (`WithWrittenEffects`; the round's facts carry it as `SessionCombatantFacts.LoadedEffects`, an event pass gets it for the life, decay, focus and encumbrance timers from `ISessionEventWorld.CritterStoredEffects`), so the first add or removal moves the maxima only by its own change and nothing
  counts twice.
- **Cost.** What a loaded list gives is worked out once per list and build and kept outside the saved state.
- **Older saves.** A list a session adopted without rules saved its stored numbers with no changes; setting the rules fills those (a number the tables do not know, or one that has changes, stays). No schema change. The recorded damage is not moved: an NPC wounded to within the loss
  of a maximum its stored effects lower reads as dead after such a load, without the steps of a death.
- **Census** (`NpcStoredEffectCensusRealDataTests`, installed 1.0.7.4 data): 255 of 497 NPC prototypes store a list, every one with an effect that changes something; of 3792 placed NPCs on the 81 maps 1939 have a list and 1278 one that
  changes something. The numbers are the races (64 to 74, the human's 64 without changes), the backgrounds 75 to 85, the woman's 330 and encumbrance 158; they change stats, skills, resistances and reaction.
- **Combat skills (ARC-COMBAT-5408).** `WithNpcEffects` lays the skill changes of the list too: the bow, melee, throwing, firearms, dodge and backstab levels of an NPC, and a monstrous one's melee tier, read them through `SkillRules.Level` as the
  hero's do (the start value, the changes, the clamp, the cap of the effective key stat; ledger [SR15](../research/ledger/skills.md#skill-rules-arc-skills-001)). A levelled follower's sheet reads them the same way, under its own stats and poison. A list laid again replaces the one before, so nothing counts twice.
  Census (`The_combat_skills_the_stored_effects_change_are_counted`, unharmed, no gear): 457 of 3792 placed NPCs (77 prototypes) read another level, 278 of them on the main map. Most rise by 1 or 2 (melee 126, dodge 125, bow 123 and throwing 106 NPCs go from 19 to 20; firearms from 0 to 2 for 140);
  the largest are +4 (one NPC, melee and dodge 7 to 11) and +3 (two, melee 11 to 14); firearms fall by 1 or 2 for 7. One level is 5 % of attack effectiveness (throwing 7 %, dodge 2 %).
- **One reading (ARC-AI-5508).** The session's attacks, the AI host's combat values, the walk pace and the best-items choice all read an NPC through `GameSessionOwner.Levelled`: the saved sheet's skills and level of a levelled follower, then the effect list. The sheet's build is kept until the record changes.
  Among the weapons the installed companions have (their own and every line of their inventory source; with ammunition for each, the art check left out, one placed NPC per script and prototype), only Doc Roberts' choice changes with the levels his scheme buys (6053 to 6051 at level 45); for 26 of 38 some pair of given weapons has another winner at level 50 (`LevelledWeaponChoiceCensusRealDataTests`). The doll numbers and the spell runs read it since ARC-COMBAT-5591 (below).
- **Bought stats, points and level (ARC-COMBAT-5590).** The same reading gives a levelled follower its saved sheet's primary stats, magick and tech points under the effect list, so its damage bonus, speed (turn-based action points, attack pause, walk pace), armour class adjustment,
  weapon strength test, aptitude and carry weight are those its sheet and the scripts' get stat show; `WithNpcSheet` is that build before the list. The pack's weight test at a take-off and the encumbrance timer read the sheet's strength too. Its life facts (`SessionCritterCombat.LevelledFacts`: bought hit and fatigue points, adjustments, level, strength, constitution, willpower, heal rate, poison recovery) are
  laid where the session reads any NPC's life (`WithWrittenEffects`), before the effect list. They set the sheet's values and add none, so the points and the level count once whether the host gives the map data's facts or the levelled build's, and the record is found by entity: a waiting follower, one that left and one on another map read the same.
  In the original one getter (0x4B0490) serves all these readers and the maxima (0x43D5A0, 0x45D670); both rule modes have it. A level step (0x4A6CB0, 0x4A7030) writes no damage, so the current values rise with the maxima. No schema change: a save holds damage, so in an older save a follower at full health is full
  under the higher maximum, a hurt one keeps its damage, and a dead one (its damage is pinned) stays dead.
  Census (`LevelledCombatStatsCensusRealDataTests`, installed 1.0.7.4 data, unharmed, no worn items; companions below the level only), now against the recruit's values read before: level 10, 6 companions, together damage bonus +2, speed +3, hit points +79, fatigue +61; level 25, 21 companions, +64, +60, +642, +570; level 50, 35 companions,
  +157, +160, +3699, +2413. The hit chance with their own weapons does not move (no weapon of theirs needs more strength than the recruit has; the bought skills counted already); with the installed weapon that needs most strength it rises by 210 percent points together at level 50. For 26 of 38 companions (21 before) some pair of given weapons has another winner.
- **Doll numbers and spells (ARC-COMBAT-5591).** The damage and armour ratings of a companion's inventory window (`AreaCombatHost.DollRatings`; 0x464630 takes the weapon skill's effectiveness and the damage bonus of the wielder) and what a spell run reads of an NPC (`SessionSpellCaster`: dodge, level and damage values of
  `Combatant`, the stats with the level and the aptitude of `Stat`, the save's magic resistance) go through `Levelled` too. Census (the same test class, unharmed, wielding the weapon of its own that needs most strength), damage/armour rating and dodge level, recruit then levels 10, 25 and 50: Virgil 8/4 and 4, 11/4 and 8, 18/6 and 12, 21/8 and 20;
  Sogg Mead Mug 9/10 and 4, 16/10 and 12, 20/12 and 16, 23/12 and 20; Magnus 11/8 and 4, 11/10 and 8, 15/12 and 12, 23/24 and 20. At level 50, 26 of 35 companions show another damage rating (none a lower one), 25 another armour rating and 24 another dodge.
  Two readers keep the fields as they are: the character sheet's resistance lines (`AreaNpcSheet`: the stored resistances under the sheet's own constitution and the effect list, nothing a level buys) and the "dumb" test of the greeting (`AreaGreeting`: intelligence 4 or less of the stored stats; no installed companion's scheme moves it across 4).
- **Character sheet (ARC-COMBAT-5647).** The stat, derived stat and aptitude lines of an NPC's character sheet (`AreaNpcSheet`) are the values of `Levelled` too, in the NPC's life state now: the original has one stat getter (0x4B0490), so both rule modes have it. The sheet dropped the stored changes of derived stats
  (encumbrance's speed) and the stat ranges, and read the map data's effects and poison where the session holds its own. The Max followers line adds the getter's follower at Persuasion training Expert or Master (ledger AP4). The skills page followed with ARC-COMBAT-5703 (below).
  Census (`LevelledCombatStatsCensusRealDataTests`, unharmed), before and now: speed of Magnus 9 and 7 as recruited, 18 and 16 at level 50, of Doc Roberts 12 and 10, 18 and 16; the maximum of the range for carry weight 10000 (Chukka 11000 before, 13000 at level 50; Thorvald, Murgo, Sogg Mead Mug and an orc thug), heal rate 6
  (five companions at level 50, 7 before) and poison recovery 20 (Jormund, 21 before); the minimum 1 of max followers (Gorgoth, the Warven and the Black Defiler, 0 before). No primary stat, damage bonus, armour class adjustment, reaction modifier or aptitude line moves. The resistance lines are unchanged.
- **Alignment (ARC-COMBAT-5721).** The alignment line of an NPC's sheet is the value the follow checks read (`AreaAiHost.AlignmentUnder`: the effect list over the stored stat 19, clamped), the hero's line and party side are `QueryHeroScriptStat(19)`'s value;
  the original's sheet (0x55EC90) and follow checks (0x4AD950, 0x4ADB50) share the one stat getter (0x4B0490), so both rule modes have it. An effect never enters the stored value.
- **Skills outside the fight (ARC-COMBAT-5703).** The modifiers of `AreaAdvancement.Npc` (the sheet's skills page, the AI host's skill checks, prowling, trap spotting, theft, locks, healing, repair, gambling, a script's skill read, an NPC's schematics, a level step's purchases) are `GameSessionOwner.QueryNpcModifiers`: the effect list the session holds for the NPC,
  else the stored one, under the poison of its life record, else the stored one, so they give the level the fight gives. In the original every one of them reads one getter (0x4C5EB0, 0x4C65E0 through 0x4EA6C0, no cause filtered); both rule modes have it. Until the session changes an NPC's list or life nothing moves, so no placed NPC differs at a map's start.
  Census (`The_skills_the_sessions_effects_move_are_counted`, 37 companions, one entry of each effect an installed spell adds, recruit or level 25): effect 157 moves the trap spotting of all 37 (Virgil, Sogg Mead Mug and Magnus 0 to 7), 116 the persuasion of all 37 (0 to 2, Druella 12 to 14), 132, 133 and 320 the skills of 21 or 22, mostly one level of melee or dodge, a few
  melee levels by 4 (19 to 15), and 132 also healing (Virgil's 4 to 3, at level 25 12 to 11; Jayna Stiles' 8 to 7), poison 250 the same skills of 23 (Magnus' melee 8 to 7), the other effects 8 or fewer.
  A level step under a passing effect or poison buys by the values it finds, as the original does and the hero's step did already (0x4A76B0, 0x4A77A0, 0x4A7890, 0x4A79C0, 0x4A7AA0; ledger [AL16](../research/ledger/character.md#auto-level-schemes-arc-world-036)): at most 5 of the 37 buy another point in the step to level 11, and at level 25 their sheets are the same again but for one companion under effects 149 and 358, since the scheme runs from its start at every level.
- **Encumbrance of bought strength (ARC-COMBAT-5649).** Each strength point a companion's scheme buys recalculates its entries of effect 158 when it changes the encumbrance level ([auto-level session](advancement-runtime.md), ledger AL15), so its speed on the sheet, in a fight and on a walk follows at once.
  Census (the same test class, 37 companions, 94 strength points up to level 50). With the items they are placed with, nothing changes: every companion is at level 0, and Magnus and Doc Roberts keep the one entry their map data stores, as in the original, which compares levels and not the list.
  Under a test load of half of the recruit's carry weight (level 3, three entries; not what they are placed with), 12 lose entries. The changes of three, speed before and after the step: Sogg Mead Mug at level 5 (3 to 2 entries, speed 4 to 6), Gar at levels 12 and 29 (3 to 2 to 1; 6 to 8, 14 to 16), Magnus at 23 and 45 (3 to 2 to 1; 6 to 8, 14 to 16).
- **Encumbrance of carried items (ARC-COMBAT-5707).** An item that enters or leaves an NPC's list, or an effect that moves its strength, recalculates its entries of effect 158 and its fatigue timer when the encumbrance level changes, as the hero's
  ([encumbrance of an NPC](inventory-runtime.md#encumbrance-of-an-npc-arc-combat-5707)). A companion the hero loads slows down at that moment, not at a later level-up.
- Tests: `NpcEffectStateTests`, `EffectConsumerStateTests`, `LevelledCombatStatsTests`, `FollowerEncumbranceTests`, `NpcItemEncumbranceTests`, `AreaNpcSheetTests`, `QuestScenarioNpcStoredEffectsRealDataTests`.

## Consumers of resistance and stat changes (ARC-MAGIC-027)

Magic audit slice MA-2 ([audit](../research/magic-audit-res-103.md)): what the changes of an effect list do once they are in it. Requirements
[FR-CHAR-022](../requirements/characters-skills.md#fr-char-022), [FR-COMBAT-008](../requirements/combat-magic-tech.md#fr-combat-008) and
[FR-MAGIC-010](../requirements/combat-magic-tech.md#fr-magic-010). Evidence: ledger [RE1–RE3](../research/ledger/magic.md#effect-consumers-arc-magic-027) (the effective resistance function 0x43D6D0 and the magic save 0x4537B0, read in the retail executable).

- **Resistances (RE1).** The effective resistance (`CombatantRules.Resistances`, 0x43D6D0) is the stored value plus the worn armour's adjustments plus, for poison, `5 × (CN − 4)` when positive; **then** the effect aggregation of that
  resistance (the same one as for stats: percents summed, factors multiplied, adds summed, the highest minimum, the lowest maximum), **then** the clamp to 0..95 (not for a monstrous NPC, which keeps the sum). A buff that lifts a
  resistance past 95 is cut for a PC and an ordinary NPC; a curse can take a stored resistance down to 0. `EffectResistances` carries the five lists of modifiers; `EffectDomain.Resistances` collects them from a list.
- **The hero.** `QueryHeroAttack` builds the hero's `Combatant` with its durable effects' resistance changes (so every attack, spell damage and the poison tick of the hero meet them; the hero's normal resistance for its life facts too).
  The innate entries' resistance changes (race, gender) are read since ARC-MAGIC-1700 from the rules the host attaches (`AttachInnateEffects`; `HeroEffectResistances`: the innate entries first, then the durable ones, for the sheet, the doll, the attack, the spell save and the life facts' normal resistance, a swap's trial reading the innate entries the hero holds at each of its two steps); the hero's innate stat and skill changes were already modelled (ARC-WORLD-015, ARC-SKILLS-002), ARC-MAGIC-1723 adds their special values: maximum hit points and fatigue, the reaction, good reaction and bad reaction values and experience gain are read over the innate entries first and the durable ones after them (`HeroInnateRules`: the life facts, the reaction facts, the advancement modifiers and the experience award; the original's special getters 0x4EAA20, 0x4EAA50, 0x4EAA80, 0x4EAAB0 and 0x4EABC0 pass the "ignore innate" flag 0, so the whole list is read, only the stat getter 0x4EA930 has the skipping form), a swap's removal and add each move the damage by the change of the maxima (a special-only entry counts), and the bounds of the durable adds and of a swap (`EffectDomain.Bounded`) hold over the innate entries too; the age change of an innate effect (stat 25 add) is a recorded limit (the effective age is no session value: the setter reads the stored age, the character sheet shows no age line). The hero's creation scheme (`CreationScheme`, before the host attaches the rules) and the load-time validity check of the saved durable list still read the durable entries alone. The hero's stored resistance is the array a TraitIdx write changes (none for a new hero).
- **An NPC.** `GameSessionOwner.WithNpcEffects(SessionCritterCombat)` returns the NPC's combat values under its list (the session's, else the loaded one when the host gave `NpcEffectRules`): the stat changes of the entries
  are applied to a throwaway copy of its character owner (the shared one is never touched; race and gender causes of a loaded list are applied as spell entries there), its resistance changes to the effective resistances. Speed
  (the turn-based action points through `AreaCombatWorld.Facts`, the attack pause through `AttackValues`), strength, armour class adjustment and the other stats read through it, and so do the NPC's attacks and defences in the
  session (`Levelled` of `GameSessionNpcAttack`, the hero's attack on an NPC) and the AI host (`Build`). The viewer's round facts take it too.
- **The Effect component.** `SessionSpellCaster.EffectComponent` adds and removes on an NPC target through `AddNpcEffect` and `RemoveNpcEffect` (the census no longer lists the NPC's Effect: the college spells 10, 15, 20, 25, 37, 40, 46, 51, 67, 70, 76, 77, the NPC half of the Body spells and Shield of Protection, and the same records outside the colleges).
- **The magic save reads the effects (RE2 fixed, ARC-MAGIC-033).** The original's spell resistance (0x4537B0) reads the **stored** magic resistance (the object's resistance array, index 4) directly, not the effective one, so the
  `resistmagic` changes of effects 56 (Resist Magick), 154, 155, 51, 52 and 55 change what the character sheet's Magick line shows and nothing a save rolls. That is a bug of the game, and the owner decided (D6c, 2026-11-11) to fix it
  **in both modes with no switch**: `SpellResistanceRules.ResistanceUnderEffects` is the stored value under the effect aggregation (no change: the stored value exactly), cut to 0..95 for a PC and an ordinary NPC but never outside a wider
  stored value (an immune NPC stays immune), a monstrous NPC cut to the resolver's ±1000 only; the hero stores none, so its value is the effects alone (`GameSessionOwner.HeroSaveMagicResistance`, `SessionCritterCombat.SaveMagicResistance`).
  `SessionSpellCaster.ResistTarget` builds the facts with it, so the save, the entangle re-resistance and the AI's fail-chance predictor read the same value ([ledger RS11–RS13](../research/ledger/magic.md#resist-magick-in-the-magic-save-arc-magic-033)).
- **An NPC's maxima under its stats (ARC-WORLD-1144).** The maximum hit points and fatigue formulas read the effective strength, willpower and constitution (0x43D5A0, 0x43D630, 0x45D670 through the stat getter 0x4B0490, for a PC or an NPC alike), so
  the stat changes of the session's list reach them: `GameSessionOwner.WithStatEffects` re-reads the strength (also under each poison penalty, which lowers the base before the effects and the race's range cuts after them), the willpower, the
  constitution and the heal rate and poison recovery it derives, through the same character owner the NPC's combat stats use (`LifeFacts.Race` gives the range). It lays the list over the host's own facts, once; an add or a removal then moves the damage by the
  change of each maximum as for a maximum's own change (a buff does not heal). Facts built without a race count as human. The level is not a stat of that owner: a level change stays inert.
- **The poison tick and the sheet's resistance lines (ARC-UI-1145).** The normal resistance a poison tick meets (`LifeFacts.NormalResistance`, 0x43D6D0 with the normal type) is the stored value plus the worn armour's adjustment under the
  list's `resistnormal` changes, clamped as the combat's resistance is (0..95, a monstrous NPC ±1000): the host's facts carry the sum before the effects (`NormalResistanceBase`, `NormalResistanceUnclamped`) and
  `WithCritterEffects` works the value out from it, so a list laid over facts again gives the same (constitution does not enter the normal resistance, only the poison line's bonus). Facts without a base keep their value. The character sheet's five
  resistance lines now read the effects: the hero's (`QueryHeroSheetResistances`: worn armour, the poison bonus of the effective constitution and the durable effects' changes, the Magick line the worn magic resistance under the `resistmagic` changes; the
  doll's armour rating reads the same) and an NPC's (`SessionCritterCombat.SheetResistances` over `WithNpcEffects`: stored resistances, the poison bonus of the sheet's own effective constitution (the one its Constitution row shows, which reads the map data's list and the session's advancement, not the session's list), the resistance changes of its list, the session's else the map data's one when the host gave `NpcEffectRules`; the Magick line the stored value under
  `resistmagic`, which the save still does not read, RE2 above; the NPC sheet reads no worn armour, CHW24). Tests: `NpcEffectStateTests` (the poison tick), `AreaCharacterSheetTests`, `AreaNpcSheetTests`.
- **Not done.** The spell host's own NPC combatant (`SessionSpellCaster.Combatant`, line 550) and its stat getter (line 1182) still read the NPC without its list until ARC-DEV-352 (#941) is merged, since that
  file is that slice's; encumbrance and walking speed stay as they were (the original's walking does not read the speed stat, ledger XR rows of the audit).
- **Tests.** `EffectConsumerStateTests` (resistances of the hero and of an NPC, the clamp, monstrous NPCs, stat changes of an NPC's list, a loaded list with a host rule), `CombatSkillRulesTests.ResistanceEffectsAreAggregatedOverTheSumAndUnderTheClamp`,
  `SessionSpellEntangleTests` (the component on an NPC victim), the spell census `SpellCensusRealDataTests`, and for the magic save `SessionSpellCasterResistMagickTests` and `SpellResistanceRulesTests` (ARC-MAGIC-033).
