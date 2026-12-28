using Arcanum.Simulation.Equipment;

namespace Arcanum.Session;

/// <summary>The item messages of refusals (0x4673F0) that wait for the host's message window: refused created items (ARC-SCRIPT-3957), wears (ARC-RENDER-5417) and moves between the hero and another holder (ARC-SCRIPT-3995).</summary>
internal sealed class ItemRefusalMessages
{
    // ARC-SCRIPT-3957: the refused created items since the host last took them. Not state: never saved, as the original's message window is not.
    private readonly List<SessionItemRefusalReceipt> _waiting = [];

    /// <summary>The messages since the last call, in order.</summary>
    internal IReadOnlyList<SessionItemRefusalReceipt> Take()
    {
        var receipts = _waiting.ToArray();
        _waiting.Clear();
        return Array.AsReadOnly(receipts);
    }

    [Arcanum.Simulation.OriginalFunction(0x4673F0, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    internal void Refused(SessionInsertVerdict verdict)
    {
        int? message = verdict switch
        {
            SessionInsertVerdict.TooHeavy => GameSessionOwner.TooHeavyMessage,
            SessionInsertVerdict.NoRoom => GameSessionOwner.NoRoomMessage,
            SessionInsertVerdict.TechnologyRefused => GameSessionOwner.TechnophobiaMessage,
            _ => null,
        };
        if (message is { } number) Note(number);
    }

    /// <inheritdoc cref="GameSessionOwner.NoteWearRefused"/>
    internal void WearRefused(EquipmentRefusal refusal)
    {
        int? code = refusal switch
        {
            EquipmentRefusal.WrongType => 3,
            EquipmentRefusal.NoFreeHand => 4,
            EquipmentRefusal.Crippled => 5,
            EquipmentRefusal.Broken => 7,
            EquipmentRefusal.WrongSize => 8,
            EquipmentRefusal.NotWieldable => 9,
            EquipmentRefusal.WrongGender => 10,
            EquipmentRefusal.NotDroppable => 11,
            EquipmentRefusal.WieldMagicItems => 18,
            _ => null,
        };
        if (code is { } number) Note(100 + number);
    }

    /// <inheritdoc cref="GameSessionOwner.NoteHeroTransferRefusal"/>
    internal InventoryMutationResult HeroTransfer(InventoryMutationResult result)
    {
        if (result.Disposition == GameSessionDisposition.NoChange) return result;
        if (result.PcMessage is { } message) Note(message);
        else if (result.Verdict is { } verdict) Refused(verdict);
        return result;
    }

    private void Note(int number)
    {
        if (_waiting.Count == GameSessionOwner.MaxPendingItemRefusalReceipts) _waiting.RemoveAt(0);
        _waiting.Add(new(number));
    }
}
