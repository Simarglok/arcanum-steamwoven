using Arcanum.Simulation.Combat;

namespace Arcanum.Session;

/// <summary>What one payment of the hero would do (<see cref="TurnBasedRules.Charge"/>): refused ends his turn, overexerted takes <paramref name="FatigueLost"/> and may knock him out.</summary>
public readonly record struct HeroTurnPayment(int Cost, ActionPointChargeKind Kind, int PointsLeft, int FatigueLost, bool KnockedOut)
{
    public bool GoesAhead => Kind != ActionPointChargeKind.Refused;
}

/// <summary>
/// The hero's own turn of a round played ahead without the session: each payment answers what <see cref="GameSessionOwner.ConsumeActionPoints"/> would do with it, by the same rules, on a copy of the
/// points and of the hero's life. Nothing is drawn, spent or revised. <see cref="GameSessionOwner.QueryHeroTurn"/> gives the turn as it stands.
/// </summary>
public readonly struct HeroTurnForecast
{
    private readonly LifeState _state;
    private readonly LifeFacts _facts;

    internal HeroTurnForecast(int points, LifeState state, LifeFacts facts) => (Points, _state, _facts) = (points, state, facts);

    /// <summary>The action points left.</summary>
    public int Points { get; }

    public int Fatigue => LifeRules.Evaluate(_state, _facts).Fatigue;

    /// <summary>He can act: a hero without fatigue lies.</summary>
    public bool Active => LifeRules.Evaluate(_state, _facts).IsActive;

    /// <summary>The turn after a payment of <paramref name="cost"/> points.</summary>
    public HeroTurnForecast Pay(int cost, out HeroTurnPayment payment)
    {
        var charge = TurnBasedRules.Charge(Points, cost, localPc: true, Fatigue);
        if (charge.Kind != ActionPointChargeKind.Overexerted)
        {
            payment = new(cost, charge.Kind, charge.ActionPointsLeft, 0, false);
            return new(charge.ActionPointsLeft, _state, _facts);
        }
        var tired = LifeRules.ApplyDamage(_state, _facts, new() { Fatigue = TurnBasedRules.OverexertionFatigueDamage(_facts.NormalResistance) }, NoCombatRolls.Instance);
        var after = new HeroTurnForecast(charge.ActionPointsLeft, tired.After, _facts);
        payment = new(cost, charge.Kind, charge.ActionPointsLeft, Fatigue - after.Fatigue, tired.Events.HasFlag(LifeEvents.LostConsciousness));
        return after;
    }

    /// <summary>The turn after the fatigue that running in combat mode takes once in so many steps (<see cref="GameSessionOwner.ChargeCombatRun"/>).</summary>
    public HeroTurnForecast TireByRunning() => new(Points, LifeRules.ChargeFatigue(_state, _facts, RealTimeCombatRules.RunChargeFatigue).After, _facts);
}
