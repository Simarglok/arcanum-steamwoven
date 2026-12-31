using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.StaticObjects;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Data.Tests.Area.AreaIdentityTests;

namespace Arcanum.Data.Tests.Area;

/// <summary>ARC-DATA-032 window plans on synthetic fixtures: the window's own sectors from the module archive, its generated
/// sectors from terrain template inputs, and the owner's refusals of an inconsistent window.</summary>
[TestClass]
public sealed class AreaWindowTests
{
    private const long Own = 67108865; // sector (1, 1)
    private static readonly AreaInputKey Template = new(AreaSourceRole.TerrainTemplate);
    private const string TemplatePath = "terrain/grass/67108865.sec";

    [TestMethod]
    public void A_window_loads_its_own_sectors_and_moves_a_template_into_a_generated_one()
    {
        // The template is its folder's sector (1, 1): its record lies at tile (70, 80), its light at (65, 66).
        var template = SectorWithLight(65, 66, Record(Id(0), location: 70L | (80L << 32)));
        var window = new AreaWindow([new(new(1, 1), AreaScope.Core, null), new(new(0, 0), AreaScope.Context, Template, TemplatePath)]);
        using var f = new Fixture([(Own, [])], selection: AreaSectorSelection.Window, window: window, extraInputs: [(Template, template)],
            limits: new() { MaxTerrainTemplates = 1 }, resourceEntries: Resources());
        var snapshot = f.Owner.LoadStrict();

        Assert.AreEqual("arc-data-032-window-original-rules-v1", snapshot.Profile);
        var own = snapshot.Sectors.Single(s => s.Coordinate == new AreaSectorCoordinate(1, 1));
        Assert.AreEqual((AreaScope.Core, true, (AreaInputKey?)null), (own.Scope, own.Present, own.Template));
        Assert.IsNotNull(own.DatOrdinal);
        var generated = snapshot.Sectors.Single(s => s.Coordinate == new AreaSectorCoordinate(0, 0));
        Assert.AreEqual((AreaScope.Context, true, (AreaInputKey?)Template, (int?)null), (generated.Scope, generated.Present, generated.Template, generated.DatOrdinal));
        Assert.AreEqual(Hash(template), generated.PayloadSha256);
        // Tile (70, 80) of the template slot is tile (6, 16) of sector (0, 0); the light moves the same way.
        var placed = snapshot.Objects.Single(o => o.Key.Sector == new AreaSectorCoordinate(0, 0).Packed);
        Assert.AreEqual((6L, 16L, AreaScope.Context), (placed.WorldX!.Value, placed.WorldY!.Value, placed.Scope));
        Assert.AreEqual((1, 2), (generated.Lights[0][2], generated.Lights[0][3]));
        Assert.AreEqual(2 * 4096, snapshot.Terrain.Count);
        Assert.AreEqual((1, 1, 0), (snapshot.Reconciliation.CoreSectors, snapshot.Reconciliation.ContextPresent, snapshot.Reconciliation.ContextMissing));
    }

