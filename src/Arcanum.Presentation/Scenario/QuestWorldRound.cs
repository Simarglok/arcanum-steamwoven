using Arcanum.Session;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-DEV-4726 (viewer rules slice S3 remainder (g)): the hero's combat mode and turn-based round over a world, the viewer's own <see cref="AreaHeroCombatHost"/> with this world's side of it:
/// the keys (R, Space, E), the right release, the walk's step charge and the attack's charge, and the round's event in the frame.
/// </summary>
public sealed partial class QuestWorld
{
    private AreaHeroCombatHost? _round;

    internal AreaHeroCombatHost? RoundHost => _round;

    /// <summary>The viewer's turn-based setting (off at first).</summary>
    public bool TurnBasedSetting { get; set; }

    public string TurnBasedNotice { get; private set; } = "";
    public string CombatModeNotice { get; private set; } = "";

    /// <summary>Every charge of the hero since the round host started.</summary>
    public List<(string What, int Cost, AreaHeroCharge Charge)> Charges { get; } = [];

    /// <summary>Every round event the host has seen.</summary>
    public List<SessionCombatEvent> RoundEvents { get; } = [];

    /// <summary>ARC-COMBAT-5524: the same events with the world cell the session held the hero on when the host took each.</summary>
    public List<(SessionCombatEvent Event, CellCoord Hero)> RoundPlaces { get; } = [];

    /// <summary>Starts the hero's combat mode and round host; call before <see cref="StartAi"/>, whose host reads the round's world from it.</summary>
    public AreaHeroCombatHost StartRound()
    {
        if (_ai is not null) throw new InvalidOperationException("QUEST_ROUND_BEFORE_AI");
        if (_round is not null) return _round;
        var round = _round = new(new QuestCombatLive(this), _sectorEntries);
        Hero.AreaStepCharge = round.StepCharge;
        ((AreaGridSession)Hero.Session!).StepCharge = round.StepCharge;
        WireRealSteps();
        Actions.Round = () => _round;
        Actions.Push = new AreaHeroPush(new QuestHeroPushLive(this));
        Actions.EntryActs = () => _heroEntries.Acts(_transfers);
        return round;
    }

    /// <summary>The viewer's world press: in a round the world takes the hero's command only on its own subturn.</summary>
    public HeroRequestOutcome PressCell(CellCoord cell)
    {
        if (_round?.AnotherHasTheTurn == true) return HeroRequestOutcome.Ignored;
        return Actions.Requests.Apply(new WalkRequest(Chart.ToChart(new(cell.X, cell.Y)), false)).Outcome;
    }

    /// <summary>The session destroyed or switched off the NPC <paramref name="entity"/>, so no round counts it.</summary>
    public bool Removed(string entity) => Known.Gone(entity);

    /// <summary>The round's combat world, or null without a round host.</summary>
    internal AreaCombatWorld? RoundWorldOrNull() => _round is null ? null : RoundWorld();

    private AreaCombatWorld RoundWorld() => new(MapNumber, ScanCritters, CombatantFacts);

    private IReadOnlyList<AreaScanCritter> ScanCritters() =>
        AreaRoundScan.Critters((AreaGridSession)Hero.Session!, Map, PcOverlay.Removed(), _bodies.Group, _ai, SectorEntriesNow());

    // The viewer's HeroCombat.SectorEntries, kept by the world so that a scenario without a round has the record too (ARC-MAGIC-5646).
    private readonly AreaSectorEntries _sectorEntries = new();

    private AreaSectorEntries SectorEntriesNow()
    {
        _sectorEntries.Sync(Session, MapNumber, HeroCell, _bodies?.Group is { } group ? AreaRoundScan.Companions((AreaGridSession)Hero.Session!, group).Select(c => (c.Entity, c.World)) : [], _ai);
        return _sectorEntries;
    }

    private SessionCombatantFacts? CombatantFacts(string entity) => AreaRoundScan.Facts(Session, Combat, Map, PcOverlay.IsRemoved, entity);

