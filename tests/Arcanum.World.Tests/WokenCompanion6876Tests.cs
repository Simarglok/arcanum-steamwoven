using Arcanum.Data.Area;
using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Residency;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Ledger RL8, RL16, RL17 and CX9 (0x4AD200, 0x4AD4D0, 0x441FC0; issue 6876): a follower whose tick found its sector out of the cache and caught nobody up has no next one; in a loaded sector again it gets the fold's tick,
/// also where the session's fold does not list it. Synthetic rows on a map of 8 × 8 sectors.
/// </summary>
[TestClass]
public sealed class WokenCompanion6876Tests
{
    private const int Map = AreaAiHostRebindTests.Map;
    private static readonly CellCoord Recorded = new(140, 10), Fell = new(210, 10), Hero = new(460, 460), Neighbour = new(340, 20);

    private sealed class Group(AreaAiNpc member) : IAreaAiFollowers
    {
        public CellCoord Cell = Fell;
        public IReadOnlyList<AreaAiNpc> Npcs { get; } = [member];
        public bool Step(string entity, CellCoord next, bool running, bool sneaking = false, bool passesCritters = false) => true;
        public void Face(string entity, CellCoord toward) { }
        public bool Jump(string entity, CellCoord cell) { Cell = cell; return true; }
    }

    private sealed class Scene : IDisposable
    {
        public required AreaAiHostRebindTests.Fixture F { get; init; }
        public required AreaAiHost Host { get; init; }
        public required Group Group { get; init; }
        private long _ms;
        public (long DeadlineMs, bool WakeUp)? Tick => F.Session.QueryAiTick(F.A);
        public void Dispose() => F.Dispose();
        public void Touch(CellCoord cell) => Assert.AreEqual(GameSessionFailure.None, F.Session.TouchSectors(F.Session.Version, new(Map), [cell]).Failure);

        public void Frame(long gameMs)
        {
            Assert.AreEqual(ClockMutationDisposition.Changed, F.Session.JumpClocks(F.Session.QueryClockSnapshot().Token, gameMs).Disposition);
            F.Session.ProcessEvents(Host);
            Host.Frame(_ms += 50);
        }
    }

    // The follower A lies unconscious in a sector other than the recorded one, far from the hero; only the hero's sector is loaded. B, of another sector, belongs to nobody.
    private static Scene Open(bool down = true, RuleMode mode = RuleMode.Steamwoven)
    {
        var f = AreaAiHostRebindTests.Open();
        Assert.AreNotEqual(GameSessionDisposition.Rejected, f.Session.SelectRules(mode));
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        if (down)
        {
            var life = f.Combat.Build(f.Session, Map, f.A).Combat!.Target;
            Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ApplyDamage(f.Session.Version, life, new LifeDamage { Fatigue = 10_000 }).Disposition);
        }
        var opened = AreaResidency.OpenWhole(f.Session, new(Map), new("test", new(MapResidentRowsStatus.Ready,
            [new(f.A, SessionResidentKind.Npc, Recorded), new(f.B, SessionResidentKind.Npc, Neighbour)], ""), new(8, 8)), null);
        Assert.AreEqual(ResidencyStatus.Open, opened!.Residency.Status, opened.Residency.Detail);
        var group = new Group(new(f.A, f.RowA, Recorded));
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [new(f.B, f.RowB, Neighbour)], withChart: true) with
        {
            HeroCell = () => Hero, Shared = AreaAiEmptyScene.Shared with { Followers = group, Companions = () => [(f.A, f.RowA.Key, group.Cell)] },
        });
        var scene = new Scene { F = f, Host = host, Group = group };
        scene.Touch(Hero);
        host.ScheduleTicks();
        Assert.IsNotNull(scene.Tick);
        return scene;
    }

    private static Scene Ended(RuleMode mode)
    {
        var scene = Open(mode: mode);
        for (var i = 0; i < 4; i++) scene.Frame(6_000);
        Assert.IsNull(scene.Tick, "unconscious in a sector that is not loaded: no next tick, as in the original");
        return scene;
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_follower_the_group_brings_to_the_hero_has_a_tick_again(RuleMode mode)
    {
        using var scene = Ended(mode);
        scene.Group.Cell = Hero; // the group's own catch-up, once he came round
        scene.Frame(1);
        Assert.IsTrue(scene.Tick is { WakeUp: true }, $"the fold's marked tick: {scene.Tick}");
        Assert.IsNull(scene.F.Session.QueryAiTick(scene.F.B), "one of a sector that is not loaded gets none");
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_follower_whose_sector_is_loaded_again_has_a_tick_though_another_cell_is_recorded(RuleMode mode)
    {
        using var scene = Ended(mode);
        scene.Touch(Fell);
        Assert.IsNull(scene.Tick, "the fold lists by the recorded cell");
        scene.Frame(1);
        Assert.IsTrue(scene.Tick is { WakeUp: true }, $"the fold's marked tick: {scene.Tick}");
        scene.Frame(10_000);
        Assert.IsNotNull(scene.Tick, "and it goes on, though he still lies there");
        Assert.IsNull(scene.F.Session.QueryAiTick(scene.F.B));
    }

    [TestMethod]
    public void A_follower_that_kept_its_tick_or_got_the_folds_keeps_it()
    {
        using var kept = Open();
        kept.Frame(1);
        var pending = kept.Tick;
        kept.Touch(Fell);
        kept.Frame(1);
        Assert.AreEqual(pending, kept.Tick, "his sector came back before the tick was due");

        using var folded = Ended(RuleMode.Steamwoven);
        folded.Group.Cell = Recorded;
        folded.Touch(Recorded);
        var fold = folded.Tick;
        Assert.IsNotNull(fold, "the fold lists one who lies in his recorded sector");
        folded.Host.Frame(1_000);
        Assert.AreEqual(fold, folded.Tick);
    }

    [TestMethod]
    public void A_dead_follower_gets_none()
    {
        using var scene = Ended(RuleMode.Steamwoven);
        var life = scene.F.Combat.Build(scene.F.Session, Map, scene.F.A).Combat!.Target;
        Assert.AreEqual(GameSessionDisposition.Changed, scene.F.Session.Kill(scene.F.Session.Version, life).Disposition);
        scene.Touch(Fell);
        scene.Frame(1);
        Assert.IsNull(scene.Tick);
    }
}
