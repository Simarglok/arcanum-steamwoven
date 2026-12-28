using Arcanum.Scripting.Dialog;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// Dialog item hand-over seam over a <see cref="GameSessionOwner"/> (ARC-DEV-199, ledger DAC5, TK1–TK3): the non-negative <c>IN</c> action. The hero's first item whose name field equals the
/// command's (its starting kit, then the items it took, then the made ones) goes to the NPC through <see cref="GameSessionOwner.GiveItemToNpc"/> with the host's insert check for the NPC.
/// Nobody holding such an item is the source's no-effect case (Applied). When the PC has none, the first follower holding it hands it over (ARC-SCRIPT-5456, ledger TK5: <see cref="GameSessionOwner.HandItemBetweenNpcs"/>); the NPC itself being
/// that follower keeps it (Applied, nothing moves). Every refusal of the move (the version, an NPC the session does not know, a script or item effect it cannot run, a full list, the host's
/// verdict), is Rejected and the conversation fails on the command. A move the host's insert check refused (<see cref="GameSessionFailure.InsertRefused"/>) or the item's remove check refused (the no-drop flag, <see cref="GameSessionFailure.ItemNotDroppable"/>, ARC-WORLD-1283, which the original tests first) is the source's transfer that did not
/// end with the NPC (ledger TK2, ARC-DEV-238): an NPC the PC leads has the item laid on its cell (<paramref name="locationOf"/>; no cell, or one the ground cannot hold, is Rejected), any other NPC
/// destroys it (<see cref="GameSessionOwner.SettleRefusedHandover"/>, for a follower's item <see cref="GameSessionOwner.SettleRefusedHandoverOf"/>); both are Applied and the string goes on. The leader is the PC's party (an NPC following another NPC is not modelled). A PC other than <paramref name="playerCharacter"/> or an NPC without a session entity is Rejected. The last move's result is kept in <see cref="LastResult"/>. The session is read
/// at each call; the port must be rebuilt when the host replaces the owner.
/// </summary>
/// <param name="session">The owner.</param>
/// <param name="playerCharacter">The one PC the port answers for.</param>
/// <param name="entityOf">The session entity of a dialog NPC, or null for one the host does not map.</param>
/// <param name="insertCheckOf">The host's insert check for an NPC, by its entity.</param>
/// <param name="locationOf">The cell of a dialog NPC on the shown map, or null for one the host cannot place; needed only for a refused hand-over to an NPC the PC leads.</param>
/// <param name="scripts">ARC-MAGIC-1823 (ledger IE3, IE4, IE6): the shown map's item script host; with it a hero's item with a wield-off (25), remove-item (28) or insert-item (21) script runs them as the move does (<see cref="GameSessionOwner.GiveItemToNpc"/>); without one such an item is refused (<see cref="GameSessionFailure.ItemScriptUnsupported"/>, Rejected).</param>
/// <param name="prepare">Called with an entity before its list is read or moved into, for a host that attaches the seed of the map listing it first (a companion carried here from its home map).</param>
/// <param name="npcWearer">ARC-SCRIPT-5456: a follower as the wearer of the wield-off script of a worn item it hands over (<see cref="SessionNpcWieldScripts"/>), or null.</param>
public sealed class SessionDialogItemTakePort(
    GameSessionOwner session,
    DialogParticipantId playerCharacter,
    Func<DialogParticipantId, string?> entityOf,
    Func<string, SessionInsertCheck> insertCheckOf,
    Action<string>? prepare = null,
    Func<string, CellCoord?>? locationOf = null,
    ISessionItemScriptHost? scripts = null,
    Func<string, SessionNpcWieldScripts?>? npcWearer = null) : IDialogItemTakePort
{
    private readonly GameSessionOwner _session = session ?? throw new ArgumentNullException(nameof(session));
    private readonly Func<DialogParticipantId, string?> _entityOf = entityOf ?? throw new ArgumentNullException(nameof(entityOf));
    private readonly Func<string, SessionInsertCheck> _insertCheckOf = insertCheckOf ?? throw new ArgumentNullException(nameof(insertCheckOf));

    /// <summary>The session's answer to the last move through this port; null before the first and when nothing was moved.</summary>
    public InventoryMutationResult? LastResult { get; private set; }

    // TK2: the transfer did not end with the NPC. A leader (the PC) keeps the item on the ground at the NPC's cell, no leader destroys it.
    private DialogCommandResult Settle(string npc, string item, string? giver = null)
    {
        CellCoord? cell = null;
        if (_session.QueryCompanion(npc).LedByPc)
        {
            if (locationOf?.Invoke(npc) is not { } at) return DialogCommandResult.Rejected;
            cell = at;
        }
        var settled = giver is null ? _session.SettleRefusedHandover(_session.Version, item, cell, scripts) : _session.SettleRefusedHandoverOf(_session.Version, giver, item, cell, scripts, npcWearer?.Invoke(giver));
        LastResult = settled;
        return settled.Disposition == GameSessionDisposition.Rejected ? DialogCommandResult.Rejected : DialogCommandResult.Applied;
    }

    public DialogCommandResult Execute(TakeItemCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        LastResult = null;
        if (command.PlayerCharacter != playerCharacter || _entityOf(command.Npc) is not { } npc) return DialogCommandResult.Rejected;
        prepare?.Invoke(npc);
        var held = _session.QueryHeroKit().Select(item => (item.Entity, item.Kind))
            .Concat(_session.QueryPcInventory().Select(item => (item.Entity, item.Kind)))
            .Concat(_session.QueryMadeItems().Select(item => (item.Entity, item.Kind)))
            .FirstOrDefault(item => _session.QueryItemName(item.Entity, item.Kind.Name) == command.ItemName);
        if (held.Entity is not null)
        {
            var result = _session.GiveItemToNpc(_session.Version, npc, held.Entity, _insertCheckOf(npc), scripts: scripts);
            LastResult = result;
            if (result.Disposition == GameSessionDisposition.Rejected) _session.NoteHandoverRefused(result);
            // ARC-WORLD-1283: the item's remove check (the no-drop flag) fails the transfer too, before the insert check; the original's fallback is the same (0x416091).
            if (result.Disposition == GameSessionDisposition.Rejected && result.Failure is GameSessionFailure.InsertRefused or GameSessionFailure.ItemNotDroppable) return Settle(npc, held.Entity);
            // ARC-SCRIPT-2827: the recipient's transfer script declined the item (0x461CA0 returns 0, as for a refused insert): the same fallback.
            if (result.DeclinedBy is not null) return Settle(npc, held.Entity);
            return result.Disposition == GameSessionDisposition.Rejected ? DialogCommandResult.Rejected : DialogCommandResult.Applied;
        }
        // TK5: the first follower that holds one, in the order the condition asks them (SessionDialogItemHoldPort), gives it. The NPC itself being that follower keeps it.
        if (SessionDialogItemHoldPort.FirstFollowerHolding(_session, command.ItemName, prepare) is not var (giver, item) || giver == npc) return DialogCommandResult.Applied;
        var handed = _session.HandItemBetweenNpcs(_session.Version, giver, npc, item, _insertCheckOf(npc), scripts, npcWearer?.Invoke(giver));
        LastResult = handed;
        // TK2: the fallback does not look at who gave the item.
        if (handed.DeclinedBy is not null || handed.Disposition == GameSessionDisposition.Rejected && handed.Failure is GameSessionFailure.InsertRefused or GameSessionFailure.ItemNotDroppable) return Settle(npc, item, giver);
        return handed.Disposition == GameSessionDisposition.Rejected ? DialogCommandResult.Rejected : DialogCommandResult.Applied;
    }
}
