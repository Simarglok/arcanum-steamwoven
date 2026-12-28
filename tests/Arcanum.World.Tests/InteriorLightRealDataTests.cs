using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Lighting;
using Arcanum.Data.Maps;
using Arcanum.Session;
using Arcanum.Simulation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-RENDER-4585 opt-in check of the installed original (DAT_ROOT = the game folder): the indoor/outdoor class and the
/// applied ambient of the cells around the Dernholm building of the owner's report, before and after one hourly change and
/// after a restore at the second hour; and the reading of the neighbouring window the report's session stood on, which
/// holds an old-version sector (ARC-RENDER-4653). Prints numbers only.
/// </summary>
[TestClass]
public sealed class InteriorLightRealDataTests
{
    // The report's hero cell (map 1) and the cells read around it.
    private const long HeroX = 79113, HeroY = 105609;
    private const int Reach = 8;

    [TestMethod, TestCategory("RealData")]
    public void Dernholm_interior_and_street_keep_their_own_ambient_across_the_hour_and_a_restore()
    {
        using var stack = Stack();
        var plan = Window(stack, (int)(HeroX / 64), (int)(HeroY / 64));

        var first = Lighting(stack, plan);
        var sector = AreaAmbientDriver.SectorOf(HeroX, HeroY);
        var created = AreaTransitionCoordinator.CreateSession(AreaAmbientDriver.ClockProfile(first.Source),
            Guid.Parse("11111111-1111-1111-1111-111111111111"), Guid.Parse("22222222-2222-2222-2222-222222222222"), new(100, 100), 1);
        using var session = created.Owner!;
        var driver = AreaAmbientDriver.Create(first.Source, session, sector);
        // To 08:33 of the report's kind of morning, from the module's start hour.
        var to0833 = ((8 - driver.Clock.Hour + 24) % 24) * AreaAmbientDriver.HourMilliseconds + 33 * 60_000;
        driver.AdvanceMilliseconds(to0833, sector);
        var before = Read(first, driver.Selection, "08");
        driver.AdvanceHours(1, sector);
        var after = Read(first, driver.Selection, "09");

        var snapshot = session.Capture();
        var restored = GameSessionOwner.Restore(snapshot, new(snapshot.Identity, snapshot.Clock.Profile, new Arcanum.Scripting.GlobalFlags.OwnerEpoch(Guid.NewGuid())));
        Assert.AreEqual(GameSessionFailure.None, restored.Failure);
        using var loaded = restored.Owner!;
        var again = Lighting(stack, plan);
        var fresh = AreaAmbientDriver.Create(again.Source, loaded, sector);
        var reloaded = Read(again, fresh.Selection, "09 restored");

        // The expected contributions: the scheme's indoor colour under the building, its outdoor colour in the street.
        var indoor = new AmbientColor(74, 80, 98);
        Expect(before, new(241, 230, 238), indoor, new(116, 126, 154));
        Expect(after, new(255, 255, 246), indoor, new(116, 126, 154));
        Assert.AreEqual(driver.Selection, fresh.Selection);
        CollectionAssert.AreEqual(after.ToArray(), reloaded.ToArray());
        CollectionAssert.AreEqual(before.Select(c => (c.X, c.Y, c.Channel)).ToArray(), after.Select(c => (c.X, c.Y, c.Channel)).ToArray());
        Assert.IsTrue(after.Any(c => c.Channel == AreaAmbientChannel.Indoor) && after.Any(c => c.Channel == AreaAmbientChannel.Outdoor));
    }

    // The floor spans dx -3..5 at dy 0 (the hero's row) with the street at dx -4 and 6; the hero's cell also has a local light.
    private static void Expect(List<(long X, long Y, AreaAmbientChannel Channel, AmbientColor Ambient, AmbientColor Object)> cells,
        AmbientColor outdoor, AmbientColor indoor, AmbientColor heroObject)
    {
        var row = cells.Where(c => c.Y == HeroY).ToDictionary(c => c.X - HeroX);
        for (var dx = -3; dx <= 5; dx++)
            Assert.AreEqual((AreaAmbientChannel.Indoor, indoor), (row[dx].Channel, row[dx].Ambient), $"floor dx={dx}");
        foreach (var dx in new[] { -4L, 6L })
            Assert.AreEqual((AreaAmbientChannel.Outdoor, outdoor), (row[dx].Channel, row[dx].Ambient), $"street dx={dx}");
        Assert.AreEqual(heroObject, row[0].Object, "the hero's cell: indoor ambient plus the local light");
    }

