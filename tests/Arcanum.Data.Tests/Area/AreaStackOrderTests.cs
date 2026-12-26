using System.Buffers.Binary;
using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Data.Tests.Area.AreaIdentityTests;

namespace Arcanum.Data.Tests.Area;

/// <summary>ARC-DATA-018: whole-map resources resolve in content-stack order, on synthetic
/// installations (plans from <see cref="AreaMapPlans"/>) and on owner plans with an explicit order.</summary>
[TestClass]
public sealed class AreaStackOrderTests
{
    private const long Start = 67108865;
    private static readonly byte[] Tile = "{0}{stone/}{100}{stone/}{200}{stone/}{300}{stone/}{400}{end/}"u8.ToArray();
    private static readonly byte[] Table = "{0}{fixture}"u8.ToArray();
    private static readonly byte[] Scenery = "{0}{fixture.art}"u8.ToArray();
    private string _root = null!;

    [TestInitialize]
    public void Create() => Directory.CreateDirectory(_root = Path.Combine(Path.GetTempPath(), "arc-stackorder-" + Guid.NewGuid().ToString("N")));

    [TestCleanup]
    public void Remove() => Directory.Delete(_root, recursive: true);

    [TestMethod]
    public void A_plan_reads_each_resource_from_the_source_that_wins_it()
    {
        // arcanum1 holds everything; Arcanum4 (above it) overrides the scenery ART; the module
        // folder (top of the stack) overrides the tile ART with a loose file; tig.dat (bottom)
        // holds an ART of its own; arcanum2 wins nothing and is no input.
        var tailed = (byte[])[.. Art(), 0];
        Install(arcanum1: Base(("art/scenery/fixture.art", Art())), arcanum4: Dat(("art/scenery/fixture.art", tailed)), tig: Dat(("art/blank.art", Art())));
        Loose("modules/Mod/art/tile/stonebse0a.art", tailed);
        using var stack = Stack();
        var result = AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", data: null);
        Assert.AreEqual(AreaMapPlanStatus.Ready, result.Status, result.Detail);
        var plan = result.Plan!;
        var order = plan.Plan.ResourceOrder;
        var arcanum4 = order.Single(s => s.Key.Role == AreaSourceRole.Archive && plan.Files.Single(f => f.Key == s.Key).Path.EndsWith("Arcanum4.dat", StringComparison.Ordinal)).Key;
        var tig = order.Single(s => s.Key.Role == AreaSourceRole.Archive && s.Key != arcanum4).Key;
        CollectionAssert.AreEqual(new[] { new AreaResourceSource(new(AreaSourceRole.Loose, 1), "art/tile/stonebse0a.art"), new(arcanum4), new(new(AreaSourceRole.Resource1)), new(tig) }, order.ToArray());
        Assert.IsFalse(plan.Files.Any(f => f.Key.Role == AreaSourceRole.Resource2));
        Assert.AreEqual(3, plan.Limits.MaxResourceInputs); // Arcanum4, tig.dat and the loose tile

        using var owner = plan.Open();
        var snapshot = owner.LoadStrict();
        Assert.IsTrue(snapshot.Terrain.Count > 0);
        Assert.IsTrue(snapshot.Visuals.Where(v => v.Key.Kind == AreaSourceKind.Terrain).All(v => v.Entry.Source == new AreaInputKey(AreaSourceRole.Loose, 1)));
        var scenery = snapshot.Visuals.Single(v => v.Key.Kind == AreaSourceKind.Static);
        Assert.AreEqual(arcanum4, scenery.Entry.Source);
        Assert.AreEqual(Hash(tailed), scenery.PayloadSha256);
        // A selected frame is read again from the loose input it names.
        using var lease = owner.AcquireSelectedFrame(snapshot, snapshot.Visuals.First(v => v.Key.Kind == AreaSourceKind.Terrain).Key);
        Assert.IsTrue(lease.PixelByteCount > 0);
    }

