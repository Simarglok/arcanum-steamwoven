using System.Globalization;
using System.Text;
using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in census (<c>DAT_ROOT</c> = the game folder): which installed NPCs would refuse an item an installed dialog takes (<c>in n</c>), by the weight and the room of the insert check 0x466510, with the goods they are placed with
/// and, as the most they can get, with every line of their own inventory source. A speaker (dialog script point 9) is asked for all items of its dialog together; every other NPC, since scripts attach the few dialogs no placed NPC has, for each item of those.
/// The stats are the placed ones, without the levels a follower gains. Numbers only, never original text.
/// </summary>
[TestClass]
public sealed class DialogHandOverRoomCensusRealDataTests
{
    private const int NpcType = 16, DialogPoint = 9, NameSlot = 21, ScriptsSlot = 31, ParentSlot = 37, WeightSlot = 38, MagicWeightSlot = 39, ArtSlot = 42, LocationSlot = 43, ComplexitySlot = 45, SourceSlot = 57, QuantitySlot = 60;

    private sealed record Thing(int Name, CarriedItem Load, int Location, int Width, int Height);

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_npcs_that_would_refuse_an_item_a_dialog_takes()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        byte[] Bytes(string key) => stack.Read(stack.Resolve(key).Winner!).Bytes!.ToArray();
        var dialogs = new SortedDictionary<int, SortedSet<int>>();
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".dlg", StringComparison.Ordinal)))
            foreach (var record in DlgReader.Read(Bytes(key), new DlgReaderOptions { Mode = DlgReadMode.Original }).Records)
                foreach (var name in Taken(record.Action.Bytes))
                {
                    var number = int.Parse(string.Concat(key[(key.LastIndexOf('/') + 1)..].TakeWhile(char.IsAsciiDigit)), CultureInfo.InvariantCulture);
                    if (!dialogs.TryGetValue(number, out var names)) dialogs[number] = names = [];
                    names.Add(name);
                }
        var taken = dialogs.Values.SelectMany(names => names).ToHashSet();

        var catalog = WorldCatalog.Open(stack);
        var barter = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!;
        var table = AreaObjectArt.ReadNameTable(Bytes(AreaObjectArt.MappingPath(AreaMappingRole.ItemInventory)!))!;
        var (sizes, unread) = (new Dictionary<uint, (int, int)>(), 0);
        (int Width, int Height) Size(uint art)
        {
            if (sizes.TryGetValue(art, out var known)) return known;
            var path = AreaObjectArt.ResolveItemInventory(art, (_, number) => table.GetValueOrDefault(number)).Path?.Path;
            (uint, uint)? pixels = null;
            if (path is not null && stack.Resolve(path).Winner is not null) { var frame = ArtDecoder.InspectFrameTable(Bytes(path)).Frames[0]; pixels = ((uint)frame.Width, (uint)frame.Height); }
            else unread++;
            return sizes[art] = InventoryGridRules.CellsOf(pixels);
        }
        var prototypes = catalog.PrototypeNumbers.ToDictionary(number => number, number => catalog.ReadPrototype(number).Prototype);
        WorldObject? Prototype(WorldObject item) => item.PrototypeNumber is { } number ? prototypes.GetValueOrDefault((int)number) : null;
        Thing Describe(WorldObject item, WorldObject? prototype, bool placed)
        {
            int Number(int slot) => unchecked((int)((item.Fields.GetValueOrDefault(slot) ?? prototype?.Fields.GetValueOrDefault(slot))?.Number ?? 0));
            var (width, height) = Size(unchecked((uint)Number(ArtSlot)));
            return new(Number(NameSlot), new(item.Type, Number(WeightSlot), Number(MagicWeightSlot), Number(ComplexitySlot), item.Type == CarryRules.AmmoType ? Number(QuantitySlot) : 0), placed ? Number(LocationSlot) : -1, width, height);
        }
        static bool Item(WorldObject item) => item.Type is >= 5 and <= 14;

        // What a dialog can take: every form (prototype, placed item) of the taken names.
        var forms = new Dictionary<int, HashSet<Thing>>();
        void Note(WorldObject item, WorldObject? prototype)
        {
            if (!Item(item) || (item.Fields.GetValueOrDefault(NameSlot) ?? prototype?.Fields.GetValueOrDefault(NameSlot))?.Number is not { } name || !taken.Contains((int)name)) return;
            if (!forms.TryGetValue((int)name, out var known)) forms[(int)name] = known = [];
            known.Add(Describe(item, prototype, placed: false));
        }
        var maps = catalog.Maps.Select(map => (map.Name, catalog.ReadMobiles(map).Objects)).ToArray();
        foreach (var prototype in prototypes.Values.OfType<WorldObject>()) Note(prototype, null);
        foreach (var item in maps.SelectMany(map => map.Objects)) Note(item, Prototype(item));

        var attached = maps.SelectMany(map => map.Objects).Where(o => o.Type == NpcType).SelectMany(o => (o.Fields.GetValueOrDefault(ScriptsSlot) ?? Prototype(o)?.Fields.GetValueOrDefault(ScriptsSlot))?.Elements ?? [])
            .Where(e => e.Words.Count == 3 && e.Key == DialogPoint).Select(e => (int)e.Words[2]).ToHashSet();
        var unplaced = dialogs.Keys.Where(dialog => !attached.Contains(dialog)).ToArray();
        var unplacedNames = unplaced.SelectMany(dialog => dialogs[dialog]).Distinct().Order().ToArray();
        int npcs = 0, speakers = 0, unbuilt = 0, refusing = 0, refusingStocked = 0, others = 0, margin = int.MaxValue, most = 0, cells = 0;
        foreach (var (map, objects) in maps)
        {
            var held = objects.Where(Item).ToLookup(item => item.Fields.GetValueOrDefault(ParentSlot)?.Fingerprint);
            for (var index = 0; index < objects.Count; index++)
            {
                if (objects[index] is not { Type: NpcType } npc) continue;
                npcs++;
                var prototype = Prototype(npc);
                if (prototype is null || CombatFieldReader.Read(InstalledCompanions.Effective(npc, prototype, index)).Fields is not { Critter: { } critter } fields || SessionCritterCombat.From($"oid:npc:{index}", fields).Combat is not { } build) { unbuilt++; continue; }
                var carry = build.EffectiveStat(CharacterStat.CarryWeight, LifeState.Unharmed);
                var aptitude = Math.Clamp(build.EffectiveStat(CharacterStat.MagickTechAptitude, LifeState.Unharmed), EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude);
                var own = held[npc.OwnIdSha256].Select(item => Describe(item, Prototype(item), placed: true)).ToList();
                var stocked = own.Concat((critter.InventorySource == 0 ? [] : InventorySourceRules.Read(barter.Sources, barter.Buy, critter.InventorySource, barter.Existing.Contains).Set?.Items ?? [])
                    .Select(line => prototypes.GetValueOrDefault(line.BasicPrototype + 20)).OfType<WorldObject>().Select(item => Describe(item, null, placed: false))).ToList();
                // The first item of the names that has no weight or no room left, each one that goes in staying in the list.
                string? Refused(List<Thing> goods, IEnumerable<int> names, bool together, bool measure = false)
                {
                    var list = goods.ToList();
                    foreach (var name in names)
                    {
                        if (!forms.TryGetValue(name, out var kinds)) continue;
                        var total = CarryRules.TotalWeight(list.Select(item => item.Load), CarryHolder.Critter, aptitude);
                        foreach (var form in kinds)
                        {
                            var weight = CarryRules.ItemWeight(form.Load, CarryHolder.Critter, aptitude);
                            if (measure) margin = Math.Min(margin, carry - total - weight);
                            if (!CarryRules.Fits(total, weight, carry)) return $"name {name} weight {total}+{weight}>{carry}";
                            if (InventoryGridRules.HolderFreeSlot([.. list.Select(item => new InventoryGridRules.HolderListItem(item.Location, item.Width, item.Height))], InventoryGridRules.CritterRows, form.Width, form.Height) < 0)
                                return $"name {name} room {form.Width}x{form.Height} with {list.Count} items";
                        }
                        if (together) list.Add(kinds.MaxBy(form => form.Width * form.Height)!);
                    }
                    if (measure) (most, cells) = (Math.Max(most, goods.Count), Math.Max(cells, list.Where(item => item.Location < 1000).Sum(item => item.Width * item.Height)));
                    return null;
                }
                var asked = fields.Object.ScriptAttachments.Where(a => a.Point == DialogPoint && dialogs.ContainsKey(a.Script)).Select(a => a.Script).Distinct().ToArray();
                foreach (var dialog in asked)
                {
                    speakers++;
                    if (Refused(own, dialogs[dialog], together: true, measure: true) is { } why) { refusing++; Console.WriteLine($"HAND-OVER-ROOM|speaker {map} prototype {npc.PrototypeNumber} dialog {dialog}: {why}"); }
                    else if (Refused(stocked, dialogs[dialog], together: true) is { } full) { refusingStocked++; Console.WriteLine($"HAND-OVER-ROOM|speaker stocked {map} prototype {npc.PrototypeNumber} dialog {dialog} source {critter.InventorySource}: {full}"); }
                }
                if (asked.Length == 0 && Refused(stocked, unplacedNames, together: false) is { } other)
                {
                    others++;
                    var scripts = string.Join(',', fields.Object.ScriptAttachments.Where(a => a.Script > 0).Select(a => $"{a.Point}:{a.Script}"));
                    Console.WriteLine($"HAND-OVER-ROOM|other {map} prototype {npc.PrototypeNumber} source {critter.InventorySource} scripts {scripts}: {other}");
                }
            }
        }
        Console.WriteLine($"HAND-OVER-ROOM|dialogs {dialogs.Count} without a placed speaker: {string.Join(',', unplaced)}, items {string.Join(',', unplacedNames)}");
        Console.WriteLine($"HAND-OVER-ROOM|npcs {npcs} speakers {speakers} unbuilt {unbuilt} unread art {unread} refusing {refusing} refusing when stocked {refusingStocked} other npcs refusing {others}; smallest weight margin {margin}, most goods {most}, most cells {cells}");
        CollectionAssert.AreEqual(new[] { 1047, 1867, 2398, 2669, 2701 }, unplaced);
        // First observation 2026-12-28, ledger R6504-4: no speaker refuses, not even with every line of its inventory source.
        Assert.AreEqual((79, 0, 0, 4), (speakers, refusing, refusingStocked, others));
    }

    // The original's scan (ledger DS1): what is no letter and no '$' is skipped, two characters are the code, the operand is read from right after them.
    private static IEnumerable<int> Taken(IReadOnlyList<byte> field)
    {
        var text = Encoding.Latin1.GetString([.. field]);
        for (var index = 0; index < text.Length;)
        {
            if (!char.IsAsciiLetter(text[index]) && text[index] != '$') { index++; continue; }
            if (index + 1 >= text.Length) yield break;
            if (text.AsSpan(index, 2).Equals("in", StringComparison.OrdinalIgnoreCase))
            {
                var digits = string.Concat(text[(index + 2)..].TrimStart().TakeWhile(char.IsAsciiDigit));
                if (digits.Length > 0) yield return int.Parse(digits, CultureInfo.InvariantCulture);
            }
            index += 2;
        }
    }
}
