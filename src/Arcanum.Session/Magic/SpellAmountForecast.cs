using System.Collections.Immutable;
using Arcanum.Data.Characters;
using Arcanum.Data.Magic;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;

namespace Arcanum.Session;

/// <summary>One value a spell's effects change: <see cref="Now"/> by the caster's present aptitude, <see cref="Most"/> by the highest. <see cref="Operator"/> says whether it is points, a share, or a bound.</summary>
public sealed record SpellEffectPart(EffectAttributeKind Kind, int Attribute, EffectChangeOperator Operator, int Now, int Most);

/// <summary>What a cast and each upkeep take: fatigue of the hero, or with <see cref="Charges"/> the charges of the item that casts. 0 for nothing.</summary>
public readonly record struct SpellPrice(int Cast, int Upkeep, bool Charges);

/// <summary>The creatures a spell brings, by the numbers of their prototype files: the one of the caster's present aptitude and the one of the highest.</summary>
public readonly record struct SpellSummons(int Now, int Most);

/// <summary>Who casts, as the cast itself sees him: <see cref="Caster"/> with the aptitude it captures, <see cref="Book"/> with his race and mastered college.</summary>
/// <param name="Effects">The rule of an effect number; an effect without one does nothing in the cast either.</param>
/// <param name="Prototypes">The facts of a prototype by its file number.</param>
/// <param name="Stat">A stat of the caster by the original's number.</param>
public sealed record SpellForecastCaster(SpellRunObject Caster, SpellCaster Book, Func<int, SessionEffectDefinition?>? Effects = null, Func<int, SessionSummonPrototype?>? Prototypes = null, Func<int, int?>? Stat = null)
{
    /// <summary>The charges of the item that casts, below 0 for one that never runs out; null when the hero casts himself.</summary>
    public int? ItemCharges { get; init; }
}

/// <summary>What a spell would do in numbers: its components in the order they strike, the seconds between two upkeeps (0 for a spell without one), and the difficulty, whose share comes on or off after the target's resistance.</summary>
public sealed record SpellAmountForecast(ImmutableArray<SpellAmountPart> Parts, int UpkeepPeriod, GameDifficulty Difficulty)
{
    /// <summary>The values its effects change while they last.</summary>
    public ImmutableArray<SpellEffectPart> Effects { get; init; } = [];
    /// <summary>What it adds to a blow of the target's bare hand.</summary>
    public (DamageType Type, int Points)? Unarmed { get; init; }
    /// <summary>The change of speed for everybody it does not strike (Tempus Fugit); 0 for none.</summary>
    public int OthersSpeed { get; init; }
    public SpellPrice Price { get; init; }
    /// <summary>The seconds a spell without upkeep lasts; 0 for one that does not last.</summary>
    public int Lasts { get; init; }
    /// <summary>How many tiles from its middle it reaches; null for one that strikes no area. A wall has none: its number is a length.</summary>
    public int? Radius { get; init; }
    public SpellSummons? Summons { get; init; }

    private const int MaximumAptitude = 100, GameMillisecondsPerSecond = 8000;

