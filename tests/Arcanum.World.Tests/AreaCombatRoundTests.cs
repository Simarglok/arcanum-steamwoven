using Arcanum.Data.Traversal;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-COMBAT-020: the AREA viewer's turn-based round host: the scan order, the world's answers and facts, the frame step and the
// hero's charges (invented critters and values).
[TestClass]
public sealed class AreaCombatRoundTests
{
    private const int Map = 1;
    private static readonly SessionCombatant Wolf = SessionCombatant.Critter("oid:wolf");

    private static AreaObjectKey Key(int index, AreaSourceKind kind = AreaSourceKind.Mobile, long sector = 0) =>
        new("src", Map, kind, sector, index, index * 16L, "id" + index, 16);

    private static GameSessionOwner Owner()
    {
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0,
            null, null, 385, []);
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        return AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(),
            AreaGridSession.Cell(AreaGridSession.Spawn), Map, load).Owner!;
    }

    private static CellCoord HeroCell(GameSessionOwner owner) => owner.QueryActor().Cell;

    // The hero and a wolf two cells away, the wolf first in scan order (the party goes last anyway).
    private static AreaCombatWorld Fight(GameSessionOwner owner, int speed = 7, Func<string, SessionCombatantFacts?>? facts = null)
    {
        var hero = HeroCell(owner);
        return new(Map, () => AreaCombatScan.Order([new(SessionCombatant.Hero, hero, 0, null), new(Wolf, new(hero.X + 2, hero.Y), 0, Key(1))]),
            facts ?? (entity => entity == Wolf.Entity ? new SessionCombatantFacts { Speed = speed, Life = new LifeFacts() } : null));
    }

    [TestMethod]
    public void The_scan_orders_by_sector_rows_then_columns_and_the_last_attached_first_in_a_sector()
    {
        AreaScanCritter At(string name, int x, int y, long entered = 0, AreaObjectKey? key = null) =>
            new(SessionCombatant.Critter(name), new(x, y), entered, key ?? Key(0));
        var order = AreaCombatScan.Order([
            At("lower-left", 10, 70, key: Key(1)),
            At("upper-right", 70, 10, key: Key(2)),
            At("upper-left-first-loaded", 5, 5, key: Key(3)),
            At("upper-left-last-loaded", 6, 6, key: Key(9)),
            At("upper-left-static", 7, 7, key: Key(20, AreaSourceKind.Static)),
            At("upper-left-walked-in", 8, 8, entered: 4, key: Key(4)),
            At("upper-left-walked-in-later", 9, 9, entered: 7, key: Key(5)),
        ]).Select(c => c.Combatant.Entity).ToArray();
        CollectionAssert.AreEqual(new[] { "upper-left-walked-in-later", "upper-left-walked-in", "upper-left-last-loaded", "upper-left-first-loaded",
            "upper-left-static", "upper-right", "lower-left" }, order);
    }

    [TestMethod]
    public void Sector_entries_number_each_new_sector_and_keep_a_sector_already_entered()
    {
        var entries = new AreaSectorEntries();
        Assert.AreEqual(0, entries.Of(null));
        entries.Observe(null, new(1, 1));
        entries.Observe("oid:virgil", new(2, 2));
        entries.Observe(null, new(63, 63));
        Assert.AreEqual((2L, 3L), (entries.Of(null), entries.Of("oid:virgil")), "a step inside the sector is no new entry");
        entries.Observe(null, new(64, 63));
        Assert.AreEqual(4, entries.Of(null));
        entries.Clear();
        Assert.AreEqual(0, entries.Of("oid:virgil"));
    }

    [TestMethod]
    public void The_critters_list_the_hero_once_and_leave_out_npcs_not_on_the_map()
    {
        var entries = new AreaSectorEntries();
        entries.Observe("oid:virgil", new(5, 5));
        var critters = AreaCombatScan.Critters([("oid:wolf", Key(1)), ("oid:away", Key(2)), ("oid:virgil", Key(3))], new(4, 4),
            entity => entity == "oid:away" ? null : entity == "oid:virgil" ? new CellCoord(5, 5) : new CellCoord(3, 3), entries);
        CollectionAssert.AreEqual(new[] { "oid:virgil", null, "oid:wolf" }, critters.Select(c => c.Combatant.Entity).ToArray(),
            "the companion entered its sector last, then the hero (entry 0, no row), then the map's NPC");
        Assert.AreEqual(1, critters.Count(c => c.Combatant.IsHero));
    }

    [TestMethod]
    public void The_world_answers_only_for_its_map_and_reads_facts_from_the_fields()
    {
        using var owner = Owner();
        var world = Fight(owner);
        Assert.AreEqual(2, world.ScanCombatants(new(Map)).Count);
        Assert.AreEqual(0, world.ScanCombatants(new(Map + 1)).Count);
        Assert.IsNull(world.CombatantFacts(new(Map + 1), Wolf.Entity!));
        Assert.AreEqual(7, world.CombatantFacts(new(Map), Wolf.Entity!)!.Speed);

        var stats = new int[28];
        for (var i = 0; i < 8; i++) stats[i] = 8;
        stats[17] = 1; stats[25] = 20;
        CombatFields Fields(uint objectFlags, uint critterFlags) => new(CombatFieldOrigin.AreaObject,
            new CombatObjectFields(16, 17102, objectFlags, 0, 0, 0, 0, 1, 2, 0, 4, [0, 0, 0, 0, 0], 0), null, null, null, null, null,
            new CombatCritterFields(critterFlags, 0, stats, new int[12], new int[4], new int[25], 0, 0, 0, 1, 0, 0),
            new CombatNpcFields(0, 0, 0, 0, 0, 0, 0, [new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, 0)]));
        var plain = Fields(0, 0);
        var combat = SessionCritterCombat.From("oid:wolf", plain).Combat!;
        var facts = AreaCombatWorld.Facts(combat, plain, combat.Loaded);
        Assert.AreEqual((combat.EffectiveStat(CharacterStat.Speed, combat.Loaded), false, false), (facts.Speed, facts.Hidden, facts.Sleeping));
        Assert.AreSame(combat.Facts, facts.Life);
        var hidden = AreaCombatWorld.Facts(combat, Fields(0x100, 0x1000), combat.Loaded);
        Assert.AreEqual((true, true), (hidden.Hidden, hidden.Sleeping), "object flag 0x100 hides it from drawing; critter flag 0x1000 is sleep");
    }

    [TestMethod]
    public void A_loaded_round_takes_its_load_rule_in_the_first_frame()
    {
        // GR19 (ARC-DEV-078): a fight saved in round 2 on the wolf's subturn, after it spent 3 of its 7 action points.
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            using var owner = Owner();
            var world = Fight(owner);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.StartCombatRound(owner.Version, world).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.EndCombatTurn(owner.Version, Wolf, world).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.EndCombatTurn(owner.Version, SessionCombatant.Hero, world).Disposition);
            Assert.AreEqual((2, Wolf), (owner.QueryCombatRound()!.Turn, owner.QueryCombatRound()!.Actor));
            Assert.AreEqual(GameSessionDisposition.Changed, owner.ConsumeActionPoints(owner.Version, Wolf, 3, world).Disposition);
            using var loaded = Load(owner, mode);
            var loadedWorld = Fight(loaded);
            var step = AreaTurnBased.Step(loaded, loadedWorld, heroIdle: true);
            var round = loaded.QueryCombatRound()!;
            if (mode == RuleMode.Original)
            {
                // The rebuild is the frame: round 1, the wolf's subturn with its saved points (not a new grant); the next frame plays it.
                Assert.AreEqual(1, step.Calls);
                CollectionAssert.AreEqual(new[] { SessionCombatEventKind.RoundBegan, SessionCombatEventKind.SubturnStarted }, step.Events.Select(e => e.Kind).ToArray());
                Assert.AreEqual((1, Wolf, 4), (round.Turn, round.Actor, round.ActionPoints));
            }
            else
            {
                // Resumed as saved: the wolf's subturn of round 2 passes on to the hero in the same frame.
                CollectionAssert.AreEqual(new[] { SessionCombatEventKind.SubturnEnded, SessionCombatEventKind.SubturnStarted }, step.Events.Select(e => e.Kind).ToArray());
                Assert.AreEqual((2, true), (round.Turn, round.Actor.IsHero));
            }
        }
    }

    private static GameSessionOwner Load(GameSessionOwner owner, RuleMode mode)
    {
        var snapshot = owner.Capture();
        var restored = GameSessionOwner.Restore(snapshot, new(snapshot.Identity, owner.QueryClockSnapshot().ProfileBinding, new(Guid.NewGuid()),
            owner.Limits, mode, owner.Experience, owner.Difficulty, owner.AutoLevel, null, owner.Reputations));
        Assert.AreEqual(GameSessionFailure.None, restored.Failure);
        return restored.Owner!;
    }

    [TestMethod]
    public void A_hero_charge_on_a_loaded_round_takes_the_load_rule_first()
    {
        // GR19 (ARC-DEV-078): a charge before the round's first frame cannot keep the round as loaded.
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            using var owner = Owner();
            var world = Fight(owner);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.StartCombatRound(owner.Version, world).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.EndCombatTurn(owner.Version, Wolf, world).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.EndCombatTurn(owner.Version, SessionCombatant.Hero, world).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.EndCombatTurn(owner.Version, Wolf, world).Disposition);
            Assert.AreEqual((2, true), (owner.QueryCombatRound()!.Turn, owner.QueryCombatRound()!.Actor.IsHero));
            var points = owner.QueryCombatRound()!.ActionPoints;
            using var loaded = Load(owner, mode);
            var charge = AreaTurnBased.ChargeHero(loaded, 2, Fight(loaded), out var events);
            Assert.AreEqual(AreaHeroCharge.Paid, charge);
            var round = loaded.QueryCombatRound()!;
            Assert.AreEqual((mode == RuleMode.Original ? 1 : 2, true, points - 2), (round.Turn, round.Actor.IsHero, round.ActionPoints), mode.ToString());
            CollectionAssert.AreEqual(mode == RuleMode.Original ? new[] { SessionCombatEventKind.RoundBegan, SessionCombatEventKind.SubturnStarted } : [],
                events.Select(e => e.Kind).ToArray(), mode.ToString());
            Assert.AreEqual(GameSessionDisposition.NoChange, loaded.ResumeLoadedCombatRound(loaded.Version, Fight(loaded)).Disposition, "the rule ran once");
        }
    }

    [TestMethod]
    public void A_frame_passes_the_npcs_subturn_and_stops_at_the_heros_held_subturn()
    {
        using var owner = Owner();
        var world = Fight(owner);
        Assert.AreEqual(AreaTurnBasedStep.None.Calls, AreaTurnBased.Step(owner, world, true).Calls, "no round, no call");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.StartCombatRound(owner.Version, world).Disposition);
        Assert.AreEqual(Wolf, owner.QueryCombatRound()!.Actor);

        var step = AreaTurnBased.Step(owner, world, heroIdle: false);
        Assert.AreEqual(1, step.Calls, "the NPC's subturn ends whether or not the hero is idle");
        CollectionAssert.AreEqual(new[] { SessionCombatEventKind.SubturnEnded, SessionCombatEventKind.SubturnStarted }, step.Events.Select(e => e.Kind).ToArray());
        var round = owner.QueryCombatRound()!;
        Assert.IsTrue(round.Actor.IsHero);
        Assert.AreEqual(TurnBasedRules.ActionPointGrant(8), round.ActionPoints);

        Assert.AreEqual(0, AreaTurnBased.Step(owner, world, heroIdle: false).Calls, "a busy hero holds its subturn");
        var revision = owner.Version.Revision;
        var idle = AreaTurnBased.Step(owner, world, heroIdle: true);
        Assert.AreEqual((1, 0, revision), (idle.Calls, idle.Events.Count, owner.Version.Revision), "an idle hero with action points keeps its subturn");
    }

    [TestMethod]
    public void A_press_on_a_thing_without_a_trap_is_told_only_while_the_hero_could_pay_for_the_work()
    {
        using var owner = Owner();
        var world = Fight(owner);
        Assert.AreEqual(561, AreaSkillLines.NoKnownTrap(owner), "no round");
        owner.StartCombatRound(owner.Version, world);
        Assert.IsNull(AreaSkillLines.NoKnownTrap(owner), "another's subturn");
        AreaTurnBased.Step(owner, world, true);
        Assert.AreEqual(561, AreaSkillLines.NoKnownTrap(owner), "his own subturn");
        AreaTurnBased.ChargeHero(owner, owner.QueryCombatRound()!.ActionPoints - 1, world);
        Assert.AreEqual((1, true), (owner.QueryCombatRound()!.ActionPoints, owner.QueryCombatRound()!.Actor.IsHero));
        Assert.AreEqual(561, AreaSkillLines.NoKnownTrap(owner), "he would overexert");
        owner.ApplyDamage(owner.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = owner.QueryHeroLife()!.Status.Fatigue - 1 });
        Assert.IsNull(AreaSkillLines.NoKnownTrap(owner), "neither points nor fatigue left");
    }

    [TestMethod]
    public void The_heros_charges_pay_overexert_and_then_refuse_passing_the_turn_on()
    {
        using var owner = Owner();
        var world = Fight(owner);
        Assert.AreEqual(AreaHeroCharge.Free, AreaTurnBased.ChargeHero(owner, 2, world), "no round: free");
        owner.StartCombatRound(owner.Version, world);
        Assert.AreEqual(AreaHeroCharge.NotTheirTurn, AreaTurnBased.ChargeHero(owner, 2, world));
        Assert.AreEqual(Wolf, owner.QueryCombatRound()!.Actor, "a command on another's subturn changes nothing");
        AreaTurnBased.Step(owner, world, true);

        var points = owner.QueryCombatRound()!.ActionPoints;
        var walk = AreaTurnBased.StepCost(MovementGait.Walk, owner.QueryHeroLife()!.Status.Fatigue);
        Assert.AreEqual((2, 1), (walk, AreaTurnBased.StepCost(MovementGait.Run, 5)));
        Assert.AreEqual(2, AreaTurnBased.StepCost(MovementGait.Run, 0), "a runner without fatigue pays a walk");
        Assert.AreEqual(AreaHeroCharge.Paid, AreaTurnBased.ChargeHero(owner, walk, world));
        Assert.AreEqual(points - walk, owner.QueryCombatRound()!.ActionPoints);
        Assert.AreEqual(AreaHeroCharge.Paid, AreaTurnBased.ChargeHero(owner, 1, world), "a pickup's point leaves an odd number");
        while (owner.QueryCombatRound()!.ActionPoints >= walk) Assert.AreEqual(AreaHeroCharge.Paid, AreaTurnBased.ChargeHero(owner, walk, world));

        var fatigue = owner.QueryHeroLife()!.Status.Fatigue;
        Assert.AreEqual(1, owner.QueryCombatRound()!.ActionPoints);
        Assert.AreEqual(AreaHeroCharge.Overexerted, AreaTurnBased.ChargeHero(owner, walk, world));
        Assert.AreEqual(fatigue - TurnBasedRules.OverexertionFatigue, owner.QueryHeroLife()!.Status.Fatigue, "the overexertion's fatigue damage");
        Assert.IsTrue(AreaTurnBased.Proceeds(AreaHeroCharge.Overexerted));
        var round = owner.QueryCombatRound()!;
        Assert.IsTrue(round.Actor.IsHero && round.ActionPoints == 0, "the hero holds its subturn with nothing left until a refusal or a completion");

        var clock = owner.QueryClockSnapshot().GameTimestampMs;
        Assert.AreEqual(AreaHeroCharge.Refused, AreaTurnBased.ChargeHero(owner, walk, world));
        Assert.IsFalse(AreaTurnBased.Proceeds(AreaHeroCharge.Refused));
        round = owner.QueryCombatRound()!;
        Assert.AreEqual((2, Wolf), (round.Turn, round.Actor), "the refusal passed the turn on: the round ended and the next began");
        Assert.AreEqual(clock + TurnBasedRules.RoundGameTimeMs, owner.QueryClockSnapshot().GameTimestampMs, "one game second per round");
    }

    // ARC-WORLD-4965 (0x425430 node 5): the hero's replan charge is one step's cost through the round host, as a step's own charge is.
    private sealed class ReplanLive(GameSessionOwner owner, AreaCombatWorld world, AreaGridSession grid) : IHeroCombatLive
    {
        public bool Stopped;
        public string Notice = "";
        public SessionCombatExit? Exit;
        public GameSessionOwner? Session => owner;
        public bool Active => true;
        public AreaGridSession? Grid => grid;
        public bool HasCombat => true;
        public int Map => 1;
        public IEnumerable<(string Entity, CellCoord World)> Companions() => [];
        public AreaCompanionGroup? CompanionGroup => null;
        public AreaAiHost? BuiltAi => null;
        public bool TurnBasedSetting { get; set; }
        public void SaveTurnBasedSetting(bool value, bool chosen) { }
        public ISessionCombatWorld World() => world;
        public AreaAiHost? Ai() => null;
        public SessionCombatExit CombatExit() => Exit ?? throw new NotSupportedException();
        public AreaHeroActionFacts Action() => throw new NotSupportedException();
        public bool AttackPlaying => false;
        public bool Casting => false;
        public bool Lying => false;
        public bool Fidgeting => false;
        public bool HasFrameSource => false;
        public bool FramePending => false;
        public void CancelAttack(string why) { }
        public void InterruptForRound() { }
        public void StopRoute(string reason) => Stopped = true;
        public void WriteHeroLocation(CellCoord cell) { }
        public void Charged(string what, int cost, AreaHeroCharge charge) { }
        public void TurnBasedNotice(string text) { }
        public void CombatModeNotice(string text) => Notice = text;
        public void OutOfFatigue() { }
        public void ConcealmentLeft(GameSessionFailure? failure) { }
        public HeroRequestResult StopHero(CellCoord? pointer) => throw new NotSupportedException();
        public void Refresh() { }
        public void Log(string line) { }
        public void LogRound(IReadOnlyList<SessionCombatEvent> events) { }
    }

    // The game's own line 24 tells the player (0x54EBF0), so the toggle answers why and the status line holds no words of the project for it.
    [TestMethod]
    public void A_toggle_refused_under_attack_is_answered_and_writes_no_words_of_the_project()
    {
        using var owner = Owner();
        var grid = new AreaGridSession(AreaCritterPassTests.Steps(), SimulationTime.At(0), StepDuration.Of(1), chart: AreaCritterPassTests.Chart, start: new(10, 10));
        var live = new ReplanLive(owner, Fight(owner), grid) { Exit = new() { AttemptingAttack = true } };
        var host = new AreaHeroCombatHost(live);
        Assert.AreEqual(SessionCombatModeRefusal.None, host.ToggleCombatMode(), "the gate is not asked on the way in");
        var entered = live.Notice;
        Assert.AreEqual(SessionCombatModeRefusal.UnderAttack, host.ToggleCombatMode());
        Assert.AreEqual((true, entered), (host.HeroInCombatMode, live.Notice));
        live.Exit = SessionCombatExit.Clear;
        Assert.AreEqual((SessionCombatModeRefusal.None, false), (host.ToggleCombatMode(), host.HeroInCombatMode));
        Assert.AreEqual("left combat mode", live.Notice);
    }

    [TestMethod]
    public void The_replan_charge_pays_a_walk_or_a_running_step_in_a_round_is_free_outside_one_and_a_refusal_sets_the_unpaid_flag()
    {
        using var owner = Owner();
        var world = Fight(owner);
        var grid = new AreaGridSession(AreaCritterPassTests.Steps(), SimulationTime.At(0), StepDuration.Of(1), chart: AreaCritterPassTests.Chart, start: new(10, 10));
        var live = new ReplanLive(owner, world, grid);
        var host = new AreaHeroCombatHost(live);
        Assert.IsTrue(host.ChargeReplanStep(new(10, 10), false), "no round: free");
        owner.StartCombatRound(owner.Version, world);
        AreaTurnBased.Step(owner, world, true);
        var points = owner.QueryCombatRound()!.ActionPoints;
        Assert.IsTrue(host.ChargeReplanStep(new(10, 10), false));
        Assert.AreEqual(points - 2, owner.QueryCombatRound()!.ActionPoints, "a walk pays 2");
        var fatigue = owner.QueryHeroLife()!.Status.Fatigue;
        Assert.IsTrue(fatigue > 0);
        Assert.IsTrue(host.ChargeReplanStep(new(10, 10), true));
        Assert.AreEqual(points - 3, owner.QueryCombatRound()!.ActionPoints, "a run with fatigue pays 1");
        Assert.IsFalse(host.StepUnpaid);
        while (owner.QueryCombatRound()!.ActionPoints >= 2) Assert.IsTrue(host.ChargeReplanStep(new(10, 10), false));
        Assert.IsTrue(host.ChargeReplanStep(new(10, 10), false), "the overexertion goes ahead once");
        Assert.IsFalse(host.ChargeReplanStep(new(10, 10), false), "then the round refuses");
        Assert.IsTrue(host.StepUnpaid);
        Assert.IsTrue(live.Stopped, "the route stops");
    }

    // Ledger R6352-1: the hero's jump through a window asks for the points of a step under Original and pays none, and a run through it does not count; Steamwoven pays it as any step.
    [TestMethod]
    [DataRow(RuleMode.Original, 0, 0)]
    [DataRow(RuleMode.Steamwoven, 2, 3)]
    public void The_heros_window_jump_is_free_under_Original(RuleMode mode, int cost, int counted)
    {
        using var made = Owner();
        using var owner = Load(made, mode);
        var world = Fight(owner);
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < 32; x++) for (var y = 0; y < 32; y++)
            terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
        var steps = new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], terrain, new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(),
            new Dictionary<AreaStepCell, AreaStepWallEdge[]> { [new(10, 10)] = [new(Key(9), new(10, 10), 5, true, AreaStepEdgeRule.WindowJump, "TEST")] });
        var grid = new AreaGridSession(steps, SimulationTime.At(0), StepDuration.Of(1), chart: new AreaChart(0, 0, new(10, 10), "TEST"), start: new(10, 10));
        var window = Enum.GetValues<NeighborDirection>().Select(d => (Direction: d, To: Arcanum.Simulation.Navigation.RoutePlanner.Neighbor(new(10, 10), d))).Single(s => grid.JumpsWindow(new(10, 10), s.To, s.Direction));
        var jump = default(AdmissionKey) with { From = new(10, 10), To = window.To, Direction = window.Direction };
        var host = new AreaHeroCombatHost(new ReplanLive(owner, world, grid));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetCombatMode(owner.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime).Disposition);
        host.StartRunSegment(0);
        host.ObserveRunSteps(new(null!, []) { AreaEvidence = [.. Enumerable.Repeat(new AreaGridStepEvidence(jump, grid.Assess(jump.From, jump.To, jump.Direction)) { Gait = MovementGait.Run }, 3)] });
        Assert.AreEqual(counted, host.RunSteps);
        owner.StartCombatRound(owner.Version, world);
        AreaTurnBased.Step(owner, world, true);
        var points = owner.QueryCombatRound()!.ActionPoints;
        Assert.IsNull(host.StepCharge(jump, MovementGait.Walk));
        Assert.AreEqual((points - cost, 2), (owner.QueryCombatRound()!.ActionPoints, host.PendingCost));
        Assert.AreEqual((mode == RuleMode.Original, mode == RuleMode.Original), (AreaWindowJumpTraps.Passes(owner, grid, jump), AreaWindowJumpTraps.Passed(owner, new(jump, grid.Assess(jump.From, jump.To, jump.Direction)))));
        var plain = jump with { From = new(20, 20), To = new(21, 20), Direction = Arcanum.Simulation.Navigation.RoutePlanner.Toward(new(20, 20), new(21, 20)) };
        Assert.IsFalse(AreaWindowJumpTraps.Passes(owner, grid, plain), "a walked step");
        while (owner.QueryCombatRound() is { Actor.IsHero: true, ActionPoints: > 0 }) Assert.IsNull(host.StepCharge(plain, MovementGait.Walk));
        Assert.IsNotNull(host.StepCharge(jump, MovementGait.Walk), "with no points left neither mode jumps");
    }

    // ARC-COMBAT-5524 (0x42E9B0, point 2 of the comment on #5524): the failed payment of a fast walk starts the next participant's turn once; StepNextTurn plays its hook at once, and is nothing on the hero's own turn.
    [TestMethod]
    public void The_next_turn_after_a_failed_payment_is_played_at_once_and_starts_once()
    {
        using var owner = Owner();
        var world = Fight(owner);
        var grid = new AreaGridSession(AreaCritterPassTests.Steps(), SimulationTime.At(0), StepDuration.Of(1), chart: AreaCritterPassTests.Chart, start: new(10, 10));
        var host = new AreaHeroCombatHost(new ReplanLive(owner, world, grid));
        owner.StartCombatRound(owner.Version, world);
        AreaTurnBased.Step(owner, world, true);
        var starts = owner.QueryCombatSubturnStarts();
        host.StepNextTurn();
        Assert.IsTrue(owner.QueryCombatRound()!.Actor.IsHero && owner.QueryCombatSubturnStarts() == starts, "the hero's turn is not touched");
        while (host.ChargeReplanStep(new(10, 10), false)) { }
        Assert.IsFalse(owner.QueryCombatRound()!.Actor.IsHero, "the refusal passed the turn");
        Assert.AreEqual(starts + 1, owner.QueryCombatSubturnStarts(), "once");
        host.StepNextTurn();
        Assert.IsTrue(owner.QueryCombatSubturnStarts() > starts + 1 || owner.QueryCombatRound()!.Actor.IsHero, "without an AI the next turn ends in the same call");
        Assert.AreEqual(new CellCoord(10, 10), grid.State.CommittedCell);
    }

    // Ledger R6263 (0x4B7C90): the end of the turn inside the hero's own run: no idle test, nothing outside a round or on another's turn.
    [TestMethod]
    public void The_refused_orders_turn_end_passes_a_busy_heros_turn_on_and_is_nothing_elsewhere()
    {
        using var owner = Owner();
        var world = Fight(owner);
        var grid = new AreaGridSession(AreaCritterPassTests.Steps(), SimulationTime.At(0), StepDuration.Of(1), chart: AreaCritterPassTests.Chart, start: new(10, 10));
        var host = new AreaHeroCombatHost(new ReplanLive(owner, world, grid));
        var revision = owner.Version.Revision;
        host.EndTurnOfRefusedOrder();
        Assert.AreEqual(revision, owner.Version.Revision, "no round");
        owner.StartCombatRound(owner.Version, world);
        var starts = owner.QueryCombatSubturnStarts();
        host.EndTurnOfRefusedOrder();
        Assert.AreEqual((Wolf, starts), (owner.QueryCombatRound()!.Actor, owner.QueryCombatSubturnStarts()), "another's turn");
        AreaTurnBased.Step(owner, world, true);
        Assert.IsTrue(owner.QueryCombatRound() is { Actor.IsHero: true, ActionPoints: > 0 });
        host.EndTurnOfRefusedOrder();
        Assert.IsFalse(owner.QueryCombatRound()!.Actor.IsHero, "the hero's turn passed on");
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_refused_orders_turn_end_on_a_loaded_round_takes_the_load_rule_first(RuleMode mode)
    {
        using var owner = Owner();
        var world = Fight(owner);
        owner.StartCombatRound(owner.Version, world);
        foreach (var actor in new[] { Wolf, SessionCombatant.Hero, Wolf }) Assert.AreEqual(GameSessionDisposition.Changed, owner.EndCombatTurn(owner.Version, actor, world).Disposition);
        Assert.AreEqual((2, true), (owner.QueryCombatRound()!.Turn, owner.QueryCombatRound()!.Actor.IsHero));
        using var loaded = Load(owner, mode);
        var grid = new AreaGridSession(AreaCritterPassTests.Steps(), SimulationTime.At(0), StepDuration.Of(1), chart: AreaCritterPassTests.Chart, start: new(10, 10));
        new AreaHeroCombatHost(new ReplanLive(loaded, Fight(loaded), grid)).EndTurnOfRefusedOrder();
        var round = loaded.QueryCombatRound()!;
        Assert.AreEqual((mode == RuleMode.Original ? 2 : 3, Wolf), (round.Turn, round.Actor), "one turn of the rebuilt round 1, or of the resumed round 2, ended");
    }

    // ARC-COMBAT-5524: a step taken at once has the admission, the charge and the evidence of a timed step, and no time.
    [TestMethod]
    public void A_step_at_once_stands_on_the_cell_facing_it_or_changes_nothing()
    {
        var grid = new AreaGridSession(AreaCritterPassTests.Steps(), SimulationTime.At(3), StepDuration.Of(1), chart: AreaCritterPassTests.Chart, start: new(10, 10));
        var charges = 0; string? refuse = null;
        grid.StepCharge = (key, _) => { charges++; Assert.AreEqual(grid.State.CommittedCell, key.From); return refuse; };
        var advance = grid.StepAtOnce(new(9, 10));
        Assert.IsNotNull(advance);
        Assert.AreEqual((new CellCoord(9, 10), NeighborDirection.XMinus, MovementPhase.Settled, SimulationTime.At(3)), (grid.State.CommittedCell, grid.State.Facing, grid.State.Phase, grid.State.Time));
        Assert.AreEqual((1, 1, 0), (charges, advance.AreaEvidence.Count, advance.Movement.Events.Count));
        Assert.AreEqual(new CellCoord(9, 10), advance.AreaEvidence[0].Key.To);
        Assert.IsNull(grid.StepAtOnce(new(5, 10)), "no neighbour");
        refuse = "NO";
        Assert.IsNull(grid.StepAtOnce(new(8, 10)));
        Assert.AreEqual((new CellCoord(9, 10), 2), (grid.State.CommittedCell, charges));
    }

    private static GridAdvance Steps(int count, MovementGait gait = MovementGait.Run)
    {
        var context = new CardinalTraversalContext("TEST_CONTEXT", 15, 2, 0, 0, false, false, CardinalTraversalActorState.OrdinaryGround, 0);
        var request = new AreaStepRequest("TEST_PROFILE", "e", 1, new(1, 1), new(2, 1), CardinalTraversalDirection.XPlus, context);
        var assessment = new AreaStepAssessment(request, new(AreaStepInputKind.Structural, "TEST_PROFILE", [], "e"), 1, CardinalTraversalCoverage.Supported,
            CardinalTraversalDisposition.Open, "TEST", null, [], [], portals: []);
        return new(null!, []) { AreaEvidence = [.. Enumerable.Repeat(new AreaGridStepEvidence(default!, assessment) { Gait = gait }, count)] };
    }

    // ARC-COMBAT-5395 (0x430FC0, AC1): the hero's run counter lives in the planned segment, a retarget counts one more step and hands the count on, and a new walk starts at 0.
    [TestMethod]
    public void The_hero_s_run_steps_count_per_segment_and_a_retarget_carries_the_count()
    {
        using var owner = Owner();
        var grid = new AreaGridSession(AreaCritterPassTests.Steps(), SimulationTime.At(0), StepDuration.Of(1), chart: AreaCritterPassTests.Chart, start: new(10, 10));
        var host = new AreaHeroCombatHost(new ReplanLive(owner, Fight(owner), grid));
        host.StartRunSegment(0);
        host.ObserveRunSteps(Steps(8));
        Assert.AreEqual((0, 0), (host.RunSteps, host.RunCharges), "out of combat mode nothing counts");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetCombatMode(owner.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime).Disposition);

        host.StartRunSegment(0);
        host.ObserveRunSteps(Steps(3, MovementGait.Walk));
        Assert.AreEqual(0, host.RunSteps, "a walk counts nothing");
        host.StartRunSegment(0);
        host.ObserveRunSteps(Steps(3));
        Assert.IsTrue(host.ChargeReplanStep(new(10, 10), true));
        Assert.AreEqual((4, 0), (host.RunSteps, host.RunCharges), "the retarget counts a step");
        host.StartRunSegment(host.RunSteps);
        host.ObserveRunSteps(Steps(1));
        Assert.AreEqual((0, 1), (host.RunSteps, host.RunCharges), "the first step of the new path is the fifth");
        Assert.AreEqual(1, owner.QueryHeroLife()!.Record.State.FatigueDamage);

        // A far walk follows the route whole: each 8 tiles are a segment, which starts from the walk's own count again.
        host.StartRunSegment(0);
        host.ObserveRunSteps(Steps(16));
        Assert.AreEqual((3, 3), (host.RunSteps, host.RunCharges));
        Assert.IsTrue(host.ChargeReplanStep(new(10, 10), false));
        Assert.AreEqual(3, host.RunSteps, "a walking hero's retarget counts nothing");

        // Fatigue-draining written on the hero (critter flags 2, 0x8): every run step charges.
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WriteObjectFlag(owner.Version, AiSchedulerRules.Pc, SessionObjectFlagField.Critter2, 0x8, true).Disposition);
        host.StartRunSegment(0);
        host.ObserveRunSteps(Steps(2));
        Assert.AreEqual((0, 5), (host.RunSteps, host.RunCharges));
    }

    [TestMethod]
    public void A_frame_stops_after_a_new_round_began_so_the_event_pump_runs_between_rounds()
    {
        using var owner = Owner();
        var world = Fight(owner);
        owner.StartCombatRound(owner.Version, world);
        AreaTurnBased.Step(owner, world, true);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.EndCombatTurn(owner.Version, SessionCombatant.Hero, world).Disposition, "E");
        Assert.AreEqual((2, Wolf), (owner.QueryCombatRound()!.Turn, owner.QueryCombatRound()!.Actor));

        // The hero spends everything, then the idle check passes the turn, the round ends and the next begins: the frame stops there.
        AreaTurnBased.Step(owner, world, true);
        while (owner.QueryCombatRound()!.ActionPoints > 0) AreaTurnBased.ChargeHero(owner, 1, world);
        var step = AreaTurnBased.Step(owner, world, true);
        Assert.AreEqual(1, step.Calls);
        Assert.IsTrue(step.Events.Any(e => e.Kind == SessionCombatEventKind.RoundBegan));
        Assert.AreEqual((3, Wolf), (owner.QueryCombatRound()!.Turn, owner.QueryCombatRound()!.Actor), "the wolf's new subturn waits for the next frame");

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaTurnBased.Step(owner, world, true, 0));
        Assert.AreEqual(1, AreaTurnBased.Step(owner, world, false, maxSubturns: 1).Calls, "the frame's bound");
    }

    [TestMethod]
    public void The_frame_calls_the_callback_for_an_idle_hero_without_points_and_the_event_pass_passes_the_turn()
    {
        // ARC-DEV-136 (MIG13 S5b, TL39): the hero's actions are no runs yet, so an idle hero with nothing significant playing stands for the free of its last slot: the frame calls the
        // animation callback, which asks for the turn-based event; the pass the event brings (the handler, 0x4B7150) passes the turn.
        using var owner = Owner();
        var world = Fight(owner);
        owner.StartCombatRound(owner.Version, world);
        AreaTurnBased.Step(owner, world, true);
        Assert.IsTrue(owner.QueryCombatRound()!.Actor.IsHero);

        var withPoints = AreaTurnBased.Frame(owner, world, heroIdle: true, null);
        Assert.AreEqual((0, 0L), (withPoints.Calls, owner.AnimationCallbacks), "an active hero with action points keeps its turn: the callback answers at once");
        Assert.IsNull(owner.QueryRealStep(SessionRealStep.TurnBasedStep));

        while (owner.QueryCombatRound()!.ActionPoints > 0) AreaTurnBased.ChargeHero(owner, 1, world);
        Assert.AreEqual(0, AreaTurnBased.Frame(owner, world, heroIdle: false, null).Calls, "a busy hero holds its turn and calls nothing");
        Assert.AreEqual(0L, owner.AnimationCallbacks);

        var frame = AreaTurnBased.Frame(owner, world, heroIdle: true, null);
        Assert.AreEqual(0, frame.Calls, "the frame passes nothing on");
        Assert.IsTrue(owner.QueryCombatRound()!.Actor.IsHero);
        Assert.AreEqual(1L, owner.AnimationCallbacks);
        Assert.IsNotNull(owner.QueryRealStep(SessionRealStep.TurnBasedStep), "the callback asked for the event");
        AreaTurnBased.Frame(owner, world, heroIdle: true, null);
        Assert.AreEqual(1L, owner.AnimationCallbacks, "one callback while its event is pending");

        // The event falls due: the frame step removes it from the real list and hands the pass out.
        Assert.IsTrue(owner.CancelRealStep(SessionRealStep.TurnBasedStep));
        var pass = AreaTurnBased.Step(owner, world, heroIdle: true);
        Assert.AreEqual(1, pass.Calls);
        Assert.AreEqual(Wolf, owner.QueryCombatRound()!.Actor, "the event's pass passed the turn on: the round ended and the next began");
        Assert.IsNull(owner.QueryRealStep(SessionRealStep.TurnBasedStep), "nothing stale is left pending");
    }

        [TestMethod]
    public void The_status_names_the_round_the_actor_and_the_points()
    {
        using var owner = Owner();
        var world = Fight(owner);
        Assert.AreEqual("turn-based: off", AreaTurnBased.Status(false, null, c => "x"));
        Assert.AreEqual("turn-based: on, no round", AreaTurnBased.Status(true, null, c => "x"));
        owner.StartCombatRound(owner.Version, world);
        Assert.AreEqual("turn-based: round 1, wolf's turn, AP 7 (1/2)", AreaTurnBased.Status(true, owner.QueryCombatRound(), c => "wolf"));
        Assert.AreEqual("", AreaTurnBased.Refusal(AreaHeroCharge.Paid));
        Assert.AreEqual("not the hero's turn", AreaTurnBased.Refusal(AreaHeroCharge.NotTheirTurn));
    }
}
