# Spell damage and heal (ARC-MAGIC-012)

Status: **Implemented bounded component; behind the run system's component port, no viewer caller.** Work item ARC-MAGIC-012
(2026-10-21), slice MT12 "Damage and Heal" of the [magic implementation plan](../research/magic-implementation-plan.md). It
covers the first two components a run applies to a target, as the original does them:
- **Damage**: typed, the `Dmg:` range or the `Scaled` amount, `Full`, the margin, the death flag, acid;
- **Heal**: hit points, poison, fatigue, `Full`, the raise and reanimation with the raise-script veto, scars and cures.

It also lands data fix DF4.

Godot-free rules in `Arcanum.Simulation.Magic` for any caster, item, critter, object and map. The damage goes through the
combat damage step the attacks use, and the heal through the life rules. The session applies both.

Requirements: [FR-MAGIC-007](../requirements/combat-magic-tech.md#fr-magic-007) (damage and heal components),
[FR-COMBAT-008](../requirements/combat-magic-tech.md#fr-combat-008) (one damage step by type, resistance and difficulty),
[FR-COMBAT-010](../requirements/combat-magic-tech.md#fr-combat-010) (death, knockout and the raise).

## Verification

Two independent readers read every rule in the retail 1.0.7.4 `Arcanum.exe`
([ledger "Spell damage and heal"](../research/ledger/spell-runs.md#spell-damage-and-heal-arc-magic-012), DH1–DH10).

The function oracle compared three functions with the original on 10,000 seeded inputs each (F3):

| Function | Address | Receipt |
| --- | --- | --- |
| Damage component | 0x4518D0 | [`4518D0.json`](../verification/receipts/4518D0.json) |
| Heal component | 0x4521A0 | [`4521A0.json`](../verification/receipts/4521A0.json) |
| acid's steps | 0x4B5810 | [`4B5810.json`](../verification/receipts/4B5810.json) |

The Original setting matches on every input. The Steamwoven setting differs only on MG37's inputs (the Damage component) and
MG38's inputs (the acid). The readers disagreed on one point: whether the acid's body-armour test ever holds. The oracle settled
it: the wearer took its share in every one of the 4,653 inputs with body armour (MG38).

Code:
- [`SpellDamageRules`](../../src/Arcanum.Simulation/Magic/SpellDamageRules.cs) — the two components and the acid;
- [`SpellLifeComponents`](../../src/Arcanum.Simulation/Magic/SpellLifeComponents.cs) — the executor over the world port;
- `AttackResolver.DamageStep` — the shared damage step (an attack's step without its rolls);
- `LifeRules.Heal` — the raise-script port;
- `DataFixProfile.RepeatedDamageFlagsLost` — DF4.

Tests:
- [`SpellDamageRulesTests`](../../tests/Arcanum.Simulation.Tests/Magic/SpellDamageRulesTests.cs);
- the three oracle tests in `SpellRunOriginalExeTests`;
- the DF4 reader test in `SpellComponentTests`;
- the census and DF4 check in `SpellRecordRealDataTests`;
- the raise veto in the session's `LifeStateTests`.

## Damage (`SpellDamageRules.Damage`, 0x4518D0)

The component fills one slot of the damage step's five (normal, poison, electrical, fire, fatigue). Its flags pass to the step,
except `Scaled` and the fatigue slot's `Full`, which the component clears.

1. **Scaled.** With `Scaled` and a critter parent, the amount is `min + (max − min) × aptitude / 100`, truncated toward zero.
   - The aptitude is the parent's, captured at the cast.
   - An armed fate "spell at maximum" made it 100 for the action (MG17, ARC-MAGIC-011).
   - At an aptitude of 0 or less the amount is the minimum.
   - Nothing is drawn.

   A parent that is no critter (a trap) rolls the range.
2. **Roll.** Otherwise `Dmg:` is rolled. An empty range draws nothing, and a reversed one is swapped (0x4CEF00).
3. **Full.** On the fatigue slot (`Dmg_Magic`), the amount is the target's current fatigue + 10, a knockout. On any other slot
   the step takes the target's current hit points instead of the sum.
4. **Acid.** Type 5 fills the normal slot. Its steps are below, and no margin applies to them.
5. **Margin.** A resistance margin (MT6, the run's last target's) cancels a component that has the death flag. Otherwise it
   takes `margin %` of the type's amount, at least 1 (MG37).

**The damage step** (`AttackResolver.DamageStep`, the original's 0x4B4390 for a spell's context).

The step is the attacks' own code, without the attack roll and the critical procedure. In order:
1. Undead and mechanical critters take no poison, and a stoned critter takes nothing.
2. An invulnerable target takes nothing.
3. A nigh-invulnerable critter takes nothing unless the context's weapon is "uber" (MG36).
4. The resistances apply per type: normal, poison, electrical, fire, and three quarters of normal for fatigue. They are skipped
   for a context weapon that ignores resistance (MG36).
5. The hit-point amount is normal + electrical + fire, or the current hit points for `Full` or `Death`.
6. A PC attacker's difficulty share applies: ×1.5 on easy, −¼ on hard. In the original it also applies to the current
   hit points (MG35).
7. A critter takes the fatigue (none when fatigue-immune) and the poison. A portal or container loses its material's
   value.
8. The step reports armour wear for fire above 0 after resistance.

The packet's effects (`LifeDamage`) go to the session's damage step (`LifeRules.ApplyDamage`) in that order: stun (0x40),
blinding (0x200), an arm (0x400), the legs (0x800), a scar (0x1000) and the dropped weapon (0x2000, the item owner's).
`Crippling` in the data is all three of 0x200, 0x400 and 0x800. A death with the death flag falls with the plain animation.

**The weapon block (ARC-MAGIC-1232, DW2, XR15).** A step that ran on a critter (not prevented, not already dead) with the dropped-weapon bit (`Weap_Dropped`, 0x2000: Disarm, one component of amount 0) takes the **target's**
wielded weapon (slot 1004) through the session's critical drop (`GameSessionOwner.SpellWeaponDrop` → `CriticalDrop`, the step an attack's critical uses): CR14's drop place from the cast map's drop map
(`ISpellCastMap.DropMap`; none lands the item on its holder's cell), the drop script (through the session's `DropScript` host, ARC-SCRIPT-2853: skip default refuses) and the no-drop flag refuse, an NPC's weapon with a wield-off (25) or remove-item (28) script runs them with the NPC as the triggerer through the session's `NpcWearerScripts` host context (ARC-SCRIPT-2856), the hero's weapon joins its placed items and an NPC's seed item lies loose, with decay. The zero amount is no exit
(DW1), a spell's step has no critical procedure (an NPC's Disarm drops a PC's weapon), and a step the game stops has no weapon block. The step carries the drop in `SessionSpellDamageStep.Criticals` (message 19 floats from it),
the cast host's log has `WeaponDropped`. The items by slot come from `ISpellCastMap.WornBySlot` (the area cast map lists an NPC's worn items and the hero's, whether of the starting kit, taken or made). At the end of the step the host is told (`DamageStepEnded`), and a hero whose weapon the spell took wields the next one when `auto switch` is on ([R5765-1](../research/ledger/ARC-MAGIC-5765.md)).

**Acid** (`SpellDamageRules.Acid`, 0x4B5810).
- On a critter, each item worn in slots 1000..1008 takes the normal amount, in slot order. The step lowers the amount in
  place by that item's resistance, so it shrinks from item to item. The executor chains the amounts through the steps
  themselves: a prevented step lowers nothing, and neither does one whose context weapon ignores resistance (MG36).
- The wearer then takes a third of what is left. In the original this happens even when it wears body armour (MG38).
- Any other target takes a third at once.

**Host's duties.** `SpellLifeComponents.Damage` returns the steps (the object, the step and the life damage) and the damage's
source: the run's other object, else its parent, which the original uses for experience and the AI. The host keeps these
duties:
- the AI's attack notice, once per target per run (0x453F20);
- the experience share and the AI reaction of the step;
- the item effects, the weapon block (above) among them;
- the damage effect when the step dealt damage;
- the taking-damage script (point 0x17), which can cancel the step.

## Heal (`SpellDamageRules.Heal`, 0x4521A0)

- **Amounts.** Without `Full`, the amount is scaled or rolled as for Damage. It goes to the poison level (type 1), the fatigue
  (type 4) or the hit points (any other type).
- **Full.** With `Full` there is no amount: the full heal takes all hit-point damage, and the fatigue only with a fatigue
  amount.
- **Flags.** The flags give the raise (`Resurrect`, 0x2), reanimation (0x400000 with it), five scars (0x1000), and the cures of
  blinding, the arms and the legs.
- **No margin.** A heal takes no margin and no AI notice.
- **Applier.** The session's heal (`LifeRules.Heal`, 0x4B58C0, ledger HL4) applies it.
- **Raise.** A raise first asks the target's raise script (point 0x12), the host's port. The original runs that script even
  when the target's flags refuse the raise, and either refusal stops it. Since ARC-MAGIC-1167 the spell caster asks the raise script (`SessionSpellCaster.RaiseScript`, `AreaUseScriptHost.RunRaise`, ledger RZ1-RZ3) before the life step, because the script's effects commit to the session, and hands the answer to the session's heal as a plain port; the healer is the triggerer, the extra object (the healer's wielded weapon) is none. Since ARC-MAGIC-1838 a refused raise (flags or script) logs message 605 for the player and the resisted effect (eye candy entry 387, no run) on the target (`SessionSpellCaster.RaiseRefusedFeedback`, ledger RZ3).

## The amount before the cast (ARC-GPAD-6920)

`SessionSpellCaster.ForecastAmounts` tells how much a spell of the hero harms or heals when it is cast now. The original tells
no such number, so it answers nothing under the Original rules (`InterfaceRuleProfile.ActionChancesHidden`).

- **One scale.** `SpellAmountRules.Of` asks `SpellDamageRules.Scale`, the function both components use: one number for a
  `Scaled` component, else the range of the roll. Beside it stands the range over all casters. Nothing is drawn, spent or changed.
- **The aptitude** is the one a cast would capture at that moment, so the answer is worked out anew for each question. For a spell
  of a held item it is the holder's too, not the item's: the run's creation (0x455C30) stores stat 16 of the run's parent, and the
  item's power only decides whether the item may be used. "Spell at maximum" armed counts as 100, but not for an item's spell,
  which takes no fate.
- **When and on whom.** `SpellAmountForecast.Of` gives each component its time (BEGIN and CALLBACK at once, MAINTAIN with each
  upkeep, END and END_CALLBACK at the end) and says whom it strikes: the target, all in an area, all in it but the party (Poison
  Vapours, Fireflash, Squall of Ice, Jolt), or the whole party (Regenerate). A component that waits for an event of an item
  (`ItemTriggers:`) is left out, because no press starts it. So is one that strikes only a target in a state of its own
  (`AoE_SF:`): Call Winds harms a Body of Air alone, and Squall of Ice does its second harm of each upkeep to a Body of Fire alone.
- **In words, not as a number:** the full and the death flag, a raise, and an amount from 10000 up, by which the data means "all of
  it" (Disintegrate 30000, the cures of all poison 32000). The installed Quench Life (59) has neither flag: it is a scaled 50 to 100.
- **No amount** is told for a Damage component without one (Disarm, Stun), nor for a spell that harms by other means. What it tells
  instead (effects, a creature, cost, upkeep, area), spell by spell: [what a spell tells](spell-amounts.md).
- **What it leaves out:** the target's resistance and saving throw. The difficulty's share of hit-point damage (DH6) is told beside the number.

`SpellAmountText` (Presentation) has the words for every screen; the gamepad's page of spells shows them. `SessionSpellAmountTests`
compares the answer with the cast, one test over every installed component (`DAT_ROOT`).

## Data fix DF4

- **Defect.** Record 221's Damage component writes `Dmg_Flags:` twice. The original reads each key once, so it loses the
  second value, `Scaled`.
- **Fix.** Under the owner's data-fix rule (ARC-DATA-022), Steamwoven reads the repeated value and ORs it in
  (`DataFixProfile.RepeatedDamageFlagsLost`, Original true). Every caller names the profile in `SpellData.Open`,
  which has no default for it, and the game passes the session's `Rules.Data` (ARC-MAGIC-6009).
- **When the data is read.** `AreaSpellDataReader` reads it on a task when a module's first map loads, and again at the
  first use after the rule mode changed, in play or by a load. The data held before serves until the new read is done, so no
  cast waits; then the cast host, the running spells included, asks the new records. A new read that fails keeps the old data.
- **No effect on damage.** Under the original's damage rules the restored flag changes nothing. The component is a full death
  hit with a 0–0 range: its amount is the target's current hit points whatever `Scaled` gives, and a margin cancels it either
  way.

## Differences from the original

Owner decisions 2026-10-20 and 2026-10-21: every difference is documented.

| Original 1.0.7.4 | Steamwoven | Mode |
| --- | --- | --- |
| A PC's full or death hit is scaled by difficulty after it took the current hit points: on hard the target lives with a quarter (MG35). | The amount is not scaled. | `MagicAnomalyProfile.DifficultyScalesKillDamage` (owner decision 2026-10-21: fix) |
| The spell's context carries the caster's wielded weapon: ignore-resistance, "uber" and damage-armour flags reach the spell (MG36). | No weapon: a nigh-invulnerable critter takes no spell damage. | `MagicAnomalyProfile.SpellDamageUsesCastersWeapon` (owner decision 2026-10-21: fix) |
| A margin takes at least 1 from an amount of 0, so a resisted stun-only spell heals a hit point (MG37). | Nothing is taken from 0 or less. | `MagicAnomalyProfile.MarginTakesFromNoDamage` (owner decision 2026-10-21: fix) |
| The acid's body-armour test compares the loop index with the slot, so the wearer always takes a third (MG38). | A wearer who wears body armour is spared. | `MagicAnomalyProfile.AcidIgnoresBodyArmour` (owner decision 2026-10-21: fix) |
| Record 221 loses its repeated `Scaled` (DF4). | Restored (no effect on any amount). | `DataFixProfile.RepeatedDamageFlagsLost` (decided) |
| A spell's damage step is cancelled by the target's taking-damage script; the AI notice, experience share, item effects and eye candy run inside the step. | The host's (no SCR runtime for point 0x17 yet; the session applies the life damage). | — |

Latent, both modes follow the original:
- acid takes no margin;
- a `Full` hit on a hit-point slot without the death flag ignores the margin, since the step takes the current hit points.

No installed record reaches either: the one acid component is a technology record, which resistance never reaches, and
`Full` alone is used only on the fatigue slot.

## Not ready

- No viewer caller: the casting UI (MT20a-2).
- The world port behind the session's NPCs is the cast host's ([spell cast host](spell-cast-host.md), ARC-MAGIC-014).
- The taking-damage script (point 0x17) runs no SCR yet.
