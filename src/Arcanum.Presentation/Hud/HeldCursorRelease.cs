using Arcanum.Simulation;

namespace Arcanum.Presentation.Hud;

/// <summary>What a mouse release does with the item on the game cursor.</summary>
public enum HeldCursorReleaseKind
{
    /// <summary>Nothing: the item stays held as it was.</summary>
    None,
    /// <summary>The item goes back to the hero.</summary>
    PutBack,
    /// <summary>The item goes on the hotkey entry under the pointer.</summary>
    Put,
    /// <summary>The item stays held as a dragged one: the press that throws it puts it back first, so its drop sound plays.</summary>
    Drag,
}

/// <summary>
/// A mouse release with an item on the game cursor and no window open (ledger ARC-UI-6502): the hotkey bar's release handler sees every release that no button took, wherever it lands, and tests the item's type before its slots.
/// A right release over the world is the world's own put back (0x54DE50). Godot-free.
/// </summary>
public static class HeldCursorRelease
{
    /// <param name="counted">The item is coins or ammunition, which no slot takes.</param>
    /// <param name="twin">Another item of its prototype lies on a hotkey entry (0x462A30).</param>
    /// <param name="left">The left button came up, else the right one.</param>
    /// <param name="overBar">The release is outside the game view, on the top or the bottom bar.</param>
    /// <param name="overSlot">The release is over a hotkey slot.</param>
    /// <param name="clicked">The press was on that same slot: the slot's own click comes before the turn test (0x57DC60).</param>
    /// <param name="otherTurn">Another critter has the turn.</param>
    [OriginalFunction(0x57E8D0, OriginalFunctionScope.Partial)]
    public static HeldCursorReleaseKind Decide(bool counted, bool twin, bool left, bool overBar, bool overSlot, bool clicked, bool otherTurn) =>
        otherTurn && !(left && clicked) ? HeldCursorReleaseKind.None
        : counted || twin ? HeldCursorReleaseKind.PutBack
        : overSlot ? HeldCursorReleaseKind.Put
        : left ? HeldCursorReleaseKind.Drag
        : overBar ? HeldCursorReleaseKind.PutBack
        : HeldCursorReleaseKind.None;
}
