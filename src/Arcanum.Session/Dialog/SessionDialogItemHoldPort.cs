using Arcanum.Scripting.Dialog;
using Arcanum.Simulation;

namespace Arcanum.Session;

/// <summary>
/// Dialog item-holding seam over a <see cref="GameSessionOwner"/> (ARC-DEV-194, ledger DCC6, IH1–IH4): the <c>in</c> and <c>ni</c> conditions. An object holds an item when its own list has one whose
/// name field equals the asked name (the item search 0x462480). <see cref="PartyHolds"/> asks the hero's lists (the starting kit, the items taken from the world, the made items) and then each
/// direct follower's list in the follower array's order, as the original's follower list goes. <see cref="NpcHolds"/> asks the NPC's list and, when the NPC has a substitute container
/// (<paramref name="substituteOf"/>, 0x45F650), the container's; a broken one holds nothing. A list the session does not know counts as empty. A PC other than <paramref name="playerCharacter"/> holds nothing. The session is read at
/// each call; the port must be rebuilt when the host replaces the owner.
/// </summary>
/// <param name="session">The owner.</param>
/// <param name="playerCharacter">The one PC the port answers for.</param>
/// <param name="entityOf">The session entity of a dialog NPC, or null for one the host does not map.</param>
/// <param name="substituteOf">The substitute container of an NPC entity (no leader, within 20 tiles of it, BT11), or null.</param>
/// <param name="prepare">Called with an entity before its list is read, for a host that attaches the seed of the map listing it first (a companion carried here from its home map).</param>
public sealed class SessionDialogItemHoldPort(
    GameSessionOwner session,
    DialogParticipantId playerCharacter,
    Func<DialogParticipantId, string?> entityOf,
    Func<string, string?> substituteOf,
    Action<string>? prepare = null) : IDialogItemHoldPort
{
    private readonly GameSessionOwner _session = session ?? throw new ArgumentNullException(nameof(session));
    private readonly Func<DialogParticipantId, string?> _entityOf = entityOf ?? throw new ArgumentNullException(nameof(entityOf));
    private readonly Func<string, string?> _substituteOf = substituteOf ?? throw new ArgumentNullException(nameof(substituteOf));

    public bool PartyHolds(DialogItemQuery query) => query.PlayerCharacter == playerCharacter && PartyHolds(_session, query.ItemName, prepare);

    /// <summary>Whether the hero or a direct follower holds an item of that name, worn ones too.</summary>
    internal static bool PartyHolds(GameSessionOwner session, int name, Action<string>? prepare)
    {
        if (session.QueryHeroKit().Any(item => session.QueryItemName(item.Entity, item.Kind.Name) == name) || session.QueryPcInventory().Any(item => session.QueryItemName(item.Entity, item.Kind.Name) == name)
            || session.QueryMadeItems().Any(item => session.QueryItemName(item.Entity, item.Kind.Name) == name)) return true;
        return FirstFollowerHolding(session, name, prepare) is not null;
    }

    /// <summary>ARC-SCRIPT-5456 (ledger TK1, TK5): the first direct follower, in the follower array's order (0x4411C0), whose list has an item of that name, and the first such item of its list (0x462480: worn ones too); null when none has.
    /// The condition and the hand-over action both ask it, so they agree on who holds the item.</summary>
    internal static (string Follower, string Item)? FirstFollowerHolding(GameSessionOwner session, int name, Action<string>? prepare)
    {
        foreach (var follower in session.QueryParty().Followers)
        {
            prepare?.Invoke(follower.Entity);
            if (session.QueryHolderItems(follower.Entity)?.FirstOrDefault(item => session.QueryItemName(item.Entity, item.Facts.Kind.Name) == name) is { Entity: not null } held) return (follower.Entity, held.Entity);
        }
        return null;
    }

    [OriginalFunction(0x462480, OriginalFunctionScope.Partial)]
    public bool NpcHolds(DialogItemQuery query)
    {
        if (query.PlayerCharacter != playerCharacter || _entityOf(query.Npc) is not { } npc) return false;
        prepare?.Invoke(npc);
        return _session.QueryHolderItems(npc)?.Any(item => _session.QueryItemName(item.Entity, item.Facts.Kind.Name) == query.ItemName) == true
            || _substituteOf(npc) is { } container && _session.StockedNamed(container, query.ItemName) is not null;
    }
}
