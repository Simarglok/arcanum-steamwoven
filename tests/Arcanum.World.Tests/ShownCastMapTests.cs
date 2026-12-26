using System.Runtime.CompilerServices;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>What an object id names in the frame after a load or a map change, before the cast host is built again. Invented rows, no original data.</summary>
[TestClass]
public sealed class ShownCastMapTests
{
    // What the view shows at one moment.
    private sealed record Scene(GameSessionOwner Session, int Map, AreaObjectRecord[] Rows)
    {
        public object Area { get; init; } = new();
        public object Walker { get; init; } = new();
        public object? Doors { get; init; }
        public AreaCombatHost Combat { get; init; } = new(new AreaInventoryHost([]));
    }

    // The view as TerrainViewerApp is one: every lookup asks for the shown map and makes it when it is not there; the cast host is built later in the frame.
    private sealed class View
    {
        public readonly ShownCastMap Maps = new();
        public required Scene Shown;
        public int Made;
        public AreaSpellCastMap Now() => Maps.Posting(Shown.Session) ?? Current();
        public AreaSpellCastMap Current()
        {
            var s = Shown;
            if (Maps.Of(s.Session, s.Area, s.Walker, s.Doors, s.Combat) is { } known) return known;
            Made++;
            return Maps.Set(s.Session, s.Area, s.Walker, s.Doors, s.Combat, new(s.Session, s.Map, Steps(), s.Rows, s.Combat, () => null, () => null));
        }
        public void BuildCastHost() => Maps.SetHost(Shown.Session, Current());
    }

    // Two maps number their objects alike, so one id names an object on each of them.
    private static AreaObjectRecord Row(char map, int index, int type) =>
        new(new(new string(map, 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string(map, 64), 100), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 3, 3,
            Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    private static AreaStepSnapshot Steps() => new(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)],
        new Dictionary<AreaStepCell, AreaStepTerrainEvidence> { [new(3, 3)] = new(new(3, 3), 0, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST") },
        new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), new Dictionary<AreaStepCell, AreaStepWallEdge[]>());

    private const string Id = "row:Mobile:4";

    [TestMethod]
    public void After_a_load_of_the_same_map_the_first_lookup_reads_the_loaded_session()
    {
        using var played = ConversationSessionFixture.Create(); using var loaded = ConversationSessionFixture.Create();
        var chest = Row('a', 4, 2);
        var view = new View { Shown = new(played, 1, [chest]) };
        view.BuildCastHost();
        var before = view.Now();

        view.Shown = view.Shown with { Session = loaded };

        Assert.AreSame(chest, view.Now().Row(Id));
        Assert.AreNotSame(before, view.Now(), "the replaced session's map no longer answers");
        Assert.IsNull(view.Maps.OfHost(loaded), "no cast host yet: this is the first frame");
        view.BuildCastHost();
        Assert.AreSame(view.Now(), view.Maps.OfHost(loaded), "the cast host takes the map the lookups made");
        Assert.AreEqual(2, view.Made, "one map for each session");
    }

    [TestMethod]
    public void After_a_load_of_another_map_the_first_lookup_reads_that_maps_rows()
    {
        using var played = ConversationSessionFixture.Create(); using var loaded = ConversationSessionFixture.Create();
        var chest = Row('a', 4, 2); var door = Row('b', 4, 0);
        var view = new View { Shown = new(played, 1, [chest]) };
        view.BuildCastHost();
        Assert.AreSame(chest, view.Now().Row(Id));

        view.Shown = new(loaded, 2, [door]);

        Assert.AreSame(door, view.Now().Row(Id), "the same id names this map's object");
        Assert.AreEqual((Id, (string?)null), (view.Now().IdOf(door.Key), view.Now().IdOf(chest.Key)));
    }

    [TestMethod]
    public void After_the_first_load_of_a_run_the_first_lookup_finds_the_object()
    {
        using var loaded = ConversationSessionFixture.Create();
        var chest = Row('a', 4, 2);
        Assert.AreSame(chest, new View { Shown = new(loaded, 1, [chest]) }.Now().Row(Id));
    }

    [TestMethod]
    public void Each_part_of_the_scene_makes_a_new_map_when_it_changes()
    {
        using var session = ConversationSessionFixture.Create();
        var view = new View { Shown = new(session, 1, [Row('a', 4, 2)]) };
        var last = view.Now();
        Assert.AreSame(last, view.Now());
        foreach (var next in new Func<Scene, Scene>[]
        {
            s => s with { Area = new() }, s => s with { Walker = new() }, s => s with { Doors = new() }, s => s with { Doors = null },
            s => s with { Combat = new(new AreaInventoryHost([])) },
        })
        {
            view.Shown = next(view.Shown);
            Assert.AreNotSame(last, view.Now());
            last = view.Now();
        }
        Assert.AreEqual(6, view.Made);
    }

    [TestMethod]
    public void A_cast_host_that_waits_for_its_replacement_names_its_own_maps_objects_while_its_log_is_posted()
    {
        using var session = ConversationSessionFixture.Create();
        var chest = Row('a', 4, 2); var door = Row('b', 4, 0);
        var view = new View { Shown = new(session, 1, [chest]) };
        view.BuildCastHost();
        view.Shown = new(session, 2, [door]);

        using (view.Maps.PostHostLog())
        {
            Assert.AreSame(chest, view.Now().Row(Id));
            using (view.Maps.PostHostLog()) Assert.AreSame(chest, view.Now().Row(Id));
            Assert.AreSame(chest, view.Now().Row(Id), "the posting inside did not end the outer one");
        }
        Assert.AreSame(door, view.Now().Row(Id));
    }

    [TestMethod]
    public void A_replaced_session_is_not_kept()
    {
        using var loaded = ConversationSessionFixture.Create();
        var (view, played) = PlayedThenReplacedBy(loaded);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.IsFalse(played.IsAlive, "nobody looked anything up since the load, and still the replaced session is let go of");
        Assert.IsNotNull(view.Now().Row(Id));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (View, WeakReference) PlayedThenReplacedBy(GameSessionOwner loaded)
    {
        var played = ConversationSessionFixture.Create();
        var view = new View { Shown = new(played, 1, [Row('a', 4, 2)]) };
        view.BuildCastHost();
        view.Shown = view.Shown with { Session = loaded };
        played.Dispose();
        return (view, new WeakReference(played));
    }
}
