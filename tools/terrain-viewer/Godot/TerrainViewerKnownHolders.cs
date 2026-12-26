using Arcanum.Session;
using Arcanum.TerrainViewer.Core;

namespace Arcanum.TerrainViewer;

// ARC-DEV-5897: the fields of the viewer known to keep a retired map or a replaced session until their next use, each list with the issue
// that empties it. The leak guards print them and fail for every holder that is not here. A name leaves its list with the repair of the field;
// a new field does not belong here: it lets go in ClearPublishedScene or ReplaceAreaSession.
public partial class ViewerToolsApp
{
    // Maps, plans and AI scenes: #5918. The next frame of the new map replaces most of them; _portalRows only a look at a door or container.
    private static readonly HashSet<string> MapHolders =
    [
        "_areaOverlay", "_areaPortalsStamp", "_bloodPoolDeathBaseline", "_bloodPoolDeathStamp", "_bodyStyleStamp", "_containerFacts", "_createdCrittersHost", "_fallenStamp",
        "_floaterScene", "_groundStamp", "_lyingBaseline", "_npcLightRead", "_objectTargetsStamp", "_portalRows", "_rewieldedHost", "_wornCompanionsStamp",
    ];

    // Sessions: #6012. Stamps that ask "is it still the same session", and hosts built for one session.
    private static readonly HashSet<string> SessionHolders =
    [
        "_aiLineOfFire", "_areaDoors", "_areaPortalsStamp", "_areaTraps", "_attackOwner", "_barCountersShown", "_barLightsSession", "_barterPending", "_barterSession",
        "_bloodPoolDeathBaseline", "_bloodPoolDeathStamp", "_bodyStyleStamp", "_bugReportEventStamp", "_combatHudStamp", "_combatModeStatus", "_companionBodies",
        "_companionDeathChecked", "_containerLootSession", "_createdCompanionLooked", "_createdCritters", "_createdCrittersHost", "_createdCrittersSession",
        "_createdInventorySession", "_createdLoopSession", "_createdSpeakersSeen", "_dialogWorldMapPending", "_eyeCandyGround", "_eyeCandyHost", "_fadingOwner",
        "_fallenPosesOf", "_fallenStamp", "_fateCounterStamp", "_fateSession", "_fireBurner", "_fireBurnerSession", "_flights", "_followerPortraits", "_gameClockSession",
        "_goneOnlyStamp", "_groundStamp", "_heroAdapter", "_heroCast", "_heroDeathSession", "_heroGaugeStamp", "_heroHeld", "_heroRunsHost", "_heroStatus",
        "_homecomingQueue", "_hotkeyBarShown", "_hotkeyItemIconSession", "_hoverRoutesSession", "_hoverStamp", "_identifyContainerPending", "_identifyItemPending",
        "_identifyObjectPending", "_identifySheetPending", "_interfaceWatch", "_inventoryCount", "_inventoryHiddenStamp", "_inventoryItemArtSession",
        "_inventoryItemSizeSession", "_inventoryOpenWarmSession", "_itemTileUse", "_junkPileSession", "_knockbackHost", "_ledMapNpcBodies", "_ledMapNpcLooked",
        "_logbookStamp", "_logbookTabSession", "_lyingBaseline", "_maintainBarOpen", "_maintainBarShown", "_mapInventoryNow", "_menuCarriedSession", "_missiles",
        "_movieLockedSession", "_npcLightRead", "_npcSheetPending", "_objectTargets", "_objectTargetsStamp", "_partySideLabel", "_portalArtStamp", "_portraitStamp",
        "_projectileHost", "_reading", "_readingScriptOpen", "_restockHost", "_retiredDoors", "_rewieldedHost", "_schematicScriptOpen", "_schematicSession",
        "_schematicsStamp", "_scriptTeleportQueue", "_sectorChartKey", "_servicePending", "_serviceSession", "_sheetStamp", "_shopInventorySession", "_skillBarShown",
        "_spellBarShown", "_spellCaster", "_spellCasterStamp", "_spellCollegeSession", "_spottedRecalledFor", "_stickHost", "_throwOwner", "_timedFidget", "_townRevealLast",
        "_townWaypointsKey", "_unlitFrame", "_useScriptHost", "_weaponBarShown", "_weaponPaneCache", "_worldMapPanel", "_wornCompanionsStamp",
    ];

    /// <summary>The names of the lists that are no field of the viewer (any more): a field that moved or went leaves the list.</summary>
    internal static string[] KnownHoldersWithoutField() => [.. MapHolders.Union(SessionHolders)
        .Where(name => typeof(TerrainViewerApp).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) is null).Order(StringComparer.Ordinal)];

    /// <summary>Whether the field of the viewer a way begins with is a known holder of that kind of object.</summary>
    private static bool KnownHolder(HeldObject held)
    {
        var end = held.Path.AsSpan().IndexOfAny('.', '[');
        return (held.Value is GameSessionOwner ? SessionHolders : MapHolders).Contains(end < 0 ? held.Path : held.Path[..end]);
    }
}
