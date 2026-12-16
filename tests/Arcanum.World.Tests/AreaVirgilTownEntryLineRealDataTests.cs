using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-SCRIPT-4142 check (<c>DAT_ROOT</c>, the game folder; ledger FVL1-FVL4): Virgil's line of the hero's first entry into Shrouded Hills, on the installed data. His new-sector script 1568
/// runs for the hero's arrival at the town's area location and queues script 1324 line 18; the queued call fires in the event pass while Virgil is a companion from another window of the main map,
/// with a life record, and floats DLG 1324 line 380 over him. Only numbers and outcomes are printed; the line's text is compared with the installed record, never quoted.
/// </summary>
[TestClass]
public sealed class AreaVirgilTownEntryLineRealDataTests
{
    private const int ScriptsField = 31, LocationField = 1, VirgilDialog = 1324, SectorScript = 1568, CallLine = 18, FloatedLine = 380;

    [TestMethod, TestCategory("RealData")]
    public void Virgil_floats_his_first_town_entry_line_from_the_call_his_new_sector_script_queued()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var main = catalog.Maps.Single(map => map.Name.Equals("arcanum1-024-fixed", StringComparison.OrdinalIgnoreCase));
        var found = main.SectorFiles.SelectMany(c => catalog.ReadSector(main, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(main).Objects)
            .First(placed => placed.Fields.TryGetValue(ScriptsField, out var scripts) && scripts.Elements.Any(e => e.Words.Count == 3 && e.Key == ScrPoint.Dialog && e.Words[2] == VirgilDialog));
        var location = found.Fields[LocationField].Number!.Value;
        var home = new CellCoord((int)(location & 0xFFFFFFFF), (int)(location >> 32));
        // The town's area location (gamearea area 1), where the world map puts the hero down.
        var arrival = new CellCoord(90226, 84176);

        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", module, "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);
        var created = AreaMapPlans.CreateWindow(stack, catalog, main.Name, WorldSectorCoordinate.Containing(new(arrival.X, arrival.Y)), data: DataFixProfile.Steamwoven);
        Assert.AreEqual(AreaMapPlanStatus.Ready, created.Status);
        using var owner = created.Plan!.Open();
        var town = owner.LoadStrict();
        var shown = new AreaMapRecords(launch, near: _ => arrival).Load(1, CancellationToken.None).Map!;
        var data = AreaCompanionData.Open(module);
        Assert.AreEqual(AreaCompanionDataStatus.Ready, data.Status, data.Detail);
        var homes = new AreaMapHomes(launch, speaker => data.Data!.Facts(speaker, out _)).Read(1, home, new HashSet<string>(), CancellationToken.None);
        Assert.IsNotNull(homes.Read, homes.Detail);
        var template = homes.Read.Templates.Single(t => t.Speaker.ScriptId == VirgilDialog);
        var virgil = AreaConversationState.EntityId(template.Speaker.Row);
        var own = new AreaMapRecords(launch, near: _ => home).Load(1, CancellationToken.None).Map!;
        var record = own.Row(virgil);
        Assert.IsFalse(shown.TryGetRow(virgil, out _), "the town's window does not list Virgil");

        using var session = ConversationSessionFixture.CreateWithHero(1);
        var inventory = new AreaInventoryHost([shown], records: new AreaMapRecords(launch, nearEntity: (_, _) => home));
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, virgil).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(1), AreaCompanionPlacement.HomeKey(virgil),
            AreaCompanionPlacement.Encode(home, NeighborDirection.XPlus)).Disposition);
        inventory.AttachCompanionHome(session, virgil, 1);
        // A companion that took any damage has a life record, so the event pass asks his life facts before it runs a call that names him. The record is made through a host of its own: the pass's host must
        // read him fresh, as the viewer's does after an arrival (a build another reader cached would answer for the shown window's number).
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, new AreaCombatHost(inventory, session: () => session).Critter(virgil)!.Target, new LifeDamage { HitPoints = 1 }).Disposition);
        var combat = new AreaCombatHost(inventory, session: () => session);

        var worldMap = AreaWorldMap.LoadData(module);
        Assert.IsNotNull(worldMap.Data, worldMap.Detail);
        var entry = MapList.Read(stack).ByRuntime(1)!;
        var area = (entry.Area, MapList.Read(stack).OfType(MapListType.Start)?.Runtime == entry.Runtime);
        var uses = new AreaUseScriptHost(session, 1, town.Objects, [], content, new AreaScriptWorld(() => arrival, _ => false, _ => null, () => null,
            CritterCell: _ => arrival, MapArea: () => area, StartMapAreaAt: cell => AreaStartMapAreas.AreaAt(worldMap.Data, town.Sectors, cell),
            Companions: () => [new(virgil, record, 1)]));
        var entered = uses.RunNewSector(new ScrObjectRef(1, virgil), session.Rules.Scripts);
        Console.WriteLine($"ARC-SCRIPT-4142 new-sector script={entered.Run?.Script} outcome={entered.Outcome} list-area={entry.Area} start-map-area={AreaStartMapAreas.AreaAt(worldMap.Data, town.Sectors, arrival)} detail={entered.Detail}");
        Assert.AreEqual(SectorScript, entered.Run!.Script);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, entered.Outcome, entered.Detail);
        var queued = session.QueryScriptCalls().Single();
        Assert.AreEqual((VirgilDialog, CallLine, SessionEventKinds.PlayerEntity, virgil), (queued.Call.Script, queued.Call.Line, queued.Call.Triggerer!.Value.Entity, queued.Call.Attachee!.Value.Entity));
        // 2 seconds of the call are 16,000 ms of game time (ledger TE1).
        Assert.AreEqual(session.QueryClockSnapshot().GameTimestampMs + 16_000, queued.DeadlineMs);
        Assert.AreEqual("no script at the point", uses.RunNewSector(new ScrObjectRef(1, virgil), session.Rules.Scripts).Detail, "the script removed itself: the first entry only");

        var talk = new AreaConversationHost(town, content, session, inventory: inventory, party: true);
        talk.Scripts.QueryHost = () => uses;
        Assert.IsNotNull(talk.AdmitVisitor(template, out var refusal), refusal);
        Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, session.JumpClocks(session.QueryClockSnapshot().Token, 20_000).Disposition);
        var pass = session.ProcessEvents(new AreaEventWorld(() => combat, () => talk));
        Assert.AreEqual(GameSessionFailure.None, pass.Failure);
        var call = pass.ScriptCalls.Single();
        Console.WriteLine($"ARC-SCRIPT-4142 call script={call.Call.Script} line={call.Call.Line} ran={call.Ran} detail={talk.LastCall?.Stop}@{talk.LastCall?.StopLine}");
        Assert.IsTrue(call.Ran);
        var floated = talk.Scripts.TakeFloats().Single();
        Assert.AreEqual(virgil, floated.Speaker.Code);
        var dialog = content.Dialog(VirgilDialog).Document!;
        var expected = ScrPrintedLine.Read(dialog, FloatedLine, alternate: false, new DialogSpeakerNames("Hero", "Virgil"));
        Assert.AreEqual(ScrPrintedLineStatus.Shown, expected.Status, expected.Detail);
        Assert.AreEqual(expected.Text, floated.Text);
    }
}
