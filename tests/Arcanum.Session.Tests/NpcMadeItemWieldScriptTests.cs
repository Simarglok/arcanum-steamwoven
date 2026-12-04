using Arcanum.Data.Scripts;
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

// ARC-SCRIPT-4012 (ledger IV89, IV90; IE5, IE7, PI2): a script-made helmet an NPC wears runs the wield-on and wield-off scripts it inherits from its prototype on the NPC's rewield and on its loot,
// as a map item runs its row's. Over a synthetic guard; script numbers and texts are invented.
[TestClass]
public sealed class NpcMadeItemWieldScriptTests
{
    private const string Guard = "oid:guard", Made = "made:1";
    private const int Proto = 5701;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind Helm = new(SessionItemType.Armor, Proto, 3800, 33800);

    // The hero makes the helmet, gives it to the guard, and the guard's best-items wield puts it on (the host's wear facts name its prototype's points), which runs its wield-on script.
    private static (GameSessionOwner Owner, GuardWorld World) Wearing()
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new SessionMapInventorySeed([new(Guard, SessionHolderKind.Npc, false, false, [], [])], [])).Failure);
        owner.AttachItemScripts(prototype => prototype == Proto
            ? [new(SessionScriptPoint.WieldOn, AddCharm, 0, 0), new(SessionScriptPoint.WieldOff, RemoveCharm, 0, 0)] : null);
        var world = new GuardWorld();
        Assert.AreEqual(Made, owner.CreateItemForHero(owner.Version, Helm, Accept, world.Scripts).Item);
        Assert.AreEqual(GameSessionFailure.None, owner.GiveItemToNpc(owner.Version, Guard, Made, Accept, scripts: world.Scripts).Failure);
        world.Wear[Made] = new(Helm, [SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff], false,
            new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Helmet, Sizes = ArmorSizes.Medium, AcAdjustment = 5 } })
        { Worth = 50, IdentifiedFlag = true };
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RewieldNpc(owner.Version, Guard, allSlots: true, world).Disposition);
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, Made) }, owner.QueryNpcWorn(Guard)!.Worn.Select(worn => (worn.Slot, worn.Item)).ToArray());
        Assert.AreEqual(1, Charms(owner, world));
        return (owner, world);
    }

    private static int Charms(GameSessionOwner owner, GuardWorld world) => owner.QueryNpcEffects(world.Target)!.Entries.Count(entry => entry.Number == Charm);

    [TestMethod]
    public void The_rewield_of_a_worn_made_item_runs_its_wield_off_then_its_wield_on_script()
    {
        var (owner, world) = Wearing();
        using var session = owner;
        var planned = owner.PlanNpcRewield(Exterior, world.Target, Guard, world.Stored, world.Scripts);
        Assert.AreEqual(GameSessionFailure.None, planned.Failure);
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.WieldOff, Made), (SessionScriptPoint.WieldOn, Made) },
            planned.Runs!.Runs.Select(run => (run.Point, run.Attachee)).ToArray());
        owner.CommitRewield(planned.Runs);
        Assert.AreEqual(1, Charms(owner, world), "taken off and put on again: one charm");

        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.PlanNpcRewield(Exterior, world.Target, Guard, world.Stored, null).Failure, "without a host nothing is skipped");
    }

    [TestMethod]
    public void The_loot_of_a_worn_made_item_runs_its_wield_off_script_with_the_npc_as_wearer()
    {
        var (owner, world) = Wearing();
        using var session = owner;
        var revision = owner.Version.Revision;
        var refused = owner.TakeItemFromNpc(owner.Version, Guard, Made, Accept, unwield: true);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, revision), (refused.Disposition, refused.Failure, owner.Version.Revision));
        var taken = owner.TakeItemFromNpc(owner.Version, Guard, Made, Accept, world.Scripts, unwield: true, npcWearer: world.NpcWieldScripts(Exterior, Guard));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Transfer, SessionEventKinds.PlayerEntity), (SessionScriptPoint.WieldOff, Made) },
            taken.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
        Assert.AreEqual(0, Charms(owner, world), "wield off removed the charm from the guard");
    }

    [TestMethod]
    public void A_made_item_whose_wield_off_slot_a_run_cleared_runs_none()
    {
        var (owner, world) = Wearing();
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.StoreItemScriptSlot(owner.Version, new(Made, SessionScriptPoint.WieldOff, 0, 0, 0)).Failure);
        var taken = owner.TakeItemFromNpc(owner.Version, Guard, Made, Accept, world.Scripts, unwield: true, npcWearer: world.NpcWieldScripts(Exterior, Guard));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Transfer, SessionEventKinds.PlayerEntity) }, taken.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
        Assert.AreEqual(1, Charms(owner, world));
    }

    // ARC-SCRIPT-4040 (IV113): the rewield reads the made item's complexity as its wield does, the prototype's: from the record the creation kept, or, for a record made while no weight source was attached, from the source now.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void The_rewield_of_a_made_item_reads_the_complexity_its_wield_read(bool attachedAtCreation)
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new SessionMapInventorySeed([new(Guard, SessionHolderKind.Npc, false, false, [], [])], [])).Failure);
        owner.AttachItemScripts(prototype => prototype == Proto ? [new(SessionScriptPoint.WieldOn, AddCharm, 0, 0)] : null);
        void Weights() => owner.AttachItemWeights(prototype => prototype == Proto ? new SessionItemWeight(100, 0, 40) : null);
        if (attachedAtCreation) Weights();
        var world = new GuardWorld();
        // The installed shape: wield on scales 10 by the item's power ratio and adds the charm that many times.
        world.Scripts.Programs[AddCharm] = WieldEventScriptTests.Scaled;
        Assert.AreEqual(Made, owner.CreateItemForHero(owner.Version, Helm, Accept, world.Scripts).Item);
        Assert.AreEqual(GameSessionFailure.None, owner.GiveItemToNpc(owner.Version, Guard, Made, Accept, scripts: world.Scripts).Failure);
        world.Wear[Made] = new(Helm, [SessionScriptPoint.WieldOn], false,
            new EquipmentItem { Kind = EquipmentItemKind.Armor, MagickTechComplexity = 40, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Helmet, Sizes = ArmorSizes.Medium, AcAdjustment = 5 } })
        { Worth = 50, IdentifiedFlag = true };
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RewieldNpc(owner.Version, Guard, allSlots: true, world).Disposition);
        var wielded = Charms(owner, world);
        Assert.IsTrue(wielded is > 0 and < 10, $"a magickal helmet the guard cannot fully power: {wielded}");
        if (!attachedAtCreation) Weights();
        var planned = owner.PlanNpcRewield(Exterior, world.Target, Guard, world.Stored, world.Scripts);
        Assert.AreEqual(GameSessionFailure.None, planned.Failure);
        owner.CommitRewield(planned.Runs);
        Assert.AreEqual(2 * wielded, Charms(owner, world), "the rewield's wield-on adds as many as the wield's");
    }
}
