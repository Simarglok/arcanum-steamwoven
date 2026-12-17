using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World.Tests;

namespace Arcanum.Presentation.Tests;

// ARC-SCRIPT-4027 (ledger IV98-IV100) opt-in (DAT_ROOT): the hero's first take of an installed container item whose insert-item script gives its container a new art number, with the world the viewer gives the
// script host: the module's art index and the shown map's containers (AreaObjectTargets.ContainerScriptOpenable). 8075 of the Panarii temple (2994) and the two items beside it, and 15085 on the main map (1191),
// whose container is drawn with a scenery art.
[TestClass]
public sealed class AreaContainerArtTakeOriginalTests
{
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    [DataRow(8075, 2994, "caladon-panarrii temple", 84L, 86L, 0x707001c0u, 0x706001c0u)]
    [DataRow(15085, 2992, "caladon-panarrii temple", 86L, 86L, 0x706801c0u, 0x706001c0u)]
    [DataRow(15085, 2993, "caladon-panarrii temple", 88L, 86L, 0x707801c0u, 0x706001c0u)]
    [DataRow(15085, 1191, "arcanum1-024-fixed", 62021L, 65648L, 0x42500340u, 0x42480340u)]
    public void The_first_take_of_a_placed_container_item_gives_the_container_its_new_art_closed(int prototype, int script, string name, long x, long y, uint before, uint after)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in container-art take check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", module, "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
            "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", name, "--area-map-sector", $"{x >> 6},{y >> 6}"]), default);
        var snapshot = result.Area!.Snapshot;
        var map = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!).Map!;
        using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
        var inventory = new AreaInventoryHost([map], scripts: content) { EffectRules = AreaInsertDestroyOriginalTests.InstalledEffects(root) };
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        using var stack = ContentStack.Open(AreaContentRoot.Discover(module).Plan!).Stack!;
        using var art = new AreaExtraArt(stack);
        int Frames(AreaObjectRecord row) => snapshot.Visuals.FirstOrDefault(v => v.Key.Layer == AreaLayerKind.Body && v.Key.Object == row.Key)?.FrameCount ?? 0;
        var shown = new AreaUseScriptHost(session, map.RuntimeMap, snapshot.Objects, [map], content,
            new AreaScriptWorld(() => new Arcanum.Simulation.Movement.CellCoord((int)x, (int)y + 1), _ => false, _ => null, () => null, ArtExists: art.Exists,
                Openable: obj => AreaObjectTargets.ContainerScriptOpenable(obj.Map, snapshot.Objects, obj.Code, Frames)));
        inventory.ShownScripts = () => shown;

        var item = map.Seed.Items.Single(candidate => candidate.Facts.Kind.Prototype == prototype
            && snapshot.Objects.Single(o => AreaUseScriptHost.EntityId(o) == candidate.Entity) is var placed && AreaUseScriptHost.LoadedSlot(placed, SessionScriptPoint.InsertItem)?.Script == script);
        var holder = map.Seed.Holders.Single(candidate => candidate.Items.Contains(item.Entity));
        Assert.AreEqual(SessionHolderKind.Container, holder.Kind);
        var openable = AreaObjectTargets.ContainerScriptOpenable(map.RuntimeMap, snapshot.Objects, holder.Entity, Frames)!;
        Assert.AreEqual(before, (uint)snapshot.Objects.Single(o => AreaUseScriptHost.EntityId(o) == holder.Entity).EffectiveFields.Single(f => f.Slot == 0).Number!.Value);

        var taken = session.LootItem(session.Version, holder.Entity, item.Entity, _ => SessionInsertVerdict.Accepted, inventory.ItemScripts(session));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
        shown.ApplyItemScriptHandUps();
        CollectionAssert.Contains(taken.Scripts.Select(run => (run.Point, run.Run.Script)).ToArray(), (SessionScriptPoint.InsertItem, (int?)script));
        Assert.AreEqual(after, session.QueryObjectArt(new SessionMapId(map.RuntimeMap), holder.Entity));
        Assert.AreEqual(0, session.QueryOpenable(openable.Openable, openable.Baseline).Frame);
    }
}
