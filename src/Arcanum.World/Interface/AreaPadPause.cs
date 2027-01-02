using Arcanum.Input;

namespace Arcanum.World;

/// <summary>What the interface has open, as the pause rules of the pad see it (<see cref="PadPauseRules"/>).</summary>
public static class AreaPadPause
{
    /// <param name="top">The interface mode on top of the stack.</param>
    /// <param name="windowOpen">A window mode is on the stack. The talk is one of them, but it holds no time while it is on top: the original pauses for no talk, and the companions walk up meanwhile.</param>
    /// <param name="menuOpen">The game menu or the Fate window is open. They are no modes of the stack and hold time over a talk too. The death screen, a movie and the diagnostic panels are neither.</param>
    /// <param name="worldGoesOn">The open window waits for the world: a rest or a journey is the passing of time itself.
    /// So does the open choice of a spell's target while the last cast plays and its missile flies. Nothing pauses then.</param>
    /// <param name="thingInHand">A thing waits on the game's cursor for the place it is thrown at, which is no mode of the interface.</param>
    public static PadPauseSurface Surfaces(InterfaceMode top, bool windowOpen, bool menuOpen, bool worldGoesOn, bool thingInHand = false) => worldGoesOn ? PadPauseSurface.None
        : (menuOpen || windowOpen && top != InterfaceMode.Dialog ? PadPauseSurface.Window : PadPauseSurface.None)
            | (thingInHand || InterfaceModes.IsTarget(top) || top == InterfaceMode.FollowerOrder ? PadPauseSurface.TargetPick : PadPauseSurface.None);
}