    [TestMethod]
    public void The_owner_refuses_an_inconsistent_window()
    {
        var template = Sector();
        var window = new AreaWindow([new(new(1, 1), AreaScope.Core, null), new(new(0, 0), AreaScope.Context, Template, TemplatePath)]);
        AreaErrorCode Refused(AreaSectorSelection selection, AreaWindow? plan, (AreaInputKey, byte[])[]? inputs, int templates = 1) =>
            Throws<AreaException>(() => new Fixture([(Own, [])], selection: selection, window: plan, extraInputs: inputs,
                limits: new() { MaxTerrainTemplates = templates }).Dispose()).Issue.Code;

        // A window without the window selection, the selection without a window, a template input without a window.
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Refused(AreaSectorSelection.AllSectors, window, [(Template, template)]));
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Refused(AreaSectorSelection.Window, null, null));
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Refused(AreaSectorSelection.TownmapComponent, null, [(Template, template)]));
        // A window template that is no input, a template input the window does not use, no core sector, a repeated sector.
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Refused(AreaSectorSelection.Window, window, null));
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Refused(AreaSectorSelection.Window, new([new(new(1, 1), AreaScope.Core, null)]), [(Template, template)]));
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Refused(AreaSectorSelection.Window, new([new(new(0, 0), AreaScope.Context, Template, TemplatePath)]), [(Template, template)]));
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Refused(AreaSectorSelection.Window,
            new([new(new(1, 1), AreaScope.Core, null), new(new(1, 1), AreaScope.Context, Template, TemplatePath)]), [(Template, template)]));
        // A template key of another role, a scope other than core or context, a missing entry.
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Refused(AreaSectorSelection.Window,
            new([new(new(1, 1), AreaScope.Core, null), new(new(0, 0), AreaScope.Context, new AreaInputKey(AreaSourceRole.Prototype, 7001))]), null));
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Refused(AreaSectorSelection.Window,
            new([new(new(1, 1), AreaScope.Core, null), new(new(0, 0), AreaScope.Outside, Template, TemplatePath)]), [(Template, template)]));
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Refused(AreaSectorSelection.Window, new([new(new(1, 1), AreaScope.Core, null), null!]), null));
        // A template without its path, a path without a template, a path outside terrain/.
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Refused(AreaSectorSelection.Window,
            new([new(new(1, 1), AreaScope.Core, null), new(new(0, 0), AreaScope.Context, Template)]), [(Template, template)]));
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Refused(AreaSectorSelection.Window, new([new(new(1, 1), AreaScope.Core, null, TemplatePath)]), null));
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Refused(AreaSectorSelection.Window,
            new([new(new(1, 1), AreaScope.Core, null), new(new(0, 0), AreaScope.Context, Template, "maps/x/1.sec")]), [(Template, template)]));
        // More templates, or more window sectors, than the limits admit.
        Assert.AreEqual(AreaErrorCode.BudgetExceeded, Refused(AreaSectorSelection.Window, window, [(Template, template)], templates: 0));
        var wide = new AreaWindow(Enumerable.Range(0, 21).Select(i => new AreaWindowSector(new(i, 0), i == 0 ? AreaScope.Core : AreaScope.Context, null)).ToArray());
        Assert.AreEqual(AreaErrorCode.BudgetExceeded, Refused(AreaSectorSelection.Window, wide, null));
    }

    [TestMethod]
    public void A_window_sector_the_module_does_not_hold_stops_the_load()
    {
        var window = new AreaWindow([new(new(1, 1), AreaScope.Core, null), new(new(2, 2), AreaScope.Core, null)]);
        using var f = new Fixture([(Own, [])], selection: AreaSectorSelection.Window, window: window);
        Assert.IsTrue(f.Owner.Inspect().Issues.Any(i => i.Code == AreaErrorCode.MissingSource && i.Stage == AreaStage.Selection));
    }

    [TestMethod]
    public void A_window_admits_the_items_its_holder_lists_wherever_they_lie_and_no_other_outside_record()
    {
        // ARC-WORLD-2036: a held item keeps the location it had when it was made or picked up. The holder (an NPC at tile 70,80, core sector 1,1) lists two items located
        // in sector 10,1; they enter as context rows, so the inventory view finds every list element. An outside item of a holder the window does not hold, one
        // with no parent, and one with a parent the holder does not list (a ground item, #3761), stay out; one the holder lists with the holder as parent but no inventory flag is held too (ARC-DATA-4019: the original reads the list and the parent, not OF_INVENTORY).
        const int Holder = 41, Held = 42, HeldToo = 43, Stranger = 44, Loose = 45, Ground = 46, Unflagged = 47;
        var window = new AreaWindow([new(new(1, 1), AreaScope.Core, null)]);
        byte[][] aggregate =
        [
            Critter(Holder, 70L | (80L << 32), Held, HeldToo, Unflagged), Item(Held, 700L | (80L << 32), Holder), Item(HeldToo, 705L | (81L << 32), Holder),
            Item(Stranger, 710L | (80L << 32), 999), Item(Loose, 720L | (80L << 32), null), Item(Ground, 730L | (80L << 32), Holder, flagged: false),
            Item(Unflagged, 740L | (80L << 32), Holder, flagged: false),
        ];
        using var f = new Fixture([(Own, [])], aggregate, selection: AreaSectorSelection.Window, window: window, resourceEntries: Resources(),
            prototype: TypedPrototype(7001, 16), extraPrototype: TypedPrototype(7002, 5));
        var report = f.Owner.Inspect();
        Assert.IsTrue(report.IsComplete, string.Join(',', report.Issues));
        var snapshot = report.Snapshot!;
        var mobiles = snapshot.Objects.Where(o => o.Key.Kind == AreaSourceKind.Mobile).OrderBy(o => o.Key.SourceIndex).ToArray();
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 6 }, mobiles.Select(o => o.Key.SourceIndex).ToArray(), "the holder, then its three listed items, in record order");
        CollectionAssert.AreEqual(new[] { AreaScope.Core, AreaScope.Context, AreaScope.Context, AreaScope.Context }, mobiles.Select(o => o.Scope).ToArray());
        Assert.IsTrue(mobiles.Skip(1).All(o => o.Disposition == AreaDisposition.ContextOnly && o.WorldX >= 700), "the item keeps its own location and has no body");
        Assert.AreEqual(0, snapshot.Visuals.Count(v => v.Key.Object is { } key && key.SourceIndex > 0), "no body for the held items");
        // The reconciliation still counts by serialized location: the five items lie outside.
        Assert.AreEqual((7, 1, 0, 6, 0), (snapshot.Reconciliation.Aggregate, snapshot.Reconciliation.CoreMobiles, snapshot.Reconciliation.ContextMobiles, snapshot.Reconciliation.OutsideMobiles, snapshot.Reconciliation.UnknownMobiles));
    }

    /// <summary>A prototype of <paramref name="type"/> whose every integer field is 0 (the art id: none, so no body is drawn) and every other field null.</summary>
    internal static byte[] TypedPrototype(int number, int type)
    {
        using var s = new MemoryStream(); I32(s, 119); s.Write(Id(-1)); s.Write(Id(1, number)); I32(s, type);
        for (var word = 0; word < StaticObjectLoader.MaskWords(type); word++) I32(s, 0);
        var kinds = StaticObjectLoader.FieldsFor(type);
        for (var slot = 0; slot < kinds.Length; slot++)
        {
            if (kinds[slot] != StaticObjectLoader.WireKind.I32) s.WriteByte(0);
            else I32(s, slot == 0 ? -1 : slot == 11 ? 100 : 0);
        }
        return s.ToArray();
    }

    /// <summary>An object ID of kind 2 (a GUID, which a map patch line names) whose payload carries <paramref name="n"/>.</summary>
    internal static byte[] GuidId(int n) { var id = Id(2); BitConverter.GetBytes(n).CopyTo(id, 8); BitConverter.GetBytes(~n).CopyTo(id, 20); return id; }

    internal static byte[] Critter(int own, long location, params int[] listed) => Critter(false, own, location, listed);

    internal static byte[] Critter(bool guid, int own, long location, params int[] listed)
    {
        byte[] Ref(int n) => guid ? GuidId(n) : Id(1, n);
        using var s = new MemoryStream(); I32(s, 119); s.Write(Id(1, 7001)); s.Write(Ref(own)); I32(s, 16);
        // Mask words 0..4: the location (slot 1) and, when it lists items, the critter's inventory list (slot 56: word 2, bit 20).
        s.Write(new byte[] { (byte)(listed.Length > 0 ? 2 : 1), 0 }); I32(s, 2); I32(s, 0); I32(s, listed.Length > 0 ? 1 << 20 : 0); I32(s, 0); I32(s, 0);
        s.WriteByte(1); I64(s, location);
        if (listed.Length > 0)
        {
            s.WriteByte(1); I32(s, 24); I32(s, listed.Length); I32(s, 0);
            foreach (var item in listed) s.Write(Ref(item));
            I32(s, 1); I32(s, (1 << listed.Length) - 1);
        }
        return s.ToArray();
    }

    /// <summary>An item (type 5) with a location, the inventory object flag when <paramref name="flagged"/> and, when <paramref name="holder"/> is given, a parent handle (slot 37) naming that object.</summary>
    internal static byte[] Item(int own, long location, int? holder, bool flagged = true, bool guid = false, int prototype = 7002)
    {
        byte[] Ref(int n) => guid ? GuidId(n) : Id(1, n);
        using var s = new MemoryStream(); I32(s, 119); s.Write(Id(1, prototype)); s.Write(Ref(own)); I32(s, 5);
        s.Write(new byte[] { 3, 0 }); I32(s, 0x40002); I32(s, 0); I32(s, 2); I32(s, 0);
        s.WriteByte(1); I64(s, location); I32(s, flagged ? 0x1000 : 0);
        if (holder is { } parent) { s.WriteByte(1); s.Write(Ref(parent)); } else s.WriteByte(0);
        return s.ToArray();
    }

    /// <summary>The fixture's resources with tile names as the universal rules read them (a name ends at '/').</summary>
    private static (string, byte[])[] Resources() =>
        [("tile.mes", "{0}{stone/}{100}{stone/}{200}{stone/}{300}{stone/}{400}{end/}"u8.ToArray()), ("facade.mes", "{0}{fixture}"u8.ToArray()),
         ("scenery.mes", "{0}{fixture.art}"u8.ToArray()), ("art/tile/stonebse0a.art", Art()), ("art/scenery/fixture.art", Art())];

    private static byte[] SectorWithLight(int x, int y, params byte[][] records)
    {
        var tail = Sector(records).AsSpan(4).ToArray();
        var bytes = new byte[4 + 48 + tail.Length];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4 + 8), x); BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4 + 12), y);
        tail.CopyTo(bytes.AsSpan(52));
        return bytes;
    }
}

