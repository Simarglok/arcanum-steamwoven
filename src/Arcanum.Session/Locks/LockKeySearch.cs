using Arcanum.Simulation.Locks;

namespace Arcanum.Session;

/// <summary>
/// The key search of an open attempt (0x463370 over 0x463240, ledger LK9, R5755-1): the holder at the top of the walker's leader chain, then every critter of its follower tree. The first key that fits the lock ends it;
/// nothing is taken or spent. A key of a list and every number on each ring of it are read, in the list's order, whichever ring the finder would answer with.
/// </summary>
internal static class LockKeySearch
{
    /// <summary>The first key that fits <paramref name="lockKey"/> among <paramref name="own"/> (the hero's), then in the lists of <paramref name="holders"/> in their order; empty when none does.</summary>
    [Arcanum.Simulation.OriginalFunction(0x463240, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    public static int[] Find(int lockKey, IEnumerable<int> own, IEnumerable<string> holders, Func<string, IReadOnlyList<SessionInventoryItem>?> itemsOf)
    {
        foreach (var key in own.Concat(holders.SelectMany(holder => KeysOf(itemsOf(holder)))))
            if (LockRules.KeyFits(lockKey, key)) return [key];
        return [];
    }

    private static IEnumerable<int> KeysOf(IReadOnlyList<SessionInventoryItem>? items) =>
        (items ?? []).SelectMany(item => item.Facts.Kind.Type switch
        {
            SessionItemType.Key when item.Facts.KeyId is { } key => [key],
            SessionItemType.KeyRing => item.Facts.RingKeys,
            _ => (IReadOnlyList<int>)[],
        });
}
