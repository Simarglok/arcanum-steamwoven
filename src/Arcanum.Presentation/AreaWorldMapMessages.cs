using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>The message of <c>mes/WorldMap.mes</c> the original posts for each refusal of the world map, and null where it is silent or the refusal is the project's own
/// (the opener 0x5607E0 and a new waypoint 0x5643E0; ledger WM3, WM96, WM125, TP8). <see cref="AreaWorldMapArtContent.Refusal"/> makes the entry of the message window.</summary>
public static class AreaWorldMapMessages
{
    public const int UnderAttack = 600, NoRoute = 601, AfterEncounter = 602, NotAvailable = 605, NoPath = 610, TownFull = 611;

    /// <summary>The opener. A scripted open is refused in the same words.</summary>
    public static int? Of(WorldMapOpenRefusal refusal) => refusal switch
    {
        WorldMapOpenRefusal.AfterEncounter => AfterEncounter,
        WorldMapOpenRefusal.SectorBlocked or WorldMapOpenRefusal.NotAvailable => NotAvailable,
        WorldMapOpenRefusal.UnderAttack => UnderAttack,
        _ => null,
    };

    /// <summary>A waypoint of the map view: only a missing route speaks, the full list of 30 is silent.</summary>
    public static int? Of(AreaWorldMapRefusal refusal) => refusal == AreaWorldMapRefusal.NoRoute ? NoRoute : null;

    /// <summary>A waypoint of the town map: the seventh and a blocked path speak, the shared cap of 30 is silent.</summary>
    public static int? Of(AreaTownWaypointRefusal refusal) => refusal switch
    {
        AreaTownWaypointRefusal.TownCap => TownFull,
        AreaTownWaypointRefusal.Blocked => NoPath,
        _ => null,
    };

    /// <summary>The map panel's own line for a waypoint refused, null for none: the missing route is told in the message window (601), the full list of 30 is silent (WM96).</summary>
    public static string? WaypointNote(AreaWorldMapRefusal refusal) => refusal switch
    {
        AreaWorldMapRefusal.None or AreaWorldMapRefusal.NoRoute or AreaWorldMapRefusal.TooMany => null,
        AreaWorldMapRefusal.Travelling => "travelling: waypoints are set before the journey",
        AreaWorldMapRefusal.NotWalkable => "no journey from here",
        _ => "off the map",
    };

    /// <summary>The map panel's own line for a journey that did not start, null for one that did.</summary>
    public static string? JourneyNote(AreaWorldMapRefusal refusal) => refusal switch
    {
        AreaWorldMapRefusal.None => null,
        AreaWorldMapRefusal.NotWalkable => "no journey from here",
        AreaWorldMapRefusal.ActionsRefused => "the hero's action cannot be interrupted: try again in a moment",
        _ => "nothing to travel to: add a waypoint",
    };
}