/// <summary>ARC-DATA-032: the window plan's own refusals on a synthetic loose-file installation (no module archive, so a
/// window that resolves stops at the module archive check).</summary>
[TestClass]
public sealed class AreaWindowPlanTests
{
    private string _root = null!;

    [TestInitialize]
    public void Create()
    {
        Directory.CreateDirectory(_root = Path.Combine(Path.GetTempPath(), "arc-window-" + Guid.NewGuid().ToString("N")));
        File.WriteAllBytes(Path.Combine(_root, "tig.dat"), Dat());
        Directory.CreateDirectory(Path.Combine(_root, "modules", "Mod"));
    }

    [TestCleanup]
    public void Remove() => Directory.Delete(_root, recursive: true);

    [TestMethod]
    public void A_window_is_refused_for_an_unknown_map_missing_types_a_centre_outside_or_a_filled_sector()
    {
        // A 3×3-sector map of grass: variant 0 everywhere but (2, 2), whose variant 1 has no template.
        Write("modules/Mod/maps/alpha/map.prp", Properties(3 * 64, 3 * 64));
        Write("modules/Mod/maps/alpha/terrain.tdf", Grid(3, 3, [0, 0, 0, 0, 0, 0, 0, 0, 1]));
        Write("modules/Mod/maps/alpha/1.sec", Sector());
        using (var noTypes = Stack())
        {
            var catalog = Arcanum.Data.Maps.WorldCatalog.Open(noTypes);
            var missing = AreaMapPlans.CreateWindow(noTypes, catalog, "alpha", new(1, 1));
            Assert.AreEqual((AreaMapPlanStatus.MissingSource, "terrain types: Missing"), (missing.Status, missing.Detail));
        }
        Write("data/terrain/terrain.mes", "{0}{Grass}\n"u8.ToArray());
        Write("data/terrain/grass/0.sec", Sector());
        using var stack = Stack();
        var map = Arcanum.Data.Maps.WorldCatalog.Open(stack);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaMapPlans.CreateWindow(stack, map, "alpha", new(1, 1), AreaMapPlans.MaxWindowRadius + 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaMapPlans.CreateWindow(stack, map, "alpha", new(1, 1), -1));
        Assert.AreEqual(AreaMapPlanStatus.UnknownMap, AreaMapPlans.CreateWindow(stack, map, "beta", new(1, 1)).Status);
        Assert.AreEqual(AreaMapPlanStatus.OutsideMap, AreaMapPlans.CreateWindow(stack, map, "alpha", new(3, 0)).Status);
        // Radius 0 around (0, 0): core (0, 0), ring (0..1, 0..1) clipped at the map's edge; every sector resolves, so the
        // plan goes on to the module archive, which a loose installation lacks.
        var edge = AreaMapPlans.CreateWindow(stack, map, "alpha", new(0, 0), radius: 0);
        Assert.AreEqual((AreaMapPlanStatus.MissingSource, "module archive"), (edge.Status, edge.Detail));
        // Radius 1 around (1, 1) reaches (2, 2), which the original would fill.
        var filled = AreaMapPlans.CreateWindow(stack, map, "alpha", new(1, 1));
        Assert.AreEqual((AreaMapPlanStatus.UnsupportedSource, "sector (2, 2) is Fill"), (filled.Status, filled.Detail));
    }

