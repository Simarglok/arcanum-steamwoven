using Arcanum.TerrainViewer.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>The walk behind the leak guards finds a held map through every kind of owner a field can move into.</summary>
[TestClass]
public sealed class OwnedObjectWalkTests
{
    private sealed class Map { public object? Inside; }
    private sealed record Plain(int Number, string Text, int[] Numbers);
    private sealed class Holder { public object? Held; }
    private class Base { private object? _hidden; public void Hide(object? value) => _hidden = value; public object? Shown => _hidden; }
    private sealed class Derived : Base;
    private sealed class Ring { public Ring? Next; public Map? Map; }
    private struct Slot { public int Number; public Map? Map; }
    private sealed class App { public object? Field; public Holder Part = new(); public event Action? Changed; public void Raise() => Changed?.Invoke(); }

    private static OwnedObjectWalk Walk() => new(assembly => assembly == typeof(App).Assembly, typeof(Map));

    private static string Paths(object? field) => Walk().Find(new App { Field = field }).Paths;

    [TestMethod]
    public void A_map_held_two_objects_deep_is_named_with_its_way()
    {
        var app = new App();
        Assert.AreEqual("none", Walk().Find(app).Paths);
        app.Part.Held = new Holder { Held = new Map() };
        Assert.AreEqual("Part.Held.Held:Map", Walk().Find(app).Paths);
        app.Part.Held = null;
        Assert.AreEqual("none", Walk().Find(app).Paths);
    }

    [TestMethod]
    public void A_map_is_found_in_collections_tuples_and_structs()
    {
        var map = new Map();
        foreach (var owner in new object[] { new[] { map }, new List<object> { 1, map }, new Dictionary<int, Map> { [3] = map }, new Dictionary<Map, int> { [map] = 3 },
            new HashSet<Map> { map }, new Queue<Map>([map]), new LinkedList<Map>([map]), new SortedDictionary<int, Map> { [1] = map }, new[] { new Slot { Number = 1, Map = map } },
            (1, map), Tuple.Create(map), new Slot { Number = 1, Map = map }, new Lazy<Map>(map), Task.FromResult(map), System.Collections.Immutable.ImmutableArray.Create(map),
            System.Collections.Immutable.ImmutableDictionary<int, Map>.Empty.Add(1, map), new System.Collections.Concurrent.ConcurrentDictionary<int, Map> { [1] = map } })
            StringAssert.EndsWith(Paths(owner), ":Map", owner.GetType().ToString());
    }

    [TestMethod]
    public void A_map_a_lambda_captured_is_found_through_the_delegate_and_the_event()
    {
        var map = new Map(); var app = new App();
        app.Changed += () => { };
        app.Changed += () => map.Inside = null;
        var found = Walk().Find(app);
        Assert.AreEqual("Changed.Target.map:Map", found.Paths);
        Assert.AreSame(map, found.Held[0].Value);
        // A lazy sequence not yet read holds its source.
        StringAssert.EndsWith(Paths(new[] { map }.Where(m => m.Inside is null)), ":Map");
    }

    [TestMethod]
    public void A_private_field_of_a_base_class_is_read()
    {
        var derived = new Derived(); derived.Hide(new Map());
        Assert.AreEqual("Field._hidden:Map", Paths(derived));
    }

    [TestMethod]
    public void An_allowed_field_is_not_read()
    {
        var app = new App { Field = new Map() }; app.Part.Held = new Map();
        var walk = new OwnedObjectWalk(assembly => assembly == typeof(App).Assembly, typeof(Map)) { Allowed = new HashSet<(Type, string)> { (typeof(Holder), nameof(Holder.Held)) } };
        Assert.AreEqual("Field:Map", walk.Find(app).Paths);
    }

    [TestMethod]
    public void A_new_way_to_an_object_an_allowed_field_shares_is_seen()
    {
        var shared = new Holder { Held = new Map() };
        var app = new App { Field = shared }; app.Part.Held = new Holder { Held = shared };
        Assert.AreEqual("Field.Held:Map", Walk().Find(app).Paths);
        var walk = new OwnedObjectWalk(assembly => assembly == typeof(App).Assembly, typeof(Map)) { Allowed = new HashSet<(Type, string)> { (typeof(App), nameof(App.Field)) } };
        Assert.AreEqual("Part.Held.Held.Held:Map", walk.Find(app).Paths);
    }

    [TestMethod]
    public void Rings_end_and_every_holder_is_named()
    {
        var map = new Map(); var first = new Ring { Map = map }; first.Next = new Ring { Next = first, Map = map };
        Assert.AreEqual("Field.Map:Map,Field.Next.Map:Map", Paths(first));
    }

    [TestMethod]
    public void What_cannot_lead_to_a_map_is_skipped_and_a_weak_reference_holds_nothing()
    {
        Assert.AreEqual("none", Paths(new WeakReference(new Map())));
        Assert.AreEqual("none", Paths(new WeakReference<Map>(new Map())));
        // The root, its part and the list; not the thousand rows.
        Assert.AreEqual(2, Walk().Find(new App { Field = Enumerable.Range(0, 1000).Select(i => new Plain(i, "x", [i])).ToList() }).Objects);
    }

    [TestMethod]
    public void A_value_in_a_weak_table_is_held_only_while_something_holds_its_key()
    {
        var key = new Holder(); var map = new Map(); key.Held = "a key that can lead to a map";
        var table = new System.Runtime.CompilerServices.ConditionalWeakTable<Holder, object> { { key, new Holder { Held = map } } };
        var app = new App { Field = table };
        Assert.AreEqual("none", Walk().Find(app).Paths);
        app.Part = key;
        Assert.AreEqual("Field[0].Held:Map", Walk().Find(app).Paths);
        // The value that leads back to its own key, a map that nothing else holds, does not keep it.
        app.Field = new System.Runtime.CompilerServices.ConditionalWeakTable<Map, object> { { map, new Holder { Held = map } } };
        Assert.AreEqual("none", Walk().Find(app).Paths);
        GC.KeepAlive(key); GC.KeepAlive(map);
    }

    [TestMethod]
    public void Only_the_counted_object_is_reported()
    {
        var old = new Map(); var now = new Map();
        var app = new App { Field = now }; app.Part.Held = old;
        Assert.AreEqual("Part.Held:Map", Walk().Find(app, value => ReferenceEquals(value, old)).Paths);
        // An object that does not count is looked into like any other.
        now.Inside = old; app.Part.Held = null;
        Assert.AreEqual("Field.Inside:Map", Walk().Find(app, value => ReferenceEquals(value, old)).Paths);
    }
}