    private AreaAiScene WithRound(AreaAiScene scene) => _round is not { } round ? scene : scene with
    {
        HeroCombatMode = round.Context, HeroTurnBased = () => TurnBasedSetting, FightMayBegin = () => _transfers?.Pending is null, HeroIdle = () => round.HeroIdle,
        FastTurnBased = () => Actions.FastTurnBased, NextTurnDecides = round.StepNextTurn,
        TileScriptOn = cell => _transfers?.TileScript(new(cell.X, cell.Y)) is not null,
    };

    private sealed class QuestCombatLive(QuestWorld world) : IHeroCombatLive
    {
        private AreaGridSession Cells => (AreaGridSession)world.Hero.Session!;
        public GameSessionOwner? Session => world.Session;
        public bool Active => true;
        public AreaRouteSource? HoverRouteSource(AreaGridSession grid) => world.Actions.RouteSource(grid);
        public AreaGridSession? Grid => world.Hero.Session as AreaGridSession;
        public bool HasCombat => true;
        public int Map => world.MapNumber;
        public IEnumerable<(string Entity, CellCoord World)> Companions() => AreaRoundScan.Companions(Cells, world._bodies.Group).Select(c => (c.Entity, c.World));
        public AreaCompanionGroup? CompanionGroup => world._bodies.Group;
        public AreaAiHost? BuiltAi => world._ai;
        public bool TurnBasedSetting { get => world.TurnBasedSetting; set => world.TurnBasedSetting = value; }
        public void SaveTurnBasedSetting(bool value, bool chosen) { }
        public ISessionCombatWorld World() => world.RoundWorld();
        public AreaAiHost? Ai() => world.NpcsAct ? world._ai : null; // held AI steps: no AI host, as an automated viewer run
        public SessionCombatExit CombatExit() => new() { AttemptingAttack = AttackPlaying, Threats = world.ThreatsNow() };
        public AreaHeroActionFacts Action() => new(Cells.State.Phase == MovementPhase.Settled, world._heroAttack is not null, Casting, false,
            world.Actions.Adapter.Turning, world.Actions.Runs.WalkRun is not null || world.Actions.RouteFollowing);
        public bool AttackPlaying => world._heroAttack is not null;
        public bool Casting => world.HeroCasting;
        public bool Lying => world.Actions.Knockdown?.Lying == true;
        public bool Fidgeting => world.Actions.Runs.FidgetRun is not null;
        public bool HasFrameSource => true;
        public bool FramePending => world._transfers?.Pending is not null;
        public void CancelAttack(string why) => world.CancelAttack();
        public void InterruptForRound()
        {
            StopRoute("ROUTE_STOPPED_BY_ROUND");
            if (world.Actions.Runs.AttackRun is null) world.CancelAttack();
        }
        public void StopRoute(string reason)
        {
            world.Actions.Runs.Interrupt(GoalInterruptRules.OrdinaryActions, reason);
            world.Actions.StopRoute(reason);
        }
        public void WriteHeroLocation(CellCoord cell)
        {
            var at = Cells.Chart.ToWorld(cell);
            var placement = new ActorPlacement(new(world.MapNumber), new(checked((int)at.X), checked((int)at.Y)), world.Hero.StandingDirection);
            if (world.Session.QueryActor() is { } held && held != placement && held.Map == placement.Map) world.Session.PlaceActor(world.Session.Version, placement);
        }
        public void Charged(string what, int cost, AreaHeroCharge charge) => world.Charges.Add((what, cost, charge));
        public void TurnBasedNotice(string text) => world.TurnBasedNotice = text;
        public void CombatModeNotice(string text) => world.CombatModeNotice = text;
        public void OutOfFatigue() { }
        public void ConcealmentLeft(GameSessionFailure? failure) { }
        public HeroRequestResult StopHero(CellCoord? pointer) => world.Actions.Requests.Apply(new StopRequest(pointer));
        public void Refresh() { }
        public void Log(string line) { }
        public void LogRound(IReadOnlyList<SessionCombatEvent> events)
        {
            world.RoundEvents.AddRange(events);
            foreach (var e in events) world.RoundPlaces.Add((e, world.Session.QueryActor().Cell));
        }
    }
}
