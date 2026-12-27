using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// The moves of the loot window between the hero and what it shows (0x5788C0 → 0x578EA0, ledger QW5, R5773): a body, a container, or a junk pile the session made. Coins and
/// ammunition go by the count (0x464830, 0x4658E0), everything else whole (0x461CA0). The session holds the rules; this names the call for each kind of holder.
/// </summary>
public static class AreaLootMoves
{
    /// <summary>The hero's item, worn or not, goes into the shown holder. <paramref name="kitMove"/> are the move facts of the hero's kit.</summary>
    public static InventoryMutationResult Give(GameSessionOwner session, AreaInventoryHost host, string holder, string item, IReadOnlyList<SessionGridMoveItem?>? kitMove, ISessionItemTriggers? triggers)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        var scripts = host.ItemScripts(session);
        if (SessionJunkPile.Number(holder) is not null)
            return host.GridMoveItem(session, item, kitMove) is { } facts ? session.DropHeroItem(session.Version, item, facts, scripts, triggers, holder)
                : new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidItem, null, null, session.Version);
        var given = session.GiveItemToNpc(session.Version, holder, item, AreaInventoryHost.DiagnosticInsertCheck, triggers, scripts);
        return given.Failure == GameSessionFailure.UnknownHolder
            ? session.GiveItemToContainer(session.Version, holder, item, AreaInventoryHost.DiagnosticInsertCheck, triggers, scripts) : given;
    }

    /// <summary>
    /// So many of the hero's coins (<see cref="SessionHeroGrid.GoldEntity"/>) or units of one of its ammunition stacks go into the shown holder. A stack that is there grows without a test; a new
    /// one needs the weight and the room of a body, the room of a container (0x466510), and lies on the holder's tile without them.
    /// </summary>
    public static InventoryMutationResult GiveStack(GameSessionOwner session, AreaInventoryHost host, string holder, string stack, SessionItemKind kind, int count)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        var scripts = host.ItemScripts(session);
        var gold = kind.Type == SessionItemType.Gold;
        if (SessionJunkPile.Number(holder) is not null)
            return gold ? session.DropHeroGold(session.Version, count, kind, scripts, holder) : session.DropHeroAmmo(session.Version, stack, count, kind, scripts, holder);
        var check = host.NpcGridInsertCheck?.Invoke(holder) ?? (item => session.QueryHolderRoom(holder, item) ? SessionInsertVerdict.Accepted : SessionInsertVerdict.NoRoom);
        return gold ? session.GiveGoldToNpc(session.Version, holder, count, kind, check, scripts) : session.GiveAmmoToNpc(session.Version, holder, stack, count, kind, check, scripts);
    }

    /// <summary>So many coins or units of a stack of the shown holder go to the hero.</summary>
    public static InventoryMutationResult TakeStack(GameSessionOwner session, AreaInventoryHost host, string holder, string stack, SessionItemKind kind, int count)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        var scripts = host.ItemScripts(session);
        var pile = SessionJunkPile.Number(holder) is not null;
        if (kind.Type == SessionItemType.Gold)
            return pile ? session.TakeGoldFromJunkPile(session.Version, holder, stack, count, scripts) : session.TakeGoldFromNpc(session.Version, holder, count, stack, scripts);
        return pile ? session.TakeAmmoFromJunkPile(session.Version, holder, stack, count, kind, host.InsertCheck, scripts)
            : session.TakeAmmoFromNpc(session.Version, holder, stack, count, kind, host.InsertCheck, scripts);
    }

    /// <summary>What the window says after <see cref="GiveStack"/>.</summary>
    public static string GivenText(InventoryMutationResult result, string name, int count) => result.Disposition switch
    {
        GameSessionDisposition.Changed => $"put {count} of {name} into the holder{AreaInventoryHost.OnTileNote(result, recipientHero: false)}{AreaInventoryHost.Printed(result)}",
        GameSessionDisposition.NoChange => $"put nothing: 0 of {name}",
        _ => $"not moved: {AreaInventoryHost.Refusal(result.Failure, result.Verdict)}",
    };

    /// <summary>What the window says after <see cref="TakeStack"/>.</summary>
    public static string TakenText(InventoryMutationResult result, string name, int count) => result.Disposition switch
    {
        GameSessionDisposition.Changed => $"took {count} of {name}{AreaInventoryHost.OnTileNote(result)}{AreaInventoryHost.Printed(result)}",
        GameSessionDisposition.NoChange => $"took nothing: 0 of {name}",
        _ => $"not taken: {AreaInventoryHost.Refusal(result.Failure, result.Verdict)}",
    };
}
