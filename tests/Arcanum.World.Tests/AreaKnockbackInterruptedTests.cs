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

        public Fixture(Func<CellCoord, bool>? wall = null, bool companion = false, RuleMode rules = RuleMode.Steamwoven, uint? art = null, Func<CellCoord?>? hero = null, bool ai = false, Func<string, int, AiAnimationClip?>? clips = null)
        {
            var row = AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1));
            if (art is { } rotated) row = row with { EffectiveFields = [.. row.EffectiveFields.Where(f => f.Slot != 0), AreaAiRouteTests.Field(0, rotated)] };
            // With the AI a second NPC stands where the push came from: another attacker.
            var other = AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)) with { Key = AreaAiRouteTests.Key(1), WorldX = Source.X, WorldY = Source.Y };
            Scene = AreaAiRouteTests.Open(row, second: ai ? other : null, adjust: clips is not null ? (_, scene) => scene with { AnimationClip = clips } : ai ? (GameSessionOwner _, AreaAiScene scene) => scene with { Npcs = [.. scene.Npcs, new(AreaAiRouteTests.Entity(1), other, Source)] } : null, hero: hero, rules: rules, wall: wall, companion: companion, led: companion, facts: ai ? _ => new SessionCombatantFacts { Speed = 7, Life = new LifeFacts() } : null);
            Pushes = new(Session, new AreaAiKnockbackBodies(() => Host), (_, end) => Ends.Add(end), Host.RunEndNodes);
            Host.KnockbackEnds = Pushes.EndNodes;
            Step = new FrameStep(Session, ai ? Host : AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => Host), null, null, () => Pushes) };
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

        public void Run(Func<bool> done, int limit = 4000) { for (var i = 0; i < limit && !done(); i++) Step.AdvanceHost(1); Assert.IsTrue(done(), $"in time: {Host.Tile(Npc)} {Goal} {Host.TraceOf(Npc)?.Step}"); }

        public (int X, int Y) Rest => Host.Movers.Of(Npc)!.Rest;
        public GoalType? Goal => Host.RunOf(Npc)?.Bottom.Goal;
        public void Dispose() => Session.Dispose();
    }

    private static void Hit(Fixture f, LifeDamage damage) => Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ApplyDamage(f.Session.Version, f.Target, damage).Disposition);

    private static AreaCombatWorld RoundWorld(Fixture f) => new AreaCombatWorld(AreaAiRouteTests.Map, () => [new(SessionCombatant.Hero, AreaAiRouteTests.HeroCell, 0, null), new(SessionCombatant.Critter(f.Npc), f.Host.Tile(f.Npc)!.Value, 0, null)], _ => new SessionCombatantFacts { Speed = 7, Life = new LifeFacts() });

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
                var world = RoundWorld(f);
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

    // Ledger R5781-1: a push has no art of its own, so a death in the slide plays the kill's animation from its first frame, unless the pushed NPC shows its fall.
    [TestMethod]
    [DataRow(false, 18, 4)]
    [DataRow(true, 7, 11)]
    public void A_death_in_the_slide_plays_the_kills_animation_and_keeps_a_fall(bool falling, int animation, int last)
    {
        using var f = new Fixture(clips: (_, shown) => new(shown == 7 ? 12 : 5, 10));
        if (falling)
        {
            Interrupt(f, "knock-down");
            f.Run(() => f.Host.ArtOf(f.Npc) is (7, 3));
        }
        f.HalfWay();
        Assert.AreEqual(falling ? (7, 3) : null, f.Host.ArtOf(f.Npc), "the slide does not go on with the fall");
        Interrupt(f, "death");
        var frames = new SortedSet<int>();
        f.Run(() => { if (f.Host.ArtOf(f.Npc) is { } art && art.Animation == animation) frames.Add(art.Frame); return f.Goal is null; });
        Assert.AreEqual((animation, last), f.Host.ArtOf(f.Npc));
        CollectionAssert.AreEqual(falling ? new[] { 3, 11 } : [0, 1, 2, 3, 4], frames.ToArray());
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

    // Rotation 6 (+X -Y), half away from an attacker south (+Y) of the NPC: the way opposite to it leads diagonally back toward the attacker.
    private const uint FacesHalfAway = 0x20000000 | 6 << 11, FacesAway = 0x20000000 | 7 << 11;

    // Two ways to a flight off the centre. Real time: the slide of an NPC that surrendered to the hero is cut by its reaction to another critter's attack, which starts the flight at once (0x434980, level 3; an AI pass
    // would stop at the busy gate). Round: a round's start cuts the slide, and the frightened NPC flees in its own subturn. The tile the slide ended on and the path of the first move away.
    private static (CellCoord From, CellCoord[] Path) FleesOffCentre(Fixture f, bool round)
    {
        f.HalfWay();
        if (round)
        {
            Interrupt(f, "round");
            Assert.IsTrue(f.Host.SpellFlee(f.Npc, AreaAiRouteTests.Entity(1)), f.Host.TraceOf(f.Npc)?.Setter);
        }
        else
        {
            f.Session.SetDangerState(f.Session.Version, new SessionDangerRequest { Entity = f.Npc, State = DangerState.Surrender, Target = SessionCombatant.Hero });
            Assert.AreEqual(DangerState.Surrender, f.Session.QueryDanger(f.Npc).State);
            f.Host.SpellAttacked(AreaAiRouteTests.Entity(1), f.Npc);
        }
        f.Run(() =>
        {
            if (round) AreaTurnBased.Step(f.Session, RoundWorld(f), heroIdle: true, f.Host);
            return f.Host.FastMoves > 0 || f.Host.RunOf(f.Npc) is { Frames.Length: > 2 } run && run.Bottom.Goal == GoalType.Flee;
        });
        Assert.AreEqual((KnockbackOutcome.Interrupted, round), (f.Ends.Single().Outcome, f.Session.QueryCombatRound() is not null));
        return (f.Ends[0].Tile, [.. f.Host.RunOf(f.Npc)?.Top.Path ?? []]);
    }

    // ARC-RENDER-5552 (0x426A80, ledger WO11, WO12): a push cut by the flight itself (its starter interrupts at level 3) or by a round's start leaves the NPC off its tile's centre when it flees.
    [TestMethod]
    [DataRow(RuleMode.Original, false, FacesHalfAway, true)]
    [DataRow(RuleMode.Original, false, FacesAway, false)]
    [DataRow(RuleMode.Steamwoven, false, FacesHalfAway, false)]
    [DataRow(RuleMode.Steamwoven, true, FacesHalfAway, false)]
    [DataRow(RuleMode.Steamwoven, false, FacesAway, false)]
    public void A_flight_after_a_cut_push_steps_opposite_the_facing_first_under_Original_only(RuleMode rules, bool round, uint art, bool back)
    {
        using var f = new Fixture(rules: rules, art: art, ai: true);
        var (from, path) = FleesOffCentre(f, round);
        CellCoord first = back ? new(from.X - 1, from.Y + 1) : new(from.X, from.Y - 1);
        CollectionAssert.AreEqual(Enumerable.Range(0, path.Length).Select(i => new CellCoord(first.X, first.Y - i)).ToArray(), path);
        Assert.IsTrue(path.Length > 2);
        // ARC-COMBAT-5628: it never fought, so in its own turn of a round it covers the row of that path at once.
        f.Run(() => round ? f.Host.Tile(f.Npc) != from : f.Host.Tile(f.Npc) == first, 2_000);
        if (round) Assert.IsTrue(Array.IndexOf(path, f.Host.Tile(f.Npc)!.Value) > 0, $"{from} -> {f.Host.Tile(f.Npc)}");
        f.Run(() => f.Rest == (0, 0), 20_000);
    }

    // ARC-COMBAT-5628: in its own turn of a round the same flight is one jump in Original, so its run is over with it: the first tile opposite the facing, then straight away from the source.
    [TestMethod]
    public void A_flight_off_the_centre_is_one_jump_in_a_round_under_Original()
    {
        using var f = new Fixture(rules: RuleMode.Original, art: FacesHalfAway, ai: true);
        var (from, _) = FleesOffCentre(f, round: true);
        var fled = f.Host.Tile(f.Npc)!.Value;
        Assert.AreEqual((1, from.X - 1, (0, 0)), (f.Host.FastMoves, fled.X, f.Rest));
        Assert.IsTrue(fled.Y < from.Y, $"{from} -> {fled}");
    }

    // The blocked tile ends the start of the flight (2 action points in a round, EX20) on the tile's centre; the NPC, surrendered by then, flees from the next attack along the plain path.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_wall_behind_the_flight_ends_its_start_and_the_next_one_flees_plainly(bool round)
    {
        using var f = new Fixture(cell => cell.X == Home.X - 1, rules: RuleMode.Original, art: FacesHalfAway, ai: true);
        var points = 0;
        var (from, path) = FleesOffCentre(f, round);
        Assert.AreEqual(new CellCoord(from.X - 1, from.Y + 1), path[0]);
        if (round) points = f.Session.QueryCombatRound()!.ActionPoints;
        f.Run(() => f.Goal is null || f.Rest == (0, 0), 2_000);
        Assert.AreEqual((from, (0, 0)), (f.Host.Tile(f.Npc)!.Value, f.Rest));
        if (round) Assert.AreEqual(points - 2, f.Session.QueryCombatRound()!.ActionPoints);
        Assert.AreEqual(DangerState.Surrender, f.Session.QueryDanger(f.Npc).State, "it surrendered as the flight began, so it stands until it is attacked again");
        f.Host.SpellAttacked(AreaAiRouteTests.Entity(1), f.Npc);
        f.Run(() =>
        {
            if (round) AreaTurnBased.Step(f.Session, RoundWorld(f), heroIdle: true, f.Host);
            return f.Host.Tile(f.Npc) != from;
        }, 20_000);
        // ARC-COMBAT-5628: it never fought, so in its own turn of a round it covers its row at once.
        var fled = f.Host.Tile(f.Npc)!.Value;
        Assert.IsTrue(fled.X == from.X && (round ? fled.Y < from.Y - 1 : fled.Y == from.Y - 1), $"{from} -> {fled}");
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
