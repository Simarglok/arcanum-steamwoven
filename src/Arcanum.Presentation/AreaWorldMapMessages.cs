using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>The message of <c>mes/WorldMap.mes</c> the original posts for each refusal of the world map, and null where it is silent or the refusal is the project's own
/// (ledger WM3, WM96, WM125, TP8). <see cref="AreaWorldMapArtContent.Refusal"/> makes the entry of the message window.</summary>
public static class AreaWorldMapMessages
{
    public const int UnderAttack = 600, NoRoute = 601, AfterEncounter = 602, NotAvailable = 605, NoPath = 610, TownFull = 611;

    /// <summary>The opener (0x5607E0). A scripted open (<paramref name="teleport"/>) that finds no world map says nothing; its other refusals are those of W.</summary>
    public static int? Of(WorldMapOpenRefusal refusal, bool teleport) => refusal switch
    {
        WorldMapOpenRefusal.AfterEncounter => AfterEncounter,
        WorldMapOpenRefusal.SectorBlocked => NotAvailable,
        WorldMapOpenRefusal.UnderAttack => UnderAttack,
        WorldMapOpenRefusal.NotAvailable or WorldMapOpenRefusal.NotOnStartMap when !teleport => NotAvailable,
        _ => null,
    };

    /// <summary>A waypoint of the map view (0x5643E0): only a missing route speaks, the full list of 30 is silent.</summary>
    public static int? Of(AreaWorldMapRefusal refusal) => refusal == AreaWorldMapRefusal.NoRoute ? NoRoute : null;

    /// <summary>A waypoint of the town map (0x5643E0): the seventh and a blocked path speak, the shared cap of 30 is silent.</summary>
    public static int? Of(AreaTownWaypointRefusal refusal) => refusal switch
    {
        AreaTownWaypointRefusal.TownCap => TownFull,
        AreaTownWaypointRefusal.Blocked => NoPath,
        _ => null,
    };
}