    [TestMethod]
    public void Name_tables_prototypes_and_the_aggregate_come_from_their_winners()
    {
        // The scenery names are a loose file in data/, above every base archive; the prototype is
        // an archive member of Arcanum4.dat, read from memory when the plan opens.
        Install(arcanum1: Base(("art/scenery/other.art", Art())), arcanum4: Dat(("proto/007001 - test.pro", Prototype())), prototypeLoose: false);
        Loose("data/art/scenery/scenery.mes", "{0}{other.art}"u8.ToArray());
        using var stack = Stack();
        var result = AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", data: null);
        Assert.AreEqual(AreaMapPlanStatus.Ready, result.Status, result.Detail);
        var plan = result.Plan!;
        var names = plan.Plan.Mappings.Single(m => m.Role == AreaMappingRole.Scenery);
        Assert.AreEqual(AreaSourceRole.Loose, names.Entry.Source.Role);
        Assert.IsFalse(plan.Plan.Mappings.Any(m => m.Role == AreaMappingRole.MissingPolicy)); // absent: the masks are rebuilt (N3)
        var prototype = plan.Files.Single(f => f.Key == new AreaInputKey(AreaSourceRole.Prototype, 7001));
        Assert.IsNotNull(prototype.Member);
        Assert.IsTrue(prototype.Path.EndsWith("Arcanum4.dat", StringComparison.Ordinal));
        using var owner = plan.Open();
        var snapshot = owner.LoadStrict();
        Assert.AreEqual(Hash(Prototype()), snapshot.Inputs.Single(i => i.Key.Role == AreaSourceRole.Prototype).Sha256);
        Assert.AreEqual(1, snapshot.Visuals.Count(v => v.Key.Kind == AreaSourceKind.Static));
    }

    [TestMethod]
    public void A_module_copy_of_a_prototype_is_ignored_and_a_module_only_prototype_is_missing()
    {
        // ARC-DATA-026: the original reads prototypes before it mounts the module.
        var changed = Prototype(); changed[^1] ^= 1;
        Install(arcanum1: Base());
        Loose("modules/Mod/proto/007001 - test.pro", changed);
        using (var stack = Stack())
        {
            var result = AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", data: null);
            Assert.AreEqual(AreaMapPlanStatus.Ready, result.Status, result.Detail);
            var prototype = result.Plan!.Files.Single(f => f.Key == new AreaInputKey(AreaSourceRole.Prototype, 7001));
            Assert.IsTrue(prototype.Path.EndsWith(Path.Combine("data", "proto", "007001 - test.pro"), StringComparison.Ordinal), prototype.Path);
            Assert.AreEqual(Hash(Prototype()), result.Plan.Plan.Identities.Single(i => i.Key == prototype.Key).Sha256);
        }
        File.Delete(Path.Combine(_root, "data", "proto", "007001 - test.pro"));
        using (var stack = Stack())
        {
            var result = AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", data: null);
            Assert.AreEqual((AreaMapPlanStatus.MissingSource, "prototype 7001"), (result.Status, result.Detail));
        }
        Loose("data/proto/007001 - a.pro", Prototype());
        Loose("data/proto/007001 - b.pro", Prototype());
        using (var stack = Stack())
        {
            var result = AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", data: null);
            Assert.AreEqual((AreaMapPlanStatus.MissingSource, "prototype 7001 is held by two files"), (result.Status, result.Detail));
        }
    }

