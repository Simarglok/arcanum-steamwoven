using Arcanum.World;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-5644: the filter of a load's long lists gives what LINQ gives, without what the shared array pool keeps.</summary>
[TestClass]
public sealed class SizedFilterTests
{
    [TestMethod]
    public void Keeps_the_rows_in_order_and_selects_as_linq_does()
    {
        int[] rows = [5, 2, 9, 4, 4, 7];
        CollectionAssert.AreEqual(rows.Where(row => row % 2 == 0).ToArray(), SizedFilter.Kept(rows, row => row % 2 == 0));
        CollectionAssert.AreEqual(rows.Where(row => row > 4).Select(row => $"r{row}").ToArray(), SizedFilter.Kept(rows, row => row > 4, row => $"r{row}"));
        Assert.IsEmpty(SizedFilter.Kept(rows, row => row > 9));
        Assert.IsEmpty(SizedFilter.Kept(Array.Empty<int>(), _ => true));
    }

    [TestMethod]
    public void A_filter_on_a_new_thread_allocates_only_its_result()
    {
        var rows = Enumerable.Range(0, 40_000).Select(row => (long)row).ToArray();
        long allocated = 0; long[] kept = [];
        // A thread of its own: the pool's arrays of another test's thread must not hide a rent.
        var thread = new Thread(() =>
        {
            _ = SizedFilter.Kept(rows, row => row < 1);
            var before = GC.GetAllocatedBytesForCurrentThread();
            kept = SizedFilter.Kept(rows, row => row >= 100);
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        });
        thread.Start(); thread.Join();
        Assert.HasCount(39_900, kept);
        Assert.IsLessThan(39_900L * sizeof(long) + 4096, allocated);
    }
}
