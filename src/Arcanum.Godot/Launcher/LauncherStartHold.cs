using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the wait at the start reads; a test gives a keyboard and pads of its own.</summary>
/// <param name="Focused">The game's window has the focus. The engine reads a pad without it too, and the same pad then serves another program.</param>
/// <param name="Pads">The pads connected now, asked in every frame: a handheld announces its own a little after the start.</param>
internal sealed record LauncherStartKeys(Func<bool> Focused, Func<bool> Shift, Func<IEnumerable<int>> Pads, Func<int, JoyButton, bool> Pressed);

/// <summary>A start that would pass the launcher over waits a moment for the player to ask for it: Shift on the keyboard, or View on any pad. No other button counts, since A and B may still be held from the shell that started
/// the game. (ARC-UI-014, ARC-UI-6737)</summary>
internal static class LauncherStartHold
{
    public const ulong WaitMsec = 750;
    public const string Hint = "hold Shift, or View on a gamepad, to open the launcher";

    public static LauncherStartKeys Machine(Window window) => new(window.HasFocus, () => global::Godot.Input.IsPhysicalKeyPressed(Key.Shift) || global::Godot.Input.IsKeyPressed(Key.Shift),
        () => global::Godot.Input.GetConnectedJoypads().Select(id => (int)id), global::Godot.Input.IsJoyButtonPressed);

    private static bool Held(LauncherStartKeys keys) => keys.Shift() || keys.Focused() && keys.Pads().Any(pad => keys.Pressed(pad, JoyButton.Back));

    /// <param name="show">Shows the line that names both ways.</param>
    /// <param name="ended">The program closes.</param>
    public static async Task<bool> Asked(Node host, LauncherStartKeys keys, Action<string> show, Func<bool> ended, ulong wait = WaitMsec)
    {
        show("Diagnostic mode unresolved | loading stage=GameFolder | " + Hint);
        var end = Time.GetTicksMsec() + wait;
        while (!Held(keys))
        {
            if (Time.GetTicksMsec() >= end || ended()) return false;
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        return true;
    }
}
