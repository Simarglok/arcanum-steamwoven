namespace Arcanum.World;

/// <summary>What the first step of an order's run finds of a hero whose fall his sheet cut (<see cref="AreaHeroKnockdownHost.RisesForOrder"/>).</summary>
public enum HeroOrderRise
{
    /// <summary>No cut fall: the order goes on.</summary>
    Stands,
    /// <summary>The hero gets up first: the run waits.</summary>
    Rising,
    /// <summary>The get-up may not begin: the run ends.</summary>
    Refused,
}
