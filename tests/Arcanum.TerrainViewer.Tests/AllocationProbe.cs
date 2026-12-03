namespace Arcanum.TerrainViewer.Tests;

/// <summary>The one reading behind this project's exact-zero allocation assertions (ARC-DEV-3426, ARC-DEV-3430).</summary>
internal static class AllocationProbe
{
    /// <summary>
    /// Runs <paramref name="measured"/> once to warm it up, then returns the bytes the current thread allocates in a second run. For code that
    /// must allocate nothing: only then is the reading exact. A background collection that ends inside the interval can raise
    /// <see cref="GC.GetAllocatedBytesForCurrentThread"/> by the unused rest of the thread's allocation context (up to about 8 KB) although
    /// nothing was allocated (dotnet/runtime#134724, open). The blocking collection waits out a background one and leaves the thread without a
    /// context, and an interval that allocates nothing takes none. Nothing that allocates may go between the collection and the second reading.
    /// </summary>
    internal static long BytesAllocatedBy(Action measured)
    {
        measured();
        GC.Collect();
        var before = GC.GetAllocatedBytesForCurrentThread();
        measured();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
