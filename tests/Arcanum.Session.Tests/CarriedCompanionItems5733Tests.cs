using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// ARC-WORLD-5733 (0x461AB0 → 0x466E00 → 0x467860, 0x43CCA0): a companion carried to a map of another number, whose list is on its home map's seed, loses its own items there as it does at home: a script destroy of a worn one runs wield off (25), a critical's
/// drop and a throw lay it on the map it stands on. The item is in one place only through every way back, a save and a load. Entities, scripts and numbers are invented.
/// </summary>
[TestClass]
public sealed class CarriedCompanionItems5733Tests
{
    private const string Pal = "pal", Other = "local", Sword = "pal-sword", Helm = "pal-helm";
    private const int SwordName = 2901, WieldOffScript = 700, RemoveScript = 701;
    private static readonly CellCoord PalCell = new(101, 200), Tile = new(104, 200);
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    private static SessionCritterCombat PalCombat()
    {
        var fields = AttackStateTests.Npc(material: 0, hpAdjustment: 5000, critterFlags: 0);
        return SessionCritterCombat.From(Pal, fields with { Critter = fields.Critter! with { CriticalHitChart = 0 } }).Combat!;
    }

    private static void Attach(GameSessionOwner owner, params int[] scripts)
    {
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([new(Other, SessionHolderKind.Npc, false, false, [], [])], [])).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, new([new(Pal, SessionHolderKind.Npc, false, false, [], [Sword, Helm])],
            [
                new(Sword, InventoryStateTests.Facts(SessionItemType.Weapon, SwordName, (int)EquipmentSlot.Weapon, 0, null, scripts) with { Weight = 15 }, null),
                new(Helm, InventoryStateTests.Facts(SessionItemType.Armor, 2902, (int)EquipmentSlot.Helmet), null),
            ])).Failure);
    }

    private static GameSessionOwner Owner(GameSessionLimits? limits = null, params int[] scripts)
    {
        var owner = GameSessionOwner.Create(Descriptor(limits) with { Hero = HalfElf() }).Owner!;
        Attach(owner, scripts);
        return owner;
    }

    private static GameSessionOwner Reload(GameSessionOwner owner)
    {
        var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Attach(restored);
        return restored;
    }

    private static NpcThrowScriptTests.Host Hosted(GameSessionOwner owner, bool readsHomeRow = true, params int[] points)
    {
        var host = new NpcThrowScriptTests.Host(owner);
        if (readsHomeRow) host.Carried[Sword] = points.Length > 0 ? points : [SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem];
        host.Programs[WieldOffScript] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.ReturnRunDefault));
        host.Programs[RemoveScript] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 7)), C(ScrCatalogue.Action.ReturnRunDefault));
        owner.NpcWearerScripts = npc => npc == Pal ? new(host, PalCombat().Target, new int[SessionCritterIndexedWrites.StatCount]) : null;
        return host;
    }

    private static string[] Slots(NpcThrowScriptTests.Host host) => host.Asked.Where(line => line.StartsWith("slot ", StringComparison.Ordinal)).ToArray();

    private static readonly string[] OffThenRemove = [$"slot {Sword} {SessionScriptPoint.WieldOff}", $"slot {Sword} {SessionScriptPoint.RemoveItem}"];

    private static bool Holds(GameSessionOwner owner, string npc, string item = Sword) => owner.QueryHolderItems(npc)?.Any(held => held.Entity == item) == true;

    // Every place the item is in: each attached map's lists and ground, and the hero's list.
    private static int Places(GameSessionOwner owner, string item = Sword) => new[] { Exterior, Cave }.Select(map => owner.QueryMapInventory(map)!)
        .Sum(view => view.Ground.Count(ground => ground.Item.Entity == item) + view.Holders.Sum(holder => holder.Items.Count(held => held.Entity == item)))
        + owner.QueryPcInventory().Count(held => held.Entity == item);

    private static CellCoord? Lies(GameSessionOwner owner, SessionMapId map) => owner.QueryMapInventory(map)!.Ground.FirstOrDefault(ground => ground.Item.Entity == Sword)?.Cell;

    private static Dictionary<EquipmentSlot, SessionWearItem> Worn() => new() { [EquipmentSlot.Weapon] = new(Sword, new(1000, 0, 0, false)) };

    private static SessionCriticalStepOutcome Drop(GameSessionOwner owner)
    {
        var steps = owner.SpellWeaponDrop(PalCombat().Target, Worn(), PalCell, null, out var failure);
        Assert.AreEqual(GameSessionFailure.None, failure);
        return steps.Single().Outcome;
    }

    private static void Throw(GameSessionOwner owner)
    {
        var result = owner.ThrowByNpc(owner.Version, new(NpcThrowStateTests.Combat(Pal), Sword, 15, PalCell, Tile) { ThrowerWorn = Worn(), Flight = true });
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.LandThrownItem(owner.Version, result.Shots.Single(), Tile).Disposition);
    }

    private static void Done(InventoryMutationResult result) => Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));

    [TestMethod]
    public void A_script_destroy_of_its_worn_item_runs_wield_off_then_remove_item()
    {
        using var owner = Owner(null, SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem);
        var host = Hosted(owner);
        Done(owner.DestroyNamedItem(owner.Version, Pal, SwordName, host));
        CollectionAssert.AreEqual(OffThenRemove, Slots(host));
        Assert.AreEqual((true, true, true), (ReadFlag(owner, 3), ReadFlag(owner, 7), owner.IsItemDestroyed(Sword)));
        Assert.AreEqual((0, 1), (Places(owner), Places(owner, Helm)));
    }

    [TestMethod]
    public void A_host_that_does_not_read_the_home_row_refuses_the_destroy_and_the_drop()
    {
        using var owner = Owner(null, SessionScriptPoint.WieldOff);
        var host = Hosted(owner, readsHomeRow: false);
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.DestroyNamedItem(owner.Version, Pal, SwordName, host).Failure);
        Assert.AreEqual(SessionCriticalStepOutcome.ScriptUnsupported, Drop(owner));
        Assert.AreEqual((true, 1, 0), (Holds(owner, Pal), Places(owner), Slots(host).Length));
    }

    [TestMethod]
    public void A_critical_drop_runs_its_scripts_and_lays_it_on_the_shown_map()
    {
        using var owner = Owner(null, SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem);
        var host = Hosted(owner);
        Assert.AreEqual(SessionCriticalStepOutcome.Dropped, Drop(owner));
        CollectionAssert.AreEqual(OffThenRemove, Slots(host));
        Assert.AreEqual((false, 1, (CellCoord?)PalCell, (CellCoord?)null), (Holds(owner, Pal), Places(owner), Lies(owner, Exterior), Lies(owner, Cave)));
        Assert.AreEqual(DangerFlags.LookForWeapon | DangerFlags.CheckWield, owner.QueryDanger(Pal).Flags & (DangerFlags.LookForWeapon | DangerFlags.CheckWield));
        Assert.IsTrue(owner.QueryItemDecays().Any(decay => decay.Entity == Sword), "a dropped item decays (ID4)");
        Assert.AreEqual(SessionCriticalStepOutcome.NoItem, Drop(owner), "it is dropped once");
    }

    [TestMethod]
    public void Its_drop_script_is_asked_with_the_home_map_s_row_and_may_refuse()
    {
        using var owner = Owner(null, SessionScriptPoint.Drop);
        Hosted(owner, true, SessionScriptPoint.Drop);
        SessionDropScriptRequest? asked = null;
        owner.DropScript = request => { asked = request; return SessionDropScriptAnswer.SkipDefault; };
        Assert.AreEqual(SessionCriticalStepOutcome.Refused, Drop(owner));
        Assert.AreEqual(new SessionDropScriptRequest(Sword, Cave.RuntimeMap, Pal, Exterior.RuntimeMap), asked);
        Assert.AreEqual((true, 1), (Holds(owner, Pal), Places(owner)));
        owner.DropScript = _ => SessionDropScriptAnswer.RunDefault;
        Assert.AreEqual(SessionCriticalStepOutcome.Dropped, Drop(owner));
        Assert.AreEqual((false, 1), (Holds(owner, Pal), Places(owner)));
    }

    [TestMethod]
    [DataRow(SessionScriptPoint.WieldOff)]
    [DataRow(SessionScriptPoint.RemoveItem)]
    [DataRow(SessionScriptPoint.Drop)]
    public void An_unread_home_row_refuses_the_drop_before_its_drop_script_is_asked(int point)
    {
        using var owner = Owner(null, [.. new[] { SessionScriptPoint.Drop, point }.Distinct()]);
        Hosted(owner, readsHomeRow: false);
        owner.DropScript = _ => throw new AssertFailedException("nothing runs for a drop that is refused");
        Assert.AreEqual(SessionCriticalStepOutcome.ScriptUnsupported, Drop(owner));
        Assert.AreEqual((true, 1), (Holds(owner, Pal), Places(owner)));
    }

    [TestMethod]
    public void The_destroy_of_the_companion_runs_25_then_28_and_lays_its_item_on_the_map_it_stands_on()
    {
        // The script destroy's walk takes out the invulnerable items only (0x4639E0).
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([], [])).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, new([new(Pal, SessionHolderKind.Npc, false, false, [], [Sword])],
            [new(Sword, InventoryStateTests.Facts(SessionItemType.Weapon, SwordName, (int)EquipmentSlot.Weapon, 0, null, SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem) with { Invulnerable = true }, null)])).Failure);
        var host = Hosted(owner);
        var result = owner.DestroyMapNpc(owner.Version, Cave, Pal, PalCell, scripts: host, dropMap: Exterior);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        CollectionAssert.AreEqual(OffThenRemove, Slots(host));
        Assert.AreEqual((1, (CellCoord?)PalCell, (CellCoord?)null), (Places(owner), Lies(owner, Exterior), Lies(owner, Cave)));
    }

    // A loaded session whose other NPC holds the sword of a map that is not attached, or a made item.
    private static (GameSessionOwner Owner, string Item) HeldByOther(bool unattached)
    {
        using var owner = Owner();
        string item;
        if (unattached)
        {
            Done(owner.GiveItemToPc(owner.Version, Pal, SwordName, Accept));
            Done(owner.GiveItemToNpc(owner.Version, Other, Sword, Accept));
            item = Sword;
        }
        else
        {
            var made = owner.AddItemToNpc(owner.Version, Other, InventoryStateTests.Facts(SessionItemType.Weapon, SwordName).Kind, Accept);
            Done(made);
            item = made.Item!;
        }
        var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Exterior, new([new(Other, SessionHolderKind.Npc, false, false, [], [])], [])).Failure);
        return (restored, item);
    }

    // ARC-WORLD-5815: the throw refuses what the drop refuses, before any roll or lift; a host that reads the row lets it fly.
    [TestMethod]
    [DataRow(true, false, false)]
    [DataRow(true, true, false)]
    [DataRow(true, true, true)]
    [DataRow(false, false, false)]
    [DataRow(false, true, false)]
    public void A_made_item_flies_and_one_of_a_map_not_attached_only_when_its_row_is_read(bool unattached, bool hosted, bool read)
    {
        var (restored, item) = HeldByOther(unattached);
        using var _ = restored;
        var host = new NpcThrowScriptTests.Host(restored);
        if (read) host.Carried[item] = [];
        var before = restored.Version;
        var result = restored.ThrowByNpc(before, new(NpcThrowStateTests.Combat(Other), item, 15, PalCell, Tile)
        {
            ThrowerWorn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new(item, new(1000, 0, 0, false)) },
            Flight = true,
            Scripts = hosted ? new(host, PalCombat().Target, new int[SessionCritterIndexedWrites.StatCount]) : null,
        });
        var refused = unattached && !read;
        Assert.AreEqual(refused ? (GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, 0) : (GameSessionDisposition.Changed, GameSessionFailure.None, 1),
            (result.Disposition, result.Failure, result.Shots.Count));
        Assert.AreEqual((refused, refused), (Holds(restored, Other, item), restored.Version == before), "a refused throw rolls and lifts nothing");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_made_item_and_one_of_a_map_not_attached_drop_or_are_refused(bool unattached)
    {
        var (restored, item) = HeldByOther(unattached);
        using var _ = restored;
        var worn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new(item, new(1000, 0, 0, false)) };
        var outcome = restored.SpellWeaponDrop(NpcThrowStateTests.Combat(Other).Target, worn, PalCell, null, out var _).Single().Outcome;
        Assert.AreEqual(unattached ? SessionCriticalStepOutcome.ScriptUnsupported : SessionCriticalStepOutcome.Dropped, outcome, "the scripts of a row nobody reads are not skipped");
        Assert.AreEqual((unattached, unattached ? 0 : 1), (Holds(restored, Other, item), restored.QueryPlacedItems().Count(placed => placed.Entity == item && placed.Cell == PalCell)));
    }

    // The hero's three kit items fill the ground store's bound.
    [TestMethod]
    public void A_full_ground_store_leaves_it_with_the_companion()
    {
        using var owner = Owner(new GameSessionLimits(maxPcItems: 3));
        Assert.AreEqual(SessionCriticalStepOutcome.ItemCannotLie, Drop(owner));
        Assert.AreEqual((true, 1), (Holds(owner, Pal), Places(owner)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_dropped_or_thrown_item_is_in_one_place_through_every_way_back(bool thrown)
    {
        foreach (var taker in new[] { "hero", Pal, Other })
        {
            var owner = Owner();
            try
            {
                for (var round = 1; round <= 3; round++)
                {
                    var what = $"{taker}, round {round}";
                    if (thrown) Throw(owner); else Assert.AreEqual(SessionCriticalStepOutcome.Dropped, Drop(owner), what);
                    var cell = (CellCoord?)(thrown ? Tile : PalCell);
                    Assert.AreEqual((false, 1, cell, 1), (Holds(owner, Pal), Places(owner), Lies(owner, Exterior), Places(owner, Helm)), what);
                    // The hero (and the companion with it) goes to the home map and comes back, a save and a load on each side.
                    foreach (var map in new[] { Cave, Exterior })
                    {
                        Swap(ref owner, Reload(owner));
                        Assert.AreEqual((false, 1, cell), (Holds(owner, Pal), Places(owner), Lies(owner, Exterior)), what + ": after the load");
                        Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, Start with { Map = map }).Disposition);
                        Assert.AreEqual((false, 1, cell, (CellCoord?)null), (Holds(owner, Pal), Places(owner), Lies(owner, Exterior), Lies(owner, Cave)), what + $": on map {map.RuntimeMap}");
                    }
                    if (taker == "hero")
                    {
                        Done(owner.PickUpItem(owner.Version, Sword, Accept));
                        Assert.AreEqual((false, 1, 1), (Holds(owner, Pal), Places(owner), owner.QueryPcInventory().Count));
                        Done(owner.GiveItemToNpc(owner.Version, Pal, Sword, Accept));
                    }
                    else
                    {
                        Done(owner.PickUpItemByNpc(owner.Version, taker, Sword, Accept));
                        if (taker == Other) { Assert.AreEqual((true, false, 1), (Holds(owner, Other), Holds(owner, Pal), Places(owner))); break; }
                    }
                    Swap(ref owner, Reload(owner));
                    Assert.AreEqual((true, 1, (CellCoord?)null), (Holds(owner, Pal), Places(owner), Lies(owner, Exterior)), what + ": taken back");
                }
            }
            finally { owner.Dispose(); }
        }
    }

    private static void Swap(ref GameSessionOwner owner, GameSessionOwner next) { owner.Dispose(); owner = next; }
}
