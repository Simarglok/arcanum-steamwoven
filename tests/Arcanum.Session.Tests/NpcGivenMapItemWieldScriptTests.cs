using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using GuardWorld = Arcanum.Session.Tests.NpcWieldItemScriptTests.World;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.NpcWieldItemScriptTests;
using static Arcanum.Session.Tests.SessionFixtures;
using static Arcanum.Session.Tests.WieldEventScriptTests;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4018 (ledger IV96; IE3, IE5, IE7, PI2): a map item the hero gave an NPC runs the wield-on and wield-off scripts of its row, as a pair, on the NPC's best-items wield, its rewield, the take of the worn
// item and the destroy of it. The host's wear facts name no script point, so the session's own reading of the row is what runs. Over a synthetic helmet and guard; script numbers are invented.
[TestClass]
public sealed class NpcGivenMapItemWieldScriptTests
{
    private const string Guard = "oid:guard", Helm = "helm";
    private const int HelmName = 3800;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemFacts HelmFacts = Facts(SessionItemType.Armor, HelmName, scripts: [SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff]);

    // The helmet lies on the exterior; the guard stands there or in the cave. The hero picks the helmet up, goes to the guard's map and gives it.
    private static (GameSessionOwner Owner, GuardWorld World) Given(bool inCave = false)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        SessionSeedHolder[] guard = [new(Guard, SessionHolderKind.Npc, false, false, [], [])];
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior,
            new SessionMapInventorySeed(inCave ? [] : guard, [new(Helm, HelmFacts, new(5, 200))])).Failure);
        var world = new GuardWorld();
        world.Scripts.Slots[(Helm, SessionScriptPoint.WieldOn)] = AddCharm;
        world.Scripts.Slots[(Helm, SessionScriptPoint.WieldOff)] = RemoveCharm;
        world.Wear[Helm] = new(HelmFacts.Kind, [], false,
            new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Helmet, Sizes = ArmorSizes.Medium, AcAdjustment = 5 } })
        { Worth = 50, IdentifiedFlag = true };
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, Helm, Accept).Failure);
        if (inCave)
        {
            Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, new(guard, [])).Failure);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, Start with { Map = Cave }).Disposition);
        }
        Assert.AreEqual(GameSessionFailure.None, owner.GiveItemToNpc(owner.Version, Guard, Helm, Accept, scripts: world.Scripts).Failure);
        return (owner, world);
    }

    private static int Charms(GameSessionOwner owner, GuardWorld world) => owner.QueryNpcEffects(world.Target)!.Entries.Count(entry => entry.Number == Charm);

    private static bool Wears(GameSessionOwner owner) => owner.QueryNpcWorn(Guard)?.Worn.Any(worn => worn.Item == Helm) == true;

    private static void Wield(GameSessionOwner owner, GuardWorld world)
    {
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RewieldNpc(owner.Version, Guard, allSlots: true, world).Disposition);
        Assert.IsTrue(Wears(owner));
        Assert.AreEqual(1, Charms(owner, world), "wield on ran with the best-items wield");
    }

    private static InventoryMutationResult Take(GameSessionOwner owner, GuardWorld world, SessionMapId map) =>
        owner.TakeItemFromNpc(owner.Version, Guard, Helm, Accept, world.Scripts, unwield: true, npcWearer: world.NpcWieldScripts(map, Guard));

    private static void RewieldThenTake(GameSessionOwner owner, GuardWorld world, SessionMapId map)
    {
        var planned = owner.PlanNpcRewield(map, world.Target, Guard, world.Stored, world.Scripts);
        Assert.AreEqual(GameSessionFailure.None, planned.Failure);
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.WieldOff, Helm), (SessionScriptPoint.WieldOn, Helm) }, planned.Runs!.Runs.Select(run => (run.Point, run.Attachee)).ToArray());
        owner.CommitRewield(planned.Runs);
        Assert.AreEqual(1, Charms(owner, world));
        var taken = Take(owner, world, map);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Transfer, SessionEventKinds.PlayerEntity), (SessionScriptPoint.WieldOff, Helm) },
            taken.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
        Assert.AreEqual(0, Charms(owner, world), "wield off removed the charm from the guard");
    }

    [TestMethod]
    public void A_given_map_item_runs_its_wield_scripts_on_the_wield_the_rewield_and_the_take()
    {
        var (owner, world) = Given();
        using var session = owner;
        Wield(owner, world);
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.PlanNpcRewield(Exterior, world.Target, Guard, world.Stored, null).Failure, "without a host nothing is skipped");
        var revision = owner.Version.Revision;
        var refused = owner.TakeItemFromNpc(owner.Version, Guard, Helm, Accept, unwield: true);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, revision), (refused.Disposition, refused.Failure, owner.Version.Revision));
        RewieldThenTake(owner, world, Exterior);
    }

    [TestMethod]
    public void The_destroy_of_a_worn_given_map_item_runs_its_wield_off_script()
    {
        var (owner, world) = Given();
        using var session = owner;
        Wield(owner, world);
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.QueryNamedItemDestroy(Guard, HelmName).Failure);
        owner.NpcWearerScripts = npc => world.NpcWieldScripts(Exterior, npc);
        var destroyed = owner.DestroyNamedItem(owner.Version, Guard, HelmName, world.Scripts);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (destroyed.Disposition, destroyed.Failure));
        Assert.AreEqual(0, Charms(owner, world));
    }

    [TestMethod]
    public void On_another_map_the_pair_runs_from_the_carried_row_and_without_it_the_item_is_not_wielded()
    {
        var (owner, world) = Given(inCave: true);
        using var session = owner;
        var unread = owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        Assert.IsFalse(Wears(owner), "a row the host cannot read: not wielded");
        Assert.IsTrue(unread.Steps.Any(step => step.Unsupported == Helm && step.Failure == GameSessionFailure.ItemScriptUnsupported), "the refusal is recorded");
        Assert.AreEqual(0, Charms(owner, world));

        world.Scripts.Carried[Helm] = [SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff];
        Wield(owner, world);
        world.Scripts.Carried.Clear();
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.PlanNpcRewield(Cave, world.Target, Guard, world.Stored, world.Scripts).Failure);
        var revision = owner.Version.Revision;
        var refused = Take(owner, world, Cave);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, revision), (refused.Disposition, refused.Failure, owner.Version.Revision), "wield off is never skipped");

        world.Scripts.Carried[Helm] = [SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff];
        RewieldThenTake(owner, world, Cave);
    }
}
