using System.Runtime.CompilerServices;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>A mark tells one object from another as the object itself does, and neither a mark nor a kept value keeps the object.</summary>
[TestClass]
public sealed class ObjectMarkTests
{
    // Two of the same number are equal, as two records of one map load would be.
    private sealed record Map(int Number);
    private sealed class Drawn { public Map? Of; public byte[] Frames = new byte[1000]; }

    [TestMethod]
    public void An_object_has_one_mark_and_an_equal_one_has_another()
    {
        var map = new Map(1); var equal = new Map(1);
        Assert.AreEqual(map, equal);
        Assert.AreSame(ObjectMark.Of(map), ObjectMark.Of(map));
        Assert.AreNotEqual(ObjectMark.Of(map), ObjectMark.Of(equal));
        Assert.IsNull(ObjectMark.Of(null));
        object stamp = (ObjectMark.Of(map), 5L);
        Assert.IsTrue(Equals((ObjectMark.Of(map), 5L), stamp));
        Assert.IsFalse(Equals((ObjectMark.Of(equal), 5L), stamp));
        Assert.IsFalse(Equals((ObjectMark.Of(map), 6L), stamp));
    }

    [TestMethod]
    public void A_value_is_given_back_for_its_own_object_only()
    {
        var kept = new KeptWith<Map, Drawn>(); var map = new Map(1); var equal = new Map(1);
        Assert.IsNull(kept.Of(map)); Assert.IsNull(kept.Of(null));
        var first = kept.Set(map, new Drawn());
        Assert.AreSame(first, kept.Of(map)); Assert.IsNull(kept.Of(equal));
        var second = kept.Set(map, new Drawn());
        Assert.AreSame(second, kept.Of(map));
        // One value at a time: another map's replaces it, also when the first map comes back.
        kept.Set(equal, new Drawn());
        Assert.IsNull(kept.Of(map));
    }

    [TestMethod]
    public void The_last_value_is_found_whoever_it_was_set_for_until_it_is_cleared()
    {
        var kept = new KeptWith<Map, Drawn>(); var map = new Map(1);
        Assert.IsNull(kept.Last);
        var drawn = kept.Set(map, new Drawn());
        Assert.AreSame(drawn, kept.Last); Assert.IsNull(kept.Of(new Map(1)));
        kept.Clear();
        Assert.IsNull(kept.Last); Assert.IsNull(kept.Of(map));
        GC.KeepAlive(map);
    }

    [TestMethod]
    public void A_mark_and_a_kept_value_let_the_object_go()
    {
        var kept = new KeptWith<Map, Drawn>();
        var (mark, map, drawn) = Remember(kept);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.IsFalse(map.IsAlive, "the map"); Assert.IsFalse(drawn.IsAlive, "the value that leads back to it"); Assert.IsNull(kept.Last);
        Assert.AreNotEqual(mark, ObjectMark.Of(new Map(1)));
        GC.KeepAlive(kept);
    }

    /// <summary>The session lives on while its values change with every map window; one collection takes the old ones (ARC-DEV-6224).</summary>
    [TestMethod]
    public void A_replaced_or_cleared_value_goes_at_the_next_collection_while_its_object_lives()
    {
        var kept = new KeptWith<Map, Drawn>(); var map = new Map(1);
        var replaced = Replace(kept, map, 20);
        GC.Collect();
        Assert.AreEqual(0, replaced.SkipLast(1).Count(value => value.IsAlive), "replaced values"); Assert.IsTrue(Holds(kept, map), "the value set last");
        kept.Clear();
        GC.Collect();
        Assert.IsFalse(replaced[^1].IsAlive, "the cleared value");
        GC.KeepAlive(map); GC.KeepAlive(kept);
    }

    // In a method of its own, so that the test's stack does not keep the value.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Holds(KeptWith<Map, Drawn> kept, Map map) => kept.Of(map) is not null;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] Replace(KeptWith<Map, Drawn> kept, Map map, int times)
        => [.. Enumerable.Range(0, times).Select(_ => new WeakReference(kept.Set(map, new Drawn())))];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (ObjectMark Mark, WeakReference Map, WeakReference Drawn) Remember(KeptWith<Map, Drawn> kept)
    {
        var map = new Map(1);
        var drawn = kept.Set(map, new Drawn { Of = map });
        return (ObjectMark.Of(map), new(map), new(drawn));
    }
}
