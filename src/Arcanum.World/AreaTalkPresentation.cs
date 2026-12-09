namespace Arcanum.World;

/// <summary>What a talk request shows after the speaker's dialog script ran (<see cref="AreaTalkPresentation.Of"/>).</summary>
public enum AreaTalkShows
{
    /// <summary>No window and no greeting: a refused start, or a script that skipped default without a dialog action. What the run did (a floating line) is all the player sees.</summary>
    Nothing,
    /// <summary>The generic greeting: a floating line over the NPC and no window.</summary>
    Greeting,
    /// <summary>The dialog window opens.</summary>
    Window,
}

/// <summary>
/// ARC-SCRIPT-4143, ARC-SCRIPT-4149 (SU15, 0x57CC70): the one decision of what a talk request shows, shared by the viewer's talk flow and the headless scenario's, so a change to it shows in both. A dialog point
/// that answered skip default without a dialog action ends the talk request: no window opens and an open one stays (ARC-SCRIPT-4143); a talk whose dialog point ran default shows the generic greeting as a
/// floating line and opens no window (ARC-DEV-324, GT219); any other start opens the window.
/// </summary>
public static class AreaTalkPresentation
{
    public static AreaTalkShows Of(AreaConversationStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        return start.Status switch
        {
            AreaConversationStartStatus.DialogStartRefused => AreaTalkShows.Nothing,
            AreaConversationStartStatus.ScriptEnded => AreaTalkShows.Nothing,
            AreaConversationStartStatus.GenericGreeting => AreaTalkShows.Greeting,
            _ => AreaTalkShows.Window,
        };
    }
}