    [TestMethod]
    public void A_map_opens_as_a_window_when_two_open_cells_face_each_other_over_the_border_of_its_own_sectors()
    {
        // The own sector (1, 1) of a 3×3 map in the middle of the template's grass. One blocked side cell of each keeps the other's open one shut.
        Write("modules/Mod/maps/alpha/map.prp", Properties(3 * 64, 3 * 64));
        Write("modules/Mod/maps/alpha/terrain.tdf", Grid(3, 3, new ushort[9]));
        Write("data/terrain/terrain.mes", "{0}{Grass}\n"u8.ToArray());
        var own = $"modules/Mod/maps/alpha/{new Arcanum.Data.Maps.WorldSectorCoordinate(1, 1).Id}.sec";
        Assert.IsTrue(Opens(_ => false, _ => false), "open ground on both sides");
        Assert.IsFalse(Opens(_ => true, _ => false), "the map's own sector is blocked");
        Assert.IsFalse(Opens(_ => false, _ => true), "the ground around it is blocked");
        Assert.IsFalse(Opens(cell => cell != 63 + 64 * 5, cell => cell != 64 * 6), "the open cells do not face each other");
        Assert.IsTrue(Opens(cell => cell != 63 + 64 * 5, cell => cell != 64 * 5), "one pair to the east");
        Assert.IsTrue(Opens(cell => cell != 64 * 5, cell => cell != 63 + 64 * 5), "one pair to the west");
        Assert.IsTrue(Opens(cell => cell != 9, cell => cell != 9 + 64 * 63), "one pair to the north");
        Assert.IsTrue(Opens(cell => cell != 9 + 64 * 63, cell => cell != 9), "one pair to the south");
        Write("data/terrain/terrain.mes", "{0}{Rock}\n"u8.ToArray());
        Assert.IsFalse(Opens(_ => false, _ => false), "a sector the original would fill has no template to walk on");

        bool Opens(Func<int, bool> ownBlocked, Func<int, bool> templateBlocked)
        {
            Write(own, MaskedSector(ownBlocked)); Write("data/terrain/grass/0.sec", MaskedSector(templateBlocked));
            using var stack = Stack();
            var catalog = Arcanum.Data.Maps.WorldCatalog.Open(stack);
            return AreaMapPlans.OpensAsWindow(catalog, catalog.Find("alpha")!);
        }
    }

