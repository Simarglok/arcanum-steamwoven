namespace Arcanum.World;

/// <summary>ARC-UI-5405: what becomes of a kept Map press in this frame.</summary>
public enum WorldMapPressStep
{
    /// <summary>The files are still read, or the hero is between two cells: ask again next frame.</summary>
    Wait,
    /// <summary>The way is clear: the opener runs as for a press now (its own refusals, a failed read's too, apply).</summary>
    Open,
    /// <summary>The player or the world moved on since the press: it is forgotten.</summary>
    Drop,
}

/// <summary>
/// ARC-UI-5405: the player's press of the Map button or W while the world-map files are still read in the background. The original has them at hand and opens
/// the map at once, so the one press is kept until they are read. The record is the state at the press; <see cref="Next"/> compares it with the state now.
/// </summary>
/// <param name="Session">The game session (compared by reference).</param>
/// <param name="Map">The runtime map the hero is on.</param>
/// <param name="CombatMode">The hero is in combat mode.</param>
/// <param name="FateOpen">The Fate Point window is open (it is no mode and stays under a press).</param>
/// <param name="Mode">The top interface mode.</param>
public sealed record WorldMapPress(object Session, int Map, bool CombatMode, bool FateOpen, InterfaceMode Mode)
{
    /// <param name="now">The same facts now; null while no map is shown.</param>
    /// <param name="blocked">A window, a dialog, the menu or another cover owns the input, the hero is down, or a change of map is under way.</param>
    /// <param name="reading">The files the opener needs are still read.</param>
    /// <param name="settled">The hero stands on a cell.</param>
    public WorldMapPressStep Next(WorldMapPress? now, bool blocked, bool reading, bool settled)
    {
        if (now is null || blocked || !ReferenceEquals(now.Session, Session) || now.Map != Map || now.CombatMode && !CombatMode || now.FateOpen && !FateOpen
            || now.Mode != Mode && now.Mode != InterfaceMode.Game) return WorldMapPressStep.Drop;
        return reading || !settled ? WorldMapPressStep.Wait : WorldMapPressStep.Open;
    }
}
