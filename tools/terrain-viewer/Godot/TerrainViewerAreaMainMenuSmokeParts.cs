using Arcanum.Data.Messages;
using Arcanum.Data.Traversal;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Reputation;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaMainMenu.cs; the game names none of them.
public partial class ViewerToolsApp
{
    // Native observation (ARC_AREA_MAP_SMOKE_ONLY=menu, map mode on the start map with --main-menu true), on a temporary save folder:
    // the menu opened over the published map with the game's own texts; each step goes by the button's own hotkey letter through the
    // production key route. "Last Save" with no save stays; the browser reads the real pre-made heroes; Start begins a new game as
    // the first hero (its prototype, gold and main-menu flag in the new session); after F7, a reopened menu's "Last Save" loads it.
    private async Task RunAreaMainMenuSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            // The scene's failure line names only the exception's type: the reason is printed first.
            GD.Print("ARC-UI-011 main menu smoke FAILED: " + why);
            throw new InvalidOperationException("ARC-UI-011 main menu smoke: " + why);
        }
        var directory = ViewerAutomatedStorage.TempFolder("arc-ui-011-");
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        _saveLibraryForSelfTest = new(directory);
        try
        {
            void Choose(int message)
            {
                var button = _mainMenu!.Shown.FirstOrDefault(shown => shown.Message == message) ?? throw new InvalidOperationException("ARC-UI-011 main menu smoke: no button " + message);
                var letter = _mainMenu.Texts.Hotkey(button) ?? throw new InvalidOperationException("ARC-UI-011 main menu smoke: no letter for " + message);
                var key = letter is >= 'A' and <= 'Z' ? (Key)letter : Key.None;
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = char.ToLowerInvariant(letter), Pressed = true });
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = char.ToLowerInvariant(letter), Pressed = false });
            }
            Require(_arguments?.MainMenu == true && MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.Main, "the menu is open over the map (run with --main-menu true)");
            var texts = _mainMenu!.Texts;
            Require(texts.FromGame && texts.Text(10).Length > 0 && texts.Text(52).Length > 0, "the texts come from the game: " + texts.Detail);
            // The stage "launcher" before this one leaves the pad in hand, and then the pointer moves no light: start with the mouse in hand.
            ResetControllersForSelfTest(); ConfigureControllers();
            for (long until = 0; (_pad.Plays || _mainMenu.PadInHand) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!_mainMenu.PadInHand, "the mouse is in hand");
            await MainMenuArtForSmoke(Require);
            Require(_mainMenu.NewGameRefusal is null, "a new game can start on this map: " + _mainMenu.NewGameRefusal);
            // ARC-DEV-381 (O1): the menu opened while the start map loaded; the choices that need the scene wait for it.
            EarlyMenuForSmoke(Require, Choose);
            var placeholder = _areaSession;
            // ARC-DEV-332, ARC-UI-139: the menu plays the opening map's sector pair (the shop map's 26/29, "Main Menu") through its own scheme player (no
            // session): it began when the menu opened, before the scene, and went on across the scene's attach; the scene's own scheme is not played.
            if (_audio is not null && AreaSoundCatalog() is not null && SoundWorld().Maps is { } menuMaps && Arcanum.Data.Audio.MainMenuSound.Choose(menuMaps) is { } menuPlace)
            {
                var menuSector = menuPlace.Sector is { } menuCoordinate ? SectorSound((menuPlace.Map.Catalogue, menuCoordinate.Id)) : null;
                var menuMusic = menuSector is { } menuRecord && (menuRecord.MusicScheme != 0 || menuRecord.AmbientScheme != 0) ? menuRecord.MusicScheme : MapSoundDefault(menuPlace.Map.Catalogue)?.Music ?? 0;
                Require(_menuMusic is { } menuState && menuState.Slot0?.Id == menuMusic && menuState.Voices.Count > 0,
                    $"the menu plays the opening map's scheme {menuMusic} through its own player: slot {_menuMusic?.Slot0?.Id} voices {_menuMusic?.Voices.Count}");
                GD.Print($"ARC-DEV-332 native-smoke menu-sound PASS map={menuPlace.Map.Name} music={menuMusic} voices={_menuMusic!.Voices.Count} (ARC-UI-139, no session)");
            }
            Choose(10);
            Require(_mainMenu.Window == AreaMenuWindow.SinglePlayer, "single player by its letter");
            Choose(52);
            Require(MainMenuOpen && ReferenceEquals(placeholder, _areaSession) && _mainMenu.Notice == "no save to continue from", "Last Save without a save stayed");
            Choose(50);
            // ARC-UI-2489 (M03): the new-game window, as NAME-newgame.png beside ARC_AREA_MENU_CAPTURE's main window.
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_MENU_CAPTURE") is { Length: > 0 } newGameCapture)
            {
                Require(_mainMenu.Window == AreaMenuWindow.NewGame, "the new game window opened for its capture: " + _mainMenu.Window);
                for (var i = 0; i < 2; i++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
                using var newGameShot = GetViewport().GetTexture().GetImage();
                Require(newGameShot.SavePng(System.IO.Path.ChangeExtension(newGameCapture, null) + "-newgame.png") == Error.Ok, "the new game capture saved");
            }
            Choose(420);
            Require(_mainMenu.Window == AreaMenuWindow.PickCharacter, "the pre-made browser opened");
            // ARC-UI-066: the browser in the original's look, browsed by its arrows.
            await PremadeBrowserArtForSmoke(Require);
            var first = MainMenuHero(0);
            var definition = first.Definition ?? throw new InvalidOperationException("ARC-UI-011 main menu smoke: the first hero did not read: " + first.Detail);
            Require(first.Status == AreaHeroStatus.Ready && _mainMenuPanel!.HeroForSelfTest().StartsWith("1/12 halfling-male\n", StringComparison.Ordinal),
                "the first real hero reads: " + first.Status + " " + first.Detail);
            MainMenuCommand(() => { _mainMenu!.Browse(1); return AreaMenuCommand.Nothing; });
            Require(MainMenuHero(1).Status == AreaHeroStatus.Ready && _mainMenuPanel!.HeroForSelfTest().StartsWith("2/12 gnome-male\n", StringComparison.Ordinal), "Next read the second hero");
            MainMenuCommand(() => { _mainMenu!.Browse(-1); return AreaMenuCommand.Nothing; });
            // ARC-UI-066: Start pressed and released over itself in the browser's art.
            await ClickPremadeForSmoke(AreaPremadeBrowserButton.Start);
            var session = _areaSession!;
            var flags = session.Flags;
            var flag = flags.Read(new Arcanum.Scripting.GlobalFlags.GlobalFlagReadRequest(new(Guid.NewGuid()), flags.Version, new(first.Flag!.Value)));
            Require(!MainMenuOpen && !ReferenceEquals(placeholder, session) && session.QueryHero()?.Prototype == first.Definition!.Prototype
                && session.QueryGold() == first.Definition.Gold && flag.Value == true, $"the new game is the first hero's: {_quickSaveStatus} {session.QueryHero()?.Prototype} flag {flag.Status} {flag.Value}");
            Require(_menuMusic is null, "the menu's song ended with the menu (ARC-UI-139)");
            // ARC-DEV-332: the start map opened: its arrival sector's pair (else the map's default) plays, no scheme of the menu is left.
            if (_audio is not null && AreaSoundCatalog() is not null && _readyArea is { } startedArea)
            {
                var arrival = CurrentSoundSector() is { } arrivalKey ? SectorSound(arrivalKey) : null;
                var startMusic = arrival is { } record && (record.MusicScheme != 0 || record.AmbientScheme != 0) ? record.MusicScheme : MapSoundDefault(startedArea.Snapshot.CatalogueMap)?.Music ?? 0;
                Require(session.QuerySound().State.Slot0 == startMusic, $"the new game plays the start map's scheme {startMusic}: slots {session.QuerySound().State.Slot0}/{session.QuerySound().State.Slot1}");
                GD.Print($"ARC-DEV-332 native-smoke new-game-sound PASS music={startMusic}");
            }
            // ARC-SCRIPT-2850 (TQ40): the start's landing is an arrival, so the start sector's script (when the map has one) runs once, in the frame after the start.
            if (_mapTransfers is { } startTransfers && _worldActor.Session is AreaGridSession startGrid && startGrid.Chart.ToWorld(startGrid.State.CommittedCell) is var startCell
                && startTransfers.SectorScript(Arcanum.Data.Maps.WorldSectorCoordinate.Containing(new(startCell.X, startCell.Y))) is not null)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(startTransfers.LastScripted?.Outcome is AreaScriptedUseOutcome.NoTeleport, "the new game's start sector script ran at the landing: " + startTransfers.LastScripted?.Outcome);
                GD.Print("ARC-SCRIPT-2850 native-smoke new-game-sector-script PASS");
            }
            else GD.Print($"ARC-SCRIPT-2850 native-smoke new-game-sector-script none transfers={_mapTransfers is not null} grid={_worldActor.Session is AreaGridSession}");
            // ARC-UI-069: and its player name (field 0x10E, MW21), the save info's name.
            Require(session.QueryHero()!.PlayerName.Length > 0 && session.QueryHero()!.PlayerName.SequenceEqual(first.Read!.Hero!.PlayerName),
                $"the started hero keeps its player name: {AreaStartingHero.Name(session.QueryHero()!)}");
            // ARC-UI-068: the hero keeps its story's number (field 0x102, MW19).
            Require(session.QueryHeroBackgroundDescription() == first.Read!.Hero!.BackgroundDescription && first.Read.Hero.BackgroundDescription > 1000,
                $"the started hero keeps its background description: {session.QueryHeroBackgroundDescription()} (read {first.Read.Hero.BackgroundDescription})");
            for (var i = 0; i < 3; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            QuickKey(Key.F7);
            Require(_saveLibraryForSelfTest.AutoSlot.Exists, "F7 saved the new game: " + _quickSaveStatus);
            // ARC-UI-115: cover Save as well as Load without the scene smoke's unrelated map handoff.
            if (System.Environment.GetEnvironmentVariable("ARC_SAVE_HD_VERIFY") == "1")
            {
                OpenSaveList(AreaSaveListMode.Save);
                Require(SaveListOpen && _saveList!.Mode == AreaSaveListMode.Save, "HD probe opened the save window");
                await SaveListArtForSmoke(Require);
                EndSaveList(); // inspect only; the temporary auto-save is the only save written
            }
            // ARC-UI-062: Load Game shows the load window in the original's look with the auto-save listed; a click on its row selects
            // it, and Previous Screen pressed and released over itself gives the menu back.
            OpenMainMenu(texts);
            Choose(10); Choose(51);
            Require(SaveListOpen && _saveList!.Mode == AreaSaveListMode.Load && _saveList.Entries.Count == 1, "Load Game opened the load window with the auto-save");
            // ARC-UI-3510 (AC2, MW34): from the main menu no game stands behind the window: the lens is black and shows no world.
            Require(_saveListPanel!._art.LensForSelfTest() == (true, false), "the load window over the main menu has a black lens and no world picture: " + _saveListPanel._art.LensForSelfTest());
            await SaveListArtForSmoke(Require);
            // ARC-UI-3137: the overwrite question of a long description with the dialog art and without it (checked; ARC_SAVE_QUESTION_CAPTURE=PREFIX also saves both).
            await CaptureSaveQuestionAsync(Require, System.Environment.GetEnvironmentVariable("ARC_SAVE_QUESTION_CAPTURE"));
            await SaveNamesBeyondTheFontForSmoke(Require);
            var saveArt = _saveListPanel!._art;
            // ARC-UI-3888: no press is left held across a frame, where the engine's hover drop can take it away.
            async Task Click(Vector2 at)
            {
                foreach (var pressed in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton
                    {
                        ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0,
                    });
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            var (rowX, rowY, _, _) = AreaSaveListArtLayout.Row(0);
            await Click(saveArt.ScreenPointForSelfTest(rowX + 10, rowY + 10));
            Require(SaveListOpen && _saveList!.Selected == 0, "a click on the auto-save's row selects it: " + _saveList?.Selected);
            await SaveInfoForSmoke(Require, Click);
            var (_, backX, backY) = AreaSaveListArtLayout.Button(AreaSaveListArtButton.Back);
            await Click(saveArt.ScreenPointForSelfTest(backX + 30, backY + 30));
            Require(!SaveListOpen && MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.SinglePlayer, "Previous Screen closed the load window back to the menu: " + _mainMenu?.Window);
            Choose(52);
            Require(!MainMenuOpen && !ReferenceEquals(session, _areaSession) && _areaSession!.QueryHero()?.Prototype == definition.Prototype
                && _quickSaveStatus?.StartsWith("Last save quick loaded", StringComparison.Ordinal) == true, "Last Save loaded the auto-save: " + _quickSaveStatus);
            Require(_areaSession!.Experience is not null && _areaSession.AutoLevel is not null && _areaEffectRules is not null && _areaKitHealing is not null
                && _arguments!.Hero?.Name == "halfling-male", "the hero's tables came with the new game and the load");
            for (var i = 0; i < 3; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            GD.Print("ARC-UI-011 native-smoke main menu PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Texts = texts.Detail, Map = _readyMapName, Hero = first.Hero.Name, definition.Prototype, Flag = first.Flag, definition.Gold,
                LastSave = "auto-save", Revision = _areaSession!.Version.Revision }));

            // ARC-UI-030: New Character on the real generic start and background table: a dwarf's refused gender press keeps the
            // background (Steamwoven, the automated run's setting), an elf woman takes a background, and Accept starts her.
            OpenMainMenu(texts);
            Choose(10); Choose(50); Choose(421);
            Require(_mainMenu!.Window == AreaMenuWindow.NewCharacter, "New Character opened its window: " + _mainMenu.Notice);
            // ARC-UI-068: the window in the original's look, its arrows, bands and name field by the pointer.
            await NewCharacterArtForSmoke(Require);
            var creation = _mainMenu.Creation!;
            Require(creation.Race == Arcanum.Simulation.Character.CharacterRace.Human && creation.Gender == Arcanum.Simulation.Character.CharacterGender.Male
                && creation.Background == 0 && creation.Chosen is null && creation.Generic.Backgrounds is not null && creation.BackgroundText() is not null,
                "the generic human man with the real background table: " + creation.Generic.BackgroundsDetail);
            void Press(AreaNewCharacterButton button) => _mainMenuPanel!.CreationPressForSelfTest(button);
            Press(AreaNewCharacterButton.RaceNext); Press(AreaNewCharacterButton.BackgroundNext);
            var dwarfBackground = creation.Chosen;
            Press(AreaNewCharacterButton.GenderNext);
            Require(creation.Race == Arcanum.Simulation.Character.CharacterRace.Dwarf && creation.Gender == Arcanum.Simulation.Character.CharacterGender.Male
                && dwarfBackground is not null && creation.Chosen == (CreationRules().RefusedGenderClearsBackground ? null : dwarfBackground),
                $"the dwarf's gender press under {CreationRules().Name}: {creation.Chosen}");
            Press(AreaNewCharacterButton.RaceNext); Press(AreaNewCharacterButton.GenderNext);
            Require(creation.Race == Arcanum.Simulation.Character.CharacterRace.Elf && creation.Gender == Arcanum.Simulation.Character.CharacterGender.Female
                && creation.Chosen is null, "an elf woman, background cleared");
            Press(AreaNewCharacterButton.BackgroundNext);
            var chosen = creation.Chosen ?? throw new InvalidOperationException("ARC-UI-030 new character smoke: no background landed");
            // ARC-UI-068: the art shows her background's name, and its story when its number is above 1000 (MW19).
            var elfArt = _mainMenuPanel!._newCharacterArt.ViewForSelfTest();
            Require(elfArt is not null && elfArt.Character.BackgroundName.Length > 0
                && (chosen.Description > AreaPremadeBrowserArtLayout.DefaultDescription ? elfArt.Character.DescriptionTitle is null : elfArt.Character.DescriptionTitle is not null),
                $"the art shows her background {chosen.Background} ({chosen.Description}): {elfArt?.Character.BackgroundName}");
            // ARC-UI-033: the elf woman's portraits from the real file (her first after the gender change, then next and previous), the
            // default name refused by Accept (506), and a name typed through the window's keys.
            var portraits = creation.Generic.Portraits ?? throw new InvalidOperationException("ARC-UI-033 new character smoke: portraits " + creation.Generic.PortraitsDetail);
            var woman = new Arcanum.Data.Characters.PortraitSubject((int)creation.Race, Arcanum.Data.Characters.PortraitCatalogue.FemaleGender);
            var firstPortrait = creation.Portrait;
            Require(firstPortrait == portraits.First(woman) && creation.PortraitText() is not null, $"the elf woman's first portrait: {firstPortrait}");
            Press(AreaNewCharacterButton.PortraitNext);
            var secondPortrait = creation.Portrait;
            Require(secondPortrait != firstPortrait && portraits.Allows(secondPortrait, woman), $"portrait next: {secondPortrait}");
            Press(AreaNewCharacterButton.PortraitPrevious); Press(AreaNewCharacterButton.PortraitNext);
            Require(creation.Portrait == secondPortrait, "portrait previous and next again");
            _mainMenuPanel!.AcceptForSelfTest();
            Require(MainMenuOpen && _mainMenu.Window == AreaMenuWindow.NewCharacter && _mainMenu.Notice == _mainMenu.Texts.Text(CharacterNameRules.RefusalMessage)
                && creation.Name.SequenceEqual(creation.DefaultName), "Accept refused the default name: " + _mainMenu.Notice);
            _mainMenuPanel.NameClickForSelfTest();
            Require(creation.TypingName && creation.Name.IsEmpty, "a click on the name field cleared it");
            foreach (var typed in "Velaa")
                HandleMainMenuKey(new InputEventKey { Pressed = true, Keycode = Key.A, Unicode = typed });
            HandleMainMenuKey(new InputEventKey { Pressed = true, Keycode = Key.Backspace });
            HandleMainMenuKey(new InputEventKey { Pressed = true, Keycode = Key.Enter });
            Require(!creation.TypingName && creation.NameText() == "Vela" && _mainMenuPanel._newCharacterArt.ViewForSelfTest()?.Character.Name == "Vela",
                "the typed name: " + _mainMenuPanel._newCharacterArt.ViewForSelfTest()?.Character.Name);
            var beforeAccept = _areaSession;
            // ARC-UI-034: Accept opens the character editor on her draft; the real stats, skills and spells pages spend her points: willpower
            // (the original's sheet order, row 7), a hit point, the first skill and a college 1 spell (willpower 9 lets rank 1 be learned); a
            // second hit-point − is refused at the opening. ARC-UI-036: Return opens the opening shop with her kit; its Back returns to the
            // editor, where the willpower bought before the shop is still free (taken back and bought again); Return twice starts the game
            // with the presses replayed, the kit's gold and items and its best weapon and body armour worn.
            _mainMenuPanel!.AcceptForSelfTest();
            Require(MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.CharacterEditor && CharacterEditorShown && ReferenceEquals(beforeAccept, _areaSession)
                && _editorPanel!._statsView is { UnspentPoints: 5, EditorOpen: true } && _editorPanel._skillsView is not null,
                "Accept opened the character editor: " + _mainMenu?.Notice);
            var willpower = _editorPanel!._statsView!.Rows[7];
            Require(willpower.Stat == Arcanum.Simulation.Character.CharacterStat.Willpower && willpower.Value == 8, "row 7 is willpower 8: " + AreaStatsPage.Line(willpower));
            // ARC-UI-147: with the game's art the editor is the sheet's original look and the willpower's + is pressed by the pointer on it.
            // ARC-UI-5430: the art look's part also holds the + for two points and gives them back, four presses more.
            var heldPresses = _editorPanel.ArtMode ? 4 : 0;
            if (_editorPanel.ArtMode) await CharacterEditorArtForSmoke(Require);
            else _editorPanel!.StatPlusForSelfTest(7).EmitSignal(BaseButton.SignalName.Pressed);
            _editorPanel!.StatPlusForSelfTest(0).EmitSignal(BaseButton.SignalName.Pressed);
            _editorPanel!.SkillPlusForSelfTest(0).EmitSignal(BaseButton.SignalName.Pressed);
            _editorPanel!.CollegeTabForSelfTest(0).EmitSignal(BaseButton.SignalName.Pressed);
            _editorPanel!._spellPlus.EmitSignal(BaseButton.SignalName.Pressed);
            var learned = _editorPanel!.SkillMessageForSelfTest();
            _editorPanel!.StatMinusForSelfTest(0).EmitSignal(BaseButton.SignalName.Pressed);
            _editorPanel!.StatMinusForSelfTest(0).EmitSignal(BaseButton.SignalName.Pressed);
            var editorPresses = _mainMenu!.Creation!.Presses.Count;
            Require(_editorPanel!._statsView is { UnspentPoints: 2 } && editorPresses == 5 + heldPresses && learned.StartsWith("learned ", StringComparison.Ordinal)
                && _editorPanel!.SkillMessageForSelfTest() == "refused: nothing bought since the sheet opened to refund",
                $"the editor's presses: {editorPresses} learned='{learned}' last='{_editorPanel!.SkillMessageForSelfTest()}'");
            HandleMainMenuKey(new InputEventKey { Pressed = true, Keycode = Key.Enter });
            Require(_mainMenuPanel!.MessageLog.Shown is null, "the shop opens without a text of the editor in the message window: " + _mainMenuPanel.MessageLog.Shown?.Title);
            var shopKit = _mainMenu!.Creation!.Kit ?? throw new InvalidOperationException("ARC-UI-036 opening shop smoke: no kit (" + _mainMenu.Notice + ")");
            Require(MainMenuOpen && _mainMenu.Window == AreaMenuWindow.Shop && !CharacterEditorShown && shopKit is { Background: var kitBackground, Clothes: not null }
                && kitBackground == chosen.Background && shopKit.Gold == creation.Generic.Backgrounds!.Block(chosen.Background).Block!.Money
                && shopKit.Items.Contains(shopKit.Clothes!.Value) && ReferenceEquals(beforeAccept, _areaSession)
                && (_mainMenuPanel!.ShopForSelfTest().StartsWith($"gold {shopKit.Gold}", StringComparison.Ordinal) || _mainMenuPanel.ShopForSelfTest().StartsWith("trading with ", StringComparison.Ordinal)
                    || _mainMenuPanel.ShopArtMode),
                $"Return opened the opening shop with her kit: {_mainMenu.Notice} '{_mainMenuPanel!.ShopForSelfTest()}'");
            // ARC-UI-038: the shop map's merchant (loaded behind the menu since the new-character window) opens its barter above the shop:
            // the chest's regenerated coins are the merchant's; the cheapest ware she can pay is bought.
            async Task<AreaShopSession> ShopBarterAsync()
            {
                for (long until = 0; _mainMenu is { Window: AreaMenuWindow.Shop, ShopNote: AreaMainMenu.ShopLoading } && SmokeWaiting(ref until);)
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var opened = _mainMenu?.Creation?.Shop ?? throw new InvalidOperationException("ARC-UI-038 shop barter smoke: no shop session (" + _mainMenu?.ShopNote + ")");
                Require(BarterOpen && _barterInShop && ReferenceEquals(_barterSession, opened.Owner) && opened.Owner!.QueryActor().Map.RuntimeMap == opened.Map.RuntimeMap
                    && _barter!.View() is { MerchantGold: > 0, Wares.Count: > 0 }
                    && (_mainMenuPanel!.ShopForSelfTest().StartsWith("trading with ", StringComparison.Ordinal) || _mainMenuPanel.ShopArtMode),
                    $"the shop's barter opened on the shop map: {_mainMenu?.ShopNote} '{_mainMenuPanel!.ShopForSelfTest()}'");
                return opened;
            }
            (string Entity, int Price) BuyCheapest()
            {
                var view = _barter!.View();
                var ware = view.Wares.Where(line => line.Quote.Refusal == Arcanum.Simulation.Items.TradeRefusal.None && line.Count == 1 && line.Quote.Price <= view.HeroGold)
                    .OrderBy(line => line.Quote.Price).FirstOrDefault() ?? throw new InvalidOperationException("ARC-UI-038 shop barter smoke: no ware she can pay");
                // The window's Buy button runs this handler.
                BuyFromMerchant(ware.Entity);
                Require(_barter!.View().HeroGold == view.HeroGold - ware.Quote.Price && _barter.View().Hero.Any(line => line.Entity == ware.Entity),
                    $"she bought {ware.Text} for {ware.Quote.Price}: {_barterText.Message}");
                return (ware.Entity, ware.Quote.Price);
            }
            var firstShop = await ShopBarterAsync();
            var firstShopView = _barter!.View();
            var firstBuy = BuyCheapest();
            var firstOwner = firstShop.Owner!;
            await ShopQuantitySmokeAsync();
            await ShopBetQuestionSmokeAsync(firstShop);
            await ShopDollSmokeAsync(firstShop);
            // ARC-UI-069: the shop in the original's look; its Back clicked in the art.
            await ShopArtForSmoke(Require, back: true);
            Require(_mainMenu!.Window == AreaMenuWindow.CharacterEditor && CharacterEditorShown && _mainMenu.Creation!.Kit is null, "the shop's Back returned to the editor");
            Require(!BarterOpen && firstShop.Owner is null && _mainMenu.Creation.Shop is null, "the shop's Back closed the barter and dropped the shop's session");
            await ShopQuantityEscapeSmokeAsync(ShopBarterAsync);
            await PadShopAsync(Require, () => { HandleMainMenuKey(new InputEventKey { Pressed = true, Keycode = Key.Enter }); return ShopBarterAsync(); });
            _editorPanel!.StatMinusForSelfTest(7).EmitSignal(BaseButton.SignalName.Pressed);
            var refundedAfterShop = _editorPanel!._statsView is { UnspentPoints: 3 } && _editorPanel._statsView.Rows[7].Value == 8;
            _editorPanel!.StatPlusForSelfTest(7).EmitSignal(BaseButton.SignalName.Pressed);
            Require(refundedAfterShop && _editorPanel!._statsView is { UnspentPoints: 2 } && _mainMenu!.Creation!.Presses.Count == editorPresses + 2,
                "the willpower bought before the shop was taken back and bought again: " + _editorPanel!.SkillMessageForSelfTest());
            // The last shop trades on Hard under the Original rules, and the game goes on with both.
            var (playerSettings, playerRules) = (_gameSettings, _scene.ChosenRules);
            _gameSettings = playerSettings with { Difficulty = 2 }; _scene.ChosenRules = playerRules.With(RuleMode.Original);
            HandleMainMenuKey(new InputEventKey { Pressed = true, Keycode = Key.Enter });
            Require(_mainMenu!.Window == AreaMenuWindow.Shop && _mainMenu.Creation!.Kit is { } again && again.Items.SequenceEqual(shopKit.Items), "Return opened the shop again");
            var shop = await ShopBarterAsync();
            Require(!ReferenceEquals(shop.Owner, firstOwner) && _barter!.View().HeroGold == shopKit.Gold, "the shop opened anew: the first trade went with its Back");
            RequireHardShop(Require, shop.Owner!, firstShopView, _barter.View());
            await CaptureShopPricesAsync(shop.Owner!);
            var bought = BuyCheapest();
            Require(_barterPanel!.ArtView?.Pc.Any(line => line.Entity == bought.Entity) == true, "the bought ware is on the hero's side of the original look");
            var shopMap = shop.Map;
            var shopOwner = shop.Owner;
            HandleMainMenuKey(new InputEventKey { Pressed = true, Keycode = Key.Enter });
            var made = _areaSession!.QueryHero();
            Require(!MainMenuOpen && !CharacterEditorShown && !ReferenceEquals(beforeAccept, _areaSession) && made is { Race: Arcanum.Simulation.Character.CharacterRace.Elf,
                Gender: Arcanum.Simulation.Character.CharacterGender.Female, Level: 1, UnspentPoints: 2 }
                && made.Stats[(int)Arcanum.Simulation.Character.CharacterStat.Willpower] == 9 && made.Advancement.HitPointPoints == 0
                && made.Advancement.BasicSkills[0] == 1 && made.Advancement.Colleges[0] == 1 && !_areaSession.HeroEditorOpen
                && made.Prototype == AreaStartingHero.GenericPrototype + Arcanum.Data.Characters.PremadeHeroReader.PrototypeOffset
                && _areaSession.QueryHeroBackground() == chosen.Background && _areaSession.QueryHeroBackgroundDescription() == chosen.Description
                && _areaSession.QueryHeroEffects()!.Effects.Count(e => e.Cause == Arcanum.Simulation.Character.EffectCause.Background) == 1
                && _areaSession.QueryGold() == shopKit.Gold - bought.Price && _areaSession.QueryHeroKit().Count == shopKit.Kit.Count, $"Accept started the elf woman: {_quickSaveStatus} {made?.Race} {made?.Gender} bg {_areaSession.QueryHeroBackground()} gold {_areaSession.QueryGold()}");
            // ARC-UI-038: the game goes on with the shop's session: the bought ware is hers and the PC stands on the start map.
            Require(ReferenceEquals(_areaSession, shopOwner) && shop.Owner is null && !BarterOpen && _areaSession.QueryActor().Map.RuntimeMap == CurrentAreaMap && CurrentAreaMap != shopMap.RuntimeMap
                && (_areaSession.QueryMadeItems().Any(item => item.Entity == bought.Entity) || _areaSession.QueryPcInventory().Any(item => item.Entity == bought.Entity)),
                $"the started game is the shop's session with the bought ware on the start map: map {_areaSession.QueryActor().Map.RuntimeMap} shown {CurrentAreaMap}");
            Require(_areaSession.Difficulty == GameDifficulty.Hard && _areaSession.Rules.Mode == RuleMode.Original, $"the game goes on with the shop's settings: {_areaSession.Difficulty} {_areaSession.Rules.Mode}");
            (_gameSettings, _scene.ChosenRules) = (playerSettings, playerRules);
            ApplySessionSettings(_areaSession);
            Require(made!.Portrait == secondPortrait && AreaStartingHero.Name(made) == "Vela", $"the session's portrait and name: {made.Portrait} {AreaStartingHero.Name(made)}");
            for (var i = 0; i < 3; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            GD.Print("ARC-UI-030 native-smoke new character PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Backgrounds = creation.Generic.Backgrounds!.Count, DwarfBackground = dwarfBackground!.Background, Rules = CreationRules().Name,
                chosen.Background, chosen.Description, chosen.Effect, made!.Prototype, Revision = _areaSession.Version.Revision }));
            GD.Print("ARC-UI-034 native-smoke character editor PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Presses = editorPresses, made.UnspentPoints, Willpower = made.Stats[(int)Arcanum.Simulation.Character.CharacterStat.Willpower],
                Skill = made.Advancement.BasicSkills[0], College = made.Advancement.Colleges[0], Learned = learned, Life = _areaSession.QueryHeroLife()?.Status.HitPoints }));
            var armour = _areaSession.QueryEquipment().Worn.FirstOrDefault(worn => worn.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Armor);
            GD.Print("ARC-UI-036 native-smoke opening shop PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                shopKit.Background, shopKit.Gold, Items = string.Join(",", shopKit.Items), Kit = shopKit.Kit.Count, shopKit.Clothes, shopKit.Jacket,
                shopKit.Skipped, Armour = armour?.Entity, Worn = _areaSession.QueryEquipment().Worn.Count, RefundedAfterShop = refundedAfterShop,
                Presses = editorPresses + 2 }));
            GD.Print("ARC-UI-038 native-smoke shop merchant PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                shopMap.Name, shopMap.RuntimeMap, shopMap.Merchant, Container = shop.Barter.Merchant.Container, MerchantGold = firstShopView.MerchantGold,
                Wares = firstShopView.Wares.Count, Created = shop.ContainerRegeneration?.Regeneration?.Created.Count, FirstBuy = firstBuy.Price, Bought = bought.Entity,
                bought.Price, Gold = _areaSession.QueryGold(), Map = _areaSession.QueryActor().Map.RuntimeMap, Worn = _areaSession.QueryEquipment().Worn.Count }));
            GD.Print("ARC-UI-033 native-smoke name and portrait PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Portraits = portraits.GameCount, FirstPortrait = firstPortrait, made.Portrait, NameBytes = made.PlayerName.Length,
                DefaultNameBytes = creation.DefaultName.Length, Refusal = CharacterNameRules.RefusalMessage }));
            // The next save and loads are of this character: its ammunition pile goes through them.
            await BackgroundAmmunitionForSmoke(Require, Choose, texts);
            // ARC-DEV-387: a game saved here, then Last Save before any scene: the save's own map loads and the save into it.
            QuickKey(Key.F7);
            Require(_saveLibraryForSelfTest.AutoSlot.Exists, "F7 saved the game for the last-save check: " + _quickSaveStatus);
            // ARC-UI-3503: the load window's load from the main menu shows the loading line too.
            await ListLoadFromMenuForSmoke(Require, Choose, texts);
            await FailedLoadOverSceneForSmoke(Require, Choose, texts);
            await FailedLoadBeforeSceneForSmoke(Require, Choose, texts);
            await LastSaveBeforeSceneForSmoke(Require, Choose, texts);
        }
        finally
        {
            if (_mainMenu is not null) EndMainMenu("smoke end");
            _saveLibraryForSelfTest = null; _quickKeys.Reset();
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            System.IO.Directory.Delete(directory, recursive: true);
        }
    }
}