    [TestMethod]
    public void Name_tables_come_from_the_base_and_step_rules_from_their_load_phase()
    {
        // ARC-DATA-027: name tables, tile names and effects are read at game start, so a module copy is ignored (the
        // module's broken effect table would refuse the steps if read); the module's game effects at module load.
        var effects = "{50}{}"u8.ToArray();
        Install(arcanum1: Base(("art/scenery/fixture.art", Art()), ("rules/effect.mes", effects)));
        Loose("modules/Mod/art/scenery/scenery.mes", "{0}{other.art}"u8.ToArray());
        Loose("modules/Mod/rules/effect.mes", "{x}{y}"u8.ToArray());
        Loose("modules/Mod/rules/gameeffect.mes", "{0}{}"u8.ToArray());
        using (var stack = Stack())
        {
            var result = AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", data: null);
            Assert.AreEqual(AreaMapPlanStatus.Ready, result.Status, result.Detail);
            Assert.AreEqual(new AreaInputKey(AreaSourceRole.Resource1), result.Plan!.Plan.Mappings.Single(m => m.Role == AreaMappingRole.Scenery).Entry.Source);
            using var owner = result.Plan.Open();
            var snapshot = owner.LoadStrict();
            Assert.AreEqual(1, snapshot.Visuals.Count(v => v.Key.Kind == AreaSourceKind.Static), "the base table names fixture.art");
            var steps = Arcanum.Data.Traversal.AreaStepInspector.InspectWholeMap(snapshot, stack, null, 1);
            var sources = steps.InputIdentity.Sources;
            Assert.IsTrue(sources.Any(r => r.Role == "rules/effect.mes" && r.Length == effects.Length), "base effects");
            Assert.IsTrue(sources.Any(r => r.Role == "rules/gameeffect.mes" && r.Length == 5), "module game effects, a loose file");
        }
        // A base copy shadowed by a module copy that is not an input of the plan cannot be bound.
        Loose("data/art/scenery/scenery.mes", Scenery);
        using (var stack = Stack())
            Assert.AreEqual(AreaMapPlanStatus.UnsupportedSource, AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", data: null).Status);
    }

    [TestMethod]
    public void A_base_table_outside_the_resource_order_and_a_module_only_rule_are_refused()
    {
        // Arcanum4.dat holds only a scenery table that a module copy shadows: it wins no art name, so it is no plan input.
        Install(arcanum1: Base(("art/scenery/fixture.art", Art())), arcanum4: Dat(("art/scenery/scenery.mes", Scenery)));
        Loose("modules/Mod/art/scenery/scenery.mes", Scenery);
        using (var stack = Stack())
        {
            var result = AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", data: null);
            Assert.AreEqual(AreaMapPlanStatus.UnsupportedSource, result.Status);
            StringAssert.Contains(result.Detail, "art/scenery/scenery.mes");
        }
        File.Delete(Path.Combine(_root, "Arcanum4.dat"));
        Directory.Delete(Path.Combine(_root, "modules", "Mod"), recursive: true);
        // Effects are read at game start: a copy only the module holds is not read, so the steps have no effect table.
        Loose("modules/Mod/rules/effect.mes", "{50}{}"u8.ToArray());
        using (var stack = Stack())
        {
            var result = AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", data: null);
            Assert.AreEqual(AreaMapPlanStatus.Ready, result.Status, result.Detail);
            using var owner = result.Plan!.Open();
            var snapshot = owner.LoadStrict();
            var error = Throws<Arcanum.Data.Traversal.AreaStepInvocationException>(() => Arcanum.Data.Traversal.AreaStepInspector.InspectWholeMap(snapshot, stack, null, 1));
            Assert.AreEqual(Arcanum.Data.Traversal.AreaStepInvocationCode.InvalidSelection, error.Code);
        }
    }

    [TestMethod]
    public void The_map_patch_changes_the_mobile_object_it_names_for_every_consumer()
    {
        // ARC-DATA-028: one mobile scenery object with a GUID in the map's game-generated mobile file, and a map.patch
        // in the module folder that switches it off; the original applies it when the map opens.
        var id = Id(2); for (var i = 0; i < 16; i++) id[8 + i] = (byte)(0x10 + i);
        var guid = new Guid(id.AsSpan(8, 16));
        var aggregate = (byte[])[.. new byte[16], .. Record(id, location: 70L | (71L << 32))];
        // The editor's copy of the object in the module archive, which the owner checks the mobile file against.
        Install(arcanum1: Base(("art/scenery/fixture.art", Art()), ("rules/effect.mes", "{50}{}"u8.ToArray())), moduleExtra: ("maps/test/1.mob", Record(id, location: 70L | (71L << 32))));
        Loose("modules/Mod/maps/" + WorldCatalog.AggregateName("test"), aggregate);
        var line = "G_" + guid.ToString("D").ToUpperInvariant().Replace('-', '_');
        var unknownObjects = 0;
        AreaSnapshot Load(string? patch, Arcanum.Data.Fixes.DataFixProfile? data = null)
        {
            var path = Path.Combine(_root, "modules", "Mod", "rules", "map.patch");
            if (patch is null) { if (File.Exists(path)) File.Delete(path); }
            else Loose("modules/Mod/rules/map.patch", Encoding.ASCII.GetBytes(patch));
            using var stack = Stack();
            var result = AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", data);
            Assert.AreEqual(AreaMapPlanStatus.Ready, result.Status, result.Detail);
            Assert.AreEqual(patch is not null, result.Plan!.Plan.MapPatch is not null);
            if (patch is not null) Assert.AreEqual(data?.Applies("MP7") ?? false, result.Plan.Plan.MapPatch!.ScriptZeroClears, "the MP7 switch, read when the plan is made");
            using var owner = result.Plan.Open();
            var snapshot = owner.LoadStrict();
            unknownObjects = Arcanum.Data.Traversal.AreaStepInspector.InspectWholeMap(snapshot, stack, result.Plan.Map.AggregatePath, 1).UnknownObjects;
            return snapshot;
        }
        static AreaObjectRecord Mobile(AreaSnapshot snapshot) => snapshot.Objects.Single(o => o.Key.Kind == AreaSourceKind.Mobile);

        var plain = Load(null);
        Assert.IsNull(Mobile(plain).MapPatch);
        Assert.AreEqual(1, plain.Visuals.Count(v => v.Key.Kind == AreaSourceKind.Mobile));

        var patched = Load("# switch it off\r\n" + line + ":obj_flag OF_OFF internal_name 77\r\n");
        var mobile = Mobile(patched);
        CollectionAssert.AreEqual(new[] { 2 }, mobile.MapPatch!.Lines.ToArray());
        Assert.AreEqual(2L, mobile.EffectiveFields.Single(f => f.Slot == 18).Number, "OF_OFF over the prototype's flags");
        Assert.AreEqual((77L, AreaValueOrigin.Instance), (mobile.EffectiveFields.Single(f => f.Slot == 21).Number, mobile.EffectiveFields.Single(f => f.Slot == 21).Origin));
        Assert.AreEqual(Mobile(plain).RawSha256, mobile.RawSha256, "the raw record is unchanged");
        Assert.AreEqual(AreaDisposition.BodySuppressedBySerializedState, mobile.Disposition);
        Assert.AreEqual(0, patched.Visuals.Count(v => v.Key.Kind == AreaSourceKind.Mobile), "an object the patch switches off is not drawn");
        Assert.AreEqual(0, unknownObjects, "the step evidence reads the patched object instead of leaving it Unknown");
        Load(line + " without a colon\n");
        Assert.AreEqual(1, unknownObjects, "a change the original makes differently (here a crash) stays Unknown");

        // A patch line whose effect is not modelled keeps the plan and the step evidence honest about it.
        var unmodelled = Load("A_0001:faction 1\n" + line + ":obj_flag OF_OFF\n");
        Assert.IsTrue(unmodelled.MapPatch!.HasUnmodelledLines);
        Assert.AreEqual(1, unknownObjects, "MAP_PATCH_LINE_UNSUPPORTED");

        // script: the script file named by number (module scripts 1..999 from every source), its 8-byte header and the number.
        Loose("modules/Mod/scr/00042Fixture.scr", [7, 0, 0, 0, 9, 0, 0, 0, 0xFF]);
        var scripted = Mobile(Load(line + ":script 9 42 script 10 43\n"));
        var scripts = scripted.EffectiveFields.Single(f => f.Slot == 31);
        CollectionAssert.AreEqual(new long[] { 7, 9, 42 }, scripts.Elements.Single(e => e.Key == 9).Words.ToArray());
        Assert.IsFalse(scripts.Elements.Any(e => e.Key == 10), "script 43 names no file: nothing is attached");

        // ARC-DATA-037 (MP7): script 0 empties the slot under Steamwoven and attaches nothing under Original (and by default).
        var zero = line + ":script 9 42\n" + line + ":script 9 0\n";
        CollectionAssert.AreEqual(new long[] { 7, 9, 42 }, Mobile(Load(zero)).EffectiveFields.Single(f => f.Slot == 31).Elements.Single(e => e.Key == 9).Words.ToArray());
        CollectionAssert.AreEqual(new long[] { 7, 9, 42 },
            Mobile(Load(zero, Arcanum.Data.Fixes.DataFixProfile.Original)).EffectiveFields.Single(f => f.Slot == 31).Elements.Single(e => e.Key == 9).Words.ToArray());
        var emptied = Mobile(Load(zero, Arcanum.Data.Fixes.DataFixProfile.Steamwoven));
        CollectionAssert.AreEqual(new long[] { 0, 0, 0 }, emptied.EffectiveFields.Single(f => f.Slot == 31).Elements.Single(e => e.Key == 9).Words.ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, emptied.MapPatch!.Lines.ToArray());
    }

    [TestMethod]
    public void The_owner_takes_a_map_patch_input_exactly_when_the_plan_binds_one()
    {
        // ARC-DATA-028: an input without a binding, a binding without an input, a numbered input, or a binding that does not
        // match the authenticated file is refused.
        AreaMapPatchBinding Binding(bool unmodelled = false, params int[] scripts) =>
            new(scripts.ToDictionary(n => n, n => (Arcanum.Data.Maps.MapPatchScriptHeader?)null), unmodelled);
        var patch = (new AreaInputKey(AreaSourceRole.MapPatch), "# none\n"u8.ToArray());
        AreaResourceSource[] order = [new(new(AreaSourceRole.Resource1))];
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Throws<AreaException>(() => new OrderFixture(order, 0, null, patch).Dispose()).Issue.Code);
        Assert.AreEqual(AreaErrorCode.InvalidSelection, Throws<AreaException>(() => new OrderFixture(order, 0, Binding()).Dispose()).Issue.Code);
        Assert.AreEqual(AreaErrorCode.InvalidSelection,
            Throws<AreaException>(() => new OrderFixture(order, 0, Binding(), (new AreaInputKey(AreaSourceRole.MapPatch, 1), patch.Item2)).Dispose()).Issue.Code);
        using (var accepted = new OrderFixture(order, 0, Binding(), patch)) Assert.IsNotNull(accepted.Owner.LoadStrict().MapPatch);
        using (var lying = new OrderFixture(order, 0, Binding(unmodelled: true), patch))
            Assert.IsTrue(lying.Owner.Inspect().Issues.Any(i => i.Code == AreaErrorCode.InputIdentityMismatch));
        var scripted = (patch.Item1, "G_01234567_89AB_CDEF_0123_456789ABCDEF:script 1 42\n"u8.ToArray());
        using (var missing = new OrderFixture(order, 0, Binding(), scripted))
            Assert.IsTrue(missing.Owner.Inspect().Issues.Any(i => i.Code == AreaErrorCode.InputIdentityMismatch));
        using (var decided = new OrderFixture(order, 0, Binding(false, 42), scripted)) decided.Owner.LoadStrict();
    }

