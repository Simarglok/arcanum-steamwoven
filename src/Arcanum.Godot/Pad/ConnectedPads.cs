namespace Arcanum.TerrainViewer;

/// <summary>The ids of the pads connected to the machine, kept in the client: read from the engine once when the viewer starts, then changed by its connection signal. The engine's own
/// list is a <c>Godot.Collections.Array</c>, whose count is not safe to read (<see cref="ChildNodes"/>), and the world asks for the pads in every frame. (ARC-DEV-6845)</summary>
internal static class ConnectedPads
{
    private static bool _watching;

    /// <summary>The pads connected now, the lowest id first. A change makes a new array, so a walk of an earlier one goes on undisturbed.</summary>
    public static int[] Ids { get; private set; } = [];

    /// <summary>Begins to follow the engine; a second call does nothing. Before anything else listens to the signal, so that a listener finds the list already changed.</summary>
    public static void Watch()
    {
        if (_watching) return;
        _watching = true;
        // First the signal, then the list: a pad that comes between the two is told twice, never missed.
        global::Godot.Input.JoyConnectionChanged += Changed;
        Ids = [.. global::Godot.Input.GetConnectedJoypads().Select(id => (int)id).Order()];
    }

    public static void Stop()
    {
        if (!_watching) return;
        _watching = false;
        global::Godot.Input.JoyConnectionChanged -= Changed;
        Ids = [];
    }

    private static void Changed(long device, bool connected)
    {
        var id = (int)device;
        if (connected == Ids.Contains(id)) return;
        Ids = connected ? [.. Ids.Append(id).Order()] : [.. Ids.Where(other => other != id)];
    }
}
