using System.Globalization;
using Arcanum.Data.Audio;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Presentation.Audio;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in census (<c>DAT_ROOT</c>, ledger R5771-8, ARC-UI-5771): the installed sceneries with a sound base, those whose art has one frame, the prototypes a scenery made in play can have, and how many loops one place needs at once.
/// Numbers only. <c>ARC_SCENERY_SOUND_REPORT</c>, when set, names a text file the rows are written to.
/// </summary>
[TestClass]
public sealed class SceneryLoopSoundCensusRealDataTests
{
    private const int LocationSlot = 1, ObjectFlagsSlot = 18, SpellFlagsSlot = 19, NameSlot = 21, ArtSlot = 0, SoundSlot = 32, SceneryFlagsSlot = 36, DestroyedArtSlot = 24, Scenery = 3;

    [TestMethod, TestCategory("RealData")]
    public void The_installed_sceneries_with_a_loop_sound_are_known()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var art = new AreaExtraArt(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!, new(MaxArts: 65536, MaxRgbaBytes: 1L << 32));
        var sounds = SoundCatalog.Open(stack).Catalog!;
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number) => prototypes.TryGetValue(number, out var known) ? known : prototypes[number] = catalog.ReadPrototype(number).Prototype;
        long? Number(WorldObject o, int slot) => (o.Fields.TryGetValue(slot, out var own) ? own : o.PrototypeNumber is { } n ? Prototype(n)?.Fields.GetValueOrDefault(slot) : null)?.Number;
        uint Word(WorldObject o, int slot) => unchecked((uint)(Number(o, slot) ?? 0));
        string Row(WorldObject o)
        {
            var aid = Word(o, ArtSlot);
            var id = (int)Word(o, SoundSlot) + 2;
            var sfx = sounds.ResolveSfx(id);
            var frame = art.Load(aid);
            return string.Create(CultureInfo.InvariantCulture, $"proto {o.PrototypeNumber}\tname {Word(o, NameSlot)}\tart {aid:X8}\tframes {frame.Frame?.FramesPerGroup ?? -1} {frame.Status}\tsound {id} {sfx.Status} {sfx.Playable} {sfx.File?.Key}\tflags {Word(o, ObjectFlagsSlot):X}\tscenery {Word(o, SceneryFlagsSlot):X}\tspell {Word(o, SpellFlagsSlot):X}\tdestroyed {Word(o, DestroyedArtSlot):X8}");
        }
        var rows = new List<string>();
        var placed = new List<(string Map, long X, long Y, long Range, bool Still)>();
        var destroyedArts = 0;
        foreach (var map in catalog.Maps)
        {
            foreach (var o in map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects))
            {
                if (o.Type != Scenery || !o.Fields.ContainsKey(LocationSlot) || Word(o, SoundSlot) == 0) continue;
                var at = Number(o, LocationSlot)!.Value;
                var range = PositionalSoundRules.Size(Scenery, Word(o, SceneryFlagsSlot)) switch
                {
                    PositionalSize.Small => sounds.Positional.Small, PositionalSize.Medium => sounds.Positional.Medium, PositionalSize.Large => sounds.Positional.Large, _ => sounds.Positional.ExtraLarge,
                };
                if (sounds.ResolveSfx((int)Word(o, SoundSlot) + 2).Playable) placed.Add((map.Name, at & 0xFFFFFFFF, at >> 32, range.RangeTiles, art.Load(Word(o, ArtSlot)).Frame?.FramesPerGroup == 1));
                if (Word(o, DestroyedArtSlot) != uint.MaxValue) destroyedArts++;
                rows.Add(string.Create(CultureInfo.InvariantCulture, $"{map.Name}\t{at & 0xFFFFFFFF},{at >> 32}\t") + Row(o));
            }
        }
        rows.Sort(StringComparer.Ordinal);
        var made = new List<int>();
        foreach (var number in ContentPrototypes.Open(stack).Numbers)
            if (Prototype(number) is { Type: Scenery } p && Word(p, SoundSlot) != 0) { made.Add(number); rows.Add($"PROTOTYPE {number}\t" + Row(p)); }
        if (Environment.GetEnvironmentVariable("ARC_SCENERY_SOUND_REPORT") is { Length: > 0 } output) File.WriteAllLines(output, rows);
        Assert.AreEqual((857, 0), (placed.Count, destroyedArts), "placed with a loop sound that plays; none has a broken look that could sound on");
        CollectionAssert.AreEqual(new[] { "arcanum1-024-fixed 14", "the pit-fixed 5" }, placed.Where(p => p.Still).GroupBy(p => p.Map).Select(g => $"{g.Key} {g.Count()}").Order(StringComparer.Ordinal).ToArray(), "of one frame");
        CollectionAssert.AreEqual(new[] { 4063, 4067, 4069 }, made, "4067 and 4069 are the markers of the laid explosives (ledger TP2)");
        // The most loops one tile of the player character hears: 32 voices are there for them and everything else.
        int Heard(string map, long x, long y) => placed.Count(p => p.Map == map && SceneryLoopSoundRules.Distance(p.X, p.Y, x, y) <= p.Range);
        var most = placed.Max(p => new[] { -p.Range, 0, p.Range }.Max(dx => new[] { -p.Range, 0, p.Range }.Max(dy => Heard(p.Map, p.X + dx, p.Y + dy))));
        var positional = sounds.Positional;
        Assert.AreEqual((3, 10, 20, 37), (positional.Small.RangeTiles, positional.Medium.RangeTiles, positional.Large.RangeTiles, positional.ExtraLarge.RangeTiles), "tiles a sound reaches, by size class");
        Assert.AreEqual((12, 6), (most, Heard("arcanum1-024-fixed", 62124, 65767)), "the most anywhere (Ashbury), the harbour of Tarant");
    }

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_surf_of_the_harbour_of_Tarant_gets_its_loops()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        var area = AreaMadeItemMovesOriginalTests.LoadAt(root, 62141, 65749).Area!;
        var still = AreaSceneryAnimation.Create(area.Plan, area.Snapshot.Objects, area.Snapshot.Visuals).Loops.Where(l => l.Frames.Count == 1).ToArray();
        Assert.IsTrue(still.Length >= 7, $"{still.Length}");
        Assert.IsTrue(still.All(l => l.Sound.SoundEffect != 0 && l.Loop.PauseMs > 0));
        Assert.IsTrue(still.Any(l => (l.Loop.X, l.Loop.Y) == (62141, 65749)));
    }
}
