namespace Arcanum.World;

/// <summary>ARC-UI-5405: what becomes of a kept Map press in this frame.</summary>
public enum WorldMapPressStep
{
    /// <summary>The files are still read: ask again next frame.</summary>
    Wait,
    /// <summary>The files are read and the hero is between two cells: end its walk and ask again next frame.</summary>
    StopHero,
    /// <summary>The way is clear: the opener runs as for a press now (its own refusals, a failed read's too, apply).</summary>
    Open,
    /// <summary>The player or the world moved on since the press: it is forgotten.</summary>
    Drop,
}

/// <summary>
/// ARC-UI-5405: the player's press of the Map button or W while the world-map files are still read in the background. The original has them at hand and opens
/// the map at once, so the one press is kept until they are read. It also opens the map while the hero walks and ends the walk (0x424070); here the hero first ends its step, so
/// the press is kept for that too. The record is the state at the press; <see cref="Next"/> compares it with the state now.
/// </summary>
/// <param name="Session">The game session (compared by reference).</param>
/// <param name="Map">The runtime map the hero is on.</param>
/// <param name="CombatMode">The hero is in combat mode.</param>
/// <param name="FateOpen">The Fate Point window is open (it is no mode and stays under a press).</param>
/// <param name="Mode">The top interface mode.</param>
/// <param name="ForStep">The files were read at the press: it waits only for the hero to end its step. Combat mode begun in that step does not drop it: the opener asks the exit gate and opens or posts 600.</param>
public sealed record WorldMapPress(object Session, int Map, bool CombatMode, bool FateOpen, InterfaceMode Mode, bool ForStep = false)
{
    /// <param name="now">The same facts now; null while no map is shown.</param>
    /// <param name="blocked">A window, a dialog, the menu or another cover owns the input, the hero is down, or a change of map is under way.</param>
    /// <param name="reading">The files the opener needs are still read.</param>
    /// <param name="settled">The hero stands on a cell.</param>
    public WorldMapPressStep Next(WorldMapPress? now, bool blocked, bool reading, bool settled)
    {
        if (now is null || blocked || !ReferenceEquals(now.Session, Session) || now.Map != Map || now.CombatMode && !CombatMode && !ForStep || now.FateOpen && !FateOpen
            || now.Mode != Mode && now.Mode != InterfaceMode.Game) return WorldMapPressStep.Drop;
        return reading ? WorldMapPressStep.Wait : settled ? WorldMapPressStep.Open : WorldMapPressStep.StopHero;
    }
}
