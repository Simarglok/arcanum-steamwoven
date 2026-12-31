using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder; issue 6876, ledger RL8, RL16, RL17, CX9) in Caladon's sewers, a map loaded whole with more sectors than the cache holds: a companion knocked out and left behind has a heartbeat
/// again when he comes round and the group brings him to the hero, and when the hero comes back to him.
/// </summary>
[TestClass]
public sealed class QuestScenarioWokenCompanionRealDataTests
{
    private const string Sewers = "caladons sewers";
    private static readonly CellCoord Start = new(184, 110);

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, false)]
    public void A_companion_knocked_out_and_left_behind_has_a_heartbeat_again(RuleMode mode, bool wakes)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Sewers, Start);
        world.UseRules(mode);
        world.UseResidency();
        var friend = world.JoinLedNpc("") ?? throw new AssertFailedException("an NPC joins");
        world.StartAi();
        var (session, map) = (world.Session, new SessionMapId(world.MapNumber));
        SessionLifeTarget Life() => world.Combat.Build(session, world.MapNumber, friend).Combat!.Target;
        CellCoord At() => world.Ai.Tile(friend)!.Value;
        world.Frames(5);

        // He follows the hero into another sector than his recorded one and falls there.
        var fell = Open(cell => cell.X >> 6 != Start.X >> 6 && Far(cell, Start) is > 40 and < 100);
        Assert.IsTrue(world.Actions.Place(fell));
        world.Frames(40);
        Assert.IsTrue(Far(At(), fell) <= 8, $"he came along: {At()} hero {fell}");
        var lies = At();
        Assert.AreNotEqual(ResidentSector.Of(AreaCompanionPlacement.StandingCell(session, map, friend) ?? Start), ResidentSector.Of(lies), "the recorded cell is of another sector");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, Life(), new LifeDamage { Fatigue = 10_000 }).Disposition);

        // The hero goes on until the cache has dropped that sector.
        var away = Open(cell => Far(cell, lies) > 200);
        Assert.IsTrue(world.Actions.Place(away));
        foreach (var x in new[] { 0, 2, 4 }) foreach (var y in new[] { 2, 4 }) { world.PanView(new((x << 6) + 60, (y << 6) + 60)); world.Frames(2); }
        world.PanView(null);
        world.Frames(300);
        Assert.AreEqual(lies, At());
        Assert.AreEqual(false, world.SectorLoaded(lies));
        Assert.IsNull(session.QueryAiTick(friend), "no heartbeat in a sector that is not loaded");

        if (wakes)
            Assert.AreEqual(GameSessionDisposition.Changed, session.Heal(session.Version, Life(), new LifeHeal { Full = true, Fatigue = 1000 }).Disposition);
        else Assert.IsTrue(world.Actions.Place(fell));
        for (var frame = 0; frame < 200 && wakes && Far(At(), world.HeroCell) > 8; frame++) world.Frames(1);
        world.Frames(5);
        if (wakes) Assert.IsTrue(Far(At(), world.HeroCell) <= 8, $"the group stands him beside the hero: {At()}");
        else Assert.AreEqual(lies, At());
        Assert.AreEqual(true, world.SectorLoaded(At()));
        Assert.IsNotNull(session.QueryAiTick(friend), "his heartbeat goes on");
        world.Frames(440);
        Assert.IsNotNull(session.QueryAiTick(friend), "and lasts");

        // The nearest cell the hero can stand on that is asked for (every eighth cell of the map is tried).
        CellCoord Open(Func<CellCoord, bool> wanted)
        {
            var hero = world.HeroCell;
            for (var y = 4; y < 384; y += 8)
                for (var x = 4; x < 384; x += 8)
                    if (new CellCoord(x, y) is var cell && wanted(cell) && world.Chart.Contains(world.Chart.ToChart(new(x, y))) && world.Actions.Place(cell))
                    {
                        Assert.IsTrue(world.Actions.Place(hero));
                        return cell;
                    }
            throw new AssertFailedException("no open cell");
        }
    }

    private static int Far(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
}
