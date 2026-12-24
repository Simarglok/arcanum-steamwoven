using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-RENDER-5551 (0x42FA50, goals 43 and 64, ledger WO9): a knockback cut half way leaves its line's last sample on the pushed NPC, through the interruptions the game's own steps make: a stun, a fall, a death, a round's
/// start and a starter of level 3 or more. A finished and a blocked push stand on the tile's centre. Invented rows, no original data.
/// </summary>
[TestClass]
public sealed class AreaKnockbackInterruptedTests
{
    private static readonly CellCoord Home = AreaAiRouteTests.NpcCell, Source = new(Home.X, Home.Y + 3);

    private sealed class Fixture : IDisposable
    {
        public AreaAiRouteTests.Scene Scene { get; }
        public AreaKnockbackHost Pushes { get; }
        public FrameStep Step { get; }
        public List<KnockbackFinished> Ends { get; } = [];
        public GameSessionOwner Session => Scene.Session;
        public string Npc => Scene.Npc;
        public AreaAiHost Host => Scene.Host;

        public Fixture(Func<CellCoord, bool>? wall = null, bool companion = false)
        {
            Scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)), wall: wall, companion: companion, led: companion);
            Pushes = new(Session, new AreaAiKnockbackBodies(() => Host), (_, end) => Ends.Add(end), Host.RunEndNodes);
            Host.KnockbackEnds = Pushes.EndNodes;
            Step = new FrameStep(Session, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => Host), null, null, () => Pushes) };
            Step.Register(new AreaAiFrameParticipant(() => Host));
        }

        public SessionLifeTarget Target => Scene.Combat!.Build(Session, Npc).Combat!.Target;

        /// <summary>Pushes the NPC and stops after <paramref name="ticks"/> ticks of the slide; the offset its line has there.</summary>
        public (int X, int Y) HalfWay(int ticks = 3)
        {
            Assert.IsTrue(Pushes.Start(Npc, Source));
            Run(() => Pushes.Active is not [{ } slide] || slide.Ticks >= ticks);
            var active = Pushes.Active.Single();
            Assert.AreEqual(ticks, active.Ticks);
            var offset = KnockbackRules.TileOffset(active.Flight!);
            Assert.AreNotEqual((0, 0), offset, "the case stops between two centres");
            Assert.AreEqual(active.Flight!.Tile, Host.Tile(Npc));
            return offset;
        }

        public void Run(Func<bool> done, int limit = 4000) { for (var i = 0; i < limit && !done(); i++) Step.AdvanceHost(1); Assert.IsTrue(done(), "in time"); }

        public (int X, int Y) Rest => Host.Movers.Of(Npc)!.Rest;
        public GoalType? Goal => Host.RunOf(Npc)?.Bottom.Goal;
        public void Dispose() => Session.Dispose();
    }

    private static void Hit(Fixture f, LifeDamage damage) => Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ApplyDamage(f.Session.Version, f.Target, damage).Disposition);

    private static void Interrupt(Fixture f, string how)
    {
        switch (how)
        {
            case "stun": Hit(f, new LifeDamage { HitPoints = 1, Effects = CriticalHitEffects.Stun }); break;
            case "knock-down": Hit(f, new LifeDamage { HitPoints = 1, Effects = CriticalHitEffects.Knockdown }); break;
            case "knock-out": Hit(f, new LifeDamage { Fatigue = 10_000 }); break;
            case "death": Hit(f, new LifeDamage { HitPoints = 10_000 }); break;
            case "script animation": Assert.AreEqual("started", f.Host.ScriptAnimate(f.Npc, 4)); break;
            case "round":
                var world = new AreaCombatWorld(AreaAiRouteTests.Map,
                    () => [new(SessionCombatant.Hero, AreaAiRouteTests.HeroCell, 0, null), new(SessionCombatant.Critter(f.Npc), Home, 0, null)], _ => new SessionCombatantFacts { Speed = 7, Life = new LifeFacts() });
                Assert.AreEqual(GameSessionDisposition.Changed, f.Session.StartCombatRound(f.Session.Version, world).Disposition);
                f.Host.ObserveRound();
                break;
            default: throw new ArgumentOutOfRangeException(nameof(how));
        }
    }

    [TestMethod]
    [DataRow("stun", GoalType.AnimateStunned)]
    [DataRow("knock-down", GoalType.KnockDown)]
    [DataRow("knock-out", GoalType.KnockDown)]
    [DataRow("death", GoalType.Dying)]
    [DataRow("script animation", GoalType.Animate)]
    [DataRow("round", null)]
    public void A_slide_cut_half_way_leaves_the_npc_at_its_lines_last_sample(string how, GoalType? next)
    {
        using var f = new Fixture();
        var offset = f.HalfWay();
        var tile = f.Host.Tile(f.Npc);
        Interrupt(f, how);
        f.Run(() => f.Pushes.Count == 0, 60);
        Assert.AreEqual((KnockbackOutcome.Interrupted, tile), (f.Ends.Single().Outcome, (CellCoord?)f.Ends[0].Tile));
        Assert.AreEqual((tile, offset), (f.Host.Tile(f.Npc), f.Rest));
        Assert.AreEqual(offset, f.Session.QueryNpcOffset(f.Npc), "saved with the place");
        Assert.AreEqual(next, f.Goal);
    }

    // The followers' own host keeps it (AreaCompanionTests.ACompanionKeepsTheOffsetOfAnInterruptedPush).
    [TestMethod]
    [DataRow("stun")]
    [DataRow("knock-down")]
    [DataRow("death")]
    public void A_companions_cut_slide_hands_its_followers_host_the_offset_once(string how)
    {
        using var f = new Fixture(companion: true);
        var offset = f.HalfWay();
        Interrupt(f, how);
        f.Run(() => f.Pushes.Count == 0, 60);
        Assert.AreEqual(KnockbackOutcome.Interrupted, f.Ends.Single().Outcome);
        Assert.AreEqual((f.Npc, offset), f.Scene.Walks.LeftOffCentre.Single());
    }

    [TestMethod]
    public void A_dead_npc_lies_where_the_slide_was_cut()
    {
        using var f = new Fixture();
        var offset = f.HalfWay();
        Interrupt(f, "death");
        f.Run(() => f.Goal is null);
        for (var i = 0; i < 100; i++) f.Step.AdvanceHost(50);
        Assert.AreEqual(offset, f.Rest, "dying has no end node that writes 0, 0 (WO7)");
        Assert.AreEqual(offset, f.Scene.Rebuild().ShooterOffset(f.Npc));
    }

    private static void Load(GameSessionOwner session, out GameSessionOwner loaded)
    {
        var decoded = GameSessionSnapshotCodec.TryDecode(GameSessionSnapshotCodec.Encode(session.Capture())).Snapshot ?? throw new AssertFailedException("the save decodes");
        loaded = GameSessionOwner.Restore(decoded, new(decoded.Identity, decoded.Clock.Profile, new OwnerEpoch(Guid.NewGuid()))).Owner!;
    }

    [TestMethod]
    public void A_save_keeps_the_offset_and_one_after_the_stun_keeps_the_centre()
    {
        using var f = new Fixture();
        var offset = f.HalfWay();
        Interrupt(f, "stun");
        f.Run(() => f.Pushes.Count == 0, 60);
        Load(f.Session, out var first);
        using (first) Assert.AreEqual(offset, first.QueryNpcOffset(f.Npc));
        Assert.AreEqual(offset, f.Scene.Rebuild().ShooterOffset(f.Npc));
        // The stun's end node writes 0, 0 (WO7).
        f.Run(() => f.Goal is null, 200_000);
        Assert.AreEqual((0, 0), f.Rest);
        Load(f.Session, out var second);
        using (second) Assert.AreEqual((0, 0), second.QueryNpcOffset(f.Npc));
        Assert.AreEqual((0, 0), f.Scene.Rebuild().ShooterOffset(f.Npc));
    }

    [TestMethod]
    public void A_walk_after_the_cut_slide_ends_on_the_centre()
    {
        using var f = new Fixture();
        f.HalfWay();
        Assert.AreNotEqual("started", f.Host.ScriptWalk(f.Npc, new(Home.X - 5, Home.Y), run: false), "a script's walk starts at level 2 and does not cut the slide");
        foreach (var step in f.Session.InterruptGoals(f.Npc, GoalInterruptRules.OrdinaryActions).Steps) f.Host.RunEndNodes(step.Ended!);
        Assert.AreNotEqual((0, 0), f.Rest);
        Assert.AreEqual("started", f.Host.OrderWalk(f.Npc, new(Home.X - 5, Home.Y)));
        f.Run(() => f.Goal is null, 20_000);
        Assert.AreEqual((0, 0), f.Rest);
        Assert.AreEqual((0, 0), f.Session.QueryNpcOffset(f.Npc));
    }

    [TestMethod]
    public void A_finished_and_a_blocked_push_leave_the_npc_on_the_centre()
    {
        using var free = new Fixture();
        Assert.IsTrue(free.Pushes.Start(free.Npc, Source));
        free.Run(() => free.Pushes.Count == 0);
        Assert.AreEqual((KnockbackOutcome.Exhausted, new CellCoord(Home.X, Home.Y - 4), (0, 0)), (free.Ends.Single().Outcome, free.Ends[0].Tile, free.Rest));
        using var blocked = new Fixture(cell => cell.Y == Home.Y - 3);
        Assert.IsTrue(blocked.Pushes.Start(blocked.Npc, Source));
        blocked.Run(() => blocked.Pushes.Count == 0);
        Assert.AreEqual((KnockbackOutcome.Blocked, new CellCoord(Home.X, Home.Y - 2), (0, 0)), (blocked.Ends.Single().Outcome, blocked.Ends[0].Tile, blocked.Rest));
        Assert.IsNull(free.Session.QueryNpcOffset(free.Npc), "no field for an NPC that never had an offset");
    }

    [TestMethod]
    public void A_second_push_goes_on_from_the_first_ones_offset()
    {
        using var f = new Fixture();
        var offset = f.HalfWay();
        var tile = f.Host.Tile(f.Npc)!.Value;
        Assert.IsTrue(f.Pushes.Start(f.Npc, new(tile.X + 3, tile.Y)));
        Assert.AreEqual((KnockbackOutcome.Interrupted, offset), (f.Ends.Single().Outcome, f.Rest));
        f.Run(() => f.Pushes.Count == 0);
        Assert.AreEqual((new CellCoord(tile.X - 4, tile.Y), offset), (f.Host.Tile(f.Npc)!.Value, f.Rest), "a whole push keeps the offset it began with");
    }

    // The offset is measured from the tile the line has under its point, so the body's own tile (0x4B9420) is that tile at every sample, in the eight directions.
    [TestMethod]
    public void At_every_sample_the_offset_lies_inside_the_tile_the_npc_stands_on()
    {
        for (var rotation = 0; rotation < 8; rotation++)
        {
            var goal = Enumerable.Range(0, 4).Aggregate(new CellCoord(50, 50), (at, _) => Arcanum.Simulation.Navigation.OriginalPathRequest.Neighbor(at, rotation));
            var flight = KnockbackRules.Line(new(50, 50), goal)!;
            while (flight.Next < flight.Samples.Count)
            {
                flight = ProjectileRules.Step(flight, _ => true).Flight!;
                var offset = KnockbackRules.TileOffset(flight);
                // A tile is 80 by 40 pixels; whole pixels go past its border by one at most.
                Assert.IsTrue(Math.Abs(offset.X) + 2 * Math.Abs(offset.Y) <= 42, $"rotation {rotation}, sample {flight.Next}, offset {offset}");
                Assert.AreEqual(flight.Tile, new AreaAiMover("oid:a", default, flight.Tile, flight.Tile, NeighborDirection.XPlus) { Rest = offset }.CellAt(0));
            }
            Assert.AreEqual((goal, (0, 0)), (flight.Tile, KnockbackRules.TileOffset(flight)));
        }
    }
}
