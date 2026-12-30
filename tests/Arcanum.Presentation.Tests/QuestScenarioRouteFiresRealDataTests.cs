using Arcanum.Data.Audio;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder) for the fire in a route (ledger R5779-1 to R5779-11): the installed Wall of Fire (21) raised across the hero's way on the Crash Site, over the kit's world, in both rule
/// modes, after a save and a load too: the hero and an NPC go round it, with 45 % fire resistance they walk through it, and one raised on a walk under way is walked through.
/// </summary>
[TestClass]
public sealed class QuestScenarioRouteFiresRealDataTests
{
    private const int WallOfFire = 21, FirePiece = 4051, FireResistance = 1;
    private static readonly CellCoord CrashSite = new(92958, 82592);

    // The kit shows no scenery and so steps no loop: here the host the viewer has steps the burning pieces, before the kit's own router.
    private sealed class Burning(AreaSceneryHost host, IGoalStepHost kit) : IGoalStepHost
    {
        public void GoalStepClosed() => kit.GoalStepClosed();
        public SessionGoalStepAnswer StepGoal(GoalRun run, FrameClocks clocks) => AiExecutorRules.IsSceneryRunGoal(run.Bottom.Goal) ? host.StepGoal(run, clocks) : kit.StepGoal(run, clocks);
    }

