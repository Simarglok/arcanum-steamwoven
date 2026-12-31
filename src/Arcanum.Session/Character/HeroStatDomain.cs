using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;

namespace Arcanum.Session;

/// <summary>What the hero's stats ask the rest of the session.</summary>
internal interface IHeroStatPort
{
    /// <summary>The speed change of Tempus Fugit for the hero now.</summary>
    int HeroTempusFugitShift();
}

/// <summary>
/// The one place that asks the hero's effective stats (0x4B0490). The original has one getter, which reads under the critter each time it is asked, so every reader sees the change the hero's background makes
/// for the ground, the hour and the light it stands in now (backgrounds 62 to 68, ledger BG6), together with the poison, the crippled legs, the sector's aptitude and Tempus Fugit. The rest of the session asks
/// <see cref="Now"/>, or <see cref="Of"/> for a trial copy of the stats, and never the character owner itself: a query with a context of its own would forget the place (<c>HeroStatReadTests</c> holds this).
/// The rest of the session calls it through GameSessionHeroStatContext.cs.
/// </summary>
internal sealed class HeroStatDomain(SessionCore core, Simulation.Clock.GameClockOwner clock, HeroDomain? hero, LifeDomain life, IHeroStatPort session)
{
    private readonly SessionCore _core = core;
    private readonly Simulation.Clock.GameClockOwner _clock = clock;
    private readonly HeroDomain? _hero = hero;
    private readonly LifeDomain _life = life;
    private readonly IHeroStatPort _session = session;

    internal Func<SessionHeroGround>? Ground { get; private set; }
    internal Func<int>? Light { get; private set; }

    // Where the host's answers come from: the ground under the hero and the light at its cell.
    internal void AskGround(Func<SessionHeroGround>? ground) => Ground = ground;
    internal void AskLight(Func<int>? light) => Light = light;

    /// <summary>Runs <paramref name="work"/> with the hero on <paramref name="ground"/>, then asks the host's ground again.</summary>
    internal T On<T>(SessionHeroGround ground, Func<T> work)
    {
        var before = Ground;
        Ground = () => ground;
        try { return work(); }
        finally { Ground = before; }
    }

    private LifeState Life => _life.Hero?.State ?? LifeState.Unharmed;

    /// <summary>The hero's stats here and now, or null without a hero.</summary>
    internal CharacterStatsSnapshot? Now() => _hero is null ? null : Of(_hero.Stats, Life);

    /// <summary>The hero's stats here in the life state <paramref name="state"/>, which a step under way may not have stored yet. Needs a hero.</summary>
    internal CharacterStatsSnapshot In(LifeState state) => Of(_hero!.Stats, state);

    /// <summary>The same for <paramref name="stats"/>, a trial copy of the hero's stats.</summary>
    internal CharacterStatsSnapshot Of(CharacterStatsOwner stats, LifeState state) => stats.Query(Context(state)).Snapshot!;

    /// <summary>The hero's stats as if it stood nowhere, unharmed: only for a reader that compares what was written to the stats, not what they are.</summary>
    internal CharacterStatsSnapshot Placeless() => _hero!.Stats.Query(new(0)).Snapshot!;

    internal CharacterStatContext Context(LifeState state) =>
        Context(Math.Clamp(state.PoisonLevel, 0, CharacterStatRules.MaxPoisonLevel), state.Conditions.HasFlag(LifeConditions.CrippledLegsBoth));

    internal CharacterStatContext Context(int poisonLevel, bool crippledLegs) => Context(poisonLevel, crippledLegs, Ground?.Invoke() ?? default(SessionHeroGround));

    private CharacterStatContext Context(int poisonLevel, bool crippledLegs, SessionHeroGround ground)
    {
        var background = _hero?.State.Background ?? SessionBackgrounds.None;
        var dark = background == CharacterStatRules.DarkBackground && IsDark();
        return new(Math.Clamp(ground.SectorAptitudeAdjustment, -CharacterStatRules.MaxSectorAptitudeAdjustment, CharacterStatRules.MaxSectorAptitudeAdjustment), poisonLevel, crippledLegs, background,
            _clock.QueryClockSnapshot().Hour, ground.OutdoorTile, ground.NatureTile, _session.HeroTempusFugitShift(), ground.WaterTile, dark);
    }

    private bool _askingLight;

    // The light at the hero has his own lamp in it, and how bright a worn lamp is follows his aptitude: the host asks the stats while it answers. Those reads take the hero as standing in light, which moves
    // no point the aptitude is made of.
    private bool IsDark()
    {
        if (_askingLight || Light is not { } light) return false;
        _askingLight = true;
        try { return light() < GameSessionOwner.DarkLightBelow; }
        finally { _askingLight = false; }
    }

    /// <summary>
    /// The hero's life facts here, for <paramref name="stats"/> of <paramref name="hero"/> (its own or a trial's). They carry the facts of the background's other side (<see cref="LifeFacts.Elsewhere"/>),
    /// which keep the hero alive and awake when only the place lowered its maximum, unless <see cref="CombatAnomalyProfile.PlaceChangeKills"/> is on. While the host does not know the place yet (a load, a change
    /// of map), they do so in both modes: a place nobody knows kills nobody.
    /// </summary>
    internal LifeFacts Facts(CharacterStatsOwner stats, SessionHeroState hero, LifeState state, int normalResistance,
        System.Collections.Immutable.ImmutableArray<EffectModifier> maxHitPoints, System.Collections.Immutable.ImmutableArray<EffectModifier> maxFatigue)
    {
        var ground = Ground?.Invoke() ?? default(SessionHeroGround);
        var here = Context(0, state.Conditions.HasFlag(LifeConditions.CrippledLegsBoth), ground);
        var facts = LifeDomain.HeroFacts(stats, hero, here, normalResistance, maxHitPoints, maxFatigue);
        return CharacterStatRules.OtherPlace(here) is not { } other ? facts : facts with
        {
            Elsewhere = LifeDomain.HeroFacts(stats, hero, other, normalResistance, maxHitPoints, maxFatigue),
            PlaceKills = ground.Known && _core.Rules.Combat.PlaceChangeKills,
        };
    }
}
