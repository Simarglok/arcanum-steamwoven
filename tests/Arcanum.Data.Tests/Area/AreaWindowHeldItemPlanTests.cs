using System.Buffers.Binary;
using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Data.Tests.Area.AreaIdentityTests;
using static Arcanum.Data.Tests.Area.AreaWindowTests;

namespace Arcanum.Data.Tests.Area;

/// <summary>ARC-WORLD-2098: the window plan's counting of held items (ARC-WORLD-2036), through <see cref="AreaMapPlans.CreateWindow"/> on a synthetic installation
/// (a 2×2-sector map "test"; the window around sector (1,1) with radius 0 is that sector, its own file, and three generated ones from one template), checked against
/// what the builder admits when the plan's own limits load the window.</summary>
[TestClass]
public sealed class AreaWindowHeldItemPlanTests
{
    private const long Start = 67108865; // sector (1, 1)
    private const int Holder = 41, Held = 42, HeldToo = 43, Ground = 44, Stranger = 46;
    private static readonly long Standing = 70L | (80L << 32), Outside = 700L | (80L << 32);
    private string _root = null!;

    [TestInitialize]
    public void Create() => Directory.CreateDirectory(_root = Path.Combine(Path.GetTempPath(), "arc-heldplan-" + Guid.NewGuid().ToString("N")));

    [TestCleanup]
    public void Remove() => Directory.Delete(_root, recursive: true);

    [TestMethod]
    public void The_plan_counts_the_held_items_outside_the_window_as_the_builder_admits_them()
    {
        // The holder stands in the window and lists two items that lie far outside; a ground item (not listed, flagged as no inventory object) and an item of a holder the
        // window does not hold also lie outside. The plan counts the items whose parent stands in the window, listed or not (an upper bound, ARC-DATA-4019), so the ground
        // item is one object too many; the stranger is not counted. Without the ground item the plan's count is the builder's exactly.
        byte[][] listed = [Critter(Holder, Standing, Held, HeldToo), Item(Held, Outside, Holder), Item(HeldToo, Outside + 5, Holder)];
        Install(listed);
        var tight = Plan();
        Assert.AreEqual(3 + 1, tight.Limits.MaxObjects, "the holder and its two items, plus the one the limit adds");
        Assert.AreEqual(2, tight.Limits.MaxPrototypes, "the critter's and the items' prototypes");
        var snapshot = Load(tight);
        Assert.AreEqual(3, snapshot.Objects.Count);
        Assert.AreEqual(tight.Limits.MaxObjects - 1, snapshot.Objects.Count, "MaxObjects parity with the builder");
        Assert.AreEqual(tight.Limits.MaxPrototypes, snapshot.Objects.Select(o => o.PrototypeNumber).Distinct().Count(), "MaxPrototypes parity with the builder");
        Assert.AreEqual(2, snapshot.Objects.Count(o => o.Scope == AreaScope.Context), "the held items enter as context rows");

        Install([.. listed, Item(Ground, Outside + 10, Holder, flagged: false), Item(Stranger, Outside + 15, 999)]);
        var bound = Plan();
        Assert.AreEqual(4 + 1, bound.Limits.MaxObjects, "the unlisted item with an admitted parent is counted, the stranger's is not");
        Assert.AreEqual(2, bound.Limits.MaxPrototypes, "the same two prototypes");
        var admitted = Load(bound);
        Assert.AreEqual(3, admitted.Objects.Count, "the builder keeps the unlisted unflagged item out");
        Assert.IsTrue(admitted.Objects.Count < bound.Limits.MaxObjects, "an upper bound, so the load stays inside the limit");
    }

    [TestMethod]
    public void The_plan_and_the_builder_leave_an_item_without_a_usable_location_out()
    {
        // ARC-WORLD-2098: an item with no location field, one whose location reads negative as a 32-bit tile and one with bit 31 set stand nowhere the window can place;
        // the builder files them as Unknown and admits none even when a holder in the window lists them (decided: not admitted; no installed map carries such an item,
        // see the ledger). The plan counts none of the three, so its count is the builder's.
        const int NoLocation = 47, Negative = 48, High = 49;
        Install([Critter(Holder, Standing, NoLocation, Negative, High), ItemWithoutLocation(NoLocation, Holder), Item(Negative, 0xFFFFFFFFL | (80L << 32), Holder), Item(High, 0x80000000L | (80L << 32), Holder)]);
        var planned = Plan();
        Assert.AreEqual(1 + 1, planned.Limits.MaxObjects, "only the holder");
        Assert.AreEqual(1, planned.Limits.MaxPrototypes, "only the holder's prototype");
        using var owner = planned.Open();
        var report = owner.Inspect();
        Assert.AreEqual(1, report.Snapshot!.Objects.Count, "the builder admits the holder alone");
        Assert.AreEqual(3, report.Issues.Count(i => i.Code == AreaErrorCode.UnknownLocation), "the three items are filed as Unknown: " + string.Join(",", report.Issues));
    }

