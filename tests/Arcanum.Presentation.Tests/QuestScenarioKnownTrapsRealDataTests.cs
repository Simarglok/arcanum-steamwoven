using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-WORLD-5470 scenario (<c>DAT_ROOT</c>, the game folder): the script trap device 15100 laid on the Crash Site across the hero's way, over the kit's world: the hero's walk goes round it, a free NPC's walk
/// does not, both rule modes, after a save and a load too; the drop map agrees. The installed trap objects carry the no-block flag, so a trap's tile is dear and never shut.
/// </summary>
[TestClass]
public sealed class QuestScenarioKnownTrapsRealDataTests
{
    private const int Device = 15100;
    private static readonly CellCoord CrashSite = new(92958, 82592);

    [TestMethod, TestCategory("RealData")]
    public void A_laid_trap_across_the_way()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, CrashSite);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        var (from, step) = QuestScenarioWallsBlockRealDataTests.OpenWay(world);
        CellCoord On(int n) => new(from.X + step.X * n, from.Y + step.Y * n);
        HashSet<CellCoord> Hero(CellCoord goal)
        {
            Assert.AreEqual(HeroRequestOutcome.Done, world.Actions.Requests.Apply(new WalkRequest(world.Chart.ToChart(new(goal.X, goal.Y)), false)).Outcome);
            var seen = new HashSet<CellCoord>();
            for (var i = 0; i < 1200 && world.HeroCell != goal; i++) { world.Frames(1); seen.Add(world.HeroCell); }
            Assert.AreEqual(goal, world.HeroCell);
            world.WaitUntil(() => world.Actions.Runs.WalkRun is null, 200);
            return seen;
        }
        Assert.IsTrue(world.Actions.Place(from));
        world.Frames(1);
        Assert.IsTrue(Hero(On(8)).Contains(On(4)), "the way is straight without a trap");
        Hero(from);

        world.ItemAim.PlaceTrapDeviceUse(world.Give(Device), null, new SpellLocation(checked((uint)On(4).X), checked((uint)On(4).Y)));
        Assert.AreEqual(SessionScriptTrapOutcome.Armed, world.ItemAim.LastScriptTrapUse?.Outcome);
        world.Frames(1);
        var npc = world.Session.QueryMapInventory(new(world.MapNumber))!.Holders.First(h => h.Kind == SessionHolderKind.Npc && !h.Dead && world.Ai.Tile(h.Entity) is not null
            && world.Session.QueryCompanion(h.Entity).Standing == Arcanum.Session.CompanionStanding.Free).Entity;
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            world.UseRules(mode);
            Assert.IsFalse(Hero(On(8)).Contains(On(4)), $"{mode}: the hero goes round its own trap");
            Hero(from);
            // Placed anew: its own routine may have led it away.
            world.Ai.PlaceTeleported(npc, On(1));
            var path = world.Ai.PlanPath(npc, new AiPathRequest(AiPathKind.ToTile, null, On(7), 0, false, false));
            Assert.IsTrue(path!.Steps.Contains(On(4)), $"{mode}: a free NPC does not know it: from {world.Ai.Tile(npc)} {string.Join(" ", path.Steps.Select(c => $"{c.X - from.X},{c.Y - from.Y}"))}");
        }
        Assert.IsFalse(Drop(Arcanum.Simulation.Items.DropOwner.PcSide).Contains(On(4)));
        Assert.IsTrue(Drop(Arcanum.Simulation.Items.DropOwner.Npc).Contains(On(4)));
        world.SaveAndLoad();
        world.StartAi();
        world.Frames(5);
        Assert.IsFalse(Hero(On(8)).Contains(On(4)), "after a load");

        CellCoord[] Drop(Arcanum.Simulation.Items.DropOwner who)
        {
            var map = world.DropMap();
            var path = map.Path(On(1), On(7), who);
            var cells = new List<CellCoord>();
            for (var (i, at) = (0, On(1)); i < path.Result; i++) cells.Add(at = map.Step(at, path.Rotations[i])!.Value);
            return [.. cells];
        }
    }

    [TestMethod, TestCategory("RealData")]
    public void The_trap_objects_of_the_mine_do_not_shut_their_tile_and_free_NPCs_know_them_from_the_start()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        const string mine = "bessietoonesmine-fixed";
        using var world = QuestWorld.Open(root, mine, QuestWorld.MapStart(root, mine));
        var traps = world.Area.Snapshot.Objects.Where(row => row.Type == 17).ToArray();
        Assert.AreEqual(6, traps.Length);
        foreach (var row in traps)
            Assert.AreNotEqual(0L, row.EffectiveFields.First(f => f.Slot == 18).Number!.Value & 0x400, $"prototype {row.PrototypeNumber}: no-block");
        var cells = traps.Select(row => new CellCoord((int)row.WorldX!.Value, (int)row.WorldY!.Value)).ToHashSet();
        var known = world.PcOverlay.KnownTraps();
        Assert.IsTrue(known.FreeNpc.SetEquals(cells), "a free NPC knows every trap");
        Assert.AreEqual(0, known.PcSide.Count, "the hero none before one is spotted");
    }
}
