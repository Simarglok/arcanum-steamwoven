using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>How far the mirrored hot spot of a body in a facing of 1 to 3 lies from the one its file names: over the installed stand ARTs, and over the creatures the installed maps draw in such a facing (ledger ARC-RENDER-6807).</summary>
[TestClass]
public sealed class AreaMirroredBodyCensusRealDataTests
{
    private const int ArtSlot = 0, FlagsSlot = 18;
    /// <summary>The flags whose row the plan draws no body for (<see cref="AreaScenePlan"/>).</summary>
    private const uint Hidden = 0x1 | 0x2 | 0x100 | 0x200 | 0x1000;
    private static readonly ArtDecoderOptions Options = new() { MaxInputBytes = AreaArtArchives.MaxArtBytes, MaxFrameCount = 8 * 64, AllowTrailingBytes = true };

    /// <summary>How many pixels at full size further left (negative: further right) a mirrored picture is drawn when it is placed by its mirrored hot spot instead of the one its file names.</summary>
    private static int Shift(ArtFrameMetadata frame) => frame.Width - 2 * frame.HotX - 1;

    private static ContentStack Open()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        return ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
    }

    private static string Line(string what, List<int> shifts)
    {
        var sizes = shifts.Select(Math.Abs).Order().ToArray();
        return $"{what}: count={sizes.Length} none={sizes.Count(s => s == 0)} median={sizes[sizes.Length / 2]} p90={sizes[sizes.Length * 9 / 10]} largest={sizes[^1]} left={shifts.Count(s => s > 0)} right={shifts.Count(s => s < 0)}";
    }

    [TestMethod, TestCategory("RealData")]
    public void Installed_stand_arts_by_the_distance_of_their_two_hot_spots()
    {
        using var stack = Open();
        var lines = new List<string>();
        foreach (var folder in new[] { "art/critter/", "art/monster/", "art/unique_npc/" })
        {
            var shifts = new List<int>();
            foreach (var key in stack.Keys(folder).Where(k => k.EndsWith("a.art", StringComparison.Ordinal)))
            {
                var bytes = stack.Read(stack.Resolve(key).Winner!).Bytes!;
                var art = ArtDecoder.Inspect(bytes, Options);
                foreach (var group in art.Header.PhysicalGroupCount == 1 ? new[] { 0 } : [5, 6, 7]) shifts.Add(Shift(art.GetFrame(group, 0)));
            }
            lines.Add(Line(folder, shifts));
        }
        foreach (var line in lines) Console.WriteLine(line);
        // First observation 2026-12-31 (installed 1.0.7.4 data).
        CollectionAssert.AreEqual(new[]
        {
            "art/critter/: count=2214 none=22 median=15 p90=31 largest=54 left=324 right=1868",
            "art/monster/: count=381 none=21 median=13 p90=37 largest=55 left=69 right=291",
            "art/unique_npc/: count=325 none=17 median=11 p90=27 largest=53 left=59 right=249",
        }, lines, "the installed stand ARTs changed: update ledger ARC-RENDER-6807");
    }

    [TestMethod, TestCategory("RealData")]
    public void Installed_creatures_drawn_mirrored_by_the_distance_of_their_two_hot_spots()
    {
        using var stack = Open();
        var catalog = WorldCatalog.Open(stack);
        MesFile Names(string path) => MesFile.Parse(stack.Read(stack.Resolve(path).Winner!).Bytes!).File!;
        var (monsters, uniques) = (Names("art/monster/monster.mes"), Names("art/unique_npc/unique_npc.mes"));
        string? Name(AreaMappingRole role, int number) => (role == AreaMappingRole.MonsterNames ? monsters : uniques).Find(number) is { } m ? System.Text.Encoding.ASCII.GetString(m.Bytes.Span) : null;
        var arts = new Dictionary<string, ArtMetadata>();
        var prototypes = new Dictionary<int, WorldObject?>();
        long Effective(WorldObject row, int slot)
        {
            if (row.Fields.TryGetValue(slot, out var own)) return own.Number ?? 0;
            if (row.PrototypeNumber is not { } number) return 0;
            if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
            return prototype is not null && prototype.Fields.TryGetValue(slot, out var held) ? held.Number ?? 0 : 0;
        }
        int drawn = 0; var shifts = new List<int>(); var mapsHeld = new HashSet<string>(); var most = (Shift: 0, Row: "");
        foreach (var map in catalog.Maps)
        {
            void Count(WorldObject row)
            {
                var art = unchecked((uint)Effective(row, ArtSlot));
                if (row.Type != AreaNpcRouteReader.NpcType || art >> 28 is not (2 or 12 or 13) || (unchecked((uint)Effective(row, FlagsSlot)) & Hidden) != 0) return;
                drawn++;
                var facing = (int)((art >> 11) & 7);
                if (facing is not (1 or 2 or 3)) return;
                var path = AreaDataOwner.CritterArtPath(AreaDataOwner.RepairedCritterArt(art, Name, file => stack.Resolve(file).Winner is not null), Name);
                if (!arts.TryGetValue(path, out var held)) arts[path] = held = ArtDecoder.Inspect(stack.Read(stack.Resolve(path).Winner!).Bytes!, Options);
                var shift = Shift(held.GetFrame(held.Header.PhysicalGroupCount == 1 ? 0 : 8 - facing, (int)((art >> 14) & 31)));
                shifts.Add(shift); mapsHeld.Add(map.Name);
                if (Math.Abs(shift) > Math.Abs(most.Shift)) most = (shift, $"{map.Name}:{row.PrototypeNumber} {path} facing {facing}");
            }
            foreach (var coordinate in map.SectorFiles) if (catalog.ReadSector(map, coordinate).Sector is { } sector) foreach (var row in sector.Objects) Count(row);
            foreach (var row in catalog.ReadMobiles(map).Objects) Count(row);
        }
        var line = $"drawn={drawn} maps={mapsHeld.Count} " + Line("mirrored", shifts);
        Console.WriteLine(line); Console.WriteLine($"largest: {most.Shift} {most.Row}");
        foreach (var group in shifts.GroupBy(s => Math.Abs(s) / 5).OrderBy(g => g.Key)) Console.WriteLine($"{group.Key * 5}..{group.Key * 5 + 4}: {group.Count()}");
        // First observation 2026-12-31 (installed 1.0.7.4 data).
        Assert.AreEqual("drawn=3429 maps=39 mirrored: count=504 none=37 median=4 p90=11 largest=33 left=119 right=348", line, "the installed NPC rows or their ARTs changed: update ledger ARC-RENDER-6807");
    }
}
