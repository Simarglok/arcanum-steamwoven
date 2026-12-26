using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-AI-2113 opt-in (<c>DAT_ROOT</c>): where the installed whole maps put a guard (social class 5) or a notify NPC within the witness square (10 tiles) of a portal, container or scenery. Numbers only.</summary>
[TestClass]
public sealed class GuardWitnessCensusRealDataTests
{
    /// <summary>The pinned result of the installed 1.0.7.4 data (2026-12-21): the maps that hold a guard or an object near one, the guards (social class 5), the sceneries within the square of a guard, the containers and portals within it of a guard or of their notify NPC, and of those the ones that name a notify NPC.</summary>
    private const int Maps = 18, Guards = 118, SceneryNear = 639, ContainersNear = 74, ContainersNotify = 49, PortalsNear = 98, PortalsNotify = 47;
    /// <summary>The map the <c>guard-witness</c> smoke stage runs on: it holds a guard within the square of a container or portal.</summary>
    private const string SmokeMap = "tarant-city hall downstairs";

    [TestMethod, TestCategory("RealData")]
    public void Census_of_guards_and_notify_npcs_beside_objects()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        long? Num(AreaObjectRecord o, int slot) => o.EffectiveFields.FirstOrDefault(f => f.Slot == slot && f.Presence == AreaPresence.Value)?.Number;
        int maps = 0, guardsAll = 0, sceneryAll = 0, contAll = 0, contNotifyAll = 0, portAll = 0, portNotifyAll = 0;
        var smokeMapHasGuardAndObject = false;
        foreach (var map in catalog.Maps)
        {
            if (map.SectorFiles.Count > AreaMapPlans.MaxSectorFiles) continue;
            var created = AreaMapPlans.Create(stack, catalog, map.Name, data: null);
            if (created.Status != AreaMapPlanStatus.Ready) continue;
            using var owner = created.Plan!.Open();
            var snap = owner.LoadStrict();
            var npcs = snap.Objects.Where(o => o.Type == 16 && o.WorldX is not null).ToList();
            var guards = npcs.Where(n => Num(n, 85) == 5).ToList();
            int scen = 0, cont = 0, port = 0, contNotify = 0, portNotify = 0;
            foreach (var o in snap.Objects.Where(o => o.Type is 1 or 2 or 3 && o.WorldX is not null))
            {
                bool Near(Func<AreaObjectRecord, bool> pick) => npcs.Any(n => pick(n) && Math.Abs(n.WorldX!.Value - o.WorldX!.Value) <= 10 && Math.Abs(n.WorldY!.Value - o.WorldY!.Value) <= 10);
                if (o.Type == 3) { if (Near(n => Num(n, 85) == 5)) scen++; continue; }
                var notify = Num(o, o.Type == 1 ? 39 : 42) ?? 0;
                bool hit = Near(n => Num(n, 85) == 5 || notify != 0 && Num(n, 21) == notify);
                if (o.Type == 1 && hit) { port++; if (notify != 0) portNotify++; }
                if (o.Type == 2 && hit) { cont++; if (notify != 0) contNotify++; }
            }
            if (guards.Count > 0 || scen + cont + port > 0)
            {
                maps++; guardsAll += guards.Count; sceneryAll += scen; contAll += cont; contNotifyAll += contNotify; portAll += port; portNotifyAll += portNotify;
                if (map.Name == SmokeMap) smokeMapHasGuardAndObject = guards.Count > 0 && cont + port > 0;
                Console.WriteLine($"ARC-AI-2113 census map={map.Name} guards={guards.Count} scenery-near={scen} container-near={cont}(notify {contNotify}) portal-near={port}(notify {portNotify})");
            }
        }
        Assert.AreEqual((Maps, Guards, SceneryNear, ContainersNear, ContainersNotify, PortalsNear, PortalsNotify), (maps, guardsAll, sceneryAll, contAll, contNotifyAll, portAll, portNotifyAll), "the installed data's guards beside objects changed");
        Assert.IsTrue(smokeMapHasGuardAndObject, "the guard-witness smoke map holds a guard beside a container or portal");
    }
}
