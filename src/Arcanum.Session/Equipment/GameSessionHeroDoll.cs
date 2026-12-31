using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// The hero's five resistances in their display form (0x43D6D0 with its identified-only argument, ledger EQ8, CS6), which the lines of its character sheet and the armour rating of its doll
    /// (<see cref="QueryHeroDollRatings"/>) both read: the hero's stored resistances (zero unless a TraitIdx write set them, ARC-MAGIC-1658), the worn items' adjustments without the magic ones of a
    /// magickal item that is not <paramref name="identified"/> (by wear slot), the poison bonus of <paramref name="constitution"/> and the innate (ARC-MAGIC-1700) and durable effects' resistance
    /// changes, 0 to 95. All zero without a hero.
    /// </summary>
    public (DamageResistances Damage, int Magic) QueryHeroDisplayResistances(Func<EquipmentSlot, bool> identified, int constitution)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(identified);
        return _hero is null ? (DamageResistances.None, 0) : HeroDisplayResistances(HeroDisplayedEquipment(identified), constitution);
    }

    private (DamageResistances Damage, int Magic) HeroDisplayResistances(EquipmentCombat displayed, int constitution)
    {
        var effects = HeroEffectResistances();
        var stored = HeroStoredResistances();
        return (CombatantRules.Resistances(stored.Damage, displayed.Resistances, constitution, false, effects), CombatantRules.MagicResistance(stored.Magic, displayed.Resistances.Magic, false, effects.Magic));
    }

    // The worn items' values in the display form of the armour class and the resistances.
    private EquipmentCombat HeroDisplayedEquipment(Func<EquipmentSlot, bool> identified) =>
        EquipmentRules.Evaluate(_equipment.Items().ToDictionary(pair => pair.Key, pair => EquipmentRules.Displayed(pair.Value, identified(pair.Key))), HeroAptitude(), HeroWeaponTraining(HeroSkills()));

    /// <summary>
    /// ARC-MAGIC-1658 (the stored resistance array, field 31, that the TraitIdx component writes): the hero's stored resistances as the combat resistance getter reads them, the base under the worn armour and the effects, each cut to the bound the
    /// resistance rules read (±<see cref="CombatantRules.MaxValue"/>; the array itself keeps the 32-bit value). Zero for a hero nothing was written for and without a hero.
    /// </summary>
    private (DamageResistances Damage, int Magic) HeroStoredResistances()
    {
        if (_hero is not { } hero) return (DamageResistances.None, 0);
        int At(int index) => Math.Clamp(hero.State.Resistances[index], -CombatantRules.MaxValue, CombatantRules.MaxValue);
        return (new(At(0), At(3), At(2), At(1)), At(4));
    }

    /// <summary>
    /// ARC-UI-1267 (ledger IW25, IW41, IW43): the numbers the hero's own inventory window prints under its doll and the overlay it draws, read from the hero's session
    /// values as <see cref="SessionCritterCombat.DollValues"/> reads an NPC's: the displayed damage rating (0x464630, <see cref="DollRatings.Damage"/>) over the weapon the hero strikes
    /// with (<see cref="QueryHeroAttack"/>) with the weapon skill's effectiveness under the game's difficulty (<see cref="AttackRules.AttackEffectiveness"/>, 0x4C62E0 reads
    /// the player character's difficulty adjustment), the displayed armour rating (0x464700, <see cref="DollRatings.Armour"/>) over the display form of the armour class and the
    /// resistances (0x43D880 and 0x43D6D0 with their identified-only argument: a worn magickal item that is not <paramref name="identified"/> (by wear slot, 0x464370) gives none of
    /// its magic adjustments; the magic resistance is the hero's stored one (zero unless a TraitIdx write set it) under its worn items' and its durable effects'), and whether the weapon in the weapon slot needs
    /// more strength than the hero has now (0x465E90). Null without a hero.
    /// </summary>
    public SessionDollRatings? QueryHeroDollRatings(Func<EquipmentSlot, bool> identified)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(identified);
        if (QueryHeroAttack() is not { } hero) return null;
        var state = _life.Hero!.Value.State;
        var snapshot = _hero!.Stats.Query(new(0, state.PoisonLevel, state.Conditions.HasFlag(LifeConditions.CrippledLegsBoth), SpeedShift: HeroTempusFugitShift())).Snapshot!;
        var effectiveness = AttackRules.AttackEffectiveness(hero.Skill, hero.SkillLevel, hero.Combatant.ExtraordinaryIntelligence, isPc: true, _difficulty,
            targetMagneticInversion: false);
        var damage = DollRatings.Damage(hero.Weapon, hero.Combatant.DamageBonus, hero.Skill, effectiveness);
        var slots = _equipment.Worn.Keys.ToHashSet();
        var equipment = HeroDisplayedEquipment(identified);
        var armorClass = AttackRules.ArmorClass(0, equipment.ArmorClassAdjustment, snapshot.GetEffective(CharacterStat.AcAdjustment),
            value => snapshot.ApplyEffects(CharacterStat.AcAdjustment, value), _rules.Combat);
        var (resistances, magic) = HeroDisplayResistances(equipment, snapshot.GetEffective(CharacterStat.Constitution));
        var armour = DollRatings.Armour(armorClass, resistances.Normal, resistances.Fire, resistances.Electrical, resistances.Poison, magic);
        return new(damage, armour, slots.Contains(EquipmentSlot.Weapon) && DollRatings.TooHeavy(hero.Weapon.MinimumStrength, hero.Combatant.Strength))
        {
            WeaponMinimumStrength = hero.Weapon.MinimumStrength, Detail = new(effectiveness, DollRatings.Ranges(hero.Weapon, hero.Combatant.DamageBonus, hero.Skill), armorClass, resistances.Normal, resistances.Fire, resistances.Electrical, resistances.Poison, magic),
        };
    }
}
