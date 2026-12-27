using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>The message of <c>mes/WorldMap.mes</c> the original posts for each refusal of the world map, and null where it is silent or the refusal is the project's own
/// (the opener 0x5607E0 and a new waypoint 0x5643E0; ledger WM3, WM96, WM125, TP8). <see cref="AreaWorldMapArtContent.Refusal"/> makes the entry of the message window.</summary>
public static class AreaWorldMapMessages
{
    public const int UnderAttack = 600, NoRoute = 601, AfterEncounter = 602, NotAvailable = 605, NoPath = 610, TownFull = 611;

    /// <summary>The opener. A scripted open (<paramref name="teleport"/>) is refused in the same words; it opens on any map, so <see cref="WorldMapOpenRefusal.NotOnStartMap"/> is not for it.</summary>
    public static int? Of(WorldMapOpenRefusal refusal, bool teleport) => refusal switch
    {
        WorldMapOpenRefusal.AfterEncounter => AfterEncounter,
        WorldMapOpenRefusal.SectorBlocked or WorldMapOpenRefusal.NotAvailable => NotAvailable,
        WorldMapOpenRefusal.UnderAttack => UnderAttack,
        WorldMapOpenRefusal.NotOnStartMap when !teleport => NotAvailable,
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
}
