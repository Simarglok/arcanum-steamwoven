namespace Arcanum.Simulation.Magic;

/// <summary>When a component of a spell strikes: with the cast, with each upkeep, or when the spell ends.</summary>
public enum SpellAmountTime { AtOnce, Upkeep, End }

/// <summary>Whom a component strikes: the target, all in an area, all in it but the caster's own party, or that party.</summary>
public enum SpellAmountReach { Target, Area, AreaSparingParty, Party }

/// <summary>A component whose effect is no number: <see cref="All"/> is the whole of what it takes or gives (it kills, knocks out, heals or cures wholly).</summary>
public enum SpellAmountWhole { None, All, Raises, Reanimates }

/// <summary>
/// What one Damage or Heal component does for this caster, before the target's resistance: <see cref="Least"/> to <see cref="Most"/> now (one number when the caster's aptitude fixes it, the roll's range otherwise), and
/// the range over all casters. The amounts say nothing when <see cref="Whole"/> is set. <see cref="DamageType"/> is the component's index (<see cref="SpellDamageComponent"/>).
/// </summary>
public sealed record SpellAmountPart(bool Heals, int DamageType, SpellAmountWhole Whole, int Least, int Most, int RangeLeast, int RangeMost)
{
    public SpellAmountTime Time { get; init; }
    public SpellAmountReach Reach { get; init; }
}

/// <summary>
/// The amounts of a spell before it is cast (docs/world/spell-damage-heal.md, "The amount before the cast"): the cast's own scale function, without a roll, a target or a run.
/// </summary>
public static class SpellAmountRules
{
    /// <summary>From here an amount stands for "all of it": the installed records write 30000 (Disintegrate) and 32000 (a cure of all poison), and no other of theirs passes 290.</summary>
    public const int WholeFrom = 10000;

    /// <summary>What a Damage component, or with <paramref name="heals"/> a Heal component, does when <paramref name="caster"/> casts it; null for one that only stuns, blinds or drops a weapon.</summary>
    public static SpellAmountPart? Of(SpellDamageComponent component, bool heals, SpellRunObject? caster)
    {
        ArgumentNullException.ThrowIfNull(component);
        var flags = component.Flags;
        var now = SpellDamageRules.Scale(component, caster, ref flags);
        var (least, most) = (Math.Min(now.Min, now.Max), Math.Max(now.Min, now.Max));
        var part = new SpellAmountPart(heals, component.DamageType, SpellAmountWhole.None, least, most, Math.Min(component.Minimum, component.Maximum), Math.Max(component.Minimum, component.Maximum));
        var full = (flags & SpellDamageFlags.Full) != 0;
        if (heals)
        {
            if ((flags & SpellDamageFlags.Raise) != 0) return part with { Whole = (flags & SpellDamageFlags.Reanimate) != 0 ? SpellAmountWhole.Reanimates : SpellAmountWhole.Raises };
            // A full heal takes the hit points whatever the type (HL4).
            if (full) return part with { DamageType = 0, Whole = SpellAmountWhole.All };
        }
        else if ((flags & SpellDamageFlags.Death) != 0 || full && component.DamageType != (int)Combat.DamageType.Fatigue) return part with { DamageType = 0, Whole = SpellAmountWhole.All };
        else if (full) return part with { Whole = SpellAmountWhole.All };
        if (least >= WholeFrom) return part with { DamageType = !heals && component.DamageType is not ((int)Combat.DamageType.Poison or (int)Combat.DamageType.Fatigue) ? 0 : component.DamageType, Whole = SpellAmountWhole.All };
        return part.RangeMost <= 0 ? null : part;
    }

    /// <summary>Whom a component strikes: those its action's area gathers (<see cref="SpellTargetRules.Collect"/>) and its own area lets through (<see cref="SpellTargetRules.Test"/>).</summary>
    public static SpellAmountReach ReachOf(SpellTargetArea action, SpellTargetArea component)
    {
        if ((action.Targets & SpellTargetRules.SourceParty) != 0) return SpellAmountReach.Party;
        if (SpellTargetRules.Form(action, 0) == default) return SpellAmountReach.Target;
        return ((action.Targets | component.Targets) & SpellTargetRules.NonParty) != 0 ? SpellAmountReach.AreaSparingParty : SpellAmountReach.Area;
    }
}
