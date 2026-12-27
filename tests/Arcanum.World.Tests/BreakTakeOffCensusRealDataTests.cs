using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-4264 opt-in census (DAT_ROOT = the game folder): the weapons (type 5) and armour (type 7) the installation holds that can leave a wear slot at a first break, over every prototype and every map's own sector files and mobiles
/// (an object without its own field takes its prototype's): those that carry a drop (5), insert-item (21), wield-off (25) or remove-item (28) script, those with a spell whose record names the unwear trigger and those with the item flag 0x20. ARC-SCRIPT-4694: and which of those scripts print a line or play an eye candy.
/// <c>ARC_BREAK_TAKEOFF_REPORT</c>, when set, names a text file the rows are written to.
/// </summary>
[TestClass]
public sealed class BreakTakeOffCensusRealDataTests
{
    private const int ScriptsField = 31, ItemFlagsField = 36, FirstSpellField = 49, SpellSlots = 5, WeaponType = 5, ArmorType = 7;
    private const uint Unwear = 0x40000000, Wear = 0x20000000, DropTrigger = 0x1000000, NoDrop = 0x20;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Installed_wearables_with_take_off_points_or_unwear_spells()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var spells = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original).Data!;
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number)
        {
            if (!prototypes.TryGetValue(number, out var known)) prototypes[number] = known = catalog.ReadPrototype(number).Prototype;
            return known;
        }
        void Note(string key) => counts[key] = counts.GetValueOrDefault(key) + 1;
        void Object(string where, WorldObject instance, WorldObject? prototype)
        {
            if (instance.Type is not (WeaponType or ArmorType)) return;
            WorldFieldValue? Field(int number) => instance.Fields.GetValueOrDefault(number) ?? prototype?.Fields.GetValueOrDefault(number);
            Note($"{where} wearables type {instance.Type}");
            foreach (var element in Field(ScriptsField)?.Elements ?? [])
                if (element.Words.Count == 3 && element.Key is 5 or 21 or 25 or 28 && element.Words[2] > 0) Note($"{where} point {element.Key} script {element.Words[2]} type {instance.Type}");
            for (var slot = 0; slot < SpellSlots; slot++)
                if (Field(FirstSpellField + slot)?.Number is { } spell && spell >= 0 && spell < SpellRecord.Count)
                {
                    var triggers = spells.Records[(int)spell].ItemTriggers;
                    if ((triggers & Unwear) != 0) Note($"{where} unwear spell {spell} type {instance.Type}");
                    if ((triggers & Wear) != 0) Note($"{where} wear spell {spell} type {instance.Type}");
                    if ((triggers & (Wear | Unwear)) != 0) Note($"{where} wear/unwear spell {spell} maintain {spells.Records[(int)spell].MaintainPeriod} technology {spells.Records[(int)spell].IsTechnology}");
                    if ((triggers & DropTrigger) != 0) Note($"{where} drop spell {spell} type {instance.Type}");
                }
            if (((Field(ItemFlagsField)?.Number ?? 0) & NoDrop) != 0) Note($"{where} no-drop type {instance.Type}");
            // Whether one item carries both an unwear spell and a point the take-off runs (where the order of the two could show).
            if (Enumerable.Range(0, SpellSlots).Any(slot => Field(FirstSpellField + slot)?.Number is { } s && s >= 0 && s < SpellRecord.Count && (spells.Records[(int)s].ItemTriggers & Unwear) != 0) &&
                (Field(ScriptsField)?.Elements ?? []).Any(e => e.Words.Count == 3 && e.Key is 21 or 25 or 28 && e.Words[2] > 0))
            {
                Note($"{where} both type {instance.Type}");
                var detail = string.Join(",", (Field(ScriptsField)?.Elements ?? []).Where(e => e.Words.Count == 3 && e.Key is 21 or 25 or 28 && e.Words[2] > 0).Select(e => $"{e.Key}:{e.Words[2]}"));
                var unwear = string.Join(",", Enumerable.Range(0, SpellSlots).Select(slot => Field(FirstSpellField + slot)?.Number).Where(s => s is >= 0 and < SpellRecord.Count && (spells.Records[(int)s].ItemTriggers & Unwear) != 0));
                Note($"{where} both detail points {detail} unwear spells {unwear} proto {instance.PrototypeNumber}");
            }
        }
        foreach (var number in catalog.PrototypeNumbers.Order())
            if (Prototype(number) is { } proto) Object("prototype", proto, null);
        foreach (var map in catalog.Maps)
        {
            WorldObject? Of(WorldObject o) => o.PrototypeNumber is { } number ? Prototype((int)number) : null;
            foreach (var coordinate in map.SectorFiles)
                if (catalog.ReadSector(map, coordinate).Sector is { } sector)
                    foreach (var item in sector.Objects) Object("placed", item, Of(item));
            foreach (var item in catalog.ReadMobiles(map).Objects) Object("placed", item, Of(item));
        }
        // The scripts of the points the take-off runs, and whether the session's item script set admits each (ledger BTO1).
        var admitted = new SortedDictionary<(int Point, int Script), bool>();
        using (var content = ScriptContent.Over(stack))
            foreach (var key in counts.Keys.Select(k => k.Split(' ')).Where(k => k[1] == "point"))
            {
                var (point, script) = (int.Parse(key[2]), int.Parse(key[4]));
                admitted[(point, script)] = content.Script(script) is { Status: ScriptContentStatus.Read, Program: { } program } && ScrAdmission.Admit(program, SessionItemScripts.Admission).IsAdmitted;
            }
        // ARC-SCRIPT-4694: which of those scripts have a line that prints (print line, float line) or plays an eye candy.
        var shows = new SortedDictionary<(int Point, int Script), string>();
        using (var content = ScriptContent.Over(stack))
            foreach (var (point, script) in admitted.Keys)
                if (content.Script(script).Program is { } program)
                {
                    var actions = program.Lines.SelectMany(line => new[] { line.OnTrue.Type, line.OnFalse.Type }).ToHashSet();
                    var what = string.Join("+", new[]
                    {
                        actions.Contains(ScrCatalogue.Action.PrintLine) ? "print" : null,
                        actions.Contains(ScrCatalogue.Action.FloatLine) ? "float" : null,
                        actions.Contains(ScrCatalogue.Action.PlayScriptEyeCandy) || actions.Contains(ScrCatalogue.Action.PlaySpellEyeCandy) ? "eyecandy" : null,
                    }.Where(name => name is not null));
                    if (what.Length > 0) shows[(point, script)] = what;
                }
        var report = counts.Select(pair => $"{pair.Key}: {pair.Value}")
            .Concat(admitted.Where(a => !a.Value).Select(a => $"not admitted: point {a.Key.Point} script {a.Key.Script}")).Append($"scripts {admitted.Count}")
            .Concat(shows.Select(pair => $"shows: point {pair.Key.Point} script {pair.Key.Script} {pair.Value}")).ToArray();
        if (Environment.GetEnvironmentVariable("ARC_BREAK_TAKEOFF_REPORT") is { Length: > 0 } output) File.WriteAllLines(output, report);
        foreach (var line in report) Console.WriteLine("BREAK-TAKEOFF-CENSUS|" + line);
        // Ledger BTO1: wearables carry points 21 and 25 (no 28, no 5), every one of those scripts is admitted, three spells of wearables name the unwear trigger and no wearable has the no-drop flag, and two placed armour objects carry both an unwear spell and a take-off point.
        CollectionAssert.AreEqual(new[] { 21, 25 }, admitted.Keys.Select(k => k.Point).Distinct().ToArray());
        Assert.IsTrue(admitted.Values.All(a => a), string.Join(", ", admitted.Where(a => !a.Value).Select(a => a.Key)));
        CollectionAssert.AreEqual(new[] { "168", "182", "84" }, counts.Keys.Where(k => k.Contains(" unwear spell ")).Select(k => k.Split(' ')[3]).Distinct().Order(StringComparer.Ordinal).ToArray());
        Assert.IsFalse(counts.Keys.Any(k => k.Contains(" no-drop ")));
        CollectionAssert.AreEqual(new[] { "21:1341 print" }, shows.Select(pair => $"{pair.Key.Point}:{pair.Key.Script} {pair.Value}").ToArray(), "one take-off script of a wearable prints, none plays an eye candy");
        Assert.AreEqual(2, counts.GetValueOrDefault("placed both type 7"), "two placed armour objects have both, so the order of the spells and the points can show on them");
    }
}