    [TestMethod]
    public void An_archive_member_changed_after_planning_is_refused_when_the_plan_opens()
    {
        Install(arcanum1: Base(("art/scenery/fixture.art", Art())), arcanum4: Dat(("proto/007001 - test.pro", Prototype())), prototypeLoose: false);
        AreaMapPlanResult result;
        // The plan opens the archives itself; the stack is closed first, since Windows does not let an open archive be rewritten.
        using (var stack = Stack()) result = AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", data: null);
        Assert.AreEqual(AreaMapPlanStatus.Ready, result.Status, result.Detail);
        var changed = Prototype(); changed[^1] ^= 1;
        File.WriteAllBytes(Path.Combine(_root, "Arcanum4.dat"), Dat(("proto/007001 - test.pro", changed)));
        Assert.AreEqual(AreaErrorCode.InputIdentityMismatch, Throws<AreaException>(() => result.Plan!.Open().Dispose()).Issue.Code);
        File.WriteAllBytes(Path.Combine(_root, "Arcanum4.dat"), [1, 2, 3]);
        Assert.AreEqual(AreaErrorCode.MalformedRecord, Throws<AreaException>(() => result.Plan!.Open().Dispose()).Issue.Code);
    }

    [TestMethod]
    public void A_sector_or_editor_mobile_overridden_outside_the_module_archive_is_refused()
    {
        foreach (var file in new[] { $"maps/test/{Start}.sec", "maps/test/0.mob" })
        {
            Directory.CreateDirectory(_root); Install(arcanum1: Base());
            Loose("modules/Mod/" + file, [0]);
            using (var stack = Stack())
            {
                var result = AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", data: null);
                Assert.AreEqual(AreaMapPlanStatus.UnsupportedSource, result.Status, file);
            }
            Directory.Delete(_root, recursive: true);
        }
        Directory.CreateDirectory(_root);
    }

