using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Data.Scripts;
using Arcanum.Data.Technology;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-4208 opt-in census (DAT_ROOT = the game folder, ledger DPP1–DPP6): every installed destroy point (2), over every prototype and every map's sector files and mobiles, the main map
/// included, against the three destroys that run no point here: destroy item named (126), the spell Destroy component and schematic reading. A failure means installed data reaches one of them.
/// Numbers only; no game text is read or printed. <c>ARC_DESTROY_PATH_REPORT</c>, when set, names a text file the rows are written to.
/// </summary>
[TestClass]
public sealed class DestroyPathCensusRealDataTests
{
    // Object fields: spell flags 19 (0x4000 summoned), name 21, scripts 31, an item's holder 37, a container's and a critter's inventory source 41 and 57, a written item's subtype 60, an item's five spell slots 49..53 (10000 = none).
    private const int SpellFlagsField = 19, SummonedFlag = 0x4000, ParentField = 37, ContainerSourceField = 41, CritterSourceField = 57, ContainerType = 2;
    private const int NameField = 21, ScriptsField = 31, WrittenSubtypeField = 60, FirstSpellField = 49, LastSpellField = 53, NoSpell = 10000;
    private const int FirstItemType = 5, LastItemType = 14, WrittenType = 13, NpcType = 16, SchematicSubtype = 5, ItemFlagsField = 36, ItemDestroyOnDropFlag = 0x10;
    private const ulong TargetSelf = 0x1, TargetSource = 0x2, TargetSummoned = 0x400000000004;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void No_installed_destroy_point_is_reached_by_the_named_destroy_the_spell_destroy_or_schematic_reading()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var report = new List<string>();
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number)
        {
            if (!prototypes.TryGetValue(number, out var known)) prototypes[number] = known = catalog.ReadPrototype(number).Prototype;
            return known;
        }
        // The object's own field, else its prototype's, as the original reads it.
        WorldFieldValue? Field(WorldObject o, int field) =>
            o.Fields.GetValueOrDefault(field) ?? (o.PrototypeNumber is { } n ? Prototype((int)n)?.Fields.GetValueOrDefault(field) : null);
        int PointScript(WorldFieldValue? scripts) =>
            scripts?.Elements.FirstOrDefault(e => e.Key == (int)ScrPoint.Destroy && e.Words.Count == 3 && e.Words[2] > 0) is { } slot ? (int)slot.Words[2] : 0;

        // Every carrier of the point, every item name and every schematic document.
        var carriers = new List<(string Where, WorldObject Object, int Script)>();
        var itemNames = new HashSet<int>();
        int schematics = 0, schematicsWithPoint = 0, prototypeCarriers = 0;
        var items = new List<WorldObject>();
        var sourced = 0;
        var unread = 0;
        void Note(string where, WorldObject o)
        {
            if (o.Type is >= FirstItemType and <= LastItemType) items.Add(o);
            if (o.Type is ContainerType or NpcType && Field(o, o.Type == NpcType ? CritterSourceField : ContainerSourceField)?.Number > 0) sourced++;
            var script = PointScript(Field(o, ScriptsField));
            if (script > 0) carriers.Add((where, o, script));
            if (o.Type is >= FirstItemType and <= LastItemType && Field(o, NameField)?.Number is { } name) itemNames.Add((int)name);
            if (o.Type != WrittenType || Field(o, WrittenSubtypeField)?.Number != SchematicSubtype) return;
            schematics++;
            if (script > 0) schematicsWithPoint++;
        }
        foreach (var number in catalog.PrototypeNumbers.Order())
            if (Prototype(number) is { } proto)
            {
                if (PointScript(proto.Fields.GetValueOrDefault(ScriptsField)) > 0) prototypeCarriers++;
                if (proto.Type is >= FirstItemType and <= LastItemType && proto.Fields.GetValueOrDefault(NameField)?.Number is { } name) itemNames.Add((int)name);
                if (proto.Type == WrittenType && proto.Fields.GetValueOrDefault(WrittenSubtypeField)?.Number == SchematicSubtype) schematics++;
            }
        void Sector(string where, WorldSectorResult read)
        {
            if (read.Sector is not { } sector) { unread++; return; }
            if (sector.ObjectIssue is not null) unread++;
            foreach (var o in sector.Objects) Note(where, o);
        }
        foreach (var map in catalog.Maps)
        {
            foreach (var coordinate in map.SectorFiles) Sector(map.Name, catalog.ReadSector(map, coordinate));
            var mobiles = catalog.ReadMobiles(map);
            unread += mobiles.Issues.Count;
            foreach (var o in mobiles.Objects) Note(map.Name, o);
        }
        // The terrain templates, whose objects a map without a sector file of its own shows.
        var templates = 0;
        foreach (var path in stack.Keys("terrain/").Where(k => k.EndsWith(".sec", StringComparison.Ordinal)))
        {
            templates++;
            Sector("template", catalog.ReadResolvedSector(catalog.Maps[0], new(new(0, 0), WorldSectorSourceKind.Template, path, null, null)));
        }
        foreach (var g in carriers.GroupBy(c => (c.Where, c.Object.Type, Name: (int)(Field(c.Object, NameField)?.Number ?? 0), c.Script)).OrderBy(g => g.Key.Type).ThenBy(g => g.Key.Script))
            report.Add($"carrier: {g.Key.Where} type {g.Key.Type} name {g.Key.Name} script {g.Key.Script}: {g.Count()}");
        report.Add($"prototype carriers {prototypeCarriers}; schematic documents {schematics}, with the point {schematicsWithPoint}");

        // The commands: destroy by name, rename, a write of the destroy point, casts of a record with a Destroy component, and the destroys the point scripts themselves hold.
        var spells = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original);
        Assert.AreEqual(SpellDataStatus.Read, spells.Status, $"{spells.Refusal}");
        var destroying = Enumerable.Range(0, SpellRecord.Count).Where(n => spells.Data!.Records[n].Components.Any(c => c.Type == SpellComponentType.Destroy)).ToHashSet();
        // The records whose Destroy aims at the record's own item (the others aim at a summoned object only).
        var ownItem = destroying.Where(n => spells.Data!.Records[n].Components.Any(c => c.Type == SpellComponentType.Destroy && c.ApplyTargets != 0)).ToHashSet();
        var carrierScripts = carriers.Select(c => c.Script).ToHashSet();
        var named = new SortedSet<int>();
        var renames = new SortedSet<int>();
        var casts = new SortedSet<(int Script, int Spell)>();
        var computed = new SortedSet<int>();
        var pointDestroys = new SortedSet<(int Script, int Line, int Focus)>();
        int computedNames = 0, pointWrites = 0;
        foreach (var entry in content.Names.Names)
        {
            if (content.Script(entry.Number) is not { Status: ScriptContentStatus.Read, Program: { } program }) continue;
            foreach (var line in program.Lines)
                foreach (var action in new[] { line.OnTrue, line.OnFalse })
                {
                    var literal = (int)ScrValueKind.Number;
                    if (action.Type == ScrCatalogue.Action.DestroyItemNamed)
                    {
                        if (action.Kind(0) == literal) named.Add(action.Value(0));
                        else computedNames++;
                    }
                    if (action.Type == ScrCatalogue.Action.Rename) renames.Add(action.Kind(1) == literal ? action.Value(1) : -1);
                    if (action.Type == ScrCatalogue.Action.ChangeScript && (action.Kind(1) != literal || action.Value(1) == (int)ScrPoint.Destroy)) pointWrites++;
                    // The spell is operand 0 of cast spell on (61, 136) and operand 1 of the casts that name a caster (48, 118, 121, 122).
                    var spellAt = action.Type is ScrCatalogue.Action.CastSpellOn or ScrCatalogue.Action.CastUnresistableSpellOn ? 0
                        : action.Type is ScrCatalogue.Action.CastSpell or ScrCatalogue.Action.CastFreeSpell or ScrCatalogue.Action.CastUnresistableSpellBy or ScrCatalogue.Action.CastFreeUnresistableSpell ? 1 : -1;
                    if (spellAt >= 0)
                    {
                        if (action.Kind(spellAt) != literal) computed.Add(entry.Number);
                        else if (ownItem.Contains(action.Value(spellAt))) casts.Add((entry.Number, action.Value(spellAt)));
                    }
                    if (carrierScripts.Contains(entry.Number) && action.Type is ScrCatalogue.Action.Destroy or ScrCatalogue.Action.DestroyItemNamed)
                        pointDestroys.Add((entry.Number, line.Number, action.Kind(0)));
                }
        }
        report.Add($"destroy item named: {string.Join(',', named)} (computed {computedNames}); on installed items {named.Count(itemNames.Contains)}");
        report.Add($"renames to: {string.Join(',', renames)}; destroy point writes {pointWrites}");
        report.Add($"records that destroy their own item, cast by scripts: {string.Join(' ', casts)}; scripts that cast a computed spell: {string.Join(',', computed)}");
        report.Add($"destroys inside the destroy point scripts: {string.Join(' ', pointDestroys)}");
        var refused = carrierScripts.Order().Where(n => content.Script(n) is not { Program: { } p } || !ScrAdmission.Admit(p, AreaUseScriptHost.Admission).IsAdmitted).ToArray();
        report.Add($"destroy point scripts {carrierScripts.Count}, refused: {string.Join(',', refused)}");
        // ARC-SCRIPT-3918 (TZ90): no point script asks for a queue slide, which only a slide run applies.
        Assert.IsFalse(carrierScripts.Any(n => content.Script(n).Program!.Lines.Any(l => l.OnTrue.Type == ScrCatalogue.Action.QueueSlide || l.OnFalse.Type == ScrCatalogue.Action.QueueSlide)));
        var components = destroying.Order().SelectMany(n => spells.Data!.Records[n].Components.Where(c => c.Type == SpellComponentType.Destroy)
            .Select(c => (Spell: n, c.Action, c.Area.Targets, c.ApplyTargets, spells.Data.Records[n].IsTechnology))).ToArray();
        report.AddRange(components.Select(c => $"spell {c.Spell} {c.Action} destroy: area 0x{c.Targets:X} apply 0x{c.ApplyTargets:X} technology {c.IsTechnology}"));

        // DPP1: the carriers are placed objects only; by object type and script, with counts. Nothing of the walk went unread.
        Assert.IsTrue(templates > 0);
        Assert.AreEqual(0, unread);
        Assert.AreEqual(0, prototypeCarriers);
        Assert.AreEqual(0, pointWrites);
        CollectionAssert.AreEqual(new[]
            {
                (1, 2905, 3), (1, 2906, 1), (1, 30019, 1), (2, 2092, 1), (2, 2095, 1), (3, 1194, 1), (3, 1734, 1), (3, 2403, 1), (3, 2560, 16), (5, 1275, 1), (7, 1256, 2), (7, 1806, 1),
                (13, 2159, 1), (13, 2240, 1), (14, 1720, 5), (14, 1808, 1), (14, 2167, 1), (14, 2391, 1), (14, 2519, 1), (NpcType, 1257, 1), (NpcType, 1807, 1), (NpcType, 2687, 4),
            },
            carriers.GroupBy(c => (c.Object.Type, c.Script)).OrderBy(g => g.Key.Type).ThenBy(g => g.Key.Script).Select(g => (g.Key.Type, g.Key.Script, g.Count())).ToArray());
        // ARC-SCRIPT-2759 (IDD2): the item carriers by type and place: weapon and armour and written held (by an NPC or a container), generic five loose on the main map and four held. Every one can be dropped and so decay.
        CollectionAssert.AreEqual(new[] { (5, true, 1), (7, true, 3), (13, true, 2), (14, false, 5), (14, true, 4) },
            carriers.Where(c => c.Object.Type is >= FirstItemType and <= LastItemType).GroupBy(c => (c.Object.Type, Held: Field(c.Object, ParentField)?.Fingerprint is not null))
                .OrderBy(g => g.Key.Type).ThenBy(g => g.Key.Held).Select(g => (g.Key.Type, g.Key.Held, g.Count())).ToArray());
        // The set admits every one of them (a run that does not apply keeps the object), the main map's included.
        Assert.AreEqual(0, refused.Length, string.Join(',', refused));
        // The only destroys inside a point script are script 2092's two, of a looped scenery of another name: no point reaches its own destroy.
        CollectionAssert.AreEqual(new[] { (2092, 1, (int)ScrFocusKind.CurrentLoopedObject), (2092, 4, (int)ScrFocusKind.CurrentLoopedObject) }, pointDestroys.ToArray());
        var looped = content.Script(2092).Program!.Lines.Where(l => l.Condition.Type == ScrCatalogue.Condition.IsNamed).Select(l => l.Condition.Value(1)).Order().ToArray();
        CollectionAssert.AreEqual(new[] { 1628, 1629 }, looped);
        Assert.IsFalse(carriers.Where(c => c.Script == 2092).Any(c => looped.Contains((int)(Field(c.Object, NameField)?.Number ?? 0))));

        // DPP2: no name destroy item named asks for, and no name a script gives, is the name of an item that carries the point.
        var carrierNames = carriers.Where(c => c.Object.Type is >= FirstItemType and <= LastItemType).Select(c => (int)(Field(c.Object, NameField)?.Number ?? 0)).ToHashSet();
        Assert.AreEqual(0, computedNames);
        Assert.AreEqual(17, named.Count);
        Assert.AreEqual(named.Count, named.Count(itemNames.Contains), "every name asked for is an installed item's, read from the field the command compares");
        Assert.IsFalse(named.Overlaps(carrierNames), string.Join(',', named.Intersect(carrierNames)));
        CollectionAssert.AreEqual(new[] { 2805 }, renames.ToArray());
        Assert.IsFalse(named.Contains(2805));

        // DPP3: a Destroy component aims at a summoned object (made from a prototype, none of which has the point) or, in a technology record, at the item itself; no carrier item holds a spell.
        Assert.AreEqual(0, components.Count(c => !(c.ApplyTargets == 0 && c.Targets == TargetSummoned) && !(c.IsTechnology && c.ApplyTargets is TargetSelf or TargetSource)),
            "a Destroy component with another target");
        foreach (var (_, item, _) in carriers.Where(c => c.Object.Type is >= FirstItemType and <= LastItemType))
            for (var field = FirstSpellField; field <= LastSpellField; field++)
                Assert.IsTrue(Field(item, field)?.Number is null or NoSpell, $"a carrier item holds a spell in field {field}");
        // A Tgt_Summoned component takes only an object with the summoned spell flag: no placed carrier has it.
        Assert.IsFalse(carriers.Any(c => ((Field(c.Object, SpellFlagsField)?.Number ?? 0) & SummonedFlag) != 0));
        // A record that destroys its own item runs on the item's holder while the item is held (0x450A50), so no NPC or container with the point holds such an item, by its placed items or its inventory source.
        bool DestroysItsOwn(WorldObject item) => Enumerable.Range(FirstSpellField, LastSpellField - FirstSpellField + 1)
            .Any(field => Field(item, field)?.Number is { } slot && slot != NoSpell && ownItem.Contains((int)(slot & 0xFF)));
        var holders = carriers.Where(c => c.Object.Type is ContainerType or NpcType).Select(c => c.Object).ToArray();
        Assert.IsTrue(holders.Length > 0 && catalog.PrototypeNumbers.Any(n => Prototype(n) is { Type: >= FirstItemType and <= LastItemType } p && DestroysItsOwn(p)), "the spell fields read here find such items");
        var holderIds = holders.Select(h => h.OwnIdSha256).ToHashSet();
        var carried = items.Where(i => i.Fields.GetValueOrDefault(ParentField)?.Fingerprint is { } parent && holderIds.Contains(parent)).ToArray();
        Assert.IsTrue(carried.Length > 0 && sourced > 0, "the holder and source fields read here find held items and inventory sources");
        Assert.AreEqual(0, carried.Count(DestroysItsOwn), "a carrier holds such an item");
        var sourceBytes = stack.Read(ContentPhase.Candidate(stack, "rules/InvenSource.mes", ContentLoadPhase.GameStart)!).Bytes!;
        var sources = MesFile.Parse(sourceBytes, new()).File!;
        var sourceNumbers = holders.Select(h => (int)(Field(h, h.Type == NpcType ? CritterSourceField : ContainerSourceField)?.Number ?? 0)).Where(n => n > 0).Distinct().Order().ToArray();
        foreach (var number in sourceNumbers)
        {
            var set = InventorySourceRules.Read(sources, null, number, basic => Prototype(basic + AreaPrototypeItems.PrototypeOffset) is not null);
            Assert.AreEqual(InventorySourceStatus.Parsed, set.Status, $"inventory source {number}");
            Assert.IsFalse(set.Set!.Items.Any(i => Prototype(i.BasicPrototype + AreaPrototypeItems.PrototypeOffset) is { } p && DestroysItsOwn(p)), $"inventory source {number} gives such an item");
        }
        report.Add($"holder carriers {holders.Length}, items they hold {carried.Length}, their inventory sources {string.Join(',', sourceNumbers)}");

        // The scripts that cast a record destroying its own item: 29019 casts 176 on an item named 5699 (KV2); 30136, which casts 175 on its extra object, is run by nothing (below). The one computed spell (script 28019) is below 80, a magic record.
        CollectionAssert.AreEqual(new[] { (29019, 176), (30136, 175) }, casts.ToArray());
        Assert.IsFalse(carrierNames.Contains(5699));
        CollectionAssert.AreEqual(new[] { 28019 }, computed.ToArray());
        // 30136 is run by no installed object, prototype, tile, sector, dialog line or call; 29019 is (the detonator's use script), which shows the walk finds such a root.
        var roots = InstalledScriptRoots.Read(root);
        var reached = roots.Census.Walk().Select(c => c.Script).ToHashSet();
        // No call or change of the data has a computed script, so none enters a script the walk misses; call-script-ex runs an object's attachment, which is a root of its own.
        Assert.AreEqual(0, roots.Census.Unfollowed.Count, string.Join(",", roots.Census.Unfollowed));
        Assert.AreEqual(0, roots.UnreadRecords);
        Assert.IsTrue(reached.Contains(29019));
        Assert.IsFalse(reached.Contains(30136));

        if (Environment.GetEnvironmentVariable("ARC_DESTROY_PATH_REPORT") is { Length: > 0 } output) File.WriteAllLines(output, report);
        foreach (var line in report) Console.WriteLine("DESTROY-PATH-CENSUS|" + line);

        // DPP5: no script an item carrier holds at any point destroys an object (68), so no item with the point destroys itself that way.
        foreach (var (_, item, _) in carriers.Where(c => c.Object.Type is >= FirstItemType and <= LastItemType))
            foreach (var slot in Field(item, ScriptsField)!.Elements.Where(e => e.Words.Count == 3 && e.Words[2] > 0))
                if (content.Script((int)slot.Words[2]) is { Program: { } held })
                    Assert.IsFalse(held.Lines.Any(l => l.OnTrue.Type == ScrCatalogue.Action.Destroy || l.OnFalse.Type == ScrCatalogue.Action.Destroy), $"script {slot.Words[2]} of an item carrier destroys");

        // ARC-SCRIPT-4906 (IDD8, counts only): the three callers of the object destroy that still skip point 2 reach no installed carrier.
        // Assembly 0x56E720 takes a component by prototype (base + 20, ledger PG8) from the crafter's own inventory (0x462540, flag 4 skips an item whose description differs from its own prototype's);
        // the census matches a carrier by prototype and, as a union, by item name against the names of the component prototypes.
        var componentPrototypes = SchematicCatalog.Open(stack).Catalog!.Records
            .SelectMany(r => r.Component1.Prototypes.Concat(r.Component2.Prototypes)).ToHashSet();
        var componentNames = componentPrototypes.Select(n => Prototype(n)?.Fields.GetValueOrDefault(NameField)?.Number).Where(n => n is not null).Select(n => (int)n!.Value).ToHashSet();
        var carrierItems = carriers.Where(c => c.Object.Type is >= FirstItemType and <= LastItemType).Select(c => c.Object).ToArray();
        Assert.IsTrue(componentPrototypes.Count > 0 && componentNames.Count > 0);
        // The prototype scale is right when some other placed item's prototype is a component's (the walk would find none with a wrong offset).
        Assert.IsTrue(items.Any(i => i.PrototypeNumber is { } n && componentPrototypes.Contains((int)n)), "no placed item has a component prototype: the base + 20 scale is wrong");
        var asComponent = carrierItems.Count(i => (i.PrototypeNumber is { } n && componentPrototypes.Contains((int)n)) || (Field(i, NameField)?.Number is { } name && componentNames.Contains((int)name)));
        // Drop-all 0x463860 runs only for a container or critter with spell flag 0x4000 (a made one) and destroys only items with spell flag 0x4000 or item flag 0x10.
        var summonedCarrierHolders = holders.Count(h => ((Field(h, SpellFlagsField)?.Number ?? 0) & SummonedFlag) != 0);
        var flaggedCarriers = carrierItems.Count(i => (((Field(i, SpellFlagsField)?.Number ?? 0) & SummonedFlag) != 0) || (((Field(i, ItemFlagsField)?.Number ?? 0) & ItemDestroyOnDropFlag) != 0));
        Console.WriteLine($"DESTROY-PATH-CENSUS|IDD8 carriers {carrierItems.Length}, schematic component prototypes {componentPrototypes.Count}, carriers that are one by prototype or name {asComponent}; carrier containers and NPCs with the summoned flag {summonedCarrierHolders}; carrier items with a drop-all flag {flaggedCarriers}");
        Assert.AreEqual(0, asComponent);
        Assert.AreEqual(0, summonedCarrierHolders);
        Assert.AreEqual(0, flaggedCarriers);

        // DPP4: reading destroys a schematic document only (written subtype 5), and none carries the point.
        Assert.IsTrue(schematics > 0);
        Assert.AreEqual(0, schematicsWithPoint);
    }
}