    // The window one sector west of the report's cell, still shown after the hero walked back east (the stream keeps it).
    // Its generated sector (1234,1651) has a version without the light scheme word; it reads 0, the map default
    // (ARC-RENDER-4653; before it the whole window was drawn unlit).
    [TestMethod, TestCategory("RealData")]
    public void Dernholm_window_with_an_old_version_sector_is_lit_with_the_map_default()
    {
        using var stack = Stack();
        using var owner = Window(stack, (int)(HeroX / 64) - 1, (int)(HeroY / 64)).Open();
        var snapshot = owner.LoadStrict();

        var old = snapshot.Sectors.Where(s => s.Scope == AreaScope.Core && s.Placeholder < 0xAA0003)
            .Select(s => (s.Coordinate.X, s.Coordinate.Y, s.Placeholder)).ToArray();
        CollectionAssert.AreEqual(new[] { (1234L, 1651L, 0xAA0000) }, old.Select(s => ((long)s.X, (long)s.Y, s.Placeholder)).ToArray());
        var read = AreaLightingReader.Read(stack, snapshot);
        Assert.AreEqual(LightingFailure.None, read.Failure);
        Assert.AreEqual(0, read.Source!.SectorSchemes[new AreaSectorCoordinate(1234, 1651).Packed]);
    }

