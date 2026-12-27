using Arcanum.Input;
using Arcanum.Input.Godot;
using Godot;

namespace Arcanum.TerrainViewer;

// The bar filter's keys on another participant's turn (ledger R6444; 0x54B5D0 and its copy 0x54C8E0): the filter tests the turn before any of its keys,
// so none opens, closes or answers anything then, an open window's own key and the quantity window's keys included. A dialog's hook stands before that test.
// Space, Escape, A, O, the F keys and the arrows are no keys of this gate; the digits, Home, F1–F6 and E ask for the turn in their own routes.
public partial class TerrainViewerApp
{
    /// <summary>True when the key was one of the bar filter's and another participant has the turn: the event is taken and does nothing.</summary>
    private bool HandleBarKeyOnAnothersTurn(InputEventKey key)
    {
        if (!AnotherHasTheTurn || ConversationOpen || PanelOutsideStackOpen || WorldUiFocus) return false;
        var routed = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
        var world = GodotInputAdapter.ToWorldKey(routed);
        if (!OriginalWorldKeyboard.BarFilterTakes(world, key.Pressed)
            && !(key.Pressed && AskingQuantityHost is not null && (routed is Key.Backspace or Key.Delete || KeypadDigit(key.Keycode) is not null || KeypadDigit(key.PhysicalKeycode) is not null))) return false;
        // Ctrl, Alt or Command with a letter is no key at all (ARC-INPUT-004): its own route leaves it.
        if (OriginalWorldKeyboard.CharacterKeySilenced(world, KeyModifiers(key))) return false;
        // The options key is the physical O, which a layout may type another letter with: it still answers.
        if (key.PhysicalKeycode == Key.O) RouteOptionsKey(key, new(world, key.Pressed, key.Echo, WorldKeyRole.OriginalReserved, false, false, null));
        GD.Print($"ARC-UI-6444 key {routed} refused: another participant has the turn");
        return true;
    }
}
