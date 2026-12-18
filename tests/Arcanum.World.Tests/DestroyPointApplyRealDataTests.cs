using Arcanum.Scripting.GlobalFlags;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-3918 opt-in check (DAT_ROOT = the game folder, ledger TZ90, TZ91): every installed destroy point (2) of a scenery or a container, which a script's destroy runs from inside its own run, is run on its map and applies whole, so none leaves its parent run
/// half applied. An NPC's script destroy with a point is refused by the host (no point runs); a transform's point of the three NPC scripts is run by <see cref="AreaBodyDecayDestroyScriptRealDataTests"/> (on the body). Numbers only.
/// </summary>
[TestClass]
public sealed class DestroyPointApplyRealDataTests
{
    private const int LocationField = 1, ScriptsField = 31, Flag2095 = 2126;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Every_installed_scenery_and_container_destroy_point_applies_whole()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        int Script(WorldObject o)
        {
            var scripts = o.Fields.GetValueOrDefault(ScriptsField);
            if (scripts is null && o.PrototypeNumber is { } n)
            {
                if (!prototypes.TryGetValue((int)n, out var proto)) prototypes[(int)n] = proto = catalog.ReadPrototype((int)n).Prototype;
                scripts = proto?.Fields.GetValueOrDefault(ScriptsField);
            }
            return scripts?.Elements.FirstOrDefault(e => e.Key == ScrPoint.Destroy && e.Words.Count == 3 && e.Words[2] > 0) is { } slot ? (int)slot.Words[2] : 0;
        }

        var ran = new List<(int Script, int Type, AreaScriptedUseOutcome Outcome, string? Detail)>();
        foreach (var name in new[] { "arcanum1-024-fixed", "ashbury-scienticians underground", "k'na tha" })
        {
            var map = catalog.Maps.Single(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            var placed = map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects)
                .Where(o => o.Type is CombatFieldReader.SceneryType or CombatFieldReader.ContainerType && Script(o) > 0).ToArray();
            foreach (var at in placed.Select(o => o.Fields[LocationField].Number!.Value).Select(l => new CellCoord((int)(l & 0xFFFFFFFF), (int)(l >> 32))).Distinct().ToArray())
            {
                var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
                    "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root,
                    "--area-map", map.Name, "--area-map-sector", $"{at.X >> 6},{at.Y >> 6}"]), default);
                Assert.IsNotNull(result.Area, $"{name}: the window does not load");
                var snapshot = result.Area.Snapshot;
                var build = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!);
                var carriers = snapshot.Objects.Where(r => r.WorldX == at.X && r.WorldY == at.Y && r.Type is CombatFieldReader.SceneryType or CombatFieldReader.ContainerType
                    && AreaUseScriptHost.LoadedSlot(r, ScrPoint.Destroy) is { Script: > 0 }).ToArray();
                Assert.IsTrue(carriers.Length > 0, $"{name}: no carrier row at {at.X},{at.Y}");
                // 2095 (a container) sets its lock state only while this global flag is set, so every carrier runs both without and with it.
                foreach (var (row, flag) in carriers.SelectMany(r => new[] { (r, false), (r, true) }))
                {
                    var runtime = snapshot.RuntimeMap;
                    using var session = ConversationSessionFixture.CreateWithHero(runtime);
                    if (flag)
                        Assert.AreEqual(GlobalFlagWriteDisposition.Applied, session.Flags.Write(new GlobalFlagWriteRequest(new GlobalFlagRequestId(Guid.NewGuid()), session.Flags.Version, new FlagId(Flag2095), true)).Disposition);
                    Assert.AreEqual(GameSessionFailure.None, new AreaInventoryHost([build.Map!], scripts: content).Attach(session));
                    var uses = new AreaUseScriptHost(session, runtime, snapshot.Objects, [build.Map!], content, new AreaScriptWorld(() => at, _ => false, _ => null, () => null, ArtExists: _ => true,
                        // Every portal and container of the map has its lock identity, as the viewer offers it to the open toggle.
                        Openable: obj => new AreaScriptOpenable(new(new(runtime), obj.Code), new SessionOpenableBaseline(OpenableKind.Portal, 0, 0, 0), null, 2)));
                    var run = uses.RunDestroyPoint(AreaUseScriptHost.EntityId(row), session.Rules.Scripts);
                    ran.Add((run.Run?.Script ?? 0, row.Type, run.Outcome, run.Detail));
                }
            }
        }
        foreach (var line in ran.GroupBy(r => (r.Script, r.Type, r.Outcome, r.Detail))) Console.WriteLine($"ARC-SCRIPT-3918 script={line.Key.Script} type={line.Key.Type} outcome={line.Key.Outcome} rows={line.Count()} detail={line.Key.Detail}");
        Assert.AreEqual(0, ran.Count(r => r.Outcome != AreaScriptedUseOutcome.NoTeleport), string.Join("; ", ran.Where(r => r.Outcome != AreaScriptedUseOutcome.NoTeleport).Select(r => $"{r.Script}: {r.Outcome} {r.Detail}")));
        // DPP1: the scenery and container carriers of the whole install, with two runs a row.
        CollectionAssert.AreEqual(new[] { (1194, 2), (1734, 2), (2092, 2), (2095, 2), (2403, 2), (2560, 32) }, ran.GroupBy(r => r.Script).OrderBy(g => g.Key).Select(g => (g.Key, g.Count())).ToArray());
    }
}
