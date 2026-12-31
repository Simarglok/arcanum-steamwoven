using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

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
    /// The doors a started step crosses while they are still shut and no run of theirs is on: the hero's walks open every door by his own goal 11 before the step (<see cref="AreaDoorHost.ShutOn"/>), which takes one door for
    /// a step, so this is left for the other leaf of a double door (Steamwoven, <see cref="OpenRest"/>) and for a body that moves without the goal table. The door's run is started for it and nothing is charged; a start the table refuses must not leave the actor crossing a shut portal: the door opens at once instead.
    /// Returns the portals it opened and whether their run started.
    /// </summary>
    public static IReadOnlyList<(AreaPortal Portal, bool Started)> OpenCrossed(AreaPortals portals, GameSessionOwner session, AreaDoorHost doors, GridAdvance advance, string opener = HeroOpener)
    {
        ArgumentNullException.ThrowIfNull(portals); ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(doors); ArgumentNullException.ThrowIfNull(advance);
        var opened = new List<(AreaPortal, bool)>();
        foreach (var evidence in advance.AreaEvidence)
        {
            if ((evidence.Live?.Disposition ?? evidence.Assessment.Disposition) != CardinalTraversalDisposition.Open) continue;
            opened.AddRange(OpenRest(portals, session, doors, evidence.Assessment, opener));
        }
        return opened;
    }

    /// <summary>
    /// The shut doors an open step crosses that nobody uses: each starts its opening run for <paramref name="opener"/>, without points, a trap or a script. In Original (<see cref="NavigationRuleProfile.OtherLeafStaysShut"/>) a step opens
    /// one door at most, so nothing opens while another leaf of the step is open or has a run. Returns the portals it opened and whether their run started.
    /// </summary>
    public static IReadOnlyList<(AreaPortal Portal, bool Started)> OpenRest(AreaPortals portals, GameSessionOwner session, AreaDoorHost doors, AreaStepAssessment step, string opener)
    {
        ArgumentNullException.ThrowIfNull(portals); ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(doors); ArgumentNullException.ThrowIfNull(step);
        IEnumerable<AreaPortal> shut = portals.CrossedClosed(session, step, open: true).Where(portal => !doors.DoorBusy(portal.Entity)).ToArray();
        if (session.Rules.Navigation.OtherLeafStaysShut)
            shut = step.Portals.Any(key => portals.TryGet(key, out var leaf) && (doors.DoorOpen(leaf.Entity) || doors.DoorBusy(leaf.Entity))) ? [] : shut.Take(1);
        return [.. shut.Select(portal => (portal, Start(doors, portal, opener)))];
    }

    // A start the table refuses opens the door at once.
    private static bool Start(AreaDoorHost doors, AreaPortal portal, string opener)
    {
        var started = doors.Open(portal, opener);
        if (!started) doors.OpenNow(portal);
        return started;
    }

    /// <summary>
    /// ARC-AI-4169 (ledger DN3, R6808-1): a follower's own walk starts a step: the first shut door the step crosses (<see cref="AreaDoorHost.FirstShut"/>) is used by the follower (the door's trap and use script) and starts its opening
    /// run, as an NPC's opener goals do; false (<c>Allowed</c>) when the use refuses, so the step does not go. A door already running is left to its run. The other leaf is not used (<see cref="OpenRest"/>).
    /// </summary>
    public static (bool Allowed, IReadOnlyList<(AreaPortal Portal, bool Started)> Opened) OpenForFollower(AreaPortals portals, GameSessionOwner session, AreaDoorHost doors, string entity, AreaStepAssessment step)
    {
        ArgumentNullException.ThrowIfNull(portals); ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(doors);
        var opened = new List<(AreaPortal, bool)>();
        if (doors.FirstShut(step, entity) is { } used)
        {
            if (!doors.UseDoor(entity, used.Entity)) return (false, []);
            opened.Add((used, Start(doors, used, entity)));
        }
        opened.AddRange(OpenRest(portals, session, doors, step, entity));
        return (true, opened);
    }
}
