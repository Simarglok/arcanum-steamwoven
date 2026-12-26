namespace Arcanum.TerrainViewer;

// The fields of the viewer known to keep a replaced session until their next use, with the issue that empties the list. The leak guards do not
// read them for their verdict and fail for every other way to such an object. A name leaves the list with the repair of the field; a new field does
// not belong here: a stamp remembers the ObjectMark, a value worked out from a map or session lies in a KeptWith (Arcanum.Presentation). No field keeps a retired map.
public partial class ViewerToolsApp
{
    // Sessions: #6012. Stamps that ask "is it still the same session", and hosts built for one session.
    private static readonly HashSet<string> SessionHolders =
    [
        "_aiLineOfFire", "_areaDoors", "_areaPortalsStamp", "_areaTraps", "_attackOwner", "_barCountersShown", "_barLightsSession", "_barterPending", "_barterSession",
        "_bloodPoolDeathBaseline", "_bloodPoolDeathStamp", "_bodyStyleStamp", "_bugReportEventStamp", "_combatHudStamp", "_combatModeStatus", "_companionBodies",
        "_companionDeathChecked", "_containerLootSession", "_createdCompanionLooked", "_createdCritters", "_createdCrittersSession",
        "_createdInventorySession", "_createdLoopSession", "_createdSpeakersSeen", "_dialogWorldMapPending", "_eyeCandyAdopted", "_eyeCandyGround", "_eyeCandyHost",
        "_fadingOwner", "_fallenPosesOf", "_fallenStamp", "_fateCounterStamp", "_fateSession", "_fireBurner", "_fireBurnerSession", "_flights", "_followerPortraits",
        "_gameClockSession", "_goneOnlyStamp", "_groundStamp", "_heroAdapter", "_heroCast", "_heroDeathSession", "_heroGaugeStamp", "_heroHeld", "_heroRequestHost",
        "_heroRunsHost", "_heroStatus", "_homecomingQueue", "_hotkeyBarShown", "_hotkeyItemIconSession", "_hoverRoutesSession", "_hoverStamp", "_identifyContainerPending",
        "_identifyItemPending", "_identifyObjectPending", "_identifySheetPending", "_interfaceWatch", "_inventoryCount", "_inventoryHiddenStamp", "_inventoryItemArtSession",
        "_inventoryItemSizeSession", "_inventoryOpenWarmSession", "_itemTileUse", "_junkPileSession", "_knockbackHost", "_ledMapNpcBodies", "_ledMapNpcLooked",
        "_logbookStamp", "_logbookTabSession", "_lyingBaseline", "_maintainBarOpen", "_maintainBarShown", "_mapInventoryNow", "_menuCarriedSession", "_missiles",
        "_movieLockedSession", "_npcLightRead", "_npcSheetPending", "_objectTargets", "_objectTargetsStamp", "_partySideLabel", "_portalArtStamp", "_portraitStamp",
        "_projectileHost", "_reading", "_readingScriptOpen", "_restockHost", "_retiredDoors", "_schematicScriptOpen", "_schematicSession",
        "_schematicsStamp", "_scriptTeleportQueue", "_sectorChartKey", "_servicePending", "_serviceSession", "_sheetStamp", "_shopInventorySession", "_skillBarShown",
        "_spellBarShown", "_spellCastMap", "_spellCaster", "_spellCasterStamp", "_spellCollegeSession", "_spottedRecalledFor", "_stickHost", "_throwOwner", "_timedFidget",
        "_townRevealLast", "_townWaypointsKey", "_unlitFrame", "_useScriptHost", "_weaponBarShown", "_weaponPaneCache", "_worldMapArtLook",
        "_worldMapPanel", "_wornCompanionsStamp",
    ];

    /// <summary>The names of the lists that are no field of the viewer (any more): a field that moved or went leaves the list.</summary>
    internal static string[] KnownHoldersWithoutField() => [.. SessionHolders
        .Where(name => typeof(TerrainViewerApp).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) is null).Order(StringComparer.Ordinal)];
}
