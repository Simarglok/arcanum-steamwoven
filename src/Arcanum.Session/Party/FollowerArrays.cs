// smoke zones: as src/Arcanum.Session/Party/GameSessionLeaders.cs
namespace Arcanum.Session;

/// <summary>
/// Who follows whom, read from the party's records as the original reads its two fields: the leader's follower array (0xF1) and the critter's leader handle (0x119).
/// A death takes the dead one out of the array and leaves it the handle (0x45DA20, ledger CW12). The records keep it at its place, so the arrays leave it out here, for every reader.
/// </summary>
/// <param name="died">Whether the critter's death was gone through with: hit points at their end alone are no leave (a dying script can stop the rest of the death).</param>
internal sealed class FollowerArrays(PartyDomain party, Func<string, bool> died)
{
    private string? _victim;

    /// <summary>Whether the death took the critter out of its leader's array.</summary>
    internal bool Left(string entity) => entity != _victim && died(entity);

    /// <summary>Runs a part of a kill that the original runs before the victim's forced leave: the victim is still in its leader's array in it.</summary>
    internal T BeforeTheLeave<T>(string victim, Func<T> part)
    {
        var outer = _victim;
        _victim = victim;
        try { return part(); }
        finally { _victim = outer; }
    }

    /// <summary>The hero's follower array.</summary>
    internal IReadOnlyList<string> Hero => Of(SessionEventKinds.PlayerEntity);

    /// <summary>The follower array of any leader, in join order: the living who do not wait.</summary>
    internal IReadOnlyList<string> Of(string leader) => WithDeadOf(leader).Where(entity => !Left(entity)).ToArray();

    /// <summary>The same with the dead at the places they had. Only for what outlasts a death: the bodies, the links, a place in the saved order.</summary>
    // ARC-WORLD-2116: a follower that waits under its NPC leader (the wait flag on its record) has left the leader's array (0x4AA7A0's forced leave) and kept the leader handle.
    internal IReadOnlyList<string> WithDeadOf(string leader) =>
        leader == SessionEventKinds.PlayerEntity ? party.OrderWithDead.ToArray()
        : party.NpcFollowersOf(leader) is { } array ? array.Where(entity => !party.Get(entity).WaitFlag).ToArray() : [];

    /// <summary>The follower tree of <paramref name="leader"/> as the original's tree walk builds it: its direct followers in array order, then each follower's own tree (recursively, in the same order) after them.</summary>
    internal IReadOnlyList<string> TreeOf(string leader) => Tree(leader, Of);

    /// <summary>The tree with the dead and with those who follow a dead one.</summary>
    internal IReadOnlyList<string> TreeWithDeadOf(string leader) => Tree(leader, WithDeadOf);

    private static List<string> Tree(string leader, Func<string, IReadOnlyList<string>> followersOf)
    {
        var direct = followersOf(leader);
        List<string> tree = [.. direct];
        foreach (var follower in direct) tree.AddRange(Tree(follower, followersOf));
        return tree;
    }

    /// <summary>The leader handle: a dead or waiting one still has it.</summary>
    internal string? LeaderOf(string critter) =>
        critter == SessionEventKinds.PlayerEntity ? null
        : party.Get(critter).LedByPc ? SessionEventKinds.PlayerEntity
        : party.NpcLed.TryGetValue(critter, out var led) ? led.Leader : null;

    /// <summary>The hero when the chain of leaders of <paramref name="critter"/> reaches it, else null.</summary>
    internal string? PcLeaderOf(string critter) => LeadsUpTo(critter, SessionEventKinds.PlayerEntity) ? SessionEventKinds.PlayerEntity : null;

    /// <summary>Whether the chain of leaders of <paramref name="critter"/> reaches <paramref name="ancestor"/> (a join of the ancestor under the critter would close a cycle).</summary>
    internal bool LeadsUpTo(string critter, string ancestor)
    {
        var at = critter;
        // Each step climbs one leader; the session holds no cycle, so the chain is at most every NPC-led follower long and then reaches the hero or a critter with no leader.
        for (var step = 0; step <= party.NpcLed.Count + 1; step++)
        {
            if (LeaderOf(at) is not { } next) return false;
            if (next == ancestor) return true;
            at = next;
        }
        return false;
    }
}
