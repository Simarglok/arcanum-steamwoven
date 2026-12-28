using Arcanum.Input;
using Arcanum.Input.Godot;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The bar filter's keys on another participant's turn (ledger R6444): the filter tests the turn before any of its keys, so none opens, closes or
/// answers anything then, an open window's own key and the quantity window's keys included. A dialog's hook stands before that test. Space, Escape, A, O, the
/// F keys and the arrows are none of them; the digits, Home, F1–F6 and E ask for the turn in their own routes.</summary>
internal static class BarTurnKeys
{
    /// <summary>True when the key is one of the filter's; <paramref name="quantityAsks"/>: the quantity window is open, whose digits, Backspace and Delete are too.</summary>
    public static bool Takes(InputEventKey key, bool quantityAsks)
    {
        var routed = Routed(key);
        var world = GodotInputAdapter.ToWorldKey(routed);
        // Ctrl, Alt or Command with a letter is no key at all (ARC-INPUT-004): its own route leaves it.
        if (OriginalWorldKeyboard.BarFilterTakes(world, key.Pressed))
            return !((key.CtrlPressed || key.AltPressed || key.MetaPressed) && OriginalWorldKeyboard.CharacterKeySilenced(world, WorldKeyModifiers.Ctrl));
        return quantityAsks && key.Pressed && (routed is Key.Backspace or Key.Delete || Keypad(key.Keycode) || Keypad(key.PhysicalKeycode));
    }

    /// <summary>The key as the options route reads it: the physical O, with which a layout may type one of the filter's letters, still answers.</summary>
    public static WorldKeyDecision Decision(InputEventKey key) =>
        new(GodotInputAdapter.ToWorldKey(Routed(key)), key.Pressed, key.Echo, WorldKeyRole.OriginalReserved, false, false, null);

    private static Key Routed(InputEventKey key) => key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;

    private static bool Keypad(Key key) => key is >= Key.Kp0 and <= Key.Kp9;
}
