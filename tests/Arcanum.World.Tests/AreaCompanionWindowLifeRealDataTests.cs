using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>Opt-in ARC-SCRIPT-4145 check (<c>DAT_ROOT</c>, the game folder): Virgil, followed into the main-map window around Doc Roberts, which does not list him, keeps his AI tick through the
/// event pass. Only numbers and outcomes are asserted.</summary>
[TestClass]
public sealed class AreaCompanionWindowLifeRealDataTests
{
    private const int ScriptsField = 31, LocationField = 1, VirgilDialog = 1324, DocDialog = 1280;

    [TestMethod, TestCategory("RealData")]
    public void Virgil_in_the_window_around_Doc_Roberts_has_life_facts_and_his_AI_tick_fires()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var main = catalog.Maps.Single(map => map.Name.Equals("arcanum1-024-fixed", StringComparison.OrdinalIgnoreCase));
        var objects = main.SectorFiles.SelectMany(c => catalog.ReadSector(main, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(main).Objects).ToArray();
        CellCoord Cell(int dialog)
        {
            var found = objects.First(placed => placed.Fields.TryGetValue(ScriptsField, out var scripts) && scripts.Elements.Any(e => e.Words.Count == 3 && e.Key == ScrPoint.Dialog && e.Words[2] == dialog));
            var location = found.Fields[LocationField].Number!.Value;
            return new((int)(location & 0xFFFFFFFF), (int)(location >> 32));
        }
        var at = Cell(VirgilDialog);
        var away = Cell(DocDialog);
        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);
        var own = new AreaMapRecords(launch, near: _ => at).Load(1, CancellationToken.None).Map!;
        var shown = new AreaMapRecords(launch, near: _ => away).Load(1, CancellationToken.None).Map!;
        var virgil = own.Seed.Holders.Single(holder => own.Row(holder.Entity) is { Type: 16 } row && row.WorldX == at.X && row.WorldY == at.Y).Entity;
        Assert.IsFalse(shown.TryGetRow(virgil, out _), "the window around Doc Roberts does not list Virgil");

        using var session = ConversationSessionFixture.CreateWithHero(1);
        var inventory = new AreaInventoryHost([shown], records: new AreaMapRecords(launch, nearEntity: (_, _) => at));
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, virgil).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(1), AreaCompanionPlacement.HomeKey(virgil),
            AreaCompanionPlacement.Encode(at, NeighborDirection.XPlus)).Disposition);
        inventory.AttachCompanionHome(session, virgil, 1);
        var combat = new AreaCombatHost(inventory, session: () => session);

        Assert.IsNull(combat.Facts(1, virgil), "the shown window's rows have no Virgil");
        Assert.IsNotNull(combat.Facts(virgil), "his life facts by identity");
        Assert.IsNotNull(combat.StoredStats(virgil));
        Assert.IsNotNull(combat.Critter(virgil), "a script's get stat reads him");
        Assert.IsNotNull(combat.Build(session, virgil).Combat, "the can-speak head and the near-death line read him");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, combat.Critter(virgil)!.Target, new LifeDamage { HitPoints = 1 }).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ScheduleAiTick(session.Version,
            new SessionAiTickRequest { Entity = virgil, Start = SessionAiTickStart.Immediate }).Disposition);
        Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, session.JumpClocks(session.QueryClockSnapshot().Token, 10).Disposition);
        var pass = session.ProcessEvents(new AreaEventWorld(() => combat, () => null));
        Assert.AreEqual(GameSessionFailure.None, pass.Failure);
        Assert.AreEqual(1, pass.AiTicks.Count(tick => tick.Entity == virgil), "the tick reached its handler");
    }
}
