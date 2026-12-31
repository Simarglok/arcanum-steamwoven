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

    // The follower tree of `leader` as 0x441260 finds it: a dead follower has left its leader's array at its death (0x45DFC0, ledger CW12), and its own followers with it; the session keeps it in the party order.
    public static IEnumerable<string> LivingTree(string leader, Func<string, IReadOnlyList<string>> followersOf, Func<string, bool> dead)
    {
        var living = followersOf(leader).Where(follower => !dead(follower)).ToArray();
        return living.Concat(living.SelectMany(follower => LivingTree(follower, followersOf, dead)));
    }

    private static IEnumerable<int> KeysOf(IReadOnlyList<SessionInventoryItem>? items) =>
        (items ?? []).SelectMany(item => item.Facts.Kind.Type switch
        {
            SessionItemType.Key when item.Facts.KeyId is { } key => [key],
            SessionItemType.KeyRing => item.Facts.RingKeys,
            _ => (IReadOnlyList<int>)[],
        });
}
