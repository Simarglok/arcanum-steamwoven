using Godot;
using Arcanum.Data.Terrain;
using Arcanum.Presentation.Animation;
using Arcanum.World;
using System.Globalization;

namespace Arcanum.TerrainViewer;

using Input = global::Godot.Input;

public partial class ViewerToolsApp
{
    private protected override bool RunToolCommand(IReadOnlyList<string> arguments)
    {
        if (RunWorldSettingsTest(arguments)) return true;
        if (!arguments.Contains("--self-test", StringComparer.Ordinal)) { ArmStartScreenStage(); return false; }
        TerrainViewerSelfTest.Run(this);
        return true;
    }

    private protected override Task? RunToolLauncherSmokeAsync() => RunLauncherSmokeAsync();

    private protected override Task? RunToolSmokeAsync(TerrainViewerArguments arguments, TerrainLoadResult result)
    {
        // The stages compare pictures: the bottom strip stands still and has no glow, unless a stage that looks at it turns them on. (ARC-UI-6780)
        _gameSettings = _gameSettings with { HdEffects = _gameSettings.HdEffects with { Glow = false } };
        return RunNativeSmokeStagesAsync(result);
    }

    private protected override bool CensusLoadFailed(string frontier) => CensusRecordFailure(frontier);

    /// <summary>The native smoke of the load <paramref name="result"/> published (<c>--native-smoke</c>).</summary>
    private async Task RunNativeSmokeStagesAsync(TerrainLoadResult? result)
    {
        if (InterfaceSourcesRecord.FromEnvironment(() => _gameBarPanel) is { } record) AddChild(record); // What each window draws from, on request
        TerrainViewerSmokeStageSet? stageClock = null; // ARC-DEV-399: ends the running stage's clock when the smoke fails
        try
        {
            if (result!.Area is not null)
            {
                // ARC-RENDER-024: ARC_AREA_MAP_SMOKE_ONLY (a comma list of map, stream, resources, transfer, roundtrip, worldmap, walk, census, cast, turn-based, knockdown, ranged, container, junk, barter, menu, scene, options, plants, bar, ai, ai-turn-based, ai-follower, premade, life, floaters, death, debug-travel, report, hover)
                // narrows a map-mode smoke to those stages, so one map can be observed at several places quickly; absent, all but
                // walk, census, barter, menu, scene, options, plants, bar, ai, ai-turn-based, life, floaters and death run.
                TerrainViewerSmokeStageSet only = new(MapSmokeStages(), SmokeStageBoundary);
                stageClock = only;
                await ApplySmokeLookAsync(); // ARC-UI-4283: a capture run's window size and HD switch from the environment
                // A hero who begins in a town discovers it once the world-map data is read (ViewerTownWalk), one session revision. Let that happen before the first stage: many compare revisions.
                if (WorldMapActive && _areaSession is not null)
                {
                    for (long until = 0; _worldMapData is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptWorldMapData(); }
                    RevealWalkedTownMapCell();
                }
                bool Stage(string name) => only!.Stage(name); // "!": the ?. tests below make the compiler see a captured non-null `only` as maybe null
                if (_readyMapName is not null)
                {
                    if (Stage("map")) { await RunAreaMapSmokeAsync(result); await RunAreaMapZoomFloorSmokeAsync(); await RunMapObjectLightSmokeAsync(); await RunLightAnimationSmokeAsync(); await RunSceneryAnimationSmokeAsync(); await RunAreaMapVaultSmokeAsync(result); await RunAreaHeroSmokeAsync(result); await RunAreaLevelMessageSmokeAsync(); await RunAreaLogbookSmokeAsync(); await RunAreaSchematicsSmokeAsync(); await RunAreaReadingSmokeAsync(); await RunAreaNpcCrafterSmokeAsync(); await RunReservedKeyHintSmokeAsync(); await RunAreaCombatModeSmokeAsync(result); await RunAreaAttackSmokeAsync(result); await RunAreaCastSmokeAsync(result); await RunAreaTurnBasedSmokeAsync(result); await RunAreaAudioSmokeAsync(); await RunAreaHeroKnockdownSmokeAsync(result); await RunAreaRoofSmokeAsync(); await RunAreaTalkSmokeAsync(); await RunAreaGreeterTalkSmokeAsync(); await RunAreaPortalSmokeAsync(); RunAreaDoorCloseSmoke(); await RunAreaGroundItemsSmokeAsync(); await RunAreaFreedCellSmokeAsync(); await RunAreaFarClickSmokeAsync(); RunAreaFrameClockSmoke(); await RunAreaRangedSmokeAsync(); await RunAreaContainerLootSmokeAsync(); await RunAreaJunkPileSmokeAsync(); await RunAreaHoverWindowSmokeAsync(); await RunAreaBugReportSmokeAsync(); await RunAreaOwnerQaSmokeAsync(); await RunAreaPerfOverlaySmokeAsync(); await RunAreaQuitSmokeAsync(); }
                    // ARC-MAGIC-015: the cast stage alone, for a quick first-cast observation (the map battery runs it too).
                    else
                    {
                        if (Stage("cast")) await RunAreaCastSmokeAsync(result);
                        // ARC-COMBAT-020: the turn-based round alone (the map battery runs it too).
                        if (Stage("turn-based")) await RunAreaTurnBasedSmokeAsync(result);
                        // ARC-COMBAT-021: the hero's fall and getting up alone (with --hero; the map battery runs it too).
                        if (Stage("knockdown")) await RunAreaHeroKnockdownSmokeAsync(result);
                        // ARC-COMBAT-015: the combat stages after the cast (ranged shot; the object, wall, critical hit and line of fire are headless, ARC-DEV-4725 and 4761), as the
                        // map battery runs them last.
                        if (Stage("ranged")) await RunAreaRangedSmokeAsync();
                        // ARC-WORLD-101: the container loot window alone (the map battery runs it before the junk pile).
                        if (Stage("container")) await RunAreaContainerLootSmokeAsync();
                        // ARC-WORLD-063: the junk pile stage alone (the map battery runs it last).
                        if (Stage("junk")) await RunAreaJunkPileSmokeAsync();
                        // ARC-UI-050: the barter window over a speaker of the map (with --hero); ARC-WORLD-103: then an NPC's redress after
                        // its own regeneration (any map with such an NPC, a speaker or not).
                        if (Stage("barter")) { await RunAreaBarterSmokeAsync(); RunAreaNpcRedressSmoke(); }
                        // ARC-UI-011: the main menu over the start map (with --main-menu true, which blocks the other stages).
                        if (Stage("menu")) await RunAreaMainMenuSmokeAsync();
                        // ARC-UI-012: the scene flow from another map (with --main-menu true; the start map loads in it).
                        if (Stage("scene")) await RunAreaSceneFlowSmokeAsync();
                        // ARC-UI-013: the options window from the main menu and from play (start map, with --main-menu true).
                        if (Stage("options")) await RunAreaOptionsSmokeAsync();
                        // ARC-UI-018: the interface bars after a new game from the main menu (start map, with --main-menu true).
                        if (Stage("bar")) await RunAreaGameBarSmokeAsync();
                        // ARC-UI-020: the health and fatigue bars (with --hero, on a map with a speaker that can join).
                        if (Stage("life")) await RunAreaLifeBarsSmokeAsync();
                        // ARC-UI-021: the floating text (with --hero, on a map with a living NPC with combat values).
                        if (Stage("floaters")) await RunAreaFloatersSmokeAsync();
                        // ARC-UI-026: the hero's death to the reopened main menu (start map, with --main-menu true; wall clock).
                        if (Stage("death")) await RunAreaHeroDeathSmokeAsync();
                        // ARC-RENDER-1879: the ending path on the installed data: Kerghan's dying script, its two movies, the end-game show and the reset to the menu (start map, with --main-menu true; wall clock; ffmpeg).
                        if (Stage("slides")) await RunAreaSlidesSmokeAsync();
                        // ARC-WORLD-081: only when named, the plant generator of a generated sector on a main-map window.
                        if (only?.Contains("plants") == true) await RunAreaTemplatePlantsSmokeAsync();
                        // ARC-WORLD-092: only when named, the first fight with the AI on (the other stages run with it off).
                        if (only?.Contains("ai") == true) await RunAreaAiSmokeAsync(result);
                        // ARC-WORLD-095: only when named, the fight in a turn-based round (the NPC acts in its own subturns).
                        if (only?.Contains("ai-turn-based") == true) await RunAreaAiTurnBasedSmokeAsync(result);
                        // Only when named: a foe in sight goes over to the attack and begins the turn-based fight with its own turn.
                        if (only?.Contains("foe-begins") == true) await RunAreaFoeBeginsSmokeAsync(result);
                        // ARC-DEV-248 (B13, SM11): only when named, a running animal killed by a spell lies on one cell: body, pool of blood and session (AI on, start map, --hero).
                        if (only?.Contains("critter-fall") == true) await RunAreaCritterFallSmokeAsync(result);
                        // Only when named (with --hero, the Black Mountain Clan mines), a body the map's data holds dead is raised: it stands, holds its cell, faints and dies again.
                        if (only?.Contains("raised-body") == true) await RunAreaRaisedBodySmokeAsync();
                        // ARC-COMBAT-3979: only when named, the timed random fidget: the chain's event, an NPC's stand frames and a Wine drinker hero's stunned art (AI on, start map, --hero).
                        if (only?.Contains("fidget") == true) await RunAreaTimedFidgetSmokeAsync();
                        // ARC-COMBAT-5605: only when named, a stunned NPC whose body has no stunned ART is drawn with its stand's frames (AI on, --hero; it makes a lizard man).
                        if (only?.Contains("stun-stand") == true) await RunStunStandSmokeAsync();
                        // ARC-AI-1315 (VA4, VAG4): only when named, two NPCs put on one tile are separated by the attack starter's tile-sharer test and by the step apart (goal 68) (AI on, --hero).
                        if (only?.Contains("please-move") == true) await RunAreaPleaseMoveSmokeAsync();
                        // ARC-DEV-308 (B07, SM07): only when named, the map's NPC rows against the AI host's NPCs before a tick and after F7 and F8, read-only (AI on, start map, --hero).
                        if (only?.Contains("placement-census") == true) await RunAreaPlacementCensusSmokeAsync(result);
                        // ARC-DEV-304 (B11, SM09): only when named, the spell holds (stone, paralysis, entangle) written on the hero stop its steps, drop its clicks and let a walk resume after the END (--hero, Crash Site).
                        if (only?.Contains("hold-hero") == true) await RunAreaHoldHeroSmokeAsync(result);
                        // ARC-MAGIC-036 (MA-5): only when named, Spatial Distortion's Movement component relocates the hero along the path request, at most eight tiles (--hero, Crash Site).
                        if (only?.Contains("movement") == true) await RunAreaMovementSmokeAsync(result);
                        // ARC-DEV-335 (V7d, B50): only when named, a light worn by the hero lights the area around it (with --hero, a lit map).
                        if (only?.Contains("worn-light") == true) await RunAreaWornLightSmokeAsync(result);
                        // ARC-RES-1978 (FR-LIGHT-013 experiment): only when named, the relit look against Legacy on a lit map (with --hero; PNGs only with ARC_RELIGHT_CAPTURE).
                        if (only?.Contains("relight") == true) await RunAreaRelightSmokeAsync(result);
                        // ARC-MAGIC-1229 (FR-LIGHT-011, IW6): only when named, Illuminate keeps a live light on the hero and on an NPC while the spell holds, the darkness sampler sees it and the END takes it off (--hero, a lit map with a living NPC).
                        if (only?.Contains("eye-light") == true) await RunAreaEyeLightSmokeAsync(result);
                        // ARC-SCRIPT-1592 (FR-SCRIPT-002): only when named, the installed void exit tile script 2549 plays script eye candy (action 120) on the hero: the use host keeps the request, the viewer starts the entry of the script list as an overlay run and draws it (--hero, the main map).
                        if (only?.Contains("script-eye-candy") == true) await RunAreaScriptEyeCandyStageAsync(result);
                        // ARC-SCRIPT-3930: only when named, a click on a scenery of the start map that has a use script and no transition walks the hero there, runs it and opens its conversation (--hero).
                        if (only?.Contains("scenery-use") == true) await RunAreaSceneryUseSmokeAsync();
                        // ARC-SCRIPT-3934: only when named, a click on an installed door of script 1459, 1523 or 1527 walks the hero there, runs the script and opens the conversation it asked for (--hero, the start map's window of those doors).
                        if (only?.Contains("door-talk") == true) await RunAreaDoorTalkSmokeAsync();
                        // Only when named, the hero acts on a talker, a door, a chest, an exit, a thing on the ground, a foe and a body by their keys alone (--hero, the town window).
                        if (only?.Contains("press-key") == true) await RunAreaPressKeySmokeAsync();
                        // Only when named, the same targets with a simulated pad: name, mark, word and buttons (--hero, a window that has all of them).
                        if (only?.Contains("pad-target") == true) await RunPadTargetStageAsync();
                        // Only when named, the choice of a target for a spell, an item, a skill, a throw and an order: with the mouse and with a simulated pad (--hero, the town window).
                        if (only?.Contains("pad-choice") == true) await RunPadChoiceStageAsync();
                        // Only when named, a whole turn-based fight with a simulated pad in both rule modes, normal and fast (--hero, a map with a monstrous NPC).
                        if (only?.Contains("pad-start") == true) await RunPadStartStageAsync();
                        // Only when named, every frame drawn from the start to the first main menu (start map, with --main-menu true; the stage begins before the start).
                        if (only?.Contains("start-screen") == true) await RunStartScreenStageAsync();
                        if (only?.Contains("pad-turn") == true) await UnpresentedAsync(RunPadTurnStageAsync);
                        // Only when named, foes whom a companion or the walls cover, with a simulated pad (--hero, the Crash Site cave).
                        if (only?.Contains("pad-covered") == true) await RunPadCoveredStageAsync();
                        // Only when named, the ten slots and the two last actions with a simulated pad (--hero, a whole map).
                        if (only?.Contains("pad-slots") == true) await RunPadSlotsStageAsync();
                        // Only when named, the menu of a target in the same window (--hero): held A, its entries and their orders.
                        if (only?.Contains("pad-target-menu") == true) await RunPadTargetStageAsync(menuAlone: true);
                        // Only when named, the same press on a ladder (--hero, a map that has one).
                        if (only?.Contains("press-ladder") == true) await RunAreaPressKeySmokeAsync(ladderAlone: true);
                        // ARC-RENDER-1990 (FR-COMBAT-006): only when named, the attack end of a hit on the hero asks the weapon's own hit effect first: the Tesla Rod's and Bronwyck's Gun's entry of the weapon list plays instead of the blood (--hero, a map window).
                        if (only?.Contains("weapon-hit") == true) await RunAreaWeaponHitStageAsync(result);
                        // Only when named, the cast eye candy of an NPC is drawn and lit on its body while its casting goal plays (AI on, --hero, a map with an NPC that can cast).
                        if (only?.Contains("npc-cast") == true) await RunNpcCastEyeCandySmokeAsync(result);
                        // ARC-DEV-353 (V7d second part): only when named, an NPC's light is carried with the NPC (AI on, a lit map with an NPC that carries a light).
                        if (only?.Contains("critter-light") == true) await RunAreaCritterLightSmokeAsync();
                        if (only?.Contains("critter-light") == true) await RunWalkedNpcTintSmokeAsync();
                        // ARC-RENDER-5144: only when named, an NPC with a pixel offset in its map data stands on its tile's centre after a walk (AI on, --hero, a map with such an NPC).
                        if (only?.Contains("walked-offset") == true) { await RunWalkedNpcOffsetSmokeAsync(); await RunWalkedLightSmokeAsync(); }
                        // ARC-RENDER-5382: and the blood on an NPC the AI walks keeps its body's anchor through the step.
                        if (only?.Contains("walked-offset") == true) await RunWalkedNpcEyeCandySmokeAsync(result);
                        // ARC-RENDER-5383: and its footsteps sound the ground under its body across a border of two ground kinds.
                        if (only?.Contains("walked-offset") == true) await RunWalkedNpcFootstepSmokeAsync(result);
                        // ARC-RENDER-5551: and an NPC stunned in the middle of a knockback's slide stays at the slide's last sample.
                        if (only?.Contains("walked-offset") == true) await RunInterruptedPushSmokeAsync(result);
                        // ARC-RENDER-5593: and so does the hero.
                        if (only?.Contains("walked-offset") == true) await RunInterruptedHeroPushSmokeAsync(result);
                        // ARC-RENDER-5421: and the blood on the walking hero.
                        if (only?.Contains("walked-offset") == true) await RunWalkedHeroEyeCandySmokeAsync(result);
                        // And the parts of an effect among the bodies: under all, right before their owner, over all.
                        if (only?.Contains("walked-offset") == true) await RunEyeCandyOrderSmokeAsync();
                        // Only when named, the hero and an NPC sink on a sinkable tile and rise on another (--hero, a map window with a shore).
                        if (only?.Contains("wading") == true) await RunWadingSmokeAsync(result);
                        // ARC-DEV-362 (technology audit T-a): only when named, degrees bought on the sheet, a Herbology heal and a Gun Smithy gun assembled, used and loaded again (--hero, best on the map "crash site cave").
                        if (only?.Contains("tech-craft") == true) await RunAreaTechCraftSmokeAsync();
                        // ARC-DEV-365 (technology audit T-g): only when named, the item cursor from the use icon, a press on a tile (goal 41) and on an NPC (goal 39) with a trap device (--hero, a map with a living NPC).
                        if (only?.Contains("item-aim") == true) await RunAreaItemAimSmokeAsync();
                        // ARC-MAGIC-051 (technology audit T-s): only when named, Therapeutics and Chemistry products assembled and used on the player's data (--hero, the Crash Site cave).
                        if (only?.Contains("tech-products") == true) await RunAreaTechProductsSmokeAsync();
                        // Only when named, the world map off the start map: it opens around the map's own area and takes no journey (--hero, an interior with an area; it ends on the start map).
                        if (only?.Contains("worldmap-interior") == true) await RunWorldMapInteriorSmokeAsync();
                        // ARC-SKILLS-1156: only when named, the hotkey bar's Disarm traps entry arms the skill cursor and a press disarms a trapped container (--hero, a map with a container in its window).
                        if (only?.Contains("disarm") == true) await RunAreaDisarmSmokeAsync();
                        // ARC-DEV-1591 (FR-ITEM-009): only when named, the hero eats installed food with the use script 30282 (hit points only, then all three) through the inventory window (--hero).
                        if (only?.Contains("eat-food") == true) await RunAreaEatFoodSmokeAsync();
                        // Only when named, potions, a trap device and a written item used from a quick slot by key and click, in a round too (--hero).
                        if (only?.Contains("slot-use") == true) await RunAreaSlotUseSmokeAsync();
                        // ARC-DEV-367 (O10): only when named, the timing probe's tables: the startup marks, six opens of each window, a map change out and back (--hero, a sector with a map exit).
                        if (only?.Contains("perf") == true) await RunAreaPerfSmokeAsync();
                        // ARC-DEV-367 (O10): only when named, the startup marks to the main menu's first frame and a new game from it (--main-menu).
                        if (only?.Contains("perf-menu") == true) await RunAreaPerfMenuSmokeAsync();
                        // ARC-DEV-1398: only when named, the soak: windows, quick save and load and map exits in a loop for ARC_SOAK_STAGE_MINUTES, the resource counters watched for growth (--hero, a sector with a map exit).
                        if (only?.Contains("soak") == true) await RunAreaSoakSmokeAsync();
                        // ARC-DEV-3845: only when named, the soak's window moves alone with the AI host on, the counters read between them with no map unload (--hero, the main map).
                        if (only?.Contains("soak-moves") == true) await RunAreaSoakSmokeAsync(movesOnly: true);
                        // ARC-UI-4283: only when named, the HD text font (Alegreya SemiBold): the five characters above ASCII of the game's texts draw, and every installed dialog, logbook, schematic and message text is laid out with its advances in its rectangle.
                        if (only?.Contains("hd-text") == true) await RunHdTextSmokeAsync();
                        // Only when named, the HD fonts of the eight places of the interface over the installed game and the active pack. (ARC-UI-6533)
                        if (only?.Contains("interface-fonts") == true) await RunInterfaceFontsSmokeAsync();
                        // Only when named, the gamepad interface with a simulated pad: each window and the way back with B, the canvas, the change of the device in hand (--hero, the main map).
                        if (only?.Contains("pad") == true) await UnpresentedAsync(RunPadStageAsync);
                        // ARC-RENDER-3095: only when named, the copies of the direct HD frames made ahead: the first inventory and world map draw no mip chain and decode nothing on the main thread (--hero, the main map, ARC_HD_PACK).
                        if (only?.Contains("direct-warm") == true) await RunDirectWarmSmokeAsync();
                        // ARC-WORLD-1160 (E3-a): only when named, the sleep window on the hero (--hero): a rest of one hour, until healed and until morning jumps the clock and heals him, the window closes at the end, the screen fades and the key toggles it.
                        if (only?.Contains("sleep") == true) await RunAreaSleepSmokeAsync();
                        // ARC-WORLD-1162 (E3-d): only when named, the beds of the Crash Site cave (--hero, the cave): a bed with no script refuses the hero (message 8), an occupied one (10), the scripted bed seats him in a sleep window that heals twice the ground and empties on the close.
                        if (only?.Contains("bed") == true) await RunAreaBedSmokeAsync();
                        // ARC-COMBAT-2167: only when named, the hero's blow on an occupied bed (--hero, the Crash Site cave): the sleeper leaves the bed and is struck with the check modifier -30, the next blow strikes the empty bed.
                        if (only?.Contains("bed-blow") == true) await RunAreaBedBlowSmokeAsync();
                        // ARC-DEV-347 (E1-a): only when named, a scenery and an eye-candy object the session creates by prototype are drawn, picked or not, resident, saved and destroyed (--hero, a map window).
                        if (only?.Contains("created-scenery") == true) await RunAreaCreatedSceneryStageAsync();
                        // ARC-SCRIPT-1735 (E5-a tail): only when named, a scenery takes another art id the way change art number writes it: kept by the session, drawn from the new art, saved, cleared by the data's id (--hero).
                        if (only?.Contains("object-art") == true) await RunAreaObjectArtStageAsync();
                        // ARC-SCRIPT-1778: the same stage on a container and a door of the map (the new art closed and open, the new art's frames and open frame, the data's id returns the T0 body).
                        if (only?.Contains("object-art") == true) await RunAreaOpenableArtStageAsync();
                        // With it, a window a break left busted is drawn from its busted ART, also when the map's portals are built again.
                        if (only?.Contains("object-art") == true) await RunAreaBrokenWindowStageAsync();
                        // ARC-SCRIPT-1779 (AN10): with it, an item takes another ground art id: an NPC's item dropped next to the hero, and an item a T0 body draws where it lies.
                        if (only?.Contains("object-art") == true) await RunAreaObjectArtItemsStageAsync();
                        // ARC-DEV-370 (E1-c2): only when named, a critter the session creates by prototype is drawn, picked, moved by the AI's movers with a walk frame and gone once destroyed (--hero, a map window with the inventory).
                        if (only?.Contains("created-critter") == true) await RunAreaCreatedCritterStageAsync();
                        if (only?.Contains("trait-body") == true) await RunAreaTraitBodyStageAsync();
                        // ARC-RENDER-1544: only when named, a companion and an NPC the AI never moved are drawn with the stand ART of the weapon they show after a re-wield, not the weapon letter of the map art (--hero, an AI host).
                        if (only?.Contains("weapon-art") == true) await RunAreaWeaponArtStageAsync();
                        // ARC-MAGIC-045 (E4-a2): only when named, the object flags a spell writes (translucent, shrunk, don't-draw, invisible) change how an NPC's body is drawn, and a hit on a shielded critter plays the run spell's hit eye candy (--hero, a map window with the inventory).
                        if (only?.Contains("body-styles") == true) await RunAreaBodyStylesStageAsync();
                        // The shadows under the critters by day and beside a lamp at night, in both rule modes (--hero, a lit map).
                        if (only?.Contains("object-shadows") == true) await RunObjectShadowsSmokeAsync(result);
                        // ARC-DEV-371 (E1-c3): only when named, the installed tile script 1629 creates critters next to the hero (--hero, a map window with the inventory): flagged, hosted by the AI host, notified, destroyed.
                        if (only?.Contains("script-critters") == true) await RunAreaScriptCrittersStageAsync();
                        // ARC-DEV-352 (E1-b): only when named, Fireflash's flash on an empty tile and none on an occupied one; Wall of Fire's pieces, their burn and their END (--hero, a map window).
                        if (only?.Contains("summon-flash") == true) await RunAreaSummonSmokeAsync(SummonFlashSpell);
                        if (only?.Contains("summon-wall") == true) await RunAreaSummonSmokeAsync(SummonWallSpell);
                        // ARC-MAGIC-053 (E1-e): only when named, Summon Undead makes a hidden, summoned, mind-controlled creature of list 5 that shows at the animation's callback, joins the party, has its creation notice queued and goes with its run (--hero, a map window).
                        if (only?.Contains("summon-undead") == true) await RunAreaSummonUndeadSmokeAsync();
                        // ARC-DEV-263 (B33, SM24): only when named, the buttons on a joined companion's portrait and body (start map, --hero).
                        if (only?.Contains("companion-click") == true) await RunAreaCompanionClickSmokeAsync(result);
                        // ARC-UI-3364: only when named, the follower arrows of the NPC sheet with joined speakers (town sector, --hero).
                        if (only?.Contains("sheet-cycle") == true) await RunAreaSheetCycleSmokeAsync();
                        // ARC-UI-4560: only when named, the hero sheet's three tabs in the kit's look, idle, hovered and pressed, over a synthetic kit (--hero).
                        if (only?.Contains("sheet-tabs") == true) await RunAreaSheetTabsSmokeAsync();
                        // ARC-WORLD-115: only when named, a joined speaker fights beside the hero (AI on, start map, --hero).
                        if (only?.Contains("ai-follower") == true) { await RunAreaAiFollowerSmokeAsync(result); await RunRoundWalkSmokeAsync(result); }
                        // ARC-DEV-203 (B46, SM19): only when named, the fire of an animated scenery is drawn over its background.
                        if (only?.Contains("fire-order") == true) await RunFireOrderSmokeAsync();
                        // ARC-DEV-203 (B45, SM18): only when named, the hero's shade through a vault out of a window.
                        if (only?.Contains("indoor-fade") == true) await RunIndoorFadeSmokeAsync(result);
                        // Only when named: the faded walls under a faded roof are not drawn (main map, --sector 1409,1314).
                        if (only?.Contains("roof-walls") == true) await RunRoofWallsSmokeAsync();
                        // ARC-DEV-206 (B25): only when named, an NPC walked onto the agent's exit tile runs the tile's script (AI on, --hero, --sector 1452,1291) (SM28).
                        if (only?.Contains("npc-tile") == true) await RunAreaNpcTileSmokeAsync();
                        // ARC-AI-1313 (VAG2): only when named, the standpoint step's wander goal 65/66 moves an NPC about its tether within four tiles (AI on, --hero, --sector 1452,1291).
                        if (only?.Contains("npc-wander") == true) await RunAreaNpcWanderSmokeAsync();
                        // ARC-DEV-298 (B20): only when named, the cave tiles of script 2768 (the ghost of Brego) run and cast (AI on, --hero, map crash site cave) (SM16).
                        if (only?.Contains("tile-ghost") == true) await RunAreaGhostTileSmokeAsync();
                        // Only when named, the generated sectors around a whole map are drawn (the Crash Site cave).
                        if (only?.Contains("surround") == true) await RunSurroundSmokeAsync(result);
                        // ARC-DEV-299 (B23): only when named, every container of the window is clicked as the player does (--hero, best on --sector 1409,1314) (SM16).
                        if (only?.Contains("container-click") == true) await RunAreaContainerClickSmokeAsync();
                        // ARC-AI-2113: only when named, a blow on an object beside a guard: the viewer's witness ask, the witness's line as a bubble (--hero, a whole map with guards).
                        if (only?.Contains("guard-witness") == true) await RunAreaGuardWitnessSmokeAsync();
                        // ARC-WORLD-114: only when named, the pre-made heroes' heartbeat scripts at the Crash Site (AI on, start map, --hero).
                        if (only?.Contains("premade") == true) await RunAreaPremadeHeroesSmokeAsync(result);
                        // ARC-SKILLS-010: only when named, the pick-pocket skill on a living NPC (AI on for the hero's sight).
                        if (only?.Contains("pickpocket") == true) { await RunAreaPickPocketSmokeAsync(); await RunBodyFromAfarSmokeAsync(); }
                        // ARC-DEV-202 (B03): only when named, a dead NPC's worn items are looted like the others (SM03).
                        if (only?.Contains("loot-worn") == true) await RunAreaLootWornSmokeAsync();
                        // ARC-DEV-333 (B48): only when named, a take without room in the hero's grid is refused and the rest stays in the body.
                        if (only?.Contains("loot-room") == true) await RunAreaLootRoomSmokeAsync();
                        // ARC-DEV-111: only when named, the interface mode stack through the production keys (SM23).
                        if (only?.Contains("inv-ui") == true) await RunAreaInterfaceModesSmokeAsync();
                        // ARC-DEV-339 (B54): only when named, the inventory window's arrange button lays the hero's items out by rows, then by columns (--hero); it runs after inv-ui on purpose: run before it in one process, the edge-scroll check of inv-ui failed once (cause not found).
                        if (only?.Contains("inv-arrange") == true) await RunAreaInvArrangeSmokeAsync();
                        // ARC-SCRIPT-046: only when named, Virgil stepping onto the plane wreck tile opens his conversation (main map, Crash Site).
                        if (only?.Contains("wreck") == true) await RunAreaWreckTileSmokeAsync();
                        // ARC-SCRIPT-052: only when named, Virgil stepping onto the altar tile opens his altar talk (--sector 1452,1291).
                        if (only?.Contains("altar") == true) await RunAreaAltarTileSmokeAsync();
                        // ARC-DEV-138: a used door closes by itself after the original's interval and the Esc menu stops it (SM10; the map battery runs it after the portal stage).
                        // ARC-RENDER-3063: the town-map render's capture (ARC_TOWNCAP names its job; the door-close stage selects the run).
                        if (TownCaptureJob(only!) is { } towncap) await RunTownCaptureAsync(towncap);
                        if (Stage("door-close") && !_townCaptured) RunAreaDoorCloseSmoke();
                        // Only when named: the stick leads the hero through a shut door, in the town and on an interior map.
                        if (only?.Contains("stick-door") == true) RunStickDoorSmoke("stick-door");
                        if (only?.Contains("stick-door-inside") == true) RunStickDoorSmoke("stick-door-inside");
                        // ARC-UI-057: the hovered object's highlight and message-window description alone (the map battery runs it too).
                        if (Stage("hover")) await RunAreaHoverWindowSmokeAsync();
                        // ARC-DEV-051: the bug report alone (the map battery runs it last).
                        if (Stage("report")) { await RunAreaBugReportSmokeAsync(); await RunAreaOwnerQaSmokeAsync(); await RunAreaPerfOverlaySmokeAsync(); await RunAreaQuitSmokeAsync(); }
                        // ARC-WORLD-2792: only when named, the roof covers an AI-walked NPC by the tile it stands on now (main map, --sector 1450,1323).
                        if (only?.Contains("npc-roof") == true) await RunAreaNpcRoofSmokeAsync();
                        // ARC-MAGIC-5821: only when named, Disintegrate destroys an NPC with its things; the pool of blood stays (AI on, --hero, the last of its block as the NPC is gone afterwards).
                        if (only?.Contains("disintegrate") == true) await RunAreaDisintegrateSmokeAsync(result);
                        // ARC-WORLD-1159 (E2-c): last of this block (ARC-DEV-5513: it ends with the hero landed elsewhere), only when named, the world journey's random encounters on the start map (--hero, the wilderness sector): a forced roll makes critters on the ring spots, closes an open rest window and an open world map (which then refuses to open for 4 s), and ends a journey in a landing where the marker stood.
                        if (only?.Contains("encounters") == true) await RunAreaEncountersSmokeAsync();
                        // The map of the land with the pad travels too, so it begins again on the first window (the wilderness, --hero).
                        if (only?.Contains("pad-map") == true) { await ReturnToSmokeBaselineWindowAsync("pad-map"); await RunPadMapStageAsync(); }
                    }
                }
                else await RunAreaSmokeAsync(result);
                // S5 must observe the retired generation become
                // collectable; this frame may not keep it reachable.
                result = null;
                if (_readyMapName is null || Stage("resources")) await RunAreaResourcesAsync();
                // ARC-MAGIC-042 (T-m1): only when named (with --hero), a creature item thrown from the pack becomes a critter that follows the hero, or one that attacks everyone around it. ARC-DEV-1187: it runs before the stages that move the window (transfer, roundtrip, stream): with the AI on, the hero it throws from stands where the first window's wolves are, and after the stream's move it stood among other ones that killed it.
                // ARC-WORLD-031: last, because a transfer to another map publishes a new scene.
                // ARC-DEV-116: the follower-home stage (only when named) is that same carry, with the former follower's homecoming after its jump smoke.
                if (_readyMapName is not null && (Stage("transfer") || only?.Contains("follower-home") == true)) { await RunAreaMapCompanionSmokeAsync(); await RunAreaMapTransferSmokeAsync(); }
                // That companion casts while the place changes (exits, a window move, the world map's landing).
                if (_readyMapName is not null && Stage("transfer")) await RunCastingCompanionMovesSmokeAsync();
                // ARC-RENDER-024: on a window map, into an interior and back by its exits.
                if (_readyMapName is not null && Stage("roundtrip")) await RunAreaMapRoundTripSmokeAsync();
                // ARC-RENDER-024: last on a window map, as the window it ends on holds no exit to use afterwards.
                if (_readyMapName is not null && Stage("stream")) await RunAreaMapStreamSmokeAsync();
                // ARC-COMBAT-024: only when named, a window published while the hero is dead (last: the hero stays dead).
                if (_readyMapName is not null && only?.Contains("dead-window") == true) { await ReturnToSmokeBaselineWindowAsync("dead-window"); await RunAreaDeadHeroWindowSmokeAsync(); }
                // ARC-WORLD-042: only when named, a long walk across the main map by its window route.
                if (_readyMapName is not null && only?.Contains("walk") == true) await RunAreaMapWalkSmokeAsync();
                // ARC-RENDER-1170: only when named (with --hero, and ffmpeg installed), the movie player on two generated test movies: the screen, the frozen clocks, the key skip, the failures that must not hang.
                if (_readyMapName is not null && only?.Contains("movies") == true) await RunAreaMoviesSmokeAsync();
                // ARC-DEV-282: only when named (with --hero), an NPC archer of the map shoots the hero: the arrow flies as a projectile and strikes through the AI host.
                if (_readyMapName is not null && only?.Contains("npc-shot") == true) await RunAreaNpcShotSmokeAsync();
                // ARC-DEV-1762: only when named (with --hero), an NPC that wields a throwing dagger throws it at the hero: the flight launches, the check plays out, the dagger lands and nothing stays in flight.
                if (_readyMapName is not null && only?.Contains("npc-throw") == true) await RunAreaNpcThrowSmokeAsync();
                // ARC-UI-048: after the stream, as the landing loads the start map around another place.
                if (_readyMapName is not null && Stage("worldmap")) { await RunAreaWorldMapSmokeAsync(); await RunAreaPortalCombatSmokeAsync(); await RunTeleportMusicSmokeAsync(); }
                // ARC-DEV-050: only when named (with --debug-mode), the debug teleport from this map to a far area.
                if (_readyMapName is not null && only?.Contains("debug-travel") == true) { await ReturnToSmokeBaselineWindowAsync("debug-travel"); await RunAreaDebugTravelSmokeAsync(); }
                // ARC-DEV-170 (B05): only when named (with --debug-mode and --hero), a joined speaker, the window moved to a far area and a quick load there (SM01).
                if (_readyMapName is not null && only?.Contains("follower-far") == true) { await ReturnToSmokeBaselineWindowAsync("follower-far"); await RunAreaFollowerFarSmokeAsync(); }
                // ARC-MAGIC-1147 (MT16, TP6-TP9): only when named (with --hero), the same companion carried by a Teleportation cast's pick on the world map.
                if (_readyMapName is not null && only?.Contains("teleport-follow") == true) { await ReturnToSmokeBaselineWindowAsync("teleport-follow"); await RunAreaFollowerFarSmokeAsync(viaSpell: true); }
                // ARC-WORLD-2261 (TT20): only when named (with --hero, the town), the hero's teleport from a deferred call, with a conversation open and without: queued as a script transfer, applied at the next frame.
                if (_readyMapName is not null && only?.Contains("talk-teleport") == true) { await ReturnToSmokeBaselineWindowAsync("talk-teleport"); await RunAreaTalkTeleportSmokeAsync(); }
                // The map of the town and the notes with the pad (only when named, with --hero, the town): it walks a few steps there.
                if (_readyMapName is not null && only?.Contains("pad-town") == true) { await ReturnToSmokeBaselineWindowAsync("pad-town"); await RunPadTownStageAsync(); }
                // The left stick held over long ways (only when named, with --hero): it walks the hero away over the windows of the map.
                if (_readyMapName is not null && only?.Contains("stick-walk") == true) { await ReturnToSmokeBaselineWindowAsync("stick-walk"); await RunStickWalkStageAsync(); }
                // The follow smoke of the transfer stage in the town window (ARC-DEV-6265), only when named (with --hero, the town): its own NPC, its own view, so a PR meets what the daily town battery would.
                if (_readyMapName is not null && only?.Contains("follow-town") == true) { await ReturnToSmokeBaselineWindowAsync("follow-town"); await RunAreaMapCompanionSmokeAsync(); await CheckFallenCompanionHomeSmokeAsync(); await CheckDominatedSpeakerSmokeAsync(); }
                // ARC-SCRIPT-4144: only when named (with --hero, the town), the first talk with the doctor ends with his walk to the bank.
                // ARC-DEV-305 (B01, B36): only when named (with --debug-mode and --hero), what the hero took and made survives the window move and a quick load (SM02).
                if (_readyMapName is not null && only?.Contains("inv-carry") == true) { await ReturnToSmokeBaselineWindowAsync("inv-carry"); await RunAreaInvCarrySmokeAsync(); }
                // ARC-WORLD-3122: only when named (with --hero, a main-map window with an exit), the items the hero took stay hidden and unpickable after a map exit and the exit back.
                if (_readyMapName is not null && only?.Contains("take-return") == true) { await ReturnToSmokeBaselineWindowAsync("take-return"); await RunAreaTakeReturnSmokeAsync(); }
                // Only when named (with --hero, a main-map window with an exit), creatures killed off their first cells lie there after a map exit and the exit back.
                if (_readyMapName is not null && only?.Contains("fallen-place") == true) { await ReturnToSmokeBaselineWindowAsync("fallen-place"); await RunAreaFallenPlaceSmokeAsync(); }
                // Only when named (with --debug-mode and --hero), creatures that give light walk into a window that does not hold their first cells.
                if (_readyMapName is not null && only?.Contains("outside-light") == true) { await ReturnToSmokeBaselineWindowAsync("outside-light"); await RunAreaOutsideLightSmokeAsync(); }
                // Only when named (with --hero, a main-map window with an exit), a creature made in the frame of a map exit keeps its goods and lets the game be saved on the other map.
                if (_readyMapName is not null && only?.Contains("waiting-inventory") == true) { await ReturnToSmokeBaselineWindowAsync("waiting-inventory"); await RunAreaWaitingInventorySmokeAsync(); }
                // ARC-RENDER-027: only when named, every map of the catalogue in turn (last: it leaves the last map shown).
                if (only?.Contains("census") == true) await RunAreaMapCensusAsync();
                stageClock.Finish();
                GetTree().Quit(0);
            }
            else await RunWorldNativeSmokeAsync(result);
        }
        catch (TerrainViewerException exception)
        {
            // All failures after ready publication while exercising a
            // native-smoke frame are readback failures.  Preserve the
            // load's reached aggregates rather than reverting to zero.
            throw new TerrainViewerException(exception.Error with
            {
                Stage = TerrainViewerFailureStage.Readback,
                Progress = result is null ? TerrainViewerProgress.Empty : ProgressFromResult(result)
            });
        }
        finally { stageClock?.Finish(); }
    }
}
