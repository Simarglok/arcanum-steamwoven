using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;

namespace Arcanum.Session;

/// <summary>What the weights ask the rest of the session: what the hero's stats depend on now, and what the hero holds.</summary>
internal interface ICarryPort
{
    /// <summary>What a query of the hero's stats reads from the session and the world, under this poison level and these legs.</summary>
    CharacterStatContext HeroStatContext(int poisonLevel, bool crippledLegs);

    /// <summary>The hero's held items in list order.</summary>
    IEnumerable<(string Entity, SessionItemKind Kind)> HeroHeld();
}

/// <summary>
/// What an item weighs and what the hero carries: the weight facts of the session's objects, the host's facts by prototype for those it creates, and the hero's load with the insert check's
/// weight part. The rest of the session calls it through GameSessionCarry.cs. What follows from a changed load (levels, effects, the drain) is decided in the session.
/// </summary>
internal sealed class CarryDomain(SessionCore core, HeroDomain? hero, InventoryDomain inventory, LifeDomain life, ICarryPort session)
{
    private readonly SessionCore _core = core;
    private readonly HeroDomain? _hero = hero;
    private readonly InventoryDomain _inventory = inventory;
    private readonly LifeDomain _life = life;
    private readonly ICarryPort _session = session;

    private Func<int, SessionItemWeight?>? _itemWeights;

    // The host's prototype data weighs what the session creates from now on; null: nothing does.
    internal void WeighCreatedItemsBy(Func<int, SessionItemWeight?>? weights) => _itemWeights = weights;

    // What the host's prototype data says an object of this prototype weighs; null without a source or when the rules refuse its answer.
    internal SessionItemWeight? PrototypeWeight(int prototype) => _itemWeights?.Invoke(prototype) is { IsValid: true } facts ? facts : null;

    /// <summary>ARC-SCRIPT-4040: whether a prototype weight source is attached.</summary>
    public bool HasItemWeightSource { get { _core.ThrowIfDisposed(); return _itemWeights is not null; } }

    /// <summary>ARC-WORLD-085: the hero's carried weight, carry weight and encumbrance level, or null without a hero. The session takes
    /// the stats without a sector's aptitude adjustment (it does not know the hero's sector).</summary>
    public SessionHeroCarry? QueryHeroCarry()
    {
        _core.ThrowIfDisposed();
        if (HeroCarryFacts() is not { } facts) return null;
        return new(facts.Weight, facts.CarryWeight, CarryRules.Level(facts.Weight, facts.CarryWeight));
    }

