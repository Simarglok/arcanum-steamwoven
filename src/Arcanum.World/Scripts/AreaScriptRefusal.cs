using Arcanum.Scripting.Scr;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-4217: why a host did not apply a run's effects: the planner's or the session's own reason, and the line of the refused
/// request when the host knows it. The one formatter of the dialog, deferred-call and use hosts (tile, heartbeat, BUST and every other
/// entry point of the latter) for the run-time record, which the log and the Ctrl+B report read.
/// </summary>
internal sealed record AreaScriptRefusal(string? Reason, ScrRequestOrigin? Origin)
{
    /// <summary>Notes <paramref name="context"/>, followed by the reason unless it holds it already, under the calling thread's host.</summary>
    public static void Note(int script, int? point, string context, AreaScriptRefusal? refusal) =>
        ScrRefusalRecord.Shared.RejectEffects(script, point, ScrRefusalRecord.CurrentHost,
            refusal?.Reason is { } reason && !context.Contains(reason, StringComparison.Ordinal) ? $"{context}: {reason}" : context, refusal?.Origin);
}
