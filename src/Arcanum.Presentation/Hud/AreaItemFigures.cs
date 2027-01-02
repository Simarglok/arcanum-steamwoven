using System.Globalization;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;

namespace Arcanum.Presentation.Hud;

/// <summary>A number the item window shows, by what it tells.</summary>
public enum AreaItemFigureKind
{
    Damage, FatigueDamage, ToHit, Range, PoisonDamage, FireDamage, ElectricalDamage,
    ArmourClass, DamageResistance, PoisonResistance, FireResistance, ElectricalResistance, MagickResistance, Noise, UnarmedDamage,
    Speed, Weight, Condition,
}

/// <summary>One number of an item as it is written, and as one amount, so that two items can be set side by side.</summary>
/// <param name="Amount">Of a range its middle; a bonus the window shows in brackets counts.</param>
public sealed record AreaItemFigure(AreaItemFigureKind Kind, string Value, double Amount);

/// <summary>
/// The numbers in the lines of the item window (<see cref="AreaItemWindowLines"/>), each by itself. What a line does not show is not here either: a bonus of a magickal item that is not identified, or the numbers of one
/// whose own words stand in their place.
/// </summary>
/// <param name="InSecondLine">The second line of the window is nothing but these numbers.</param>
/// <param name="Whole">The window tells all numbers of this weapon or piece of armour, so one that is missing is 0.</param>
public sealed record AreaItemFigures(bool InSecondLine, IReadOnlyList<AreaItemFigure> Rows, bool Whole = false)
{
    public static AreaItemFigures? Of(AreaItemWindowInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var fields = input.Fields;
        if (fields.Item is not { } item || fields.Object.Type is var type && type is < CombatFieldReader.WeaponType or > CombatFieldReader.GenericType) return null;
        var shows = item.MagickTechComplexity > 0 && input.Identified;
        // The words of an item stand in place of its numbers (0x555106).
        var words = !string.IsNullOrEmpty(input.EffectsText) && (item.MagickTechComplexity <= 0 || input.Identified);
        var rows = new List<AreaItemFigure>();
        if (!words && fields.Weapon is { } weapon && type == CombatFieldReader.WeaponType) Arms(rows, weapon, shows);
        if (!words && fields.Armor is { } armour && type == CombatFieldReader.ArmorType) Armour(rows, armour, shows, CombatItemArt.Coverage(item.InventoryArt) == AreaItemWindowLines.GauntletsCoverage);
        var second = !words && type is CombatFieldReader.WeaponType or CombatFieldReader.ArmorType;
        var aptitude = Math.Clamp(input.Viewer.Aptitude, EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude);
        if (type == CombatFieldReader.WeaponType && fields.Weapon is { } swung)
        {
            var speed = AreaItemWindowLines.WeaponSpeed(swung, item.MagickTechComplexity, aptitude, input.Viewer.TrainingOf((int)swung.Skill));
            rows.Add(new(AreaItemFigureKind.Speed, Number(speed), speed));
        }
        if (AreaItemWindowLines.HeldWeight(input, fields, item, type, aptitude) is { } weight) rows.Add(new(AreaItemFigureKind.Weight, Number(weight), weight));
        return new(second, rows, second && (item.MagickTechComplexity <= 0 || input.Identified));
    }

    private static void Arms(List<AreaItemFigure> rows, CombatWeaponFields weapon, bool shows)
    {
        void Harm(AreaItemFigureKind kind, CombatDamageIndex index)
        {
            var (low, high) = AreaItemWindowLines.Range(weapon, index);
            Add(rows, kind, low, high, AreaItemWindowLines.Magic(weapon, index, shows), signed: false);
        }
        Harm(AreaItemFigureKind.Damage, CombatDamageIndex.Normal);
        Harm(AreaItemFigureKind.FatigueDamage, CombatDamageIndex.Fatigue);
        Add(rows, AreaItemFigureKind.ToHit, weapon.BonusToHit, 0, shows ? weapon.MagicHitAdjustment : 0, signed: true);
        // A range of 1 is a weapon for close quarters (0x555A21).
        Add(rows, AreaItemFigureKind.Range, weapon.Range == 1 ? 0 : weapon.Range, 0, shows ? weapon.MagicRangeAdjustment : 0, signed: false);
        Harm(AreaItemFigureKind.PoisonDamage, CombatDamageIndex.Poison);
        Harm(AreaItemFigureKind.FireDamage, CombatDamageIndex.Fire);
        Harm(AreaItemFigureKind.ElectricalDamage, CombatDamageIndex.Electrical);
    }

    private static void Armour(List<AreaItemFigure> rows, CombatArmorFields armour, bool shows, bool gauntlets)
    {
        Add(rows, AreaItemFigureKind.ArmourClass, armour.ArmorClassAdjustment, 0, shows ? armour.MagicArmorClassAdjustment : 0, signed: false);
        void Resists(AreaItemFigureKind kind, CombatResistanceIndex index) =>
            Add(rows, kind, AreaItemWindowLines.At(armour.ResistanceAdjustment, (int)index), 0, shows ? AreaItemWindowLines.At(armour.MagicResistanceAdjustment, (int)index) : 0, signed: true);
        Resists(AreaItemFigureKind.DamageResistance, CombatResistanceIndex.Normal);
        Resists(AreaItemFigureKind.PoisonResistance, CombatResistanceIndex.Poison);
        Resists(AreaItemFigureKind.FireResistance, CombatResistanceIndex.Fire);
        Resists(AreaItemFigureKind.ElectricalResistance, CombatResistanceIndex.Electrical);
        Resists(AreaItemFigureKind.MagickResistance, CombatResistanceIndex.Magic);
        Add(rows, AreaItemFigureKind.Noise, armour.SilentMoveAdjustment, 0, shows ? armour.MagicSilentMoveAdjustment : 0, signed: true);
        if (gauntlets) Add(rows, AreaItemFigureKind.UnarmedDamage, armour.UnarmedBonusDamage, 0, 0, signed: true);
    }

    // As the window writes a segment (0x555780): nothing when all are 0.
    private static void Add(List<AreaItemFigure> rows, AreaItemFigureKind kind, int low, int high, int bonus, bool signed)
    {
        if (low == 0 && high == 0 && bonus == 0) return;
        var value = high != 0 ? Number(low) + "–" + Number(high) : signed ? Signed(low) : Number(low);
        rows.Add(new(kind, bonus == 0 ? value : $"{value} ({Signed(bonus)})", (high != 0 ? (low + high) / 2d : low) + bonus));
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Signed(int value) => value > 0 ? "+" + Number(value) : Number(value);
}
