namespace Arcanum.World;

/// <summary>
/// ARC-DEV-5644: filters a long list into an array of exactly the kept length. Since .NET 9 <c>Where(...).ToArray()</c>, whose length is not known
/// before, rents growing segments from the shared array pool, and the pool keeps one array of each size per thread that rented (until a collection
/// finds it unused for tens of seconds): a map load on another worker thread left about 9 MB more on the managed heap each time. For the lists as
/// long as a window's terrain; a short filter stays LINQ.
/// </summary>
public static class SizedFilter
{
    /// <summary>The rows of <paramref name="rows"/> that <paramref name="keep"/> holds for, in order. <paramref name="keep"/> is asked twice per row and must be pure.</summary>
    public static T[] Kept<T>(IReadOnlyList<T> rows, Func<T, bool> keep) => Kept(rows, keep, static row => row);

    /// <summary>The same, each kept row through <paramref name="select"/>.</summary>
    public static TResult[] Kept<T, TResult>(IReadOnlyList<T> rows, Func<T, bool> keep, Func<T, TResult> select)
    {
        ArgumentNullException.ThrowIfNull(rows); ArgumentNullException.ThrowIfNull(keep); ArgumentNullException.ThrowIfNull(select);
        var count = 0;
        for (var i = 0; i < rows.Count; i++) if (keep(rows[i])) count++;
        if (count == 0) return [];
        var kept = new TResult[count]; var next = 0;
        for (var i = 0; i < rows.Count; i++) if (keep(rows[i])) kept[next++] = select(rows[i]);
        return kept;
    }
}
