using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Data.Maps;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4203 opt-in check (DAT_ROOT = the game folder, ledger BD8): the installed NPC destroy scripts (point 2: 1807 on the main map, 1257 in the Pit, 2687 on the four Wheel Clan rows) are loaded from their
/// maps and run by the body's decay event. Numbers only.
/// </summary>
[TestClass]
public sealed class AreaBodyDecayDestroyScriptRealDataTests
{
    private const int ScriptsField = 31, LocationField = 1;

    private sealed class World(CellCoord cell, AreaUseScriptHost uses) : ISessionBodyWorld
    {
        public List<AreaScriptedUse> Runs { get; } = [];
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => new() { HitPointPoints = 10, FatiguePoints = 10 };
        public CellCoord? BodyCell(SessionMapId map, string entity) => cell;
        public bool BodyMayDestroy(SessionMapId map, string entity)
        {
            var allowed = uses.DestroyPointAllows(entity);
            Runs.AddRange(uses.TakeDestroyPointRuns());
            return allowed;
        }
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_destroy_scripts_run_when_the_bodies_decay()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var destinations = InteriorLoads.Load(root, "crematorium-lev 1")!.Destinations!;
        var seen = new List<(int Script, ScrOutcome Outcome, SessionBodyDecayOutcome Fate)>();
        foreach (var name in new[] { "arcanum1-024-fixed", "the pit-fixed", "wheel clan" })
        {
            var map = catalog.Maps.Single(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            var runtime = destinations.Single(d => d.Value.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Key;
            static int ScriptOf(WorldObject o) => o.Type == 16 && o.Fields.TryGetValue(ScriptsField, out var s) && s.Elements.FirstOrDefault(e => e.Key == ScrPoint.Destroy && e.Words.Count == 3) is { Words.Count: 3 } e ? (int)e.Words[2] : 0;
            foreach (var placed in catalog.ReadMobiles(map).Objects.Where(o => ScriptOf(o) > 0).ToArray())
            {
                var location = placed.Fields[LocationField].Number!.Value;
                var at = new CellCoord((int)(location & 0xFFFFFFFF), (int)(location >> 32));
                var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
                    "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", map.Name]);
                var load = new AreaMapRecords(launch, near: name == "arcanum1-024-fixed" ? _ => at : null).Load(runtime, CancellationToken.None);
                Assert.IsNotNull(load.Map, load.Detail);
                var held = load.Map.Seed.Holders.First(h => load.Map.Row(h.Entity) is { Type: 16 } row && row.WorldX == at.X && row.WorldY == at.Y
                    && AreaUseScriptHost.LoadedSlot(row, ScrPoint.Destroy) is { Script: > 0 });
                var record = load.Map.Row(held.Entity)!;
                using var session = ConversationSessionFixture.CreateWithHero(runtime);
                Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(runtime), load.Map.Seed).Disposition);
                var uses = new AreaUseScriptHost(session, runtime, [record], [], content, new AreaScriptWorld(() => at, _ => false, _ => null, () => null, CritterCell: _ => at));
                var world = new World(at, uses);
                var facts = world.CritterFacts(new(runtime), held.Entity)!;
                Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Critter(held.Entity, facts, LifeState.Unharmed)).Disposition);
                Assert.AreEqual(ClockMutationDisposition.Changed,
                    session.AdvanceGameTime(session.QueryClockSnapshot().Token, BloodPoolRules.CritterDecayDelayMs, ClockAdvanceReason.OrdinaryAdvance).Disposition);
                var fired = session.ProcessEvents(world).BodyDecays.Single();
                var ran = world.Runs.Single();
                Console.WriteLine($"ARC-SCRIPT-4203 map={name} script={ran.Run?.Script} outcome={ran.Outcome} run={ran.Run?.Outcome} decay={fired.Outcome} dropped={fired.Dropped} detail={ran.Detail}");
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
                seen.Add((ran.Run!.Script!.Value, ran.Run.Outcome, fired.Outcome));
                Assert.AreEqual(AreaUseScriptHost.DyingStops(ran) ? SessionBodyDecayOutcome.Kept : SessionBodyDecayOutcome.Removed, fired.Outcome);
                Assert.AreEqual(fired.Outcome == SessionBodyDecayOutcome.Removed, AreaUseScriptHost.Destroyed(session, runtime, held.Entity));
            }
        }
        CollectionAssert.AreEqual(new[] { 1807, 1257, 2687, 2687, 2687, 2687 }, seen.Select(s => s.Script).ToArray());
    }
}
