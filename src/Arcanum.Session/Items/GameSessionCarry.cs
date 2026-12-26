using Arcanum.Simulation.Character;
using Arcanum.Simulation.Items;

namespace Arcanum.Session;

/// <summary>
/// The names by which the host and the rest of the session reach what an item weighs and what the hero carries. Each only passes on to <see cref="CarryDomain"/>, which says what the call does;
/// the last two lines are what the weights ask back.
/// </summary>
public sealed partial class GameSessionOwner : ICarryPort
{
    // For the host.

    /// <inheritdoc cref="CarryDomain.HasItemWeightSource"/>
    public bool HasItemWeightSource => _carry.HasItemWeightSource;
    /// <inheritdoc cref="CarryDomain.QueryHeroCarry"/>
    public SessionHeroCarry? QueryHeroCarry() => _carry.QueryHeroCarry();
    /// <inheritdoc cref="CarryDomain.QueryItemWeight"/>
    public SessionItemWeight? QueryItemWeight(string entity) => _carry.QueryItemWeight(entity);

    // For the rest of the session.
    private void WeighCreatedItemsBy(Func<int, SessionItemWeight?>? weights) => _carry.WeighCreatedItemsBy(weights);
    private SessionItemWeight? PrototypeWeight(int prototype) => _carry.PrototypeWeight(prototype);
    private (int Weight, int CarryWeight, int Aptitude)? HeroCarryFacts() => _carry.HeroCarryFacts();
    private (int Weight, int CarryWeight, int Aptitude)? HeroCarryFacts(IReadOnlyDictionary<string, int?>? after) => _carry.HeroCarryFacts(after);
    private CarriedItem CarriedUnits(string entity, int units) => _carry.CarriedUnits(entity, units);
    private CarriedItem Carried(string entity, SessionItemType type) => _carry.Carried(entity, type);
    private bool HeroFits(CarriedItem item) => _carry.HeroFits(item);
    private CarriedItem Incoming(string entity, SessionItemFacts facts) => _carry.Incoming(entity, facts);
    private SessionItemWeight CreatedWeight(int prototype, int? complexity = null) => _carry.CreatedWeight(prototype, complexity);
    private int ListedComplexity(string entity, SessionItemFacts listed) => _carry.ListedComplexity(entity, listed);

    // What the weights ask back.
    CharacterStatContext ICarryPort.HeroStatContext(int poisonLevel, bool crippledLegs) => HeroStatContext(poisonLevel, crippledLegs);
    IEnumerable<(string Entity, SessionItemKind Kind)> ICarryPort.HeroHeld() => HeroHeld();
}
