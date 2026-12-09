using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-4298: the doors a walker's steps cross, lifted out of the viewer (<c>NoteMapPortals</c>, <c>OpenCompanionDoors</c>) so that the viewer and the headless quest kit use the same code (ARC-SCRIPT-4292
/// direction). The callers keep the log lines (the returned runs say what started).
/// </summary>
public static class AreaPortalSteps
{
    /// <summary>The opener name of the hero's own walk (the viewer's <c>DoorOpener</c>).</summary>
    public const string HeroOpener = "hero";

    /// <summary>
    /// ARC-DEV-138: per advance, the closed portals every started step crosses and may pass start their opening run (the open sound plays at its begin); the original starts the same goals 11, 12 and 70 for a walker
    /// (GT49), and the hero's walk is not a goal run yet (S10), so the door's run is started for it and nothing is charged. A start the table refuses must not leave the actor crossing a shut portal: the door opens at once instead.
    /// Returns the portals it opened and whether their run started.
    /// </summary>
    public static IReadOnlyList<(AreaPortal Portal, bool Started)> OpenCrossed(AreaPortals portals, GameSessionOwner session, AreaDoorHost doors, GridAdvance advance, string opener = HeroOpener)
    {
        ArgumentNullException.ThrowIfNull(portals); ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(doors); ArgumentNullException.ThrowIfNull(advance);
        var opened = new List<(AreaPortal, bool)>();
        foreach (var evidence in advance.AreaEvidence)
        {
            if ((evidence.Live?.Disposition ?? evidence.Assessment.Disposition) != CardinalTraversalDisposition.Open) continue;
            foreach (var portal in portals.CrossedClosed(session, evidence.Assessment))
            {
                var started = doors.Open(portal, opener);
                if (!started) doors.OpenNow(portal);
                opened.Add((portal, started));
            }
        }
        return opened;
    }

    /// <summary>
    /// ARC-AI-4169 (ledger DN3): a follower's own walk starts a step: each closed door the step crosses is used by the follower (the door's trap and use script, 0x428A10) and starts its opening run, as an NPC's opener goals do;
    /// false (<c>Allowed</c>) when a use refuses, so the step does not go. A door already running is left to its run. Every use comes first, so a step that a second door refuses leaves the first one shut.
    /// </summary>
    public static (bool Allowed, IReadOnlyList<(AreaPortal Portal, bool Started)> Opened) OpenForFollower(AreaPortals portals, GameSessionOwner session, AreaDoorHost doors, string entity, AreaStepAssessment step)
    {
        ArgumentNullException.ThrowIfNull(portals); ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(doors);
        var crossed = portals.CrossedClosed(session, step, open: true).Where(portal => !doors.DoorBusy(portal.Entity)).ToArray();
        if (!crossed.All(portal => doors.UseDoor(entity, portal.Entity))) return (false, []);
        var opened = new List<(AreaPortal, bool)>();
        foreach (var portal in crossed)
        {
            var started = doors.Open(portal, entity);
            if (!started) doors.OpenNow(portal);
            opened.Add((portal, started));
        }
        return (true, opened);
    }
}