    /// <summary>ARC-WORLD-085: the weight facts the session keeps for an object (its row), or null when it keeps none (it weighs 0).</summary>
    public SessionItemWeight? QueryItemWeight(string entity)
    {
        _core.ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) throw new ArgumentException("Invalid entity id.", nameof(entity));
        return _inventory.Weights.TryGetValue(entity, out var row) ? row : null;
    }

    // The hero's total weight, carry weight and aptitude now: the stats under the hero's poison and crippled legs (the getter's
    // situational adjustments), the aptitude clamped to the equipment rules' range as the attack does.
    internal (int Weight, int CarryWeight, int Aptitude)? HeroCarryFacts() => HeroCarryFacts(null);

    // The same with some held objects gone (null units) or holding fewer units (an assembly's spent components, consumed before the
    // products are made, TC3).
    internal (int Weight, int CarryWeight, int Aptitude)? HeroCarryFacts(IReadOnlyDictionary<string, int?>? after)
    {
        if (_hero is null) return null;
        var life = _life.Hero?.State ?? LifeState.Unharmed;
        var stats = _hero.Stats.Query(_session.HeroStatContext(Math.Clamp(life.PoisonLevel, 0, CharacterStatRules.MaxPoisonLevel),
            life.Conditions.HasFlag(LifeConditions.CrippledLegsBoth))).Snapshot;
        if (stats is null) return null;
        var aptitude = Math.Clamp(stats.GetEffective(CharacterStat.MagickTechAptitude), EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude);
        var held = _session.HeroHeld().Select(item => (Item: Carried(item.Entity, item.Kind.Type), Left: after is not null && after.TryGetValue(item.Entity, out var left) ? left : -1))
            .Where(pair => pair.Left is not null).Select(pair => pair.Left is >= 0 and var units ? pair.Item with { Quantity = units } : pair.Item);
        var weight = CarryRules.TotalWeight(held, CarryHolder.Critter, aptitude);
        return (weight, stats.GetEffective(CharacterStat.CarryWeight), aptitude);
    }

    // ARC-UI-086: an ammunition stack as the weight reads it when only <paramref name="units"/> of its units are the item (the units a throw splits off).
    internal CarriedItem CarriedUnits(string entity, int units)
    {
        var facts = _inventory.Weights.TryGetValue(entity, out var row) ? row : default;
        return new((int)SessionItemType.Ammo, facts.Weight, facts.MagicWeight, facts.Complexity, units);
    }

    // A tracked object as the weight reads it: its row (none: 0), its units when it is an ammunition stack.
    internal CarriedItem Carried(string entity, SessionItemType type)
    {
        var facts = _inventory.Weights.TryGetValue(entity, out var row) ? row : default;
        var units = type == SessionItemType.Ammo && _inventory.Ammo.TryGetValue(entity, out var stack) ? stack.Units : 0;
        return new((int)type, facts.Weight, facts.MagicWeight, facts.Complexity, units);
    }

    /// <summary>
    /// The insert check's weight part for the hero (0x466510, ledger WE4): an item fits when the hero's total weight plus the item's weight
    /// with the hero as holder is at most its carry weight. Gold weighs nothing, but a hero already above its carry weight takes nothing.
    /// </summary>
    internal bool HeroFits(CarriedItem item) => HeroCarryFacts() is not { } facts || HeroFits(facts, item, 0);

    // The same against given facts with a pending load (earlier units of one assembly) on top of the total.
    internal static bool HeroFits((int Weight, int CarryWeight, int Aptitude) facts, CarriedItem item, int pending) =>
        CarryRules.Fits(unchecked(facts.Weight + pending), CarryRules.ItemWeight(item, CarryHolder.Critter, facts.Aptitude), facts.CarryWeight);

    internal static int HeroItemWeight((int Weight, int CarryWeight, int Aptitude) facts, CarriedItem item) =>
        CarryRules.ItemWeight(item, CarryHolder.Critter, facts.Aptitude);

    // An item entering a list, as the weight reads it: an object with a row its row, any other the facts it brings.
    internal CarriedItem Incoming(string entity, SessionItemFacts facts) =>
        _inventory.Weights.TryGetValue(entity, out var row)
            ? new((int)facts.Kind.Type, row.Weight, row.MagicWeight, row.Complexity, facts.Kind.Type == SessionItemType.Ammo ? facts.Quantity ?? 0 : 0)
            : new((int)facts.Kind.Type, facts.Weight, facts.MagicWeight, facts.Complexity, facts.Kind.Type == SessionItemType.Ammo ? facts.Quantity ?? 0 : 0);

    // The prototype's weight facts from the attached host source; an assembly product's complexity is the one the session keeps for the
    // made item (the host's facts for the product), any other created object weighs with the prototype's. A host answer the rules refuse
    // counts as none.
    internal SessionItemWeight CreatedWeight(int prototype, int? complexity = null)
    {
        var facts = _itemWeights?.Invoke(prototype);
        _core.ThrowIfDisposed();
        return facts is { IsValid: true } valid ? valid with { Complexity = complexity ?? valid.Complexity } : new(0, 0, complexity ?? 0);
    }

    // ARC-SCRIPT-4040 (IV113): the complexity (field 0x60) of an item as a list of the session gives it. A made item recorded with none (one made while no weight source was attached, as in a save from before this change) reads its prototype's,
    // which the best-items wield reads through the host's wear facts; the original's object holds the copy of that value from its creation. Any other item, and any recorded value other than 0, as listed (a record does not tell a kept 0 from none; nothing writes a made item's complexity).
    internal int ListedComplexity(string entity, SessionItemFacts listed) =>
        listed.Complexity != 0 || SessionMadeItem.Number(entity) is null ? listed.Complexity : CreatedWeight(listed.Kind.Prototype).Complexity;
}
