# Test-only members kept in the game client

Scope: `src/Arcanum.Godot` (the assembly `Arcanum.TerrainViewer` the player's package is exported from).
ARC-DEV-4720 moved what only the smoke stages and the self-test read into the tool project
(`tools/terrain-viewer/Godot/Probes/<Class>Probes.cs`, extension methods over the client's `internal` members) or removed it.
A new read for a test goes there, not into the client. The `*ForSelfTest` / `*ForSmoke` members left in the client are the ones below.

## Read by the game itself (89)

Either a seam a test sets and the game reads (null, false or zero in play: a clock, a fake service, a forced fault, a capture switch),
or a member the game code calls in play despite its name.

| Class | Members |
| --- | --- |
| `AreaCharacterSheetArtView` | `RegionForSelfTest` |
| `AreaClockView` | `NeedleForSelfTest` |
| `AreaFloaterLayer` | `DrawnForSelfTest` |
| `AreaHeldButton` | `DownForSelfTest` |
| `AreaHotkeyBarView` | `WindowRectForSelfTest` |
| `AreaInventoryPanel` | `ViewForSelfTest` |
| `AreaKitLensRing` | `ViewsForSelfTest` |
| `AreaMainMenuPanel` | `MessageWindowShownForSelfTest` |
| `AreaMessagePopupView` | `RectForSelfTest` |
| `AreaWorldMapArtView` | `NoteLabelsOffForSelfTest`, `_pixelsPerUnitForSelfTest` |
| `DiagnosticInputSettingsPanel` | `InputTraceForSelfTest` |
| `LauncherPanel` | `PlayEnabledForSelfTest`, `PlayForSelfTest` |
| `TerrainViewerApp` | `BubbleClockForSelfTest`, `ClockDateOrderForSelfTest`, `FollowerSkillsCtrlForSelfTest`, `FollowerSkillsRightCtrlForSelfTest`, `FollowerSkillsScoreForSelfTest`, `RecordForSelfTest`, `_aiForSmoke`, `_attackAimForSelfTest`, `_barCountersOffForSelfTest`, `_cellLightForSelfTest`, `_clockMsForSelfTest`, `_combatHudArtForSelfTest`, `_combatHudFontForSelfTest`, `_combatHudForSelfTest`, `_controllerClockForSelfTest`, `_cursorClockForSelfTest`, `_cursorContentForSelfTest`, `_deathPictureForSelfTest`, `_deathSlidesForSelfTest`, `_deathVoiceForSelfTest`, `_deathVoicePlayingForSelfTest`, `_encountersForSmoke`, `_floaterClockForSelfTest`, `_frameClockForSelfTest`, `_gameBarForSelfTest`, `_hdPackProblemQuitForSelfTest`, `_heldPointerForSelfTest`, `_heroAttackSeedForSelfTest`, `_heroDeathForSelfTest`, `_heroLoaderForSelfTest`, `_hostPadsForSelfTest`, `_hoverOverGuiForSelfTest`, `_hoverPointerForSelfTest`, `_inventoryArtLookForSelfTest`, `_launcherClipboardForSelfTest`, `_launcherImporterForSelfTest`, `_launcherOpenUriForSelfTest`, `_launcherPlatformForSelfTest`, `_launcherProvisionForSelfTest`, `_launcherStartForSelfTest`, `_launcherSteamPlatformForSelfTest`, `_launcherSteamWatchForSelfTest`, `_launcherUnpackerForSelfTest`, `_launcherUpdatesForSelfTest`, `_leftAltForSelfTest`, `_leftDownForSelfTest`, `_lentItemSpellsForSelfTest`, `_lentMissileArtForSelfTest`, `_lifeBarsForSelfTest`, `_loadScreenDeferForSelfTest`, `_logbookArtForSelfTest`, `_mainMenuExitForSelfTest`, `_messageClockShiftForSelfTest`, `_moviePathForSelfTest`, `_movieSourceForSelfTest`, `_movieTableForSelfTest`, `_moviesForSelfTest`, `_padIdentityForSelfTest`, `_pendingLoadFaultForSelfTest`, `_quitClockForSelfTest`, `_quitForSelfTest`, `_saveLibraryForSelfTest`, `_saveReadForSelfTest`, `_sceneLoadForSelfTest`, `_scrollLimitForSelfTest`, `_shopMapForSelfTest`, `_slideQueueForSelfTest`, `_startupPictureForSelfTest`, `_textFontsForSelfTest`, `_weaponStripOffForSelfTest`, `_worldAdvanceObserverForSelfTest`, `_worldFocusSimulationForSelfTest`, `_worldInputTraceForSelfTest`, `_worldMapTownGateOffForSmoke`, `s_afterLoadPermitForSmoke` |

## Written by the game, read by tests (52)

The game records what it drew or did at the place it does it; a probe could not rebuild it afterwards.

| Class | Members |
| --- | --- |
| `AreaArtBar` | `CodeRectsForSelfTest` |
| `AreaBarNumber` | `PlacementForSelfTest` |
| `AreaCharacterSheetArtView` | `KitLabelPartsDrawnForSelfTest`, `KitLabelsDrawnForSelfTest`, `OwnBackgroundDrawnForSelfTest` |
| `AreaClockView` | `SlicesForSelfTest` |
| `AreaExperienceStripView` | `CodeRectsForSelfTest`, `DrawnForSelfTest` |
| `AreaFollowerPortraits` | `EntitiesForSelfTest` |
| `AreaInventoryGridArea` | `LootDrawForSelfTest` |
| `AreaSleepView` | `SoundsForSelfTest` |
| `AreaSourceOverlayLayer` | `ReadingsForSelfTest` |
| `TerrainViewerApp` | `ClockLineForSelfTest`, `CursorReappliesForSelfTest`, `HeroThrowSwingsForSelfTest`, `LastIdentifyContentsForSelfTest`, `LastIdentifyDescriptionForSelfTest`, `LastIdentifyObjectForSelfTest`, `LastIdentifySheetForSelfTest`, `LastStatLinesForSelfTest`, `ProjectileStepsForSelfTest`, `ReplyReleaseTargetForSelfTest`, `_creationNoticesForSelfTest`, `_dialogExaminesForSelfTest`, `_examineSkipsForSelfTest`, `_eyeCandyDrawnForSelfTest`, `_gameBarSoundsForSelfTest`, `_heroFaceListenerForSelfTest`, `_heroFaceSpeakerForSelfTest`, `_holdStartsForSelfTest`, `_hotkeyBarClicksForSelfTest`, `_hotkeyDescriptionsForSelfTest`, `_knockbackEndCountForSelfTest`, `_knockbackEndsForSelfTest`, `_lastCritterAttackForSelfTest`, `_lastGuardWitnessesForSelfTest`, `_lastHeldThrowForSelfTest`, `_maintainStopsForSelfTest`, `_movementsForSelfTest`, `_portraitHoversForSelfTest`, `_quantityPanePressesForSelfTest`, `_scriptEyeCandyPlayedForSelfTest`, `_scriptEyeCandyStoppedForSelfTest`, `_scriptEyeCandyTurnedForSelfTest`, `_scriptSpellEyeCandyPlayedForSelfTest`, `_skillBarPressesForSelfTest`, `_speakerFaceCallsForSelfTest`, `_spellBarPressesForSelfTest`, `_spellMissilesDrawnForSelfTest`, `_steamLooksForSelfTest`, `_summonedCrittersForSelfTest`, `_teleportsForSelfTest` |

## Raises the control's own event (33)

C# lets only the declaring class raise its event, so the press a test needs stays on the control.

| Class | Members |
| --- | --- |
| `AreaInventoryPanel` | `EmitPlantForSelfTest` |
| `AreaMainMenuPanel` | `AcceptForSelfTest`, `ChangeForSelfTest`, `CreationPressForSelfTest`, `NameClickForSelfTest`, `ShopPressForSelfTest` |
| `AreaQuitPanel` | `PressForSelfTest` |
| `AreaSaveListPanel` | `EmitCloseRequestedForSelfTest`, `EmitRowActivatedForSelfTest` |
| `LauncherHdFontsPage` | `AskForSelfTest` |
| `AreaSpellPane` | `PressForSelfTest`, `PressItemForSelfTest`, `PressWeaponForSelfTest` |
| `AreaWorldMapArtView` | `DescribeForSelfTest` |
| `LauncherPanel` | `CancelInstallForSelfTest`, `ChooseForSelfTest`, `DebugModeForSelfTest`, `HdForSelfTest`, `HdPackForSelfTest`, `HdWorldZoomForSelfTest`, `InstallForSelfTest`, `InstallRequestForSelfTest`, `RenderThreadForSelfTest`, `ResetForSelfTest`, `RulesForSelfTest`, `ShowAtStartForSelfTest`, `SkipStartupMoviesForSelfTest`, `SteamConsoleForSelfTest`, `SteamCopyForSelfTest`, `SteamGuideForSelfTest`, `SteamImportRequestForSelfTest`, `SteamSourceForSelfTest`, `SteamTargetForSelfTest` |

## Other seams without the suffix

`TerrainViewerApp.SelfTestBootstrap` and `SmokeOpenNewGameWindow`, `TerrainCanvas.AreaSmokeOmitted`, and the
fields of `TerrainViewerToolSeams.cs` are read by the game code.