    /// <summary>On a bridge of Tarant (ledger R6293-4) every lit lamp that respawns loses its light with its break and has it again after the respawn, and no other light changes.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_broken_lamp_of_Tarant_takes_its_light_with_it_until_its_respawn()
    {
        using var stack = Stack();
        var (_, loaded, snapshot) = Lighting(stack, Window(stack, 970, 1025));
        using var session = ConversationSessionFixture.Create(snapshot.RuntimeMap);
        var targets = new AreaObjectTargets(snapshot.RuntimeMap, snapshot.Objects, new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null, NightScenery.OutdoorOf(snapshot));
        void Advance(long ms) => Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed,
            session.AdvanceGameTime(session.QueryClockSnapshot().Token, ms, Arcanum.Simulation.Clock.ClockAdvanceReason.ExplicitWait).Disposition);
        HashSet<AreaObjectKey> Burning() => loaded.WithObjectsOff(targets.SceneryOffStates(session)).AtHour(session.QueryClockSnapshot().Hour).Field.Source.Lights
            .Where(l => l.Owner is not null && (l.Flags & StationaryLightFlags.Off) == 0).Select(l => l.Owner!.Value).ToHashSet();
        Advance(5 * 3_600_000);
        var night = Burning();
        foreach (var prototype in new[] { 4032, 4056 })
        {
            var lamp = snapshot.Objects.First(o => o.PrototypeNumber == prototype && night.Contains(o.Key));
            var target = targets.Target(session, lamp.Key)!.Object!;
            Assert.IsTrue(target.Baseline is { Respawning: true, Invulnerable: false }, $"{prototype}");
            Assert.AreEqual(Arcanum.Simulation.Combat.ObjectBreak.SceneryRespawns, session.DamageObject(session.Version, target, target.Baseline.Points).Hit!.Break);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var broken = Burning();
            Console.WriteLine($"ARC-RENDER-6293 lamp {prototype} at {lamp.WorldX},{lamp.WorldY}: respawn field {target.Baseline.RespawnDelay}, lights {night.Count}, relight {timer.ElapsedMilliseconds} ms");
            CollectionAssert.AreEquivalent(night.Except([lamp.Key]).ToArray(), broken.ToArray(), $"{prototype} broken: only its own light is off");
            var due = session.QueryEvents().Single(e => e.Kind == SessionEventKinds.ObjectRespawn).DeadlineMs - session.QueryClockSnapshot().GameTimestampMs;
            Console.WriteLine($"ARC-RENDER-6293 lamp {prototype} respawns after {due / 60_000d} game minutes");
            Advance(due);
            session.ProcessEvents(new NoWorld());
            while (session.NightSceneryDay) Advance(3_600_000);
            CollectionAssert.AreEquivalent(night.ToArray(), Burning().ToArray(), $"{prototype} respawned, at night");
        }
    }

    /// <summary>The street of the owner's report in Shrouded Hills at 8 in the morning (docs/research/ledger/ARC-RENDER-6385.md): the doors and shutters stand on the houses'
    /// indoor tiles, and those in a near wall take the street's light, as the wall round them does.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Shutters_and_doors_of_Shrouded_Hills_take_the_light_of_the_street()
    {
        using var stack = Stack();
        var (source, local, snapshot) = Lighting(stack, Window(stack, 1410, 1314));
        var pair = source.Schemes[1].At(8);
        Assert.AreEqual(new AmbientPair(new(241, 230, 238), new(74, 80, 98)), pair);
        var visuals = snapshot.Visuals.GroupBy(v => v.Key).ToDictionary(g => g.Key, g => g.First());
        var portals = AreaScenePlan.Create(snapshot).Commands.Where(c => c.Identity is not null && visuals[c.Visual].RawArt >> 28 == 3)
            .Select(c => (c.MapX, c.MapY, Rotation: (int)((visuals[c.Visual].RawArt >> 11) & 7), Own: local.TileChannel(c.MapX, c.MapY), Light: local.Body(c, AreaAmbientChannel.Outdoor, pair, lit: false).Left)).ToArray();
        // The door the hero stood at and a shutter of the same house.
        foreach (var (x, y) in new[] { (90259, 84154), (90262, 84152) })
        {
            var one = portals.Single(p => (p.MapX, p.MapY) == (x, y));
            Assert.AreEqual((AreaAmbientChannel.Indoor, pair.Outdoor), (one.Own, one.Light), $"{x},{y}");
            // The darkness term of a lockpick or a trap check on it: next to nothing, where its own tile gives 20.
            int Penalty(int light) => Arcanum.Simulation.Skills.SkillCheckRules.LightPenalty(Arcanum.Simulation.Skills.Skill.PickLocks, Arcanum.Simulation.Combat.SkillTraining.None, new() { Light = light });
            var day = local.AtHour(8);
            var (street, room) = (day.PortalLightLevel(x, y, one.Rotation, pair), day.LightLevel(x, y, pair));
            Console.WriteLine($"portal {x},{y} light level {room} -> {street}, darkness term {Penalty(room)} -> {Penalty(street)}");
            Assert.AreEqual((2, 20), (Penalty(street), Penalty(room)), $"{x},{y}");
        }
        Console.WriteLine($"ARC-RENDER-6385 portals={portals.Length} on indoor tiles={portals.Count(p => p.Own == AreaAmbientChannel.Indoor)} of them lit by the street={portals.Count(p => p.Own == AreaAmbientChannel.Indoor && p.Light == pair.Outdoor)}");
    }

    private sealed class NoWorld : ISessionEventWorld
    {
        public Arcanum.Simulation.Combat.LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    private static ContentStack Stack()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        return ContentStack.Open(discovery.Plan!).Stack!;
    }

    private static AreaMapPlan Window(ContentStack stack, int x, int y)
    {
        var planned = AreaMapPlans.CreateWindow(stack, WorldCatalog.Open(stack), "Arcanum1-024-fixed", new(x, y));
        Assert.AreEqual(AreaMapPlanStatus.Ready, planned.Status, planned.Detail);
        return planned.Plan!;
    }

    private static (AreaLightingSource Source, AreaLocalLighting Local, AreaSnapshot Snapshot) Lighting(ContentStack stack, AreaMapPlan plan)
    {
        using var owner = plan.Open();
        var snapshot = owner.LoadStrict();
        var ambient = AreaLightingReader.Read(stack, snapshot);
        var lights = StationaryLightReader.Read(stack, snapshot);
        var objects = ObjectLightReader.Read(stack, snapshot);
        Assert.AreEqual(LightingFailure.None, ambient.Failure);
        Assert.AreEqual(LightingFailure.None, lights.Failure);
        Assert.AreEqual(LightingFailure.None, objects.Failure);
        var chart = AreaMapLoadOperation.Chart(snapshot);
        return (ambient.Source!, AreaLocalLighting.Create(snapshot, chart, lights.Source!, objects.Source!), snapshot);
    }

    private static List<(long X, long Y, AreaAmbientChannel Channel, AmbientColor Ambient, AmbientColor Object)> Read(
        (AreaLightingSource Source, AreaLocalLighting Local, AreaSnapshot Snapshot) map, AmbientSelection selection, string label)
    {
        var local = map.Local.AtHour(selection.Hour);
        var pair = selection.Pair;
        Console.WriteLine($"ARC-RENDER-4585 {label} scheme={selection.SchemeId} hour={selection.Hour} outdoor={pair.Outdoor} indoor={pair.Indoor}");
        var cells = new List<(long, long, AreaAmbientChannel, AmbientColor, AmbientColor)>();
        foreach (var tile in map.Snapshot.Terrain.Where(t => Math.Abs(t.WorldX - HeroX) <= Reach && Math.Abs(t.WorldY - HeroY) <= Reach)
            .OrderBy(t => t.WorldY).ThenBy(t => t.WorldX))
        {
            var channel = local.TileChannel(tile.WorldX, tile.WorldY);
            cells.Add((tile.WorldX, tile.WorldY, channel, AreaLocalLighting.Ambient(channel, pair), local.Point(tile.WorldX, tile.WorldY, 0, 0, pair)));
        }
        foreach (var cell in cells)
            if (label == "08" || cell.Item1 == HeroX || cell.Item2 == HeroY)
                Console.WriteLine($"ARC-RENDER-4585 {label} cell dx={cell.Item1 - HeroX} dy={cell.Item2 - HeroY} {cell.Item3} ambient={cell.Item4} object={cell.Item5}");
        return cells;
    }
}
