using Arcanum.Session;
using Arcanum.Simulation.Sound;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// The sounds of an item that the mouse lifts, moves and puts back in the inventory, loot, steal and barter windows (0x5755A0, 0x575770, 0x5788C0, 0x578EA0; ledger R5762-1, ARC-UI-6260). None is positional: the
// original plays them at the full effects volume in the centre (0x41B780). What sounds when is AreaInventoryDrag.ReleaseSounds and AreaItemMoveSounds.
internal sealed partial class ViewerSound
{
    internal int _dropSounds;
    /// <summary>The item sounds asked for last, also without a sound output, with the sound's id (null: the item's facts do not read, nothing sounds): the tools compare them.</summary>
    internal readonly Queue<(string Item, ItemSoundAction Action, int? Id)> _itemSounds = new();
    // Which prototype an item has that neither the map nor the hero's kit names (the wares of the opening shop): one answer for each window that shows items.
    private readonly List<Func<string, int?>> _itemPrototypes = [];
    // The item a one-click take asked for, until its move is answered: such a take has no lift and no release of its own.
    private (string Item, SoundItem? Facts)? _clicked;
    private InventoryMutationResult? _answered;

    /// <summary>The sound asked for after every trade or gift that did not fail (0x579515); no installed sound list holds it.</summary>
    internal const int TradeSound = 8158;
    /// <summary>The trade sounds asked for last: the tools count them.</summary>
    internal readonly Queue<int> _tradeSounds = new();

    internal void PlayTradeSound()
    {
        if (_tradeSounds.Count == 16) _tradeSounds.Dequeue();
        _tradeSounds.Enqueue(TradeSound);
        PlayInterfaceSound(TradeSound, "barter trade");
    }

    /// <summary>A window's doll and grid sounds from now on: an item lifted plays its pickup sound, one that goes back by itself its drop sound.</summary>
    internal void SoundItemsOf(AreaInventoryGridArea area, Func<string, int?> prototype)
    {
        _itemPrototypes.Add(prototype);
        area.ItemLifted += PlayTakenItemSound;
        area.ItemWentBack += item => PlayReleasedItemSounds(item);
    }

    /// <summary>A release of the held item, or a right release that moves the item under it at once: runs <paramref name="move"/> with the sounds that are not the move's own.</summary>
    internal void Release(AreaInventoryDrop drop, Action<AreaInventoryDrop> move)
    {
        (_clicked, _answered) = (null, null);
        var item = drop.Held.Entity;
        // Read before the move: a stack that merges or a sold item may be gone after it.
        var facts = DropSoundFacts(item);
        if (drop.Quick)
        {
            move(drop);
            if (!AreaItemMoveSounds.QuickMove(_answered)) return;
            PlayItemSound(item, facts, ItemSoundAction.Pickup);
            PlayItemSound(item, facts, ItemSoundAction.Drop);
            return;
        }
        if (AreaItemMoveSounds.AtRelease(drop.Kind)) PlayItemSound(item, facts, ItemSoundAction.Drop);
        move(drop);
    }

    /// <summary>A take by one click of a list's button: one pickup sound when the item came, for a stack after its count (<paramref name="asking"/>: the count is still open).</summary>
    internal void TakeByClick(string item, Action<string> take, Func<bool> asking)
    {
        _clicked = (item, DropSoundFacts(item));
        take(item);
        if (!asking()) _clicked = null;
    }

    /// <summary>The count was cancelled: the click took nothing.</summary>
    internal void ForgetClick() => _clicked = null;

    /// <summary>What the session answered to a move between two holders.</summary>
    internal void MoveAnswered(string item, InventoryMutationResult result)
    {
        _answered = result;
        if (_clicked is { } clicked && clicked.Item == item && result.Disposition == GameSessionDisposition.Changed) PlayItemSound(item, clicked.Facts, ItemSoundAction.Pickup);
        _clicked = null;
    }

    /// <summary>The sound facts of an item about to move (read before the move): the coins sound as gold, null for an item whose facts do not read.</summary>
    internal SoundItem? DropSoundFacts(string item) => item == SessionHeroGrid.GoldEntity ? new SoundItem(0, 0, 0, SoundCueRules.GoldDescription)
        : (EntitySounds(item) ?? (_itemPrototypes.Select(prototype => prototype(item)).FirstOrDefault(number => number is not null) is { } known ? PrototypeSounds(known) : null)) is { } fields ? SessionSoundCues.Item(fields) : null;

    /// <summary>An item's pickup sound: it was lifted, taken by one click, or came onto the cursor from its slot.</summary>
    internal void PlayTakenItemSound(string item) => PlayItemSound(item, DropSoundFacts(item), ItemSoundAction.Pickup);

    /// <summary>The item left the game cursor unthrown: its drop sound, when it went back to its hero (<see cref="AreaItemMoveSounds.CursorPutBack"/>). <paramref name="owner"/> is the game it was lifted in; a replaced game's
    /// session is disposed and is not asked.</summary>
    internal void PlayCursorPutBack(string item, GameSessionOwner owner, GameSessionOwner? now, bool defaultThrow)
    {
        var sameGame = ReferenceEquals(owner, now);
        if (AreaItemMoveSounds.CursorPutBack(sameGame, sameGame && owner.QueryHeroThrowRange(item) is not null, defaultThrow)) PlayItemSound(item, DropSoundFacts(item), ItemSoundAction.Drop);
    }

    /// <summary>One item sound (the pickup sounds 5950 on, the drop sounds ten above, gold its own).</summary>
    internal void PlayItemSound(string item, SoundItem? facts, ItemSoundAction action)
    {
        if (_itemSounds.Count == 16) _itemSounds.Dequeue();
        var cue = facts is null ? null : SoundCueRules.Item(action, facts);
        _itemSounds.Enqueue((item, action, cue?.Id));
        if (_audio is null || cue is null) return;
        if (PlayInterfaceSound(cue.Id, action == ItemSoundAction.Drop ? "item dropped" : "item taken") && action == ItemSoundAction.Drop) _dropSounds++;
    }

    /// <summary>An item released within its holder or on the hotkey bar plays its drop sound once, and the occupant a wear move put on the cursor its pickup sound after it
    /// (<see cref="AreaInventoryDrag.ReleaseSounds"/>). Null plays nothing (a skill or a spell of the bar).</summary>
    internal void PlayReleasedItemSounds(string? item, AreaInventoryDropKind kind = AreaInventoryDropKind.PutBack, EquipmentMutationResult? result = null)
    {
        if (item is null) return;
        var (dropped, pickedUp) = AreaInventoryDrag.ReleaseSounds(kind, result);
        if (dropped) PlayItemSound(item, DropSoundFacts(item), ItemSoundAction.Drop);
        if (pickedUp is not null) PlayTakenItemSound(pickedUp);
    }
}
