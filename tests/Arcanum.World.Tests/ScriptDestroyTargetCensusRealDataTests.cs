using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-2963 opt-in census (<c>DAT_ROOT</c>, the game folder; ledger TZ98–TZ101): what the installed destroy (68) actions can name. Numbers only: script numbers, focus kinds, name numbers and object types.
/// No destroy names the player or a party, follower or vicinity kind of critters; the named triggerer of the tile scripts is an NPC; the one NPC with a destroy point that a script destroys is the placed one whose
/// dialog script (2532) calls script 2932 (destroy of its own attachee).
/// </summary>
[TestClass]
public sealed class ScriptDestroyTargetCensusRealDataTests
{
    private const int LoopAction = 18, NameSlot = 21, ScriptsSlot = 31, NpcType = 16, PcType = 15;
    private static readonly int[] TileNames = [6409, 6424, 6428, 6580, 6589, 6590, 6592, 6606, 6614, 6627, 6634, 6640, 6715];

    [TestMethod, TestCategory("RealData")]
    public void No_installed_destroy_names_the_hero_and_one_npc_with_a_destroy_point_is_destroyed_by_script()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in census.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var programs = new SortedDictionary<int, ScrProgram>();
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".scr", StringComparison.Ordinal)))
            if (ScrProgram.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!).Program is { } program)
                programs[int.Parse(Path.GetFileNameWithoutExtension(key)[..5], System.Globalization.CultureInfo.InvariantCulture)] = program;
        static IEnumerable<ScrClause> Clauses(ScrProgram p) => p.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse });

        // 1. The object kinds a destroy names: the triggerer, the attachee, the looped object and the extra object, never the player or a group of critters.
        var kinds = programs.SelectMany(p => Clauses(p.Value).Where(c => c.Type == ScrCatalogue.Action.Destroy)).Select(c => (ScrFocusKind)c.Kind(0)).ToHashSet();
        CollectionAssert.AreEquivalent(new[] { ScrFocusKind.Triggerer, ScrFocusKind.Attachee, ScrFocusKind.CurrentLoopedObject, ScrFocusKind.ExtraObject }, kinds.ToArray());
        // 2. A looped destroy loops over sceneries (never critters, never the hero).
        // The loop each looped destroy sits in is the nearest loop line before it.
        var loopKinds = new HashSet<ScrFocusKind>();
        foreach (var p in programs)
            foreach (var line in p.Value.Lines.Where(l => l.OnTrue.Type == ScrCatalogue.Action.Destroy && (ScrFocusKind)l.OnTrue.Kind(0) == ScrFocusKind.CurrentLoopedObject))
                loopKinds.Add((ScrFocusKind)p.Value.Lines.Take(line.Number).Last(l => l.OnTrue.Type == LoopAction).OnTrue.Kind(0));
        Console.WriteLine($"DESTROY-LOOP kinds {string.Join(",", loopKinds)}");
        Assert.IsTrue(loopKinds.All(k => k is ScrFocusKind.EverySceneryInVicinity or ScrFocusKind.EveryContainerInVicinity or ScrFocusKind.EveryItemInVicinity or ScrFocusKind.EveryPortalInVicinity), "a looped destroy never loops over critters");
        // 3. The triggerer of a destroy in a tile script is tested by name first (condition 20 on the triggerer), and no script that destroys its triggerer is reached with the hero: the names are carried by NPCs only.
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldFieldValue? Eff(WorldObject o, int slot)
        {
            if (o.Fields.TryGetValue(slot, out var own)) return own;
            if (o.PrototypeNumber is not { } number) return null;
            if (!prototypes.TryGetValue(number, out var pr)) prototypes[number] = pr = catalog.ReadPrototype(number).Prototype;
            return pr is not null && pr.Fields.TryGetValue(slot, out var held) ? held : null;
        }
        var typesOfNames = new SortedSet<int>();
        var carriers = new SortedSet<string>(StringComparer.Ordinal);
        var pcCarriers = 0;
        void Look(string where, WorldObject o)
        {
            if (o.Type == PcType && Eff(o, ScriptsSlot) is { Presence: WorldFieldPresence.Array } pcScripts && pcScripts.Elements.Any(e => e.Words.Count == 3 && e.Words[2] > 0)) pcCarriers++;
            if (Eff(o, NameSlot) is { Number: { } name } && TileNames.Contains((int)name)) typesOfNames.Add(o.Type);
            if (o.Type == NpcType && Eff(o, ScriptsSlot) is { Presence: WorldFieldPresence.Array } scripts && scripts.Elements.Any(e => e.Key == ScrPoint.Destroy && e.Words.Count == 3 && e.Words[2] > 0))
                carriers.Add($"{where}:{o.PrototypeNumber}:{string.Join(",", scripts.Elements.Where(e => e.Words.Count == 3 && e.Words[2] > 0).Select(e => $"{e.Key}={e.Words[2]}").OrderBy(x => x, StringComparer.Ordinal))}");
        }
        foreach (var number in catalog.PrototypeNumbers) if (catalog.ReadPrototype(number).Prototype is { } prototype) Look("proto", prototype);
        foreach (var map in catalog.Maps)
        {
            foreach (var coordinate in map.SectorFiles)
                if (catalog.ReadSector(map, coordinate).Sector is { } sector && sector.ObjectIssue is null) foreach (var o in sector.Objects) Look(map.Name, o);
            foreach (var o in catalog.ReadMobiles(map).Objects) Look(map.Name, o);
        }
        Assert.AreEqual(0, pcCarriers, "no installed prototype or placed object of type PC carries a script, so no attachee is the hero");
        CollectionAssert.AreEqual(new[] { NpcType }, typesOfNames.ToArray(), "the names the tile scripts destroy by are carried by NPCs only");
        Console.WriteLine($"NPC-POINT2 carriers {carriers.Count}: {string.Join(" | ", carriers.Select(c => c[(c.IndexOf(':') + 1)..]).Distinct())}");
        // 4. Of the NPCs with a destroy point, the scripts they carry reach a destroy only through call script in 2932 of dialog 2532 (the placed NPC of prototype 17262); the others reach none.
        var reaching = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var carrier in carriers)
        {
            var parts = carrier.Split(':');
            var queue = new Queue<int>(parts[2].Split(',').Select(p => int.Parse(p[(p.IndexOf('=') + 1)..], System.Globalization.CultureInfo.InvariantCulture)));
            var seen = new HashSet<int>();
            while (queue.Count > 0)
            {
                var script = queue.Dequeue();
                if (!seen.Add(script) || !programs.TryGetValue(script, out var program)) continue;
                foreach (var clause in Clauses(program))
                {
                    if (clause.Type == ScrCatalogue.Action.Destroy) reaching.Add($"{parts[1]}:{script}");
                    if (clause.Type is ScrCatalogue.Action.CallScript or ScrCatalogue.Action.CallScriptIn or ScrCatalogue.Action.CallScriptAt) queue.Enqueue(clause.Value(0));
                }
            }
        }
        Console.WriteLine($"NPC-POINT2 reaching a destroy: {string.Join(" ", reaching)}");
        CollectionAssert.AreEqual(new[] { "17262:2932" }, reaching.ToArray());
    }
}