    [TestMethod]
    public void A_template_window_counts_its_generated_sectors_objects_and_the_held_items_of_a_holder_standing_in_one()
    {
        // The holder stands in the generated sector (0, 0) (a template window sector); the template carries one object, which each of the three generated sectors gets.
        Install([Critter(Holder, 10L | (10L << 32), Held), Item(Held, Outside, Holder)], template: Sector(Record(Id(0), location: 70L | (80L << 32), parent: Id(1, 7003))));
        var planned = Plan();
        Assert.AreEqual(3 + 2 + 1, planned.Limits.MaxObjects, "three template objects, the holder and its item, plus one");
        Assert.AreEqual(3, planned.Limits.MaxPrototypes, "the critter's, the item's and the template object's");
        var snapshot = Load(planned);
        Assert.AreEqual(planned.Limits.MaxObjects - 1, snapshot.Objects.Count);
        Assert.AreEqual(planned.Limits.MaxPrototypes, snapshot.Objects.Select(o => o.PrototypeNumber).Distinct().Count());
        Assert.AreEqual(3, snapshot.Sectors.Count(s => s.Template is not null));
        Assert.IsTrue(snapshot.Objects.Any(o => o.Key.Kind == AreaSourceKind.Mobile && o.Scope == AreaScope.Context && o.WorldX >= 700), "the held item keeps its own location");
    }

    [TestMethod]
    public void A_map_patch_line_reaches_an_admitted_held_item_outside_the_window()
    {
        // The held item has a GUID; map.patch switches it off. The builder applies the patch to the context row it admits, as to any mobile object; the plan binds the patch.
        Install([Critter(true, Holder, Standing, Held), Item(Held, Outside, Holder, guid: true)]);
        var guid = new Guid(GuidId(Held).AsSpan(8, 16));
        Loose("modules/Mod/rules/map.patch", Encoding.ASCII.GetBytes("# switch the held item off\r\nG_" + guid.ToString("D").ToUpperInvariant().Replace('-', '_') + ":obj_flag OF_OFF\r\n"));
        var planned = Plan();
        Assert.IsNotNull(planned.Plan.MapPatch, "the plan binds map.patch");
        var snapshot = Load(planned);
        var item = snapshot.Objects.Single(o => o.Scope == AreaScope.Context && o.Key.Kind == AreaSourceKind.Mobile);
        CollectionAssert.AreEqual(new[] { 2 }, item.MapPatch!.Lines.ToArray(), "the patch line reached the held item");
        Assert.AreEqual(2L, item.EffectiveFields.Single(f => f.Slot == 18).Number & 2, "OF_OFF over the item's flags");
        Assert.IsNull(snapshot.Objects.Single(o => o.Key.Kind == AreaSourceKind.Mobile && o.Scope == AreaScope.Core).MapPatch, "the holder has no line");
    }