    [TestMethod]
    public void Too_many_loose_resources_are_refused()
    {
        Install(arcanum1: Base());
        for (var i = 0; i <= AreaMapPlans.MaxLooseResources; i++) Loose($"data/art/extra/{i}.art", [0]);
        using var stack = Stack();
        Assert.AreEqual(AreaMapPlanStatus.TooLarge, AreaMapPlans.Create(stack, WorldCatalog.Open(stack), "test", data: null).Status);
    }

    [TestMethod]
    public void The_first_source_in_order_wins_and_records_that_hold_no_file_are_skipped()
    {
        var upper = Art(); upper[1184] = 9;
        foreach (var (flags, wins) in new[] { (1u, true), (0x400u, false), (0x800u, false) })
        {
            using var f = new OrderFixture([new(new(AreaSourceRole.Archive, 3)), new(new(AreaSourceRole.Resource1))],
                (new(AreaSourceRole.Archive, 3), FlaggedDat(("art/scenery/fixture.art", upper, flags))));
            var visual = f.Owner.LoadStrict().Visuals.Single(v => v.Key.Kind == AreaSourceKind.Static);
            Assert.AreEqual(wins ? new AreaInputKey(AreaSourceRole.Archive, 3) : new AreaInputKey(AreaSourceRole.Resource1), visual.Entry.Source, flags.ToString());
        }
        // The same two archives in the other order: the lower archive's copy is never read.
        using var reversed = new OrderFixture([new(new(AreaSourceRole.Resource1)), new(new(AreaSourceRole.Archive, 3))],
            (new(AreaSourceRole.Archive, 3), FlaggedDat(("art/scenery/fixture.art", upper, 1))));
        Assert.AreEqual(new AreaInputKey(AreaSourceRole.Resource1), reversed.Owner.LoadStrict().Visuals.Single(v => v.Key.Kind == AreaSourceKind.Static).Entry.Source);
    }

