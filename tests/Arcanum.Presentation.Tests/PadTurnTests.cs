using System.Reflection;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// The plan of a turn (<see cref="PadTurn"/>) against what the round then charges: the same order is given to the hero's own goals over the grid, the route and the round host the client uses. The ground, the foe and
/// the weapons are invented; the hero has 8 points.
/// </summary>
[TestClass]
public sealed partial class PadTurnTests
{
    private static readonly CellCoord Start = new(20, 20);
    private static readonly SessionCombatant Foe = SessionCombatant.Critter("oid:round");
    private const int East = (int)NeighborDirection.XPlus;

    // What stands on the ground: blocked cells, and pieces on the edges of cells.
    private sealed record Ground(CellCoord[]? Blocked = null, (CellCoord Cell, int Edge, AreaStepEdgeRule Rule)[]? Pieces = null, AreaPortalPassage? Passage = null)
    {
        public static AreaObjectKey Key(int index) => new("s", 1, AreaSourceKind.Static, 0, index, index + 1, "piece" + index, 1);

        public IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>? Doors => Passage is { } p ? Pieces!.Select((_, i) => i).ToDictionary(Key, _ => p) : null;

        public AreaStepSnapshot Steps()
        {
            var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
            for (var x = 0; x < 64; x++) for (var y = 0; y < 64; y++)
                terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, Blocked?.Contains(new(x, y)) == true ? CardinalTraversalDisposition.Blocked : CardinalTraversalDisposition.Open,
                    AreaStepTerrainSource.TileName, "TEST");
            var walls = (Pieces ?? []).Select((p, i) => new AreaStepWallEdge(Key(i), new(p.Cell.X, p.Cell.Y), p.Edge, false, p.Rule, "TEST", Passage is null ? -1 : p.Edge))
                .GroupBy(w => w.Cell).ToDictionary(g => g.Key, g => g.ToArray());
            return new(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], terrain, new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), walls);
        }
    }

    private sealed partial class Fight : IDisposable, IHeroCombatLive, IHeroPorts, IAreaHeroPushLive
    {
        private readonly AreaAiHostRebindTests.Fixture _f;
        private readonly DiagnosticGridActor _actor = new();
        private readonly QuestHeroLive _live;
        private readonly FrameStep _step;
        private readonly AreaCombatWorld _world;
        private readonly IHeroStrikeLive _strikes;
        private AreaHeroAttackGoal? _goal;
        private int _frame;

        public AreaHeroCombatHost Round { get; }
        public PadTurn Plan { get; }
        /// <summary>The player does not see the foe.</summary>
        public bool FoeUnseen { get; set; }
        /// <summary>Somebody else whom the player does not see stands here.</summary>
        public CellCoord? Hidden { get; set; }
        /// <summary>What a blow takes from the foe.</summary>
        public int Damage { get; init; }
        public CellCoord FoeCell { get; }
        public List<(string What, int Cost, AreaHeroCharge Charge)> Charges { get; } = [];
        public int Swings { get; private set; }
        /// <summary>What plays the glow of a spell, once one is put on.</summary>
        public AreaEyeCandyHost? Glow { get; set; }
        /// <summary>The turns begun when the order was planned.</summary>
        public long TurnsBegun { get; }
        public GameSessionOwner Session => _f.Session;
        public CellCoord At => Grid.State.CommittedCell;
        public int Fatigue => Session.QueryHeroLife()!.Status.Fatigue;
        public bool HeroTurn => Session.QueryCombatRound() is { Actor.IsHero: true };
        public int Points => Session.QueryCombatRound()!.ActionPoints;
        public AreaObjectKey FoeKey => _f.RowA.Key;
        private AreaObjectKey HiddenKey => FoeKey with { SourceIndex = 999 };

        public Fight(RuleMode rules = RuleMode.Steamwoven, Ground? ground = null, CellCoord? foe = null, bool run = false, bool fast = false, int spent = 0, int? fatigue = null, bool bow = false, int range = 10, bool quick = false, bool shots = false)
        {
            FoeCell = foe ?? new(60, 60);
            _f = AreaAiHostRebindTests.Open(heroEdit: quick ? h => h with { Stats = [8, 16, 8, 8, 8, 8, 8, 8, 0, 0] } : null);
            Session.SelectRules(rules);
            Session.PlaceActor(Session.Version, new(Session.QueryActor().Map, Start, NeighborDirection.XPlus));
            if (bow) Wield(CombatSkill.Bow, range);
            ground ??= new();
            _actor.AreaOccupancy = () => new AreaOccupancy([], Hidden is { } cell ? [FoeCell, cell] : [FoeCell]);
            _actor.Configure(ground.Steps(), SimulationTime.At(0), StepDuration.Of(1, 4), chart: new AreaChart(0, 0, Start, "TEST"), start: Start);
            _live = new QuestHeroLive(Session, _actor, name => name == "thing" ? Cells(4) : name == _f.A ? FoeCell : null, _ => false, advance => { if (!fast) Round!.ObserveRunSteps(advance); }) { AttackPorts = this, AttackGoal = () => _goal, FastTurnBased = fast };
            _live.UseGait(run ? MovementGait.Run : MovementGait.Walk);
            // Num Lock leaves a walk with Ctrl what it is, a run.
            _live.Input = new(false, NumLockRun: run);
            _step = new FrameStep(Session, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => Doors, new AreaAiGoalSteps(() => null), null, null, null, null, () => Glow, () => _live.Runs) };
            _world = new(AreaAiHostRebindTests.Map, () => AreaCombatScan.Order([new(SessionCombatant.Hero, Start, 0, null), new(Foe, Cells(2), 0, FoeKey)]),
                entity => entity == Foe.Entity ? new SessionCombatantFacts { Speed = 7, Life = new LifeFacts() } : null);
            // The kit has 20 frames a second and its body is one frame behind the goals: slow steps keep that under half a step, as the client's frames do.
            var stride = new GaitStride(20, 20, 40, 20, 40);
            _actor.AreaGaitTiming = Grid.Timing = new(stride, stride, GaitTiming.BaseSpeed);
            Round = new(this);
            _live.Round = () => Round;
            _live.Push = new AreaHeroPush(this);
            Grid.StepCharge = Round.StepCharge;
            Grid.StepPassesCritters = (from, to) => _live.RouteOf(Grid)?.GivenStepPassesCritters(from, to) == true;
            if (ground.Doors is { } doors) Grid.Portals = () => doors;
            _strikes = DispatchProxy.Create<IHeroStrikeLive, AreaHeroBlowEventTests.BlowLive>();
            var blows = (AreaHeroBlowEventTests.BlowLive)(object)_strikes;
            blows.Combat = _f.Combat;
            blows.Cells = new() { [FoeKey] = FoeCell };
            blows.Critter = key => key == FoeKey ? Target : null;
            // The line of a shot, which whoever stands on it stops.
            if (shots) blows.Lines = () => new(ground.Steps(), [], new HashSet<AreaObjectKey>(), [new(FoeCell, _f.RowA), .. Hidden is { } at ? [new(at, _f.RowA with { Key = HiddenKey })] : Array.Empty<KeyValuePair<CellCoord, AreaObjectRecord>>(),
                // Whoever stands in a blocked cell stops a shot over it.
                .. (ground.Blocked ?? []).Select((cell, i) => new KeyValuePair<CellCoord, AreaObjectRecord>(cell, _f.RowA with { Key = FoeKey with { SourceIndex = 1000 + i } }))], _ => false, _ => false, _ => null);
            Plan = new(_live, _live.Adapter, _strikes, () => FoeUnseen ? [(FoeKey, FoeCell)] : Hidden is { } cell ? [(HiddenKey, cell)] : []);

            Session.SetCombatMode(Session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
            Assert.AreEqual(GameSessionDisposition.Changed, Session.StartCombatRound(Session.Version, _world).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, Session.EndCombatTurn(Session.Version, Foe, _world).Disposition);
            if (fatigue is { } left) Session.ApplyDamage(Session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = Fatigue - left });
            if (spent > 0) Assert.IsTrue(Round.ChargeAction(spent, "spent"));
            Assert.AreEqual((true, (quick ? 16 : 8) - spent, fatigue ?? Fatigue), (HeroTurn, Points, Fatigue));
            Charges.Clear();
            TurnsBegun = Session.QueryCombatSubturnStarts();
        }

        /// <summary>The hero walks and runs as the client's does with Always Run on or off; without it at the one gait of <c>run</c>.</summary>
        public bool AlwaysRun { init { _live.GaitFollowsWalk = true; _live.Input = new(value, NumLockRun: false); } }

        public AreaCombatTarget Target => _f.Combat.Target(Session, _f.A)!;

        private void Wield(CombatSkill skill, int range)
        {
            var kind = new SessionItemKind(SessionItemType.Weapon, 6049, 7013, 7014);
            var item = Session.CreateItemForHero(Session.Version, kind, _ => SessionInsertVerdict.Accepted).Item!;
            var values = new EquipmentItem
            {
                Kind = EquipmentItemKind.Weapon, HitPoints = 1000, MaxHitPoints = 1000,
                Weapon = new EquipmentWeapon { Skill = skill, Range = range, Damage = DamageRanges.None with { Normal = new(2, 2) }, SpeedFactor = 15 },
            };
            Assert.AreEqual(GameSessionDisposition.Changed,
                Session.Equip(Session.Version, item, EquipmentSlot.Weapon, new SessionWearableItem(kind, [], false, values), (_, _) => true, _ => SessionInsertVerdict.Accepted).Disposition);
        }

        public void WalkTo(CellCoord cell, bool run)
        {
            _live.Requests.Apply(new WalkRequest(cell, Ctrl: run));
            UntilStill();
        }

        /// <summary>The walk as the pad orders it.</summary>
        public void PadWalk(CellCoord cell, bool run)
        {
            _live.Requests.Apply(new WalkRequest(cell, Ctrl: false, Runs: run));
            UntilStill();
        }

        /// <summary>Gives an order; what the hero did before may still go on.</summary>
        public HeroRequestOutcome Order(HeroRequest request) => _live.Requests.Apply(request).Outcome;

        /// <summary>Plays the frames until the hero is in the middle of a step to <paramref name="cell"/>.</summary>
        public void UntilStepFrom(CellCoord cell)
        {
            for (var from = _frame; At != cell || Grid.State.Phase == MovementPhase.Settled; ) { Assert.IsTrue(_frame < from + 2000, $"the hero walks (at {At})"); PlayFrame(); }
        }

        /// <summary>Plays the frames until nothing of the hero goes on.</summary>
        public void Finish() => UntilStill();

        public GoalType? Main => Session.QueryGoals().MainRunOf(SessionSpellCaster.Hero)?.Bottom.Goal;

        public CellCoord? MainTile => Session.QueryGoals().MainRunOf(SessionSpellCaster.Hero)?.Bottom.Tile;

        public void FoeEnds() => Assert.AreEqual(GameSessionDisposition.Changed, Session.EndCombatTurn(Session.Version, Foe, _world).Disposition);

        public void Attack()
        {
            _goal = new(Target, Target.Build.Combat!, null);
            Assert.IsTrue(_live.Runs.Attack(_goal.Name, run: true));
            UntilStill();
        }

        /// <summary>The search of a body, as a press on it orders it.</summary>
        public void SearchThing() => Assert.IsTrue(_live.Runs.Use("thing", container: true, run: true));

        /// <summary>The walk of a thing's use up to the thing.</summary>
        public void UseOnThing(bool run)
        {
            _live.UseGait(run ? MovementGait.Run : MovementGait.Walk);
            Grid.Timing = new(new(20, 20, 40, 20, 40), new(20, 20, 40, 20, 40), GaitTiming.BaseSpeed);
            _actor.AreaGaitTiming = Grid.Timing;
            Assert.IsTrue(_live.Runs.UseItem("kit", "thing", run, noWalk: false));
            UntilStill();
        }

        /// <summary>As a push that was cut short leaves him: his walk then begins with a step along his facing, +X.</summary>
        public Fight OffCentre()
        {
            _actor.LeaveOffCentre((10, 5));
            return this;
        }

        /// <summary>A run of his own goes on, a spell's glow apart; the foe's death is played by nobody here.</summary>
        public bool Acts => Session.QueryGoals().RunsOf(SessionSpellCaster.Hero).Any(run => run.Bottom.Goal != GoalType.EyeCandy);

        private void UntilStill() => UntilStillOr(() => false);

        /// <summary>Plays the frames until nothing of the hero goes on or <paramref name="stops"/>, asked after each, says so.</summary>
        public void UntilStillOr(Func<bool> stops)
        {
            for (int still = 0, from = _frame; still < 5;)
            {
                Assert.IsTrue(_frame < from + 6000, $"the order ends (at {At})");
                PlayFrame();
                if (stops()) return;
                still = Acts || Grid.State.Phase != MovementPhase.Settled ? 0 : still + 1;
            }
        }

        private void PlayFrame()
        {
            _step.AdvanceHost(50 * Length - Late);
            _live.Frame(_frame += Length);
            if (Late > 0) _step.AdvanceHost(Late);
        }

        public void Dispose() => _f.Dispose();

        // ---- the round's host ----
        GameSessionOwner? IHeroCombatLive.Session => Session;
        public bool Active => true;
        public AreaGridSession Grid => (AreaGridSession)_actor.Session!;
        AreaGridSession? IHeroCombatLive.Grid => Grid;
        public bool HasCombat => true;
        public int Map => AreaAiHostRebindTests.Map;
        public IEnumerable<(string Entity, CellCoord World)> Companions() => [];
        public AreaCompanionGroup? CompanionGroup => null;
        public AreaAiHost? BuiltAi => null;
        public bool TurnBasedSetting { get; set; } = true;
        public void SaveTurnBasedSetting(bool value, bool chosen) { }
        public ISessionCombatWorld World() => _world;
        public AreaAiHost? Ai() => null;
        public SessionCombatExit CombatExit() => new();
        public AreaHeroActionFacts Action() => new(Grid.State.Phase == MovementPhase.Settled, false, false, false, false, false);
        public bool AttackPlaying => false;
        public bool Casting => false;
        public bool Lying => false;
        public bool Fidgeting => false;
        public bool HasFrameSource => true;
        public bool FramePending => false;
        public void CancelAttack(string why) { }
        public void InterruptForRound() { }
        public void StopRoute(string reason) { _live.Runs.Interrupt(GoalInterruptRules.OrdinaryActions, reason); _live.StopRoute(reason); }
        public void WriteHeroLocation(CellCoord cell) { }
        // A hero whom the running felled pays nothing more.
        public void Charged(string what, int cost, AreaHeroCharge charge)
        {
            if (charge != AreaHeroCharge.Inactive) Charges.Add((what, cost, charge));
        }
        public void TurnBasedNotice(string text) { }
        public void CombatModeNotice(string text) { }
        public void OutOfFatigue() { }
        public void ConcealmentLeft(GameSessionFailure? failure) { }
        public HeroRequestResult StopHero(CellCoord? pointer) => throw new NotSupportedException();
        public void Refresh() { }
        public void Log(string line) { }
        public void LogRound(IReadOnlyList<SessionCombatEvent> events) { }

        // ---- the hero's body for a jump ----
        DiagnosticGridActor IAreaHeroPushLive.Actor => _actor;
        bool IAreaHeroPushLive.TransferPending => false;
        void IAreaHeroPushLive.WriteLocation(AreaGridSession grid, CellCoord chart) { }
        void IAreaHeroPushLive.Entered(MapEntry entry) { }
        void IAreaHeroPushLive.Moved() { }

        // ---- the attack goal's ports, as the client's ----
        public AiHeroAttackTarget? AttackTarget(string target) => _goal is null ? null : new(FoeCell, false);
        public bool AttackPossible(string target) => AreaHeroAttackSteps.Refusal(Session) is null;
        public bool InAttackReach(string target) => AreaHeroAttackSteps.InReach(_strikes, Session, _f.RowA, _live.Adapter.HeroTile!.Value, Session.QueryHeroAttack()!);
        public CellCoord? AttackApproachTile(string target) => AreaHeroAttackSteps.Plan(_strikes, Grid, _goal!, Session.QueryHeroAttack()!).Cell;
        public bool AttackWalkInReach(string target, CellCoord cell) => AreaHeroAttackSteps.WalkInReach(_strikes, Session, Grid, _goal!, cell, out _);
        public AiAttackSwing? HeroBeginAttack(string target)
        {
            if (!Round.ChargeAttack(Session.QueryHeroAttack()!, throws: false)) return null;
            Swings++;
            return new(50, 50);
        }
        public void HeroAttackHit(string target) { if (Damage > 0) Session.ApplyDamage(Session.Version, Target.Build.Combat!.Target, new LifeDamage { HitPoints = Damage }); }
        public bool HeroAttackRepeats(string target) => false;
        public bool WindowOn(CellCoord from, CellCoord next) => Grid.JumpsWindow(from, next, RoutePlanner.Toward(from, next));
        public void AttackEnds(string target, AiExecutorReason reason) => _goal = null;
    }

    // The plan said before, and what then happened: the place, each payment, the points, the fatigue and the end of the turn.
    private static void Same(Fight fight, PadTurnPlan plan, int fatigueBefore, string what)
    {
        what = $"{what}: {plan} way {string.Join(' ', plan.Way.Select(c => $"{c.X},{c.Y}"))}; charged {string.Join(' ', fight.Charges)}, at {fight.At}";
        Assert.AreEqual(plan.Walked == 0 ? Start : plan.Way[plan.Walked - 1], fight.At, "the place, " + what);
        // A fast walk without a point left ends unasked, which the round takes for the end of his turn as well.
        Assert.AreEqual(plan.RefusedAt is not null, fight.Charges.Any(c => c.Charge == AreaHeroCharge.Refused) || fight.HeroTurn && fight.Points == 0 && plan.End == PadTurnEnd.OutOfPoints, "a refusal, " + what);
        Assert.AreEqual(plan.ExertsAt is not null, fight.Charges.Any(c => c.Charge == AreaHeroCharge.Overexerted), "fatigue for points, " + what);
        Assert.AreEqual(plan.Points - plan.Left, Math.Min(plan.Points, fight.Charges.Where(c => c.Charge != AreaHeroCharge.Refused).Sum(c => c.Cost)) is var paid && plan.RefusedAt is null ? paid : plan.Points, "the points, " + what);
        Assert.AreEqual(plan.Exertion + plan.RunFatigue, fatigueBefore - fight.Fatigue, "the fatigue, " + what);
        Assert.AreEqual(plan.End == PadTurnEnd.Strikes, fight.Swings == 1, "the blow, " + what);
        if (plan is { Payment: ActionPointChargeKind.Paid, KnockedOut: false }) Assert.AreEqual(
            plan.WayCost + (plan.End == PadTurnEnd.Strikes ? plan.BlowCost : 0), fight.Charges.Sum(c => c.Cost), "the cost, " + what);
        if (plan.RefusedAt is null && !plan.KnockedOut) Assert.AreEqual((true, plan.Left), (fight.HeroTurn, fight.Points), "the turn goes on, " + what);
        else Assert.IsFalse(fight.Session.QueryCombatSubturnStarts() == fight.TurnsBegun && fight.HeroTurn && fight.Points > 0 && fight.Session.QueryHeroLife()!.Status.IsActive, "the turn is over, " + what);
    }

    private static PadTurnPlan Walks(Fight fight, CellCoord to, bool run, string what)
    {
        using (fight)
        {
            var fatigue = fight.Fatigue;
            var plan = fight.Plan.Walk(to, run)!;
            fight.WalkTo(to, run);
            Same(fight, plan, fatigue, what);
            return plan;
        }
    }

    private static PadTurnPlan Strikes(Fight fight, string what)
    {
        using (fight)
        {
            var fatigue = fight.Fatigue;
            var plan = fight.Plan.Strike(fight.FoeKey)!;
            fight.Attack();
            Same(fight, plan, fatigue, what);
            return plan;
        }
    }

    private static CellCoord Cells(int count) => new(Start.X + count, Start.Y);

    private static readonly RuleMode[] Modes = [RuleMode.Steamwoven, RuleMode.Original];

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void On_open_ground_the_round_charges_what_the_plan_said(bool fast)
    {
        foreach (var rules in Modes)
        {
            var three = Walks(new(rules, fast: fast), Cells(3), false, $"{rules} three cells");
            Assert.AreEqual((PadTurnEnd.Arrives, 3, 6, 2), (three.End, three.Walked, three.WayCost, three.Left));
            var skew = Walks(new(rules, fast: fast), new(Start.X + 3, Start.Y - 2), false, $"{rules} askew");
            Assert.AreEqual((PadTurnEnd.Arrives, 6), (skew.End, skew.WayCost));
            var ran = Walks(new(rules, run: true, fast: fast), Cells(8), true, $"{rules} a run of eight");
            Assert.AreEqual((PadTurnEnd.Arrives, 8, 0, 1), (ran.End, ran.WayCost, ran.Left, ran.RunFatigue), "the fifth step tires");
            // The run counter begins anew with every segment of eight cells: steps 5 and 13 tire, not 5 and 10.
            var segments = Walks(new(rules, run: true, fast: fast, quick: true), Cells(12), true, $"{rules} a run of twelve");
            Assert.AreEqual(rules == RuleMode.Original && fast ? (PadTurnEnd.RowOver, 8, 1) : (PadTurnEnd.Arrives, 12, 1), (segments.End, segments.Walked, segments.RunFatigue));
            var far = Walks(new(rules, fast: fast), Cells(7), false, $"{rules} too far");
            Assert.AreEqual((4, 14), (far.Walked, far.WayCost));
            Assert.AreEqual(7, far.Way.Length, "the whole way is told");
        }
    }

    [TestMethod]
    public void The_last_point_buys_a_step_for_fatigue_and_the_next_is_refused()
    {
        foreach (var rules in Modes)
        {
            var plan = Walks(new(rules, spent: 1), Cells(6), false, $"{rules} seven points");
            Assert.AreEqual((PadTurnEnd.OutOfPoints, 4, 3, 4, 2, ActionPointChargeKind.Refused), (plan.End, plan.Walked, plan.ExertsAt, plan.RefusedAt, plan.Exertion, plan.Payment));
            plan = Walks(new(rules, spent: 1), Cells(4), false, $"{rules} exactly there");
            Assert.AreEqual((PadTurnEnd.Arrives, 4, ActionPointChargeKind.Overexerted, 0), (plan.End, plan.Walked, plan.Payment, plan.Left));
        }
    }

    [TestMethod]
    public void Without_fatigue_nothing_is_done_for_it()
    {
        foreach (var rules in Modes)
        {
            var plan = Walks(new(rules, spent: 7, fatigue: 1), Cells(1), false, $"{rules} one point, one fatigue");
            Assert.AreEqual((PadTurnEnd.OutOfPoints, 0, 0), (plan.End, plan.Walked, plan.RefusedAt));
            plan = Walks(new(rules, spent: 7, fatigue: 2), Cells(1), false, $"{rules} one point, two fatigue");
            Assert.AreEqual((1, true, 2), (plan.Walked, plan.KnockedOut, plan.Exertion));
        }
        var ran = Walks(new(run: true, fatigue: 1), Cells(7), true, "the running takes the last fatigue");
        Assert.AreEqual((5, true, 1), (ran.Walked, ran.KnockedOut, ran.RunFatigue));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_long_way_round_is_the_far_walk_of_Steamwoven(bool fast)
    {
        // A wall whose near end is ten cells off: the cell behind it is beyond an ordinary plan.
        var wall = new Ground(Blocked: [.. Enumerable.Range(-14, 25).Select(y => new CellCoord(Start.X + 1, Start.Y + y))]);
        var plan = Walks(new(ground: wall, run: true, fast: fast), Cells(2), true, "behind the long wall");
        Assert.AreEqual((PadTurnEnd.OutOfPoints, 8), (plan.End, plan.Walked));
        Assert.IsTrue(plan.Way.Length > 20 && plan.Way[^1] == Cells(2));
        plan = Walks(new(ground: wall, run: true, fast: fast), new(Start.X + 40, Start.Y), true, "beyond the reach of a plan");
        Assert.AreEqual(8, plan.Walked);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void On_a_long_way_round_an_archer_shoots_once_the_wall_hides_the_foe_no_more(bool fast)
    {
        // The foe is in range from the start, behind the wall, and the cell beside him is beyond an ordinary plan.
        var wall = new Ground(Blocked: [.. Enumerable.Range(-14, 22).Select(y => new CellCoord(Start.X + 1, Start.Y + y))]);
        var foe = new CellCoord(Start.X + 2, Start.Y - 4);
        var shot = Strikes(new(ground: wall, foe: foe, run: true, fast: fast, bow: true, range: 20, quick: true, shots: true), "with a bow");
        Assert.AreEqual((PadTurnEnd.Strikes, 9), (shot.End, shot.Walked));
        var blow = Strikes(new(ground: wall, foe: foe, run: true, fast: fast, quick: true), "with the bare hand");
        Assert.AreEqual((PadTurnEnd.OutOfPoints, true), (blow.End, blow.Walked > 9), "a blow has no such stop");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Off_the_centre_of_his_tile_he_first_goes_where_he_faces(bool fast)
    {
        foreach (var rules in Modes)
        {
            var plan = Walks(new Fight(rules, fast: fast).OffCentre(), new(Start.X, Start.Y + 3), false, $"{rules} off the centre");
            Assert.AreEqual((rules == RuleMode.Original && fast ? PadTurnEnd.RowOver : PadTurnEnd.Arrives, Cells(1)), (plan.End, plan.Way[0]));
        }
    }

    [TestMethod]
    public void No_points_at_all()
    {
        using var fight = new Fight(spent: 8, foe: Cells(5));
        Assert.AreEqual((PadTurnEnd.OutOfPoints, 0, 0), (fight.Plan.Walk(Cells(1), false)!.End, fight.Plan.Walk(Cells(1), false)!.Walked, fight.Plan.Reach()!.Walking.Count));
        Assert.AreEqual(PadTurnEnd.OutOfPoints, fight.Plan.Strike(fight.FoeKey)!.End);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Round_a_corner_through_a_door_and_over_a_window(bool fast)
    {
        // A wall of five cells before him.
        var wall = new Ground(Blocked: [.. Enumerable.Range(-2, 5).Select(y => new CellCoord(Start.X + 1, Start.Y + y))]);
        // A passage one cell wide and two long, with a door or window across its middle: no way leads round the piece.
        CellCoord[] passageWalls = [.. from x in new[] { 1, 2 } from y in Enumerable.Range(-7, 15) where y != 0 select new CellCoord(Start.X + x, Start.Y + y)];
        Ground Pieces(AreaStepEdgeRule rule, AreaPortalPassage? passage) => new(Blocked: passageWalls, Pieces: [(new(Start.X + 1, Start.Y), East, rule)], Passage: passage);
        foreach (var rules in Modes)
        {
            var round = Walks(new(rules, wall, run: true, fast: fast), Cells(2), true, $"{rules} round the wall");
            Assert.AreEqual(PadTurnEnd.Arrives, round.End);
            Assert.IsTrue(round.Way.Length > 2);
            var door = Walks(new(rules, Pieces(AreaStepEdgeRule.Block, AreaPortalPassage.Open), fast: fast), Cells(3), false, $"{rules} a door he can open");
            Assert.AreEqual((3, 6), (door.Way.Length, door.WayCost));
            Walks(new(rules, Pieces(AreaStepEdgeRule.Block, AreaPortalPassage.Blocked), run: true, fast: fast), Cells(3), true, $"{rules} a locked door");
            var window = Walks(new(rules, Pieces(AreaStepEdgeRule.WindowJump, null), run: true, fast: fast), Cells(3), true, $"{rules} a window");
            Assert.AreEqual((PadTurnEnd.Arrives, 3, rules == RuleMode.Original && !fast ? 2 : 3), (window.End, window.Way.Length, window.WayCost), "an ordinary jump is free in Original alone");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_way_that_is_not_there_is_walked_as_far_as_the_straight_line_goes(bool fast)
    {
        // The goal is walled in: the hero runs at the wall, in the game as in the plan.
        var closed = new Ground(Blocked: [.. from x in Enumerable.Range(-1, 3) from y in Enumerable.Range(-1, 3) where (x, y) != (0, 0) select new CellCoord(Start.X + 4 + x, Start.Y + y)]);
        foreach (var rules in Modes)
        {
            var plan = Walks(new(rules, closed, fast: fast), Cells(4), false, $"{rules} a closed cell");
            Assert.AreEqual((PadTurnEnd.Blocked, 2, rules == RuleMode.Original && fast ? 2 : 4), (plan.End, plan.Walked, plan.Left), $"{rules}: {plan}");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_blow_with_the_bare_hand_is_struck_after_the_way(bool fast)
    {
        foreach (var rules in Modes)
        {
            var beside = Strikes(new(rules, foe: Cells(1), run: true, fast: fast), $"{rules} beside him");
            Assert.AreEqual((PadTurnEnd.Strikes, 0, 5, 3), (beside.End, beside.WayCost, beside.BlowCost, beside.Left));
            var near = Strikes(new(rules, foe: Cells(4), run: true, fast: fast), $"{rules} four cells away");
            Assert.AreEqual((PadTurnEnd.Strikes, 3, 0), (near.End, near.WayCost, near.Left));
            var tired = Strikes(new(rules, foe: Cells(6), run: true, fast: fast), $"{rules} six cells away");
            Assert.AreEqual((PadTurnEnd.Strikes, 5, 5), (tired.End, tired.WayCost, tired.ExertsAt), "the blow is paid with fatigue");
            var far = Strikes(new(rules, foe: Cells(9), run: true, fast: fast), $"{rules} nine cells away");
            Assert.AreEqual((PadTurnEnd.OutOfPoints, 8, 8), (far.End, far.Walked, far.RefusedAt), "no point is left for the blow");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_bow_shoots_from_where_he_stands_or_from_the_first_cell_in_range(bool fast)
    {
        foreach (var rules in Modes)
        {
            var stands = Strikes(new(rules, foe: Cells(9), run: true, bow: true, fast: fast), $"{rules} in range");
            Assert.AreEqual((PadTurnEnd.Strikes, 0), (stands.End, stands.Way.Length));
            var steps = Strikes(new(rules, foe: Cells(12), run: true, bow: true, fast: fast), $"{rules} two cells out of range");
            Assert.AreEqual(rules == RuleMode.Steamwoven, steps.End == PadTurnEnd.Strikes, "under Original he walks right up to the foe");
        }
    }

    [TestMethod]
    public void The_chance_is_the_one_the_session_tells_from_the_cell_of_the_blow()
    {
        foreach (var rules in Modes)
        {
            using var fight = new Fight(rules, foe: Cells(4));
            var panel = fight.Session.QueryHeroAttackChance(fight.Target.Build.Combat!, 1, null)!.Percent;
            var plain = fight.Plan.Strike(fight.FoeKey)!.Chance!.Chance!;
            Assert.AreEqual(panel, plain.Percent);
            var head = fight.Plan.Strike(fight.FoeKey, HitLocation.Head)!.Chance!;
            Assert.AreEqual(fight.Session.Chances.Blow(new(fight.Target.Build.Combat!) { Distance = 1, Aim = HitLocation.Head })!.Chance, head.Chance);
            if (rules == RuleMode.Original) Assert.AreEqual(panel, head.Chance!.Percent, "the panel knows no aim");
            else Assert.IsTrue(head.Chance != plain, "the aimed part is harder");
        }
        // A bow two cells out of range: the distance is that of the cell he shoots from, not of the one he stands on.
        using var far = new Fight(RuleMode.Steamwoven, foe: Cells(8), bow: true, range: 6);
        SessionActionChance At(int distance) => far.Session.Chances.Blow(new(far.Target.Build.Combat!) { Distance = distance })!;
        Assert.AreNotEqual(At(8).Chance!.Percent, At(6).Chance!.Percent);
        Assert.AreEqual(At(6).Chance!.Percent, far.Plan.Strike(far.FoeKey)!.Chance!.Chance!.Percent);
    }

    [TestMethod]
    public void The_reach_is_every_cell_whose_way_the_points_pay()
    {
        using (var open = new Fight())
        {
            var reach = open.Plan.Reach()!;
            Assert.AreEqual((9 * 9 - 1, 17 * 17 - 1), (reach.Walking.Count, reach.Running.Count), "four steps, eight running");
            Assert.AreEqual((8, 4), (reach.Walking[new(24, 22)], reach.Running[new(24, 22)]));
        }
        var ground = new Ground(Blocked: [.. Enumerable.Range(-2, 5).Select(y => new CellCoord(Start.X + 1, Start.Y + y))], Pieces: [(new(Start.X - 2, Start.Y), East, AreaStepEdgeRule.WindowJump), (new(Start.X, Start.Y - 3), East, AreaStepEdgeRule.Block)]);
        foreach (var rules in Modes)
        {
            using var fight = new Fight(rules, ground, spent: 1);
            var reach = fight.Plan.Reach()!;
            foreach (var (told, run) in new[] { (reach.Walking, false), (reach.Running, true) })
            {
                var wanted = new Dictionary<CellCoord, int>();
                for (var x = Start.X - 9; x <= Start.X + 9; x++) for (var y = Start.Y - 9; y <= Start.Y + 9; y++)
                    if (new CellCoord(x, y) is var cell && cell != Start && fight.Plan.Walk(cell, run) is { End: PadTurnEnd.Arrives, Payment: ActionPointChargeKind.Paid } plan) wanted[cell] = plan.WayCost;
                CollectionAssert.AreEquivalent(wanted.ToArray(), told.ToArray(), $"{rules} run={run}");
            }
        }
    }

    [TestMethod]
    public void Asking_changes_nothing_and_is_answered_in_his_own_turn_alone()
    {
        using var fight = new Fight(foe: Cells(5), fast: true);
        var before = (fight.Session.Version, fight.Session.QueryRandom(), fight.At, fight.Round.PendingCost, fight.Points);
        fight.Plan.Walk(Cells(3), true); fight.Plan.Walk(new(20, 58), false); fight.Plan.Strike(fight.FoeKey, HitLocation.Head); fight.Plan.Reach();
        Assert.AreEqual(before, (fight.Session.Version, fight.Session.QueryRandom(), fight.At, fight.Round.PendingCost, fight.Points));
        fight.Session.EndCombatTurn(fight.Session.Version, SessionCombatant.Hero, fight.World());
        Assert.AreEqual((null, null, null), (fight.Plan.Walk(Cells(3), true), fight.Plan.Strike(fight.FoeKey), fight.Plan.Reach()));
    }

    [TestMethod]
    public void A_prowling_beginner_pays_for_walking()
    {
        foreach (var fast in new[] { false, true })
            foreach (var rules in Modes)
            {
                var fight = new Fight(rules, run: true, fast: fast);
                Assert.AreEqual(GameSessionDisposition.Changed, fight.Session.ToggleHeroConcealment(fight.Session.Version).Disposition);
                var row = fast && rules == RuleMode.Original;
                Assert.AreEqual(row ? 3 : 6, row ? Walks(fight, Cells(3), true, $"{rules} prowling").WayCost : fight.Plan.Walk(Cells(3), run: true)!.WayCost, "a row is paid by the order's gait");
                fight.Dispose();
            }
    }

    // A passage one cell wide and two long with a window across its middle, after so many cells.
    private static Ground WindowAfter(int cells) => new(Blocked: [.. from x in new[] { cells, cells + 1 } from y in Enumerable.Range(-14, 29) where y != 0 select new CellCoord(Start.X + x, Start.Y + y)],
        Pieces: [(new(Start.X + cells, Start.Y), East, AreaStepEdgeRule.WindowJump)]);

    [TestMethod]
    public void A_window_that_ends_a_segment_ends_the_order_in_Original()
    {
        foreach (var rules in Modes)
        {
            var original = rules == RuleMode.Original;
            var way = Walks(new(rules, WindowAfter(7), run: true, quick: true), Cells(10), true, $"{rules} the window is the eighth step");
            Assert.AreEqual(original ? (PadTurnEnd.WindowOver, 8) : (PadTurnEnd.Arrives, 10), (way.End, way.Walked));
            var blow = Strikes(new(rules, WindowAfter(1), foe: Cells(3), run: true), $"{rules} the foe right behind the window");
            Assert.AreEqual((original ? PadTurnEnd.WindowOver : PadTurnEnd.Strikes, original), (blow.End, blow.Chance is null));
        }
    }

    [TestMethod]
    public void A_row_that_fells_him_or_meets_something_stops_before_the_cell()
    {
        Fight Row(Ground? ground = null, bool run = false, int spent = 0, int? fatigue = null) => new(RuleMode.Original, ground, run: run, fast: true, spent: spent, fatigue: fatigue);
        var ran = Walks(Row(run: true, fatigue: 1), Cells(7), true, "the running takes the last fatigue");
        Assert.AreEqual((PadTurnEnd.KnockedOut, 4, 4), (ran.End, ran.Walked, ran.Left));
        var paid = Walks(Row(spent: 7, fatigue: 2), Cells(1), false, "the payment takes the last fatigue");
        Assert.AreEqual((PadTurnEnd.KnockedOut, 0), (paid.End, paid.Walked));
        Assert.AreEqual((4, 0), Walks(Row(run: true, spent: 4), Cells(6), true, "no points for the step that would tire") is var out4 ? (out4.Walked, out4.RunFatigue) : default);
        Assert.AreEqual((PadTurnEnd.Blocked, 6), Walks(Row(new(Blocked: [Cells(1)])), Cells(1), false, "the next cell is blocked, and paid") is var next ? (next.End, next.Left) : default);
    }

    // Rare grounds, found by a search over many seeds: the approach is found, but an ordinary plan of the walk to its cell runs out of budget, so he takes the far corridor or, in Original, the straight line, which meets a wall up to three times.
    [TestMethod]
    [DataRow(20952)]
    [DataRow(6041)]
    [DataRow(7302)]
    [DataRow(23750)]
    [DataRow(9923)]
    [DataRow(21095)]
    [DataRow(22899)]
    public void An_approach_beyond_an_ordinary_plan(int seed)
    {
        var random = new Random(seed);
        CellCoord Any(int far)
        {
            while (true) if (new CellCoord(Start.X + random.Next(-far, far + 1), Start.Y + random.Next(-far, far + 1)) is var cell && cell != Start) return cell;
        }
        var foe = Any(18);
        var blocked = new HashSet<CellCoord>();
        for (var walls = random.Next(2, 9); walls > 0; walls--)
        {
            var (cell, upright) = (Any(14), random.Next(2) == 0);
            for (var length = random.Next(4, 26); length > 0; length--, cell = upright ? new(cell.X, cell.Y + 1) : new(cell.X + 1, cell.Y)) blocked.Add(cell);
        }
        blocked.ExceptWith([Start, foe]);
        foreach (var rules in Modes)
            foreach (var fast in new[] { false, true })
                foreach (var bow in new[] { false, true })
                {
                    var plan = Strikes(new(rules, new([.. blocked]), foe, run: true, fast: fast, bow: bow, range: 6, quick: true), $"{rules} fast={fast} bow={bow} foe {foe}");
                    if ((seed, rules, bow) == (21095, RuleMode.Steamwoven, true)) Assert.AreEqual((PadTurnEnd.Strikes, 2), (plan.End, plan.Walked), "he shoots on the way");
                    if ((seed, rules, fast, bow) == (21095, RuleMode.Original, false, true)) Assert.AreEqual((PadTurnEnd.Strikes, 4), (plan.End, plan.Walked), "he goes on past the first clear shot");
                    if ((seed, rules, fast, bow) == (20952, RuleMode.Original, true, false)) Assert.AreEqual((0, 3), (plan.Walked, plan.WayCost), "the wall is met and paid three times");
                }
    }

    // Any ground, order and state, by seed: the plan is what the round then does.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Original, true)]
    public void On_any_ground_the_round_does_what_the_plan_said(RuleMode rules, bool fast)
    {
        var seeds = int.TryParse(Environment.GetEnvironmentVariable("ARC_PAD_TURN_SEEDS"), out var asked) ? asked : 150;
        var wrong = new List<string>();
        for (var seed = 0; seed < seeds; seed++)
        {
            var random = new Random(seed);
            CellCoord Any(int far)
            {
                while (true) if (new CellCoord(Start.X + random.Next(-far, far + 1), Start.Y + random.Next(-far, far + 1)) is var cell && cell != Start) return cell;
            }
            var strike = random.Next(2) == 0;
            var (foe, to, blocked) = (Any(strike ? 13 : 5), Any(12), new HashSet<CellCoord>());
            for (var walls = random.Next(5); walls > 0; walls--)
            {
                var (cell, upright) = (Any(8), random.Next(2) == 0);
                for (var length = random.Next(3, 16); length > 0; length--, cell = upright ? new(cell.X, cell.Y + 1) : new(cell.X + 1, cell.Y)) blocked.Add(cell);
            }
            blocked.ExceptWith([Start, foe]);
            if (random.Next(4) > 0) blocked.Remove(to);
            var pieces = Enumerable.Range(0, random.Next(3)).Select(_ => (Any(6), East, random.Next(3) == 0 ? AreaStepEdgeRule.Block : AreaStepEdgeRule.WindowJump)).ToArray();
            var run = strike || random.Next(2) == 0;
            var fight = new Fight(rules, new([.. blocked], pieces), foe, run, fast, random.Next(3) == 0 ? random.Next(1, 6) : 0, random.Next(6) == 0 ? random.Next(1, 5) : null, random.Next(2) == 0, random.Next(3, 9), random.Next(2) == 0);
            try { _ = strike ? Strikes(fight, $"seed {seed}, foe {foe}") : Walks(fight, to, run, $"seed {seed}, to {to}"); }
            catch (AssertFailedException e) { wrong.Add(e.Message); }
        }
        Assert.IsTrue(wrong.Count == 0, $"{wrong.Count} of {seeds}: {string.Join("\n", wrong.Take(3))}");
    }
}
