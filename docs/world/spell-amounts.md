# What a spell tells before it is cast

`SessionSpellCaster.ForecastAmounts` answers what a spell of the hero, or of an item he holds, does and takes if it is cast now:
harm and healing, effects, creatures, cost, upkeep and area. The original tells only the cost, the upkeep and the text of the
spell, so under the Original rules it answers nothing (`InterfaceRuleProfile.ActionChancesHidden`) and the page stays as it was.
How harm and healing are counted: [the amount before the cast](spell-damage-heal.md#the-amount-before-the-cast-arc-gpad-6920).

Requirements: [FR-MAGIC-006](../requirements/combat-magic-tech.md#fr-magic-006),
[FR-MAGIC-007](../requirements/combat-magic-tech.md#fr-magic-007).

## How each number is found

Nothing is kept between two questions, so each follows the hero's stats, equipment and effects of that moment. Nothing is drawn,
spent or changed.

| Number | Function of the cast it asks | Notes |
| --- | --- | --- |
| An effect now, and the most | `SpellEffectRules.Count` (EF9: count + scaled x aptitude / 100), which `EffectComponent` asks too, times the rule of the effect (`rules\effect.mes`) | The most is at aptitude 100. Below 0 the aptitude takes entries away: Shield of Protection adds nothing at -100 |
| Several changes of one value | - | Points and shares add up as in EF6; of two bounds the tighter one counts. A bound of a resistance is told up to 95, the most that counts for the hero and an ordinary person (Body of Fire asks 97 against poison) |
| A blow of the bare hand | `UnarmedBodyRules`, which the attack asks too | Hardened Hands +2, Body of Stone +5, Body of Fire +15 fire, Body of Water +15 fatigue |
| Tempus Fugit | `CharacterStatRules.TempusFugitShift` | +10 speed for the party, -10 for everybody else |
| Cost of the hero's cast | `SpellCostRules.RunCost`, what BEGIN pays | An odd cost in the mastered college is halved **upwards**: 3 of 5. The original's windows show `CastCost`, 2 of 5; ours tell the paid number everywhere (`SpellCostRules.ToldCost`), under the Original rules the original's (`MasteredSpellCostToldShort`). Teleportation pays the same on the map (`PayTeleportCost`) |
| Cost of an upkeep | `SpellRunRules.MaintainCost`; double for a dwarf | Never halved |
| Seconds between two upkeeps; how long a timed spell lasts | `SpellRunRules.MaintainTime`, `DurationTime` | Double in the mastered college, also for an item, whose run has its holder for the parent |
| What an item's spell takes | `SpellPaymentRules.Pay` | One charge for the cast and one for each upkeep that costs anything; none from an item that never runs out |
| Radius | `SpellTargetRules.Form` of the BEGIN area | In tiles. A wall has a length instead and tells none |
| The creature | `SummonLists.Pick` at the aptitude now and at 100; the prototype's description | A thing of the place (wall, cloud, flash) is no creature |

**Left out:** what the target takes off (resistance, save, an effect it already carries, `No_Stack:`, the 0 to 95 its resistances stay within), the dearer upkeep on a target that
resisted in part, components that wait for an event of an item (`ItemTriggers:`) or need a state of the target (`AoE_SF:`), and
mana stores of worn items, which pay before the hero's fatigue does.

How many spells can be kept up (intelligence / 4) stands on the page above the kept-up ones.

## The words

`SpellAmountText` (with `SpellEffectText`) in `Arcanum.Presentation` has them for every screen. The owner chose variant B of
[#6921](https://github.com/Simarglok/arcanum-steamwoven/issues/6921) on 2027-01-01: the number now and the most, "15 (max 40)", without
the bracket when it is the most already; a line for each effect; no line for save, resistance or reach. The question answers reach and
radius all the same. Two resistances with the same number share a line, since three are wider than the panel.

### The mouse hint

The hint of a spell in the message window has room for one line of this (ARC-UI-6921, `SpellAmountText.Headline`): red, at the right end of
the title's line, where a weapon's speed stands. It is the same in every place that shows the hint: a hotkey, a recent action, the maintain bar,
the character sheet and the character editor (the draft hero). Each asks anew at every hover, since the ground under the hero moves his
aptitude without a revision of the session.

1. The first harm or healing of the cast, else that of the upkeep with its period; a kill is the word "Kills".
2. Else the effect that moves the most values by the same number ("Resistances" for three or more), of equals the first gain, so the choice
   does not change with the aptitude: Shield of Protection "Resistances: +33 (max 50)", Body of Stone "Resists damage: at least 50".
3. Nothing for a spell that raises the dead or brings a creature, and for one without a number: its description tells it.

On a companion's sheet, and that of anybody else, the cost and the upkeep in the hint are those of the one it shows, as in the original ([R6959](../research/ledger/ARC-UI-6959.md)); it tells no number: the question is about the hero. Neither does a spell beyond the eighty on a hotkey of an item,
whose name can fill the line.

What stands on the page of the gamepad only: further effects, the share of the difficulty, creatures. A hotkey of a held item's spell asks for
that item. The panes of the bar (spells, weapon's spells) write only a name, as in the original. The Original rules tell no number.
`SpellHintFitRealDataTests` holds in the original's fonts, and the smoke stage `cast` in both looks, that none of the eighty numbers touches the name beside it;
the closest is Shield of Protection. `ARC_SPELL_HINT_CAPTURE=PREFIX` (an `--env` of that stage) saves the hints of six spells.

## The eighty spells

What each tells for a caster of aptitude 50, neither a dwarf nor a master, with the installed data. The cost is fatigue, then each
upkeep. The radius is not on the page.

| # | Spell | Tells | Takes | Radius |
| --- | --- | --- | --- | --- |
| 0 | Disarm | *nothing: no amount: the weapon falls* | 5 | - |
| 1 | Unlocking Cantrip | *nothing: a lock opens* | 10 | - |
| 2 | Unseen Force | *nothing: a push* | 15 | - |
| 3 | Spatial Distortion | *nothing: the caster moves* | 25 | - |
| 4 | Teleportation | *nothing: the caster and his group move* | 50 | - |
| 5 | Sense Alignment | *nothing: he sees alignments* | 5; 1 in 10 s | - |
| 6 | See Contents | *nothing: a container is shown* | 10 | - |
| 7 | Read Aura | *nothing: a creature is shown* | 15 | - |
| 8 | Sense Hidden | Spot trap at least 20 | 25; 5 in 10 s | - |
| 9 | Divine Magick | *nothing: an item is identified* | 30 | - |
| 10 | Vitality of Air | Constitution +4 | 5; 1 in 10 s | - |
| 11 | Poison Vapours | Poison 32 (max 50), also each 10 s; Fatigue damage 5 (max 8); Fatigue damage, each 10 s 4 (max 8) | 10; 5 in 10 s | 1 |
| 12 | Call Winds | *nothing: a push; the harm is only for a Body of Air* | 15 | 5 |
| 13 | Body of Air | Speed +10; Damage bonus no more than 0; Resists damage, poison at least 95; Resists fire +7; Resists electricity +5 | 25; 2 in 10 s | - |
| 14 | Call Air Elemental | Brings Air Elemental | 50; 5 in 10 s | - |
| 15 | Strength of Earth | Strength +4 | 5; 1 in 10 s | - |
| 16 | Stone Throw | Damage 25 (max 50) | 10 | - |
| 17 | Wall of Stone | *nothing: a wall* | 15; 1 in 10 s | - |
| 18 | Body of Stone | Speed -5; Resists damage at least 50; Resists fire +11; Resists poison at least 90; Strength +10; Unarmed damage +5 | 25; 2 in 10 s | - |
| 19 | Call Earth Elemental | Brings Earth Elemental | 50; 5 in 10 s | - |
| 20 | Agility of Fire | Dexterity +4 | 5; 1 in 10 s | - |
| 21 | Wall of Fire | *nothing: a wall* | 10; 1 in 10 s | - |
| 22 | Fireflash | Fire damage 30 (max 45) | 15 | 2 |
| 23 | Body of Fire | Resists fire, poison at least 95; Resists electricity +8; Unarmed fire damage +15 | 25; 10 in 10 s | - |
| 24 | Call Fire Elemental | Brings Fire Elemental | 50; 5 in 10 s | - |
| 25 | Purity of Water | Beauty +4 | 5; 1 in 10 s | - |
| 26 | Call Fog | *nothing: a cloud* | 10; 1 in 10 s | 1 |
| 27 | Squall of Ice | Damage 7 (max 12); Damage, each 10 s 1 | 15; 5 in 10 s | 1 |
| 28 | Body of Water | Damage bonus no more than 0; Resists damage at least 95; Resists electricity at least 90; Resists poison +10; Speed -5; Unarmed fatigue damage +15 | 25; 2 in 10 s | - |
| 29 | Call Water Elemental | Brings Water Elemental | 50; 5 in 10 s | - |
| 30 | Shield of Protection | Armor class +10; Resists damage, fire +37 (max +50); Resists electricity +37 (max +50) | 5; 1 in 10 s | - |
| 31 | Jolt | Electrical damage 13 (max 25) | 10 | 1 |
| 32 | Wall of Force | *nothing: a wall* | 15; 2 in 10 s | - |
| 33 | Bolt of Lightning | Electrical damage 45 (max 70) | 25 | - |
| 34 | Disintegrate | Effect kills the target | 50 | - |
| 35 | Charm | *nothing: the target is charmed* | 5; 1 in 10 s | - |
| 36 | Stun | *nothing: the target is stunned; its data has no time* | 10 | - |
| 37 | Drain Will | Willpower -50 % | 15; 1 in 10 s | - |
| 38 | Nightmare | *nothing: those near flee* | 20 | 5 |
| 39 | Dominate Will | *nothing: the target obeys* | 25; 6 in 10 s | - |
| 40 | Resist Magick | Resists magick at least 50 | 5; 1 in 10 s | - |
| 41 | Disperse Magick | *nothing: spells end* | 10 | - |
| 42 | Dweomer Shield | *nothing: no magick works on the target* | 15; 5 in 10 s | - |
| 43 | Bonds of Magick | *nothing: the target casts nothing* | 35; 5 in 10 s | - |
| 44 | Reflection Shield | *nothing: spells turn back* | 30; 5 in 10 s | - |
| 45 | Hardened Hands | Unarmed damage +2 | 5; 1 in 10 s | - |
| 46 | Weaken | Resists damage -37 (max -50); Strength -5 | 15; 2 in 10 s | - |
| 47 | Shrink | Damage bonus -50 % | 20; 2 in 10 s | - |
| 48 | Flesh to Stone | *nothing: the target is stone, for the time told* | 20; lasts 10 seconds | - |
| 49 | Polymorph | Damage bonus no more than 1 | 30; 5 in 10 s | - |
| 50 | Charm Beast | *nothing: animals are friendly* | 8 | 6 |
| 51 | Entangle | Speed -5 | 5; 2 in 10 s | - |
| 52 | Control Beast | *nothing: the animal obeys* | 15; 2 in 10 s | - |
| 53 | Succour Beast | Brings Tiger; At best Vorpal Bunny | 20; 4 in 10 s | - |
| 54 | Regenerate | Heals 4 (max 7), each 10 s | 25; 5 in 10 s | - |
| 55 | Harm | Damage 21 (max 40) | 5 | - |
| 56 | Conjure Spirit | *nothing: a corpse speaks* | 10; 3 in 10 s | - |
| 57 | Summon Undead | Brings Ragged Fighter; At best Undead Champion | 15; 2 in 10 s | - |
| 58 | Create Undead | Raises the dead; Cures poison all of it; At its end the target dies | 20; 3 in 10 s | - |
| 59 | Quench Life | Damage 75 (max 100) | 50 | - |
| 60 | Minor Healing | Heals 17 (max 30) | 5 | - |
| 61 | Halt Poison | Cures poison 50 | 8 | - |
| 62 | Major Healing | Heals 60 (max 80) | 20 | - |
| 63 | Sanctuary | *nothing: the undead keep off* | 15; 5 in 10 s | - |
| 64 | Resurrect | Brings back the dead | 50 | - |
| 65 | Illuminate | *nothing: light* | 3; 1 in 10 s | - |
| 66 | Flash | *nothing: the target is blind, for the time told* | 10; lasts 10 seconds | - |
| 67 | Blur Sight | Armor class +30 | 15; 2 in 10 s | - |
| 68 | Phantasmal Fiend | Brings Greater Demon | 20; 4 in 10 s | - |
| 69 | Invisibility | *nothing: the target is unseen* | 30; 6 in 10 s | - |
| 70 | Plague of Insects | Speed -5 | 3; 1 in 10 s | - |
| 71 | Orcish Champion | Brings Orc Grunt | 10; 2 in 10 s | - |
| 72 | Guardian Ogre | Brings Ogre Destroyer | 15; 3 in 10 s | - |
| 73 | Hellgate | Brings Demon | 30; 6 in 10 s | - |
| 74 | Familiar | Brings Familiar; At best Familiar Blood-Claw | 60 | - |
| 75 | Magelock | *nothing: a door is held* | 5; 1 in 10 s | - |
| 76 | Congeal Time | Speed -50 % | 10; 2 in 10 s | 9 |
| 77 | Hasten | Speed +100 % | 20; 3 in 10 s | - |
| 78 | Stasis | *nothing: the target is held* | 25; 4 in 10 s | - |
| 79 | Tempus Fugit | Speed +10; Speed of all others -10 | 40; 5 in 10 s | - |

Thirty tell nothing but what they take, and two more, Flash and Flesh to Stone, only how long they last beside it. `SessionSpellForecastTests` holds that list and every number against the
installed records (`DAT_ROOT`), and the price and the times against the run's own stage for a man, a dwarf, a master and an item.
