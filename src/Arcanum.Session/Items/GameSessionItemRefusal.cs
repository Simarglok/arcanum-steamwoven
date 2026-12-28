using Arcanum.Simulation.Equipment;

namespace Arcanum.Session;

/// <summary>ARC-SCRIPT-3957: a created item the hero has just been refused (<see cref="GameSessionOwner.TakeItemRefusalReceipts"/>): the line of the item message file the original shows.</summary>
public sealed record SessionItemRefusalReceipt(int Message);

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-SCRIPT-3957 (ledger CIM1, CIM2; 0x466510 codes, 0x4673B0): the item message numbers 100 + code of an insert check's refusal: 1 too heavy, 2 no free place, 15 Technophobia.
    /// </summary>
    public const int TooHeavyMessage = 101, NoRoomMessage = 102, TechnophobiaMessage = 115;

    /// <summary>ARC-SCRIPT-3957: the most refusal messages that wait for the host; the oldest goes when a further one comes (the message log holds ten entries).</summary>
    public const int MaxPendingItemRefusalReceipts = 10;

    // ARC-SCRIPT-3957: the refused created items since the host last took them. Not state: never saved, as the original's message window is not.
    private readonly List<SessionItemRefusalReceipt> _itemRefusals = [];

    /// <summary>
    /// ARC-SCRIPT-3957 (ledger CIM1-CIM4; 0x461810 → 0x4673F0): the refusals of new items the hero was to receive (<see cref="CreateItemForHero"/>, a new gold pile of
    /// <see cref="GiveGoldToHero"/>) since the last call, in order, for the host's message window. The refused item lies on the hero's tile. A get script that
    /// skips the default leaves the item there without a message.
    /// </summary>
    public IReadOnlyList<SessionItemRefusalReceipt> TakeItemRefusalReceipts()
    {
        ThrowIfDisposed();
        var receipts = _itemRefusals.ToArray();
        _itemRefusals.Clear();
        return Array.AsReadOnly(receipts);
    }

    [Arcanum.Simulation.OriginalFunction(0x4673F0, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    private void NoteItemRefused(SessionInsertVerdict verdict)
    {
        int? message = verdict switch
        {
            SessionInsertVerdict.TooHeavy => TooHeavyMessage,
            SessionInsertVerdict.NoRoom => NoRoomMessage,
            SessionInsertVerdict.TechnologyRefused => TechnophobiaMessage,
            _ => null,
        };
        if (message is { } number) NoteItemMessage(number);
    }

    /// <summary>
    /// ARC-RENDER-5417 (ledger IW3, EQ1; 0x464D20 codes, 0x4673F0): the message the original shows when the wear check, or in the window the no-drop flag, refuses a wear the player asked for:
    /// line 100 + the check's code. The host calls it with the refusal it was answered, and decides which callers show it (the best-items wields and the item-and-spell hotkey show none).
    /// </summary>
    public void NoteWearRefused(EquipmentRefusal refusal)
    {
        ThrowIfDisposed();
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
        if (code is { } number) NoteItemMessage(100 + number);
    }

    private void NoteItemMessage(int number)
    {
        if (_itemRefusals.Count == MaxPendingItemRefusalReceipts) _itemRefusals.RemoveAt(0);
        _itemRefusals.Add(new(number));
    }

    /// <summary>
    /// ARC-SCRIPT-3995 (ledger CIM6): a move of an item that has a parent into the hero's list that was refused or laid at the hero's feet leaves the message of its code, as the original
    /// shows a refused PC: the remove check's 111 (the no-drop flag, <see cref="InventoryMutationResult.PcMessage"/>) or the insert check's 101, 102 or 115. A dry run or a move that changed nothing leaves none.
    /// </summary>
    private InventoryMutationResult NoteHeroTransferRefusal(InventoryMutationResult result)
    {
        if (result.Disposition == GameSessionDisposition.NoChange) return result;
        if (result.PcMessage is { } message) NoteItemMessage(message);
        else if (result.Verdict is { } verdict) NoteItemRefused(verdict);
        return result;
    }

    /// <summary>The message of a hero's item an NPC did not take in a dialog (the original tells the end that is the PC): the NPC's insert check's 101 or 102, the remove check's 111; none for a transfer script that declined it.</summary>
    internal void NoteHandoverRefused(InventoryMutationResult refused) => NoteHeroTransferRefusal(refused);
}
