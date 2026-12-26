using Arcanum.Simulation.Locks;

namespace Arcanum.Session;

/// <summary>
/// The key search of an open attempt (0x463370 over 0x463240, ledger LK9, R5755-1): the holder at the top of the walker's leader chain, then every critter of its follower tree. The first key that fits the lock ends it;
/// nothing is taken or spent. The key items of a list are read; a key ring item is not (R5755-2), the hero's ring is a list of numbers.
/// </summary>
internal static class LockKeySearch
{
    /// <summary>The first key that fits <paramref name="lockKey"/> on the ring, then in the lists of <paramref name="holders"/> in their order; empty when none does.</summary>
    [Arcanum.Simulation.OriginalFunction(0x463240, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    public static int[] Find(int lockKey, IEnumerable<int> ring, IEnumerable<string> holders, Func<string, IReadOnlyList<SessionInventoryItem>?> itemsOf)
    {
        foreach (var key in ring.Concat(holders.SelectMany(holder => KeysOf(itemsOf(holder)))))
            if (LockRules.KeyFits(lockKey, key)) return [key];
        return [];
    }

    /// <summary>The follower tree of <paramref name="leader"/> as 0x441260 finds it: a dead follower has left its leader's array at its death (0x45DFC0, ledger CW12), and its own followers with it; the session keeps it in the party order.</summary>
    public static IEnumerable<string> LivingTree(string leader, Func<string, IReadOnlyList<string>> followersOf, Func<string, bool> dead)
    {
        var living = followersOf(leader).Where(follower => !dead(follower)).ToArray();
        return living.Concat(living.SelectMany(follower => LivingTree(follower, followersOf, dead)));
    }

    private static IEnumerable<int> KeysOf(IReadOnlyList<SessionInventoryItem>? items) =>
        (items ?? []).Where(item => item.Facts.Kind.Type == SessionItemType.Key).Select(item => item.Facts.KeyId).OfType<int>();
}
