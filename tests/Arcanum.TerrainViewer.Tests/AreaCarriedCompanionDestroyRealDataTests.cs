using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>Opt-in ARC-SCRIPT-4119 check (<c>DAT_ROOT</c>, the game folder; ledger CC5): the joinable NPC of dialog 1645, read from its main-map window, runs its installed heartbeat 1388 on another map as the hero's companion once
/// global flag 2157 is set, and is destroyed on its home map. Only numbers and outcomes are asserted and printed.</summary>
[TestClass]
public sealed class AreaCarriedCompanionDestroyRealDataTests
{
    private const int ScriptsField = 31, DialogNumber = 1645, Heartbeat = 1388, GoneFlag = 2157, LocationField = 1;

    [TestMethod, TestCategory("RealData")]
    public void The_installed_heartbeat_destroys_the_carried_companion_on_its_home_map()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var main = catalog.Maps.Single(map => map.Name.Equals("arcanum1-024-fixed", StringComparison.OrdinalIgnoreCase));
        static bool Talks(WorldObject placed) => placed.Fields.TryGetValue(ScriptsField, out var scripts) && scripts.Elements.Any(e => e.Words.Count == 3 && e.Key == ScrPoint.Dialog && e.Words[2] == DialogNumber);
        var found = main.SectorFiles.SelectMany(c => catalog.ReadSector(main, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(main).Objects).First(Talks);
        var location = found.Fields[LocationField].Number!.Value;
        var at = new CellCoord((int)(location & 0xFFFFFFFF), (int)(location >> 32));

        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);
        var load = new AreaMapRecords(launch, near: _ => at).Load(1, CancellationToken.None);
        Assert.IsNotNull(load.Map, load.Detail);
        var held = load.Map.Seed.Holders.Single(holder => load.Map.Row(holder.Entity) is { Type: 16 } row && row.WorldX == at.X && row.WorldY == at.Y);
        var entity = held.Entity;
        var record = load.Map.Row(entity);
        var invulnerable = held.Items.Count(item => load.Map.Seed.Items.Single(listed => listed.Entity == item).Facts.Invulnerable);
        const int visited = 2;
        using var session = ConversationSessionFixture.CreateWithHero(visited);
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), load.Map.Seed).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        session.Flags.Write(new GlobalFlagWriteRequest(new GlobalFlagRequestId(Guid.NewGuid()), session.Flags.Version, new FlagId(GoneFlag), true));
        var stands = new CellCoord(at.X, at.Y);
        var uses = new AreaUseScriptHost(session, visited, [], [], content, new AreaScriptWorld(() => stands, _ => false, _ => null, () => null,
            CritterCell: _ => stands, Companions: () => [new(entity, record, 1)]));
        var ran = uses.RunHeartbeat(record, ScrPoint.Heartbeat, session.Rules.Scripts);
        Console.WriteLine($"ARC-SCRIPT-4119 dialog={DialogNumber} script={ran.Run?.Script} outcome={ran.Outcome} held={held.Items.Count} invulnerable={invulnerable} detail={ran.Detail}");
        Assert.AreEqual(Heartbeat, ran.Run!.Script);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.IsTrue(AreaUseScriptHost.Destroyed(session, 1, entity));
        Assert.AreEqual(CompanionStanding.Free, session.QueryCompanion(entity).Standing);
        Assert.AreEqual(invulnerable, session.QueryPlacedItems().Count(item => item.Map.RuntimeMap == visited));
    }
}