    [TestMethod, TestCategory("RealData")]
    public void A_wall_of_fire_across_the_way()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var flags = Prototype(root);
        Assert.AreNotEqual(0u, flags.Scenery & AreaSceneryAnimation.BurningFlag, "the installed piece burns");
        Assert.AreNotEqual(0u, flags.Object & 0x400, "and holds no way shut");
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, CrashSite);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        var map = new SessionMapId(world.MapNumber);
        var host = Host();
        AreaSceneryHost Host()
        {
            var made = new AreaSceneryHost(world.Session, AreaSceneryAnimation.Create(world.Area.Plan, []), () => world.HeroCell);
            world.Driver.Frame.GoalSteps = new Burning(made, world.Driver.Frame.GoalSteps!);
            return made;
        }
        SessionCreatedObject[] Pieces() => [.. world.Session.QueryCreatedObjects(map).Where(o => o.Prototype == FirePiece)];
        void Light() { foreach (var piece in Pieces()) if (!host.Owns(piece.Entity)) Assert.IsTrue(host.AddCreated(piece.Entity, piece.Cell, 8, 8, flags.Object, flags.Scenery, piece.SpellFlags, piece.Summoner)); }
        int Raise(CellCoord tile)
        {
            var caster = world.SpellCaster;
            var record = world.SpellRecords[WallOfFire];
            var started = world.Session.StartSpellRun(world.Session.Version, new(new(WallOfFire, caster.Facts(SessionSpellCaster.Hero)!, null, null, new((uint)tile.X, (uint)tile.Y)), Free: true), record.Run, caster.InvocationWorld(), world.Session.SpellRolls);
            Assert.AreEqual(GameSessionDisposition.Changed, caster.Act(new(SessionSpellRunActionKind.Begin, started.Creation!.Run!.Id)).Disposition);
            Light();
            return started.Creation.Run.Id;
        }
        void End(int run)
        {
            foreach (var piece in Pieces()) host.RemoveCreated(piece.Entity);
            world.SpellCaster.Act(new(SessionSpellRunActionKind.Interrupt, run));
            world.Frames(3);
            Assert.AreEqual(0, Pieces().Length);
        }
        HashSet<CellCoord> Hero(CellCoord goal, Action? each = null)
        {
            Assert.AreEqual(HeroRequestOutcome.Done, world.Actions.Requests.Apply(new WalkRequest(world.Chart.ToChart(new(goal.X, goal.Y)), false)).Outcome);
            var seen = new HashSet<CellCoord>();
            for (var i = 0; i < 1200 && world.HeroCell != goal; i++)
            {
                world.Frames(1);
                seen.Add(world.HeroCell);
                each?.Invoke();
                // ARC-GPAD-6705: the camp's fight puts the hero into combat mode, where living critters hold its way, as in the client: an attacker in front of it ends the walk, and the player clicks again.
                if (world.HeroCell != goal && world.Actions.Runs.WalkRun is null && world.Session.QueryCombatMode(SessionCombatant.Hero))
                    world.Actions.Requests.Apply(new WalkRequest(world.Chart.ToChart(new(goal.X, goal.Y)), false));
            }
            Assert.AreEqual(goal, world.HeroCell);
            world.WaitUntil(() => world.Actions.Runs.WalkRun is null, 200);
            return seen;
        }
        IEnumerable<string> Free() => world.Session.QueryMapInventory(map)!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && world.Ai.Tile(h.Entity) is not null
            && world.Session.QueryCompanion(h.Entity).Standing == Arcanum.Session.CompanionStanding.Free).Select(h => h.Entity);
        void Resist(int value) => Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.WriteHeroResistance(world.Session.Version, FireResistance, value).Disposition);
        var (from, step) = QuestScenarioWallsBlockRealDataTests.OpenWay(world);
        CellCoord On(int n) => new(from.X + step.X * n, from.Y + step.Y * n);
        bool Touches(IEnumerable<CellCoord> cells) => cells.Any(c => Pieces().Any(p => p.Cell == c));
        Assert.IsTrue(world.Actions.Place(from));
        world.Frames(1);
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            world.UseRules(mode);
            var run = Raise(On(4));
            world.Frames(2);
            Assert.IsTrue(Pieces().Length >= 3 && Pieces().Any(p => p.Cell == On(4)), "the wall stands across the way");
            Assert.IsFalse(Touches(Hero(On(8))), $"{mode}: the hero goes round");
            Hero(from);
            Resist(45);
            Assert.IsTrue(Touches(Hero(On(8))), $"{mode}: with 45 % fire resistance it walks through");
            Resist(0);
            Hero(from);
            // Placed anew for each plan: its own routine may have led it away.
            // A living NPC that can be stood at the wall now (the fights of the camp take some of them).
            var said = new List<string>();
            var npc = Free().FirstOrDefault(id => { said.Add(world.Ai.PlaceTeleported(id, On(1))); return world.Ai.Tile(id) == On(1); });
            Assert.IsNotNull(npc, string.Join("; ", said));
            var planned = "";
            bool Npc()
            {
                Assert.AreEqual(On(1), world.Ai.Tile(npc));
                var steps = world.Ai.PlanPath(npc, new AiPathRequest(AiPathKind.ToTile, null, On(7), 0, false, false))!.Steps;
                var build = world.Combat.Build(world.Session, npc).Combat;
                planned = $"{npc} resists {build?.Combatant(world.Session.QueryLife(build.Target).View!.Status, build.Loaded, world.Session.Rules.Combat).Resistances.Fire} at {world.Ai.Tile(npc)} by {string.Join(" ", steps.Select(c => $"{c.X - from.X},{c.Y - from.Y}"))} pieces {string.Join(" ", Pieces().Select(p => $"{p.Cell.X - from.X},{p.Cell.Y - from.Y}"))}";
                return Touches(steps);
            }
            Assert.IsFalse(Npc(), $"{mode}: an NPC goes round: {planned}");
            Assert.AreEqual(GameSessionDisposition.Changed, world.Session.WriteCritterResistance(world.Session.Version, map, npc, FireResistance, 45).Disposition);
            Assert.IsTrue(Npc(), $"{mode}: an NPC that fire hardly hurts walks through: {planned}");
            Assert.AreEqual(GameSessionDisposition.Changed, world.Session.WriteCritterResistance(world.Session.Version, map, npc, FireResistance, 0).Disposition);
            world.Ai.PlaceTeleported(npc, new(from.X + step.X * 8 + step.Y * 4, from.Y + step.Y * 8 + step.X * 4));
            End(run);
            var late = -1;
            var seen = Hero(On(8), () => { if (late < 0 && world.HeroCell == On(1)) late = Raise(On(4)); });
            Assert.IsTrue(late >= 0 && Touches(seen), $"{mode}: a segment planned before the fire is walked through it");
            Hero(from);
            End(late);
        }
        Raise(On(4));
        world.Frames(2);
        world.SaveAndLoad();
        world.StartAi();
        host = Host();
        Light();
        world.Frames(5);
        Assert.IsFalse(Touches(Hero(On(8))), "after a load");
    }

    private static (uint Object, uint Scenery) Prototype(string root)
    {
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var fields = ObjectSoundReader.ReadPrototype(ContentPrototypes.Open(stack).Read, FirePiece).Fields!;
        return (fields.Flags, fields.SceneryFlags);
    }

    /// <summary>The burning sceneries (scenery flag 0x10) of every map's sector files, and how many of them hold their tile open (no-block): where a route can meet a fire in the installed game without a spell.</summary>
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_burning_sceneries_of_the_installed_maps()
    {
        const int Scenery = 3, ObjectFlags = 18, SceneryFlags = 36;
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        uint Number(WorldObject row, int slot)
        {
            if (row.Fields.TryGetValue(slot, out var own)) return unchecked((uint)(own.Number ?? 0));
            if (row.PrototypeNumber is not { } number) return 0;
            if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
            return prototype?.Fields.TryGetValue(slot, out var value) == true ? unchecked((uint)(value.Number ?? 0)) : 0;
        }
        int burning = 0, open = 0;
        var maps = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var map in catalog.Maps)
            foreach (var coordinate in map.SectorFiles)
                foreach (var row in catalog.ReadSector(map, coordinate).Sector?.Objects.Where(o => o.Type == Scenery) ?? [])
                {
                    if ((Number(row, SceneryFlags) & AreaSceneryAnimation.BurningFlag) == 0) continue;
                    burning++;
                    if ((Number(row, ObjectFlags) & 0x400) == 0) continue;
                    open++;
                    maps[map.Name] = maps.GetValueOrDefault(map.Name) + 1;
                }
        Console.WriteLine($"burning sceneries {burning}, no-block {open}: {string.Join(" ", maps.Select(m => $"{m.Key}={m.Value}"))}");
        Assert.AreEqual((125, 85), (burning, open));
    }
}