    [TestMethod]
    public void An_archive_holding_the_first_copy_twice_is_ambiguous()
    {
        using var f = new OrderFixture([new(new(AreaSourceRole.Archive, 3)), new(new(AreaSourceRole.Resource1))],
            (new(AreaSourceRole.Archive, 3), FlaggedDat(("art/scenery/fixture.art", Art(), 1), ("art/scenery/fixture.art", Art(), 1))));
        var report = f.Owner.Inspect();
        Assert.IsFalse(report.IsComplete);
        Assert.IsTrue(report.Issues.Any(i => i.Code == AreaErrorCode.AmbiguousSource && i.Stage == AreaStage.Appearance));
    }

    [TestMethod]
    public void A_loose_input_holds_its_one_path()
    {
        var loose = Art(); loose[1184] = 7;
        var key = new AreaInputKey(AreaSourceRole.Loose, 1);
        using var f = new OrderFixture([new(key, "art/scenery/fixture.art"), new(new(AreaSourceRole.Resource1))], (key, loose));
        var snapshot = f.Owner.LoadStrict();
        var visual = snapshot.Visuals.Single(v => v.Key.Kind == AreaSourceKind.Static);
        Assert.AreEqual(AreaDataOwner.LooseIdentity(key, "art/scenery/fixture.art", loose.Length), visual.Entry);
        Assert.AreEqual(Hash(loose), visual.PayloadSha256);
        Assert.AreEqual(new AreaInputKey(AreaSourceRole.Resource1), snapshot.Visuals.First(v => v.Key.Kind == AreaSourceKind.Terrain).Entry.Source);
    }

    [TestMethod]
    public void A_stack_order_must_name_every_resource_input_within_the_limit()
    {
        var extra = (new AreaInputKey(AreaSourceRole.Archive, 3), Dat(("art/x.art", Art())));
        // Listed but over the limit, then admitted, then unlisted.
        var budget = Throws<AreaException>(() => new OrderFixture([new(extra.Item1), new(new(AreaSourceRole.Resource1))], 0, extra).Dispose());
        Assert.AreEqual(AreaErrorCode.BudgetExceeded, budget.Issue.Code);
        using (new OrderFixture([new(extra.Item1), new(new(AreaSourceRole.Resource1))], 1, extra)) { }
        var unlisted = Throws<AreaException>(() => new OrderFixture([new(new(AreaSourceRole.Resource1))], 1, extra).Dispose());
        Assert.AreEqual((AreaErrorCode.InvalidSelection, AreaStage.Input), (unlisted.Issue.Code, unlisted.Issue.Stage));
    }