    [TestMethod]
    public void A_whole_map_binds_the_generated_sectors_around_its_own_only_when_asked_and_keeps_them_apart_from_the_map()
    {
        // The map's one own sector (1, 1) has three neighbours without a file inside the 2×2 map; the five outside it stay empty.
        Install([Critter(Holder, Standing)], template: Sector(Record(Id(0), location: 70L | (80L << 32), parent: Id(1, 7003))));
        using var stack = Stack();
        var catalog = WorldCatalog.Open(stack);
        var plain = AreaMapPlans.Create(stack, catalog, "test", null).Plan!;
        Assert.AreEqual(0, plain.Plan.Surround.Count, "a reader of the map's own data binds none");
        var bare = Load(plain);
        Assert.AreEqual(0, bare.SurroundTerrain.Count + bare.SurroundObjects.Count);

        var around = AreaMapPlans.Create(stack, catalog, "test", null, surround: true).Plan!;
        CollectionAssert.AreEquivalent(new[] { (0L, 0L), (1L, 0L), (0L, 1L) }, around.Plan.Surround.Select(s => (s.Coordinate.X, s.Coordinate.Y)).ToArray());
        var snapshot = Load(around);
        Assert.AreEqual(3 * 4096, snapshot.SurroundTerrain.Count);
        Assert.AreEqual(4096 * 4, snapshot.DrawnTerrain.Count);
        CollectionAssert.AreEquivalent(new[] { (6L, 16L), (70L, 16L), (6L, 80L) }, snapshot.SurroundObjects.Select(o => (o.WorldX!.Value, o.WorldY!.Value)).ToArray(),
            "the template's object stands at its place in each generated sector");
        Assert.IsTrue(snapshot.SurroundObjects.All(o => snapshot.Visuals.Any(v => v.Key.Object == o.Key)), "each has a body to draw");
        // The map itself is what it was: its sectors, terrain, objects and extent.
        Assert.AreEqual(bare.Sectors.Count, snapshot.Sectors.Count);
        Assert.AreEqual(bare.Terrain.Count, snapshot.Terrain.Count);
        CollectionAssert.AreEqual(bare.Objects.Select(o => o.Key).ToArray(), snapshot.Objects.Select(o => o.Key).ToArray());
        Assert.IsNull(snapshot.Window);
    }

    [TestMethod]
    public void A_template_that_cannot_be_read_costs_a_whole_map_its_surroundings_and_not_the_map()
    {
        Install([Critter(Holder, Standing)], template: [1, 2, 3]);
        using var stack = Stack();
        var plan = AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", null, surround: true);
        Assert.AreEqual(AreaMapPlanStatus.Ready, plan.Status);
        Assert.AreEqual(0, plan.Plan!.Plan.Surround.Count);
        Assert.AreEqual(4096, Load(plan.Plan).DrawnTerrain.Count);
    }