    /// <summary>A sector without objects whose block mask blocks the cells (x + 64·y) the caller names.</summary>
    private static byte[] MaskedSector(Func<int, bool> blocked)
    {
        using var s = new MemoryStream();
        I32(s, 0); s.Write(new byte[16384]); I32(s, 1); I32(s, 0xAA0004);
        I32(s, 0); s.Write(new byte[12]); I32(s, 2); s.Write(new byte[20]);
        var mask = new byte[512];
        for (var cell = 0; cell < 4096; cell++) if (blocked(cell)) mask[cell / 8] |= (byte)(1 << (cell % 8));
        s.Write(mask); I32(s, 0);
        return s.ToArray();
    }

    private ContentStack Stack()
    {
        var discovery = ContentMountPlan.Discover(_root, "Mod");
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        return ContentStack.Open(discovery.Plan!).Stack!;
    }

    private void Write(string relative, byte[] bytes)
    {
        var path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private static byte[] Properties(long width, long height)
    {
        var prp = new byte[24];
        BinaryPrimitives.WriteInt64LittleEndian(prp.AsSpan(8), width); BinaryPrimitives.WriteInt64LittleEndian(prp.AsSpan(16), height);
        return prp;
    }

    private static byte[] Grid(int width, int height, ushort[] words)
    {
        var tdf = new byte[32 + words.Length * 2];
        BinaryPrimitives.WriteSingleLittleEndian(tdf, 1.2f);
        BinaryPrimitives.WriteInt64LittleEndian(tdf.AsSpan(8), width); BinaryPrimitives.WriteInt64LittleEndian(tdf.AsSpan(16), height);
        for (var i = 0; i < words.Length; i++) BinaryPrimitives.WriteUInt16LittleEndian(tdf.AsSpan(32 + i * 2), words[i]);
        return tdf;
    }
}