    [TestMethod]
    public void A_stack_order_names_plan_inputs_of_resource_roles_and_normalized_loose_paths()
    {
        var identities = new AreaInputIdentity[] { new(new(AreaSourceRole.Module), 1, new string('a', 64)), new(new(AreaSourceRole.Loose, 1), 1, new string('b', 64)),
            new(new(AreaSourceRole.Prototype, 1), 1, new string('c', 64)) };
        AreaSourcePlan Plan(params AreaResourceSource[] order) => new(1, 1, new(1, 1), 0, "maps/test", identities, []) { ResourceOrder = order };
        Assert.AreEqual(2, Plan(new(new(AreaSourceRole.Loose, 1), "art/a.art"), new(new(AreaSourceRole.Module))).ResourceOrder.Count);
        foreach (var order in new AreaResourceSource[][]
        {
            [new(new(AreaSourceRole.Archive, 9))], // not an input
            [new(new(AreaSourceRole.Prototype, 1))], // not a resource role
            [new(new(AreaSourceRole.Module), "art/a.art")], // an archive names no path
            [new(new(AreaSourceRole.Loose, 1))], [new(new(AreaSourceRole.Loose, 1), "art/A.art")], [new(new(AreaSourceRole.Loose, 1), "art\\a.art")],
            [new(new(AreaSourceRole.Loose, 1), "art//a.art")], [new(new(AreaSourceRole.Loose, 1), "art/../a.art")],
            [new(new(AreaSourceRole.Module)), new(new(AreaSourceRole.Module))],
        })
            Assert.ThrowsExactly<ArgumentException>(() => Plan(order), string.Join(", ", order.Select(s => $"{s.Key} {s.Path}")));
    }

    /// <summary>A one-sector whole map with one scenery object, owner-level, whose resource archive
    /// (Resource1) holds every name; extra inputs and the stack order come from the test.</summary>
    private sealed class OrderFixture : IDisposable
    {
        internal OrderFixture(AreaResourceSource[] order, params (AreaInputKey Key, byte[] Bytes)[] extra) : this(order, extra.Length, extra) { }
        internal OrderFixture(AreaResourceSource[] order, int maxResources, params (AreaInputKey Key, byte[] Bytes)[] extra) : this(order, maxResources, null, extra) { }
        internal OrderFixture(AreaResourceSource[] order, int maxResources, AreaMapPatchBinding? mapPatch, params (AreaInputKey Key, byte[] Bytes)[] extra)
        {
            var resource = Dat(("art/tile/tilename.mes", Tile), ("art/facade/facadename.mes", Table), ("art/scenery/scenery.mes", Scenery),
                ("art/tile/stonebse0a.art", Art()), ("art/scenery/fixture.art", Art()));
            var files = new List<(AreaInputKey Key, byte[] Bytes)> { (new(AreaSourceRole.Module), Dat(($"maps/test/{Start}.sec", Sector(Record(Id(2, 11)))))),
                (new(AreaSourceRole.Resource1), resource), (new(AreaSourceRole.Prototype, 7001), Prototype()) };
            files.AddRange(extra);
            using var archive = DatArchive.Open(new MemoryStream(resource));
            var mappings = new[] { AreaMappingRole.Tile, AreaMappingRole.Facade, AreaMappingRole.Scenery }.Select((role, i) =>
            {
                var e = archive.Entries[i];
                return new AreaMappingBinding(role, new(new(AreaSourceRole.Resource1), i, 1, e.StoredSize, e.DeclaredOutputSize, e.Offset, Hash(e.RawNameBytes.ToArray())), Hash(archive.ReadEntry(e)));
            }).ToArray();
            var plan = new AreaSourcePlan(1, 1, new(1, 1), 2, "maps/test", files.Select(f => new AreaInputIdentity(f.Key, f.Bytes.Length, Hash(f.Bytes))), mappings)
            { Selection = AreaSectorSelection.AllSectors, ResourceOrder = order, MapPatch = mapPatch };
            Owner = AreaDataOwner.Open(new(files.Select(f => new AreaInput(f.Key, new MemoryStream(f.Bytes)))), plan, new() { MaxResourceInputs = maxResources });
        }
        internal AreaDataOwner Owner { get; }
        public void Dispose() => Owner.Dispose();
    }

