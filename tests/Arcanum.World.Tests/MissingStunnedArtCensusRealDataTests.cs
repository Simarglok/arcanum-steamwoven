using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-COMBAT-5605 (AC1) opt-in (<c>DAT_ROOT</c>, the game folder): the installed critter bodies with a stand ART and no stunned ART (animation 23), and who wears them: the placed critters of every
/// installed map (the instance's art id, else its prototype's), the critter prototypes and the critters a script creates. Names and numbers only.
/// </summary>
[TestClass]
public sealed class MissingStunnedArtCensusRealDataTests
{
    private const int CurrentArtSlot = 0, LocationSlot = 1, ObjectFlagsSlot = 18, CritterFlagsSlot = 36, PrototypeOffset = 20;
    private const long Undead = 0x4;

    [TestMethod, TestCategory("RealData")]
    public void The_installed_bodies_without_a_stunned_art_and_their_users_are_counted()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);

        // A body is the file name without its shield, weapon and animation letters.
        var arts = new[] { "art/critter/", "art/monster/", "art/unique_npc/" }.SelectMany(folder => stack.Keys(folder)).Where(k => k.EndsWith(".art", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var bodies = arts.Where(k => k[^5] == 'a').Select(k => k[..^7]).Where(body => !arts.Contains(body + "xbx.art")).ToHashSet(StringComparer.Ordinal);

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

        var prototypes = new SortedDictionary<int, string?>();
        var undead = new HashSet<int>();
        foreach (var number in ContentPrototypes.Open(stack).Numbers)
            if (catalog.ReadPrototype(number).Prototype is { Type: 15 or 16 } prototype)
            {
                prototypes[number] = Body(prototype.Fields.GetValueOrDefault(CurrentArtSlot)?.Number);
                if ((prototype.Fields.GetValueOrDefault(CritterFlagsSlot)?.Number & Undead) is > 0) undead.Add(number);
            }
        int maps = 0, refused = 0, critters = 0, stunnable = 0;
        var where = new Dictionary<string, string>(StringComparer.Ordinal);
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
                // An undead critter takes no critical stun (0x4B5F40).
                if (!(row.Fields.TryGetValue(CritterFlagsSlot, out var flags) ? (flags.Number & Undead) is > 0 : undead.Contains(row.PrototypeNumber ?? -1))) stunnable++;
                if (row.Fields.GetValueOrDefault(LocationSlot)?.Number is { } at) where.TryAdd(user, $"{(uint)at},{(uint)(at >> 32)} flags=0x{row.Fields.GetValueOrDefault(ObjectFlagsSlot)?.Number ?? 0:X}");
            }
        }
        var created = new SortedSet<int>();
        using (var content = ScriptContent.Over(stack))
            foreach (var key in stack.Keys("scr/"))
                if (int.TryParse(key.AsSpan(4, 5), out var number) && content.Script(number).Program is { } program)
                    foreach (var clause in program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }).Where(c => c.Type == ScrCatalogue.Action.CreateObject && c.Kind(0) == (byte)ScrValueKind.Number))
                        created.Add(clause.Value(0) + PrototypeOffset);
        Console.WriteLine($"ARC-COMBAT-5605 arts={arts.Count} bodies={bodies.Count} maps={maps} refused={refused} critters={critters} placed-users={placed.Values.Sum()} not-undead={stunnable} undead-prototypes={undead.Count}");
        foreach (var body in bodies.Order(StringComparer.Ordinal))
            foreach (var weapon in "ab".Where(w => arts.Contains($"{body}x{w}a.art")))
            {
                var key = $"{body}x{weapon}a.art";
                var stand = new AreaBodyArt(0, key, stack.Read(stack.Resolve(key).Winner!).Bytes!, new(new(AreaSourceRole.Resource1), 0, 0, 0, 0, 0, ""), 0);
                Console.WriteLine($"ARC-COMBAT-5605 body {body} stand x{weapon}a frames={stand.FramesPerGroup} fps={stand.FramesPerSecond}");
            }
        foreach (var (user, count) in placed) Console.WriteLine($"ARC-COMBAT-5605 placed {user} x{count} first={where.GetValueOrDefault(user)}");
        foreach (var (number, body) in prototypes.Where(p => p.Value is { } body && bodies.Contains(body))) Console.WriteLine($"ARC-COMBAT-5605 prototype {number} {body} undead={undead.Contains(number)} script-created={created.Contains(number)}");
        Assert.AreEqual((81, 0), (maps, refused), "a map, a mobile aggregate or a sector file was not read: the census would be short");
        Assert.AreEqual((18, 245, 203), (bodies.Count, placed.Values.Sum(), stunnable), "the bodies without a stunned ART or their users changed");
    }
}