    [TestMethod]
    public void An_npc_that_walked_into_the_window_is_counted_and_read_once_with_what_it_holds()
    {
        // Two NPCs are first placed far outside. The recorded place of one lies in the window, the other's does not (or is on another map). The one that stands in the window by its map data has a recorded place there too.
        const int Walker = 61, Carried = 62, Away = 63;
        Install([Critter(Holder, Standing, Held), Item(Held, Outside, Holder), Critter(Walker, Outside + 20, Carried), Item(Carried, Outside + 20, Walker), Critter(Away, Outside + 25)]);
        string[] ids;
        using (var stack = Stack()) { var catalog = WorldCatalog.Open(stack); ids = [.. catalog.ReadMobiles(catalog.Find("test")!).Objects.Select(o => o.OwnIdSha256)]; }
        var runtime = Plan().Plan.RuntimeMap;
        AreaObjectPlace At(int index, long x, long y, int map) => new(map, ids[index], x, y);

        var without = Load(Plan(At(2, 200, 80, runtime), At(4, 70, 80, runtime + 1)));
        CollectionAssert.AreEqual(new[] { 0, 1 }, without.Objects.Select(o => o.Key.SourceIndex).ToArray(), "a place outside the window or on another map brings nobody");

        var planned = Plan(At(0, 71, 80, runtime), At(2, 72, 80, runtime), At(4, 200, 80, runtime));
        Assert.AreEqual(4 + 1, planned.Limits.MaxObjects, "the holder, the walker and an item of each");
        var snapshot = Load(planned);
        CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, snapshot.Objects.Select(o => o.Key.SourceIndex).ToArray(), "each once, the one far away not");
        var walker = snapshot.Objects.Single(o => o.Key.SourceIndex == 2);
        Assert.AreEqual((AreaScope.Context, ids[2], (Outside + 20) & 0xFFFFFFFF), (walker.Scope, walker.Key.ObjectIdSha256, walker.WorldX!.Value), "a row of its map data, without a body of the plan");
        Assert.AreEqual(AreaScope.Core, snapshot.Objects.Single(o => o.Key.SourceIndex == 0).Scope, "one that never left the window keeps its scope");
    }

    private AreaMapPlan Plan(params AreaObjectPlace[] places)
    {
        using var stack = Stack();
        var result = AreaMapPlans.CreateWindow(stack, WorldCatalog.Open(stack), "test", new(1, 1), radius: 0, places: places);
        Assert.AreEqual(AreaMapPlanStatus.Ready, result.Status, result.Detail);
        return result.Plan!;
    }

    private static AreaSnapshot Load(AreaMapPlan plan)
    {
        using var owner = plan.Open();
        var report = owner.Inspect();
        Assert.IsTrue(report.IsComplete, string.Join(',', report.Issues));
        return report.Snapshot!;
    }

    /// <summary>tig.dat, arcanum1.dat with the name tables, module <c>Mod</c> with the 2×2 map "test" (its own sector (1, 1), grass variant 0 elsewhere, the template),
    /// the prototypes 7001 (critter), 7002 (item) and 7003 (scenery) and the map's mobile file.</summary>
    private void Install(byte[][] aggregate, byte[]? template = null)
    {
        byte[] table = "{0}{fixture}"u8.ToArray();
        File.WriteAllBytes(Path.Combine(_root, "tig.dat"), Dat());
        File.WriteAllBytes(Path.Combine(_root, "arcanum1.dat"), Dat(
            ("art/container/container.mes", table), ("art/facade/facadename.mes", table), ("art/item/item_ground.mes", table), ("art/monster/monster.mes", table),
            ("art/portal/portal.mes", table), ("art/scenery/fixture.art", Art()), ("art/scenery/scenery.mes", "{0}{fixture.art}"u8.ToArray()), ("art/tile/stonebse0a.art", Art()),
            ("art/tile/tilename.mes", "{0}{stone/}{100}{stone/}{200}{stone/}{300}{stone/}{400}{end/}"u8.ToArray()), ("art/unique_npc/unique_npc.mes", table),
            ("art/wall/structure.mes", table), ("art/wall/wallname.mes", table)));
        File.WriteAllBytes(Path.Combine(_root, "arcanum2.dat"), Dat(("rules/other.mes", "{0}{x}"u8.ToArray())));
        Directory.CreateDirectory(Path.Combine(_root, "modules"));
        var properties = new byte[24]; BinaryPrimitives.WriteInt64LittleEndian(properties.AsSpan(8), 128); BinaryPrimitives.WriteInt64LittleEndian(properties.AsSpan(16), 128);
        var terrain = new byte[32 + 8]; BinaryPrimitives.WriteSingleLittleEndian(terrain, 1.2f); BinaryPrimitives.WriteInt64LittleEndian(terrain.AsSpan(8), 2); BinaryPrimitives.WriteInt64LittleEndian(terrain.AsSpan(16), 2);
        // The editor's copy of every mobile object lies in the module archive; the owner checks the mobile file against it.
        var editors = aggregate.Select((record, index) => ($"maps/test/{index}.mob", record));
        File.WriteAllBytes(Path.Combine(_root, "modules", "Mod.dat"), Dat([.. new[] { ("maps/test/" + Start + ".sec", Sector()), ("maps/test/map.prp", properties), ("maps/test/terrain.tdf", terrain),
            ("rules/maplist.mes", "{5000}{test, 128, 128}"u8.ToArray()) }.Concat(editors).OrderBy(e => e.Item1, StringComparer.Ordinal)]));
        Loose("data/terrain/terrain.mes", "{0}{Grass}\n"u8.ToArray());
        Loose("data/terrain/grass/0.sec", template ?? Sector());
        Loose("data/proto/007001 - critter.pro", TypedPrototype(7001, 16));
        Loose("data/proto/007002 - item.pro", TypedPrototype(7002, 5));
        Loose("data/proto/007003 - scenery.pro", Scenery(7003));
        Loose("modules/Mod/maps/" + WorldCatalog.AggregateName("test"), [.. new byte[16], .. aggregate.SelectMany(r => r)]);
    }

    /// <summary>The identity tests' prototype (a scenery object of number 7001) renumbered: its own ID follows its parent's (kind -1) in the record.</summary>
    private static byte[] Scenery(int number)
    {
        var bytes = Prototype();
        Id(1, number).CopyTo(bytes, 4 + 24);
        return bytes;
    }

    /// <summary>An item (type 5) that carries no location field at all.</summary>
    private static byte[] ItemWithoutLocation(int own, int holder)
    {
        using var s = new MemoryStream(); I32(s, 119); s.Write(Id(1, 7002)); s.Write(Id(1, own)); I32(s, 5);
        s.Write(new byte[] { 2, 0 }); I32(s, 0x40000); I32(s, 0); I32(s, 2); I32(s, 0);
        I32(s, 0x1000); s.WriteByte(1); s.Write(Id(1, holder)); return s.ToArray();
    }

    private ContentStack Stack()
    {
        var discovery = ContentMountPlan.Discover(_root, "Mod");
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        return opened.Stack!;
    }

    private void Loose(string relative, byte[] bytes)
    {
        var path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }
}
