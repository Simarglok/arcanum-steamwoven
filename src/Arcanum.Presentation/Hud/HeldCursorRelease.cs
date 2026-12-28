namespace Arcanum.Presentation.Hud;

/// <summary>What a mouse release does with the item on the game cursor.</summary>
public enum HeldCursorReleaseKind
{
    /// <summary>Nothing: the item stays held as it was.</summary>
    None,
    /// <summary>The item goes back to the hero.</summary>
    PutBack,
    /// <summary>The item stays held as a dragged one: the press that throws it puts it back first, so its drop sound plays.</summary>
    Drag,
}

/// <summary>
/// A mouse release with an item on the game cursor and no window open (ledger ARC-UI-6502): the hotkey bar's release handler sees every release that no button took, wherever it lands, and tests the item's type before its slots.
/// The part over the world is the right release's own put back. Godot-free.
/// </summary>
public static class HeldCursorRelease
{
    /// <param name="counted">The item is coins or ammunition, which no slot takes.</param>
    /// <param name="left">The left button came up, else the right one.</param>
    /// <param name="overBar">The release is outside the game view, on the top or the bottom bar.</param>
    /// <param name="overSlot">The release is over a hotkey slot.</param>
    /// <param name="otherTurn">Another critter has the turn: the bar's handler stops there, but a slot's own left release came before it.</param>
    public static HeldCursorReleaseKind Decide(bool counted, bool left, bool overBar, bool overSlot, bool otherTurn) =>
        otherTurn && !(left && counted && overSlot) ? HeldCursorReleaseKind.None
        : overBar && (counted || !left) ? HeldCursorReleaseKind.PutBack
        : left && !counted && !overSlot ? HeldCursorReleaseKind.Drag
        : HeldCursorReleaseKind.None;
}
