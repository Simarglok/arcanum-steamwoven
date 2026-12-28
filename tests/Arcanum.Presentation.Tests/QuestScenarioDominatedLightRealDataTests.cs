using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Lighting;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-RENDER-5795 scenario (<c>DAT_ROOT</c>, the game folder): an NPC of a cave with a saved primary light (prototype 27337) is taken by the hero's Dominate Will, follows the hero through the exit to a map of another
/// number and lights the ground it stands on there with that light. Ids and counts only.
/// </summary>
[TestClass]
public sealed class QuestScenarioDominatedLightRealDataTests
{
    private const int DominateWill = 39, LitPrototype = 27337;
    private const string Cave = "Void - Cave of Kriggyrd's Falchion";

    [TestMethod, TestCategory("RealData")]
    public void An_npc_under_Dominate_Will_brings_its_saved_light_to_another_map()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var cave = QuestWorld.Open(root, Cave, QuestWorld.MapStart(root, Cave), premade: "human-male");
        var home = cave.MapNumber;
        var plan = cave.Area.Lighting!.Local!;
        var row = cave.Area.Snapshot.Objects.Where(o => o.PrototypeNumber == LitPrototype && o.Scope == AreaScope.Core && o.WorldX is not null)
            .OrderBy(o => Math.Abs(o.WorldX!.Value - cave.HeroCell.X) + Math.Abs(o.WorldY!.Value - cave.HeroCell.Y)).First();
        var entity = AreaConversationState.EntityId(row);
        // Beside it: the spell needs a line of fire.
        cave.Place(new(checked((int)row.WorldX!.Value) + 1, checked((int)row.WorldY!.Value)));
        var saved = plan.CritterLights.Single(light => light.Object == row.Key);
        Assert.AreEqual(saved with { OutdoorTile = false }, ObjectLightReader.CritterPrimary(row), "the row alone gives the light its home map's plan has");
        cave.StartAi();
        cave.Frames(1);
        cave.UseSpells();
        // The hero's willpower is below the spell's minimum: a made-up effect adds to it.
        Assert.AreEqual(GameSessionFailure.None, cave.Session.AddHeroEffect(cave.Session.Version, new(399, [new EffectChange(EffectAttributeKind.Stat, (int)CharacterStat.Willpower, EffectChangeOperator.Add, 12)]), EffectCause.Item).Failure);
        var cast = cave.HeroCast(DominateWill, entity, SpellLocation.None, byScript: true, unresistable: true);
        for (var step = 0; step < 200 && !cave.Session.QueryParty().Followers.Any(f => f.Entity == entity); step++) cave.Frames(1);
        Assert.IsTrue(cave.Session.QueryParty().Followers.Any(f => f.Entity == entity), $"the spell made it the hero's follower: {cast}");
        cave.BindFollowers();
        var there = QuestScenarioMapChangeRealDataTests.UseExit(cave, site => site.DestinationRuntime != home) ?? throw new AssertFailedException("the cave has an exit to another map");
        there.BindFollowers();
        var group = there.Group()!;
        Assert.IsTrue(group.Companions.Any(c => c.Entity == entity), "it stands on the destination: " + group.Status());
        IReadOnlyList<AreaAiNpc> scene = [.. there.Area.Snapshot.Objects.Where(o => o.Type == 16 && o.WorldX is not null).Select(o => new AreaAiNpc(AreaConversationState.EntityId(o), o, default))];
        var light = AreaCritterLights.Visitors(scene, AreaCompanionGroup.WithCarried(scene, group), [], [], []).Single(one => one.Light.Object == row.Key);
        Assert.IsFalse(light.Lies);
        var pose = group.Poses().Single(p => p.Key == row.Key);
        var stood = AreaCritterLights.Place(light.Light, pose);
        Assert.AreEqual((pose.CellX, pose.CellY, saved.Color, saved.ArtId), (stood.X, stood.Y, stood.Color, stood.ArtId));

        var lighting = there.Area.Lighting!;
        var frames = new Dictionary<int, StationaryLightFrame> { [CarriedLightRules.ArtNumber] = lighting.CarriedFrame! };
        Assert.AreEqual(CarriedLightRules.ArtNumber, light.Light.ArtNumber);
        var dark = new AmbientPair(default, default);
        var (before, after) = (lighting.Local!.LightLevel(stood.X, stood.Y, dark), lighting.Local.WithCarried(frames, [stood]).LightLevel(stood.X, stood.Y, dark));
        Assert.IsTrue(after > before, $"the ground under it is lit: {before} -> {after}");
        Console.WriteLine($"ARC-RENDER-5795 dominated npc proto={LitPrototype} home={home} map={there.MapNumber} level {before} -> {after}");
    }

    /// <summary>The same NPC, handed a lamp of the installed data that it wears, is dark once the hero has it back, not lit by its saved light again; also after a load (ARC-RENDER-6242, 0x467CB0, 0x467E80).</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(15090, CarriedLightSize.Medium)]
    [DataRow(15092, CarriedLightSize.Large)]
    public void A_lit_npc_that_wore_a_lamp_and_gave_it_back_is_dark(int lampPrototype, CarriedLightSize size)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var cave = QuestWorld.Open(root, Cave, QuestWorld.MapStart(root, Cave), premade: "human-male");
        var row = cave.Area.Snapshot.Objects.First(o => o.PrototypeNumber == LitPrototype && o.Scope == AreaScope.Core && o.WorldX is not null);
        Assert.IsNotNull(ObjectLightReader.CritterPrimary(row), "it has a light of its own");
        var entity = AreaConversationState.EntityId(row);
        cave.StartAi();
        cave.Frames(1);
        var session = cave.Session;
        // The restock host the viewer gives its events, with the wear check over the installed art; the kit's own events have none.
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var restock = new AreaRestockHost(session, cave.Inventory, cave.Barter, new QuestScenarioNpcEncumbranceRealDataTests.Offscreen(), new AreaExtraArt(stack).CritterArtExists);
        var events = new AreaEventWorld(() => cave.Combat, () => null, restock: () => restock, itemScripts: () => cave.Inventory.ItemScripts(session));
        var lamp = cave.Give(lampPrototype);
        Assert.AreEqual(GameSessionFailure.None, session.GiveItemToNpc(session.Version, entity, lamp, _ => SessionInsertVerdict.Accepted).Failure);
        Assert.IsNull(events.NpcLight(entity), "the lamp is in its pack: the saved light stands");
        Assert.AreEqual(GameSessionFailure.None, session.RewieldNpc(session.Version, entity, true, events).Failure);
        Assert.AreEqual(size, events.NpcLight(entity), "it wears the lamp");
        Assert.AreEqual(GameSessionFailure.None, session.TakeItemFromNpc(session.Version, entity, lamp, _ => SessionInsertVerdict.Accepted, unwield: true).Failure);
        Assert.AreEqual(CarriedLightSize.None, events.NpcLight(entity), "dark, not its saved light");
        var saved = GameSessionSnapshotCodec.TryDecode(GameSessionSnapshotCodec.Encode(session.Capture()));
        CollectionAssert.Contains(saved.Snapshot!.Inventory.NpcWornLight.ToArray(), entity, "the save keeps it");
    }
}