    /// <summary>The synthetic installation: tig.dat, the base archives given, module <c>Mod</c>
    /// (one map "test" with one scenery object of prototype 7001) and the prototype as a loose file.</summary>
    private void Install(byte[] arcanum1, byte[]? arcanum4 = null, byte[]? tig = null, bool prototypeLoose = true, params (string Name, byte[] Payload)[] moduleExtra)
    {
        File.WriteAllBytes(Path.Combine(_root, "tig.dat"), tig ?? Dat());
        File.WriteAllBytes(Path.Combine(_root, "arcanum1.dat"), arcanum1);
        File.WriteAllBytes(Path.Combine(_root, "arcanum2.dat"), Dat(("rules/other.mes", "{0}{x}"u8.ToArray())));
        if (arcanum4 is not null) File.WriteAllBytes(Path.Combine(_root, "Arcanum4.dat"), arcanum4);
        Directory.CreateDirectory(Path.Combine(_root, "modules"));
        File.WriteAllBytes(Path.Combine(_root, "modules", "Mod.dat"), Dat([.. new[] { ($"maps/test/{Start}.sec", Sector(Record(Id(2, 11)))), ("maps/test/map.prp", Properties()),
            ("rules/maplist.mes", "{5000}{test, 64, 64}"u8.ToArray()) }.Concat(moduleExtra).OrderBy(e => e.Item1, StringComparer.Ordinal)]));
        if (prototypeLoose) Loose("data/proto/007001 - test.pro", Prototype());
    }

    /// <summary>arcanum1.dat with every name table a whole-map plan binds, the tile ART and the given entries.</summary>
    private static byte[] Base(params (string Name, byte[] Payload)[] extra)
    {
        var entries = new List<(string, byte[])>
        {
            ("art/container/container.mes", Table), ("art/facade/facadename.mes", Table), ("art/item/item_ground.mes", Table),
            ("art/monster/monster.mes", Table), ("art/portal/portal.mes", Table), ("art/scenery/scenery.mes", Scenery),
            ("art/tile/stonebse0a.art", Art()), ("art/tile/tilename.mes", Tile), ("art/unique_npc/unique_npc.mes", Table),
            ("art/wall/structure.mes", Table), ("art/wall/wallname.mes", Table),
        };
        entries.AddRange(extra);
        return Dat([.. entries.OrderBy(e => e.Item1, StringComparer.Ordinal)]);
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

    private static byte[] Properties()
    {
        var prp = new byte[24];
        BinaryPrimitives.WriteInt32LittleEndian(prp, 2); BinaryPrimitives.WriteInt64LittleEndian(prp.AsSpan(8), 64); BinaryPrimitives.WriteInt64LittleEndian(prp.AsSpan(16), 64);
        return prp;
    }

    /// <summary>As <see cref="AreaIdentityTests.Dat"/> with each entry's record flags.</summary>
    private static byte[] FlaggedDat(params (string Name, byte[] Payload, uint Flags)[] entries)
    {
        using var s = new MemoryStream(); var offsets = new List<int>();
        foreach (var e in entries) { offsets.Add((int)s.Position); s.Write(e.Payload); }
        var start = s.Position; I32(s, entries.Length);
        for (var i = 0; i < entries.Length; i++)
        {
            var name = Encoding.ASCII.GetBytes(entries[i].Name + "\0"); I32(s, name.Length); s.Write(name);
            I32(s, 0); I32(s, (int)entries[i].Flags); I32(s, entries[i].Payload.Length); I32(s, entries[i].Payload.Length); I32(s, offsets[i]);
        }
        var length = s.Position - start; s.Write(new byte[16]); s.Write("1TAD"u8); I32(s, 0); I32(s, checked((int)length + 28)); return s.ToArray();
    }
}
