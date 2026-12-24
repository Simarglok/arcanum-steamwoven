using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-WORLD-5520 (AC1) opt-in (<c>DAT_ROOT</c>, the game folder): the installed critter, monster and unique NPC ARTs over 1 MiB, and who uses their bodies:
/// the placed critters of every installed map (the instance's art id, else its prototype's), the critter prototypes and the critters a script creates.
/// Names and numbers only.
/// </summary>
[TestClass]
public sealed class LargeBodyArtCensusRealDataTests
{
    private const int CurrentArtSlot = 0, PrototypeOffset = 20;

    [TestMethod, TestCategory("RealData")]
    public void The_installed_body_arts_over_one_mebibyte_and_their_users_are_counted()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);

        // A body is the file name without its shield, weapon and animation letters; every copy of a name counts, not only the winner.
        var large = new SortedDictionary<string, long>(StringComparer.Ordinal);
        var arts = 0;
        foreach (var key in new[] { "art/critter/", "art/monster/", "art/unique_npc/" }.SelectMany(folder => stack.Keys(folder)).Where(k => k.EndsWith(".art", StringComparison.Ordinal)))
        {
            arts++;
            var length = stack.Resolve(key).Candidates.Max(c => c.Entry is { } entry ? Math.Max(entry.DeclaredOutputSize, entry.StoredSize) : c.Length);
            if (length > 1024 * 1024) large[key] = length;
        }
        var bodies = large.Keys.Select(k => k[..^7]).ToHashSet(StringComparer.Ordinal);

        IReadOnlyDictionary<int, string> Names(AreaMappingRole role) => AreaObjectArt.ReadNameTable(stack.Read(stack.Resolve(AreaObjectArt.MappingPath(role)).Winner!).Bytes!)!;
        var tables = new[] { AreaMappingRole.MonsterNames, AreaMappingRole.UniqueNpcNames }.ToDictionary(role => role, Names);
        string? Body(long? art)
        {
            if (art is not { } value) return null;
            var aid = unchecked((uint)value) & ~0x000807CFu; // the shield, animation and weapon bits
            if (aid >> 28 is not (2 or 12 or 13)) return null;
            try { return AreaDataOwner.CritterArtPath(aid, (role, number) => tables[role].GetValueOrDefault(number)).ToLowerInvariant()[..^7]; }
            catch (AreaException) { return null; }
        }

        var prototypes = new Dictionary<int, string?>();
        foreach (var number in ContentPrototypes.Open(stack).Numbers)
            if (catalog.ReadPrototype(number).Prototype is { Type: 15 or 16 } prototype) prototypes[number] = Body(prototype.Fields.GetValueOrDefault(CurrentArtSlot)?.Number);
        int maps = 0, refused = 0, critters = 0;
        var placed = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var map in catalog.Maps)
        {
            maps++;
            var mobiles = catalog.ReadMobiles(map);
            refused += mobiles.Issues.Count;
            var rows = mobiles.Objects.ToList();
            foreach (var coordinate in map.SectorFiles)
                if (catalog.ReadSector(map, coordinate).Sector is { ObjectIssue: null } sector) rows.AddRange(sector.Objects); else refused++;
            foreach (var row in rows.Where(r => r.Type is 15 or 16))
            {
                critters++;
                var body = row.Fields.TryGetValue(CurrentArtSlot, out var own) ? Body(own.Number) : prototypes.GetValueOrDefault(row.PrototypeNumber ?? -1);
                if (body is null || !bodies.Contains(body)) continue;
                var user = $"{body[(body.LastIndexOf('/') + 1)..]} p{row.PrototypeNumber} {map.Name}";
                placed[user] = placed.GetValueOrDefault(user) + 1;
            }
        }
        var created = new SortedSet<int>();
        using (var content = ScriptContent.Over(stack))
            foreach (var key in stack.Keys("scr/"))
                if (int.TryParse(key.AsSpan(4, 5), out var number) && content.Script(number).Program is { } program)
                    foreach (var clause in program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }).Where(c => c.Type == ScrCatalogue.Action.CreateObject && c.Kind(0) == (byte)ScrValueKind.Number))
                        created.Add(clause.Value(0) + PrototypeOffset);
        var users = prototypes.Where(p => p.Value is { } body && bodies.Contains(body)).OrderBy(p => p.Key).ToArray();
        Console.WriteLine($"ARC-WORLD-5520 arts={arts} over-1MiB={large.Count} bodies={bodies.Count} maps={maps} refused={refused} critters={critters} placed-users={placed.Values.Sum()}");
        foreach (var (key, length) in large) Console.WriteLine($"ARC-WORLD-5520 large {key} {length}");
        foreach (var (user, count) in placed) Console.WriteLine($"ARC-WORLD-5520 placed {user} x{count}");
        foreach (var (number, body) in users) Console.WriteLine($"ARC-WORLD-5520 prototype {number} {body} script-created={created.Contains(number)}");

        // What a larger ART costs when it is first drawn: the read (inflate and header) and every frame of one facing, which is what a walk in one direction decodes; the frames stay with the body.
        var clock = new System.Diagnostics.Stopwatch();
        foreach (var warm in new[] { true, false })
            foreach (var (key, length) in large)
            {
                clock.Restart();
                var bytes = stack.Read(stack.Resolve(key).Winner!).Bytes!;
                var art = new AreaBodyArt(0, key, bytes, new(new(AreaSourceRole.Resource1), 0, 0, 0, 0, 0, ""), 0);
                var read = clock.Elapsed.TotalMilliseconds;
                clock.Restart();
                var poses = Enumerable.Range(0, art.FramesPerGroup).Select(frame => art.Pose(4, frame)).ToArray();
                var decode = clock.Elapsed.TotalMilliseconds;
                Assert.IsTrue(length <= AreaArtArchives.MaxArtBytes, key);
                if (!warm) Console.WriteLine($"ARC-WORLD-5520 cost {key} read={read:F1}ms frames={poses.Length} decode={decode:F1}ms max-frame={poses.Max(p => p.Frame.Width)}x{poses.Max(p => p.Frame.Height)} rgba-facing={poses.Sum(p => (long)p.Frame.Rgba.Length)} stride={art.Stride}");
            }
        Assert.AreEqual((81, 0), (maps, refused), "a map, a mobile aggregate or a sector file was not read: the census would be short");
        Assert.AreEqual((15, 7, 2_007_483L, 112), (large.Count, bodies.Count, large.Values.Max(), placed.Values.Sum()), "the installed ARTs over 1 MiB or their users changed: check AreaArtArchives.MaxArtBytes");
    }
}