    /// <summary>What a record does for this caster. Left out are the components no press starts, which wait for an event of an item,
    /// and those that strike only a target in a state of its own (<c>AoE_SF:</c>: the harm of Call Winds needs a Body of Air), since the target is not known yet.</summary>
    public static SpellAmountForecast Of(SessionSpellRecord record, SpellForecastCaster who, GameDifficulty difficulty)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(who);
        var components = record.Components.Where(component => component.Area.RequiredSpellFlags == 0 && SpellTargetRules.TriggersAllow(record.Run.ItemTriggers, component.ItemTriggers, 0))
            .OrderBy(component => TimeOf(component.Action)).ToArray();
        var parts = ImmutableArray.CreateBuilder<SpellAmountPart>();
        foreach (var component in components)
        {
            if (component.Damage is not { } damage || SpellAmountRules.Of(damage, component.Type == SpellComponentType.Heal, who.Caster) is not { } part) continue;
            parts.Add(part with { Time = TimeOf(component.Action), Reach = record.Areas.Length > (int)component.Action ? SpellAmountRules.ReachOf(record.Areas[(int)component.Action], component.Area) : SpellAmountReach.Target });
        }
        var atOnce = components.Where(component => TimeOf(component.Action) == SpellAmountTime.AtOnce).ToArray();
        var flags = atOnce.Where(component => component.ObjectFlag is { Field: SpellComponentTables.SpellFlagsField, On: true }).Aggregate(0, (all, component) => all | unchecked((int)component.ObjectFlag!.Flag));
        var hastes = (flags & SessionSpellCaster.TempusFugitSpellFlag) != 0;
        var time = new SpellTimeFacts(who.Caster.IsCritter, who.Book.MasteredCollege, ParentAptitude: who.Caster.Aptitude);
        var (run, spell) = (record.Run, record.Data.Number);
        return new(parts.ToImmutable(), run.MaintainPeriod > 0 ? Seconds(SpellRunRules.MaintainTime(run.MaintainPeriod, spell, time)) : 0, difficulty)
        {
            Effects = EffectsOf(atOnce, who, hastes),
            Unarmed = UnarmedBodyRules.Bonus(UnarmedBodyRules.Of(flags)),
            OthersSpeed = hastes ? CharacterStatRules.TempusFugitShift(critterHolds: false, anyCritterHolds: true) : 0,
            Price = PriceOf(record, who),
            // One that counts triggers lasts for as many of them, which no installed spell a hero casts does.
            Lasts = run is { MaintainPeriod: 0, Duration.None: false, TriggerCount: 0 } ? Seconds(SpellRunRules.DurationTime(run.Duration, spell, who.Stat?.Invoke(run.Duration.Stat), time)) : 0,
            Radius = record.Areas.Length > 0 && SpellTargetRules.Form(record.Areas[0], 0) is { Wall: null } form && form != default ? form.Radius : null,
            Summons = atOnce.Select(component => SummonsOf(component.Summon, who)).FirstOrDefault(summons => summons is not null),
        };
    }

    // The same value moved by several components, or by several entries of one effect, is one number to the player: the changes add up as they do on the target, and of two bounds the tighter counts.
    private static ImmutableArray<SpellEffectPart> EffectsOf(SessionSpellComponent[] components, SpellForecastCaster who, bool hastes)
    {
        var list = new List<SpellEffectPart>();
        void Change(EffectChange change, int now, int most)
        {
            var adds = change.Operator is EffectChangeOperator.Add or EffectChangeOperator.Percent;
            // A bound stands or does not: one that this caster does not set is not told.
            if ((adds ? Math.Max(now, most) : now) <= 0 || change.Operator is EffectChangeOperator.Multiply or EffectChangeOperator.Divide) return;
            // No resistance of the hero or of an ordinary person counts above the limit, whatever the effect asks (Body of Fire: 97 against poison).
            var bound = change is { Kind: EffectAttributeKind.Resistance, Operator: EffectChangeOperator.Minimum } ? Math.Min(change.Value, CombatantRules.MaxResistance) : change.Value;
            var part = new SpellEffectPart(change.Kind, change.Attribute, change.Operator, adds ? change.Value * Math.Max(0, now) : bound, adds ? change.Value * Math.Max(0, most) : bound);
            var at = list.FindIndex(known => (known.Kind, known.Attribute, known.Operator) == (part.Kind, part.Attribute, part.Operator));
            if (at < 0) { list.Add(part); return; }
            var before = list[at];
            list[at] = change.Operator switch
            {
                EffectChangeOperator.Minimum => before with { Now = Math.Max(before.Now, part.Now), Most = Math.Max(before.Most, part.Most) },
                EffectChangeOperator.Maximum => before with { Now = Math.Min(before.Now, part.Now), Most = Math.Min(before.Most, part.Most) },
                _ => before with { Now = before.Now + part.Now, Most = before.Most + part.Most },
            };
        }
        foreach (var data in components.Select(component => component.Effect).OfType<EffectData>())
        {
            if (!data.Add || who.Effects?.Invoke(data.Effect) is not { } rule) continue;
            var (now, most) = (SpellEffectRules.Count(data.Count, data.Scaled, who.Caster), SpellEffectRules.Count(data.Count, data.Scaled, who.Caster with { Aptitude = MaximumAptitude }));
            foreach (var change in rule.Changes) Change(change, now, most);
        }
        if (hastes) Change(new(EffectAttributeKind.Stat, SpeedStat, EffectChangeOperator.Add, CharacterStatRules.TempusFugitShift(critterHolds: true, anyCritterHolds: true)), 1, 1);
        return [.. list];
    }

    private const int SpeedStat = 11;

    // The payment asks the cost of the run's source: the hero with his race and mastery, or the item, which gives one charge for any cost (docs/world/spell-cost-runtime.md, "Payment plan").
    private static SpellPrice PriceOf(SessionSpellRecord record, SpellForecastCaster who)
    {
        var run = record.Run;
        if (run.ChargesFromCells) return default;
        var begins = SpellCostRules.BeginPays(freeRun: false, who.Caster.IsCritter, run.Technology, run.SkipsBeginCost);
        // A teleport takes nothing when it begins: the map does, once the hero has chosen a place on it (SessionSpellCaster.PayTeleportCost), and it asks no item.
        var onTheMap = record.Components.Any(component => component.Movement is { Location: SpellComponentTables.TeleportTile });
        if (who.ItemCharges is not { } charges)
            return new(begins || onTheMap ? SpellCostRules.RunCost(run.Cost, record.Data.Number, who.Book, cheat: false) : 0, run.MaintainPeriod > 0 ? SpellRunRules.MaintainCost(run.MaintainCost, who.Book) : 0, Charges: false);
        return new(charges >= 0 && begins && run.Cost > 0 ? 1 : 0, charges >= 0 && run is { MaintainPeriod: > 0, MaintainCost: > 0 } ? 1 : 0, Charges: true);
    }

    // A wall, a cloud and a flash are things of the place, not creatures. A list drawn by lot names no one creature.
    private static SpellSummons? SummonsOf(SummonData? data, SpellForecastCaster who)
    {
        if (data is null) return null;
        int File(int aptitude) => data.Prototype > 0 ? data.Prototype + SessionSpellCaster.PrototypeFileOffset
            : SummonLists.ByAptitude(data.List) && SummonLists.Pick(data.List, aptitude, (low, _) => low) is { } pick ? pick + SessionSpellCaster.PrototypeFileOffset : 0;
        var (now, most) = (File(who.Caster.Aptitude), File(MaximumAptitude));
        return now > 0 && who.Prototypes?.Invoke(now)?.Type == SessionSpellCaster.CritterObjectType ? new(now, most) : null;
    }

    private static int Seconds(uint gameMilliseconds) => (int)(gameMilliseconds / GameMillisecondsPerSecond);

    // The callback comes when the effect of the cast has played, still within the same cast.
    private static SpellAmountTime TimeOf(SpellRunAction action) => action switch
    {
        SpellRunAction.Maintain => SpellAmountTime.Upkeep,
        SpellRunAction.End or SpellRunAction.EndCallback => SpellAmountTime.End,
        _ => SpellAmountTime.AtOnce,
    };
}
