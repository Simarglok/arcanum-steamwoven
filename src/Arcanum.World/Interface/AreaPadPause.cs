using Arcanum.Input;

namespace Arcanum.World;

/// <summary>What the interface has open, as the pause rules of a pad scheme see it (<see cref="PadPauseRules"/>).</summary>
public static class AreaPadPause
{
    /// <param name="top">The interface mode on top of the stack.</param>
    /// <param name="windowOpen">A window of the game is open. The death screen, a movie and the diagnostic panels are none.</param>
    /// <param name="worldGoesOn">The open window waits for the world: a rest or a journey is the passing of time itself, and a theft under way is the
    /// hero's walk and skill. Nothing pauses then.</param>
    public static PadPauseSurface Surfaces(InterfaceMode top, bool windowOpen, bool worldGoesOn) => worldGoesOn ? PadPauseSurface.None
        : (windowOpen ? PadPauseSurface.Window : PadPauseSurface.None)
            | (InterfaceModes.IsTarget(top) || top == InterfaceMode.FollowerOrder ? PadPauseSurface.TargetPick : PadPauseSurface.None);
}
