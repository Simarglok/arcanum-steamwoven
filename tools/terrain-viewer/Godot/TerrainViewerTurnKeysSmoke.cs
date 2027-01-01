using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>R6444: with another participant's turn running, every key of the bar filter changes nothing, with and without an open window; A, Escape and O still answer,
    /// and Space, the last, turns the turn-based setting off and with it the round. No frame runs, so the others do not act.</summary>
    private void KeysOnAnothersTurnSmoke(GameSessionOwner session, Action<bool, string> require)
    {
        string State() => $"windows={string.Join(",", _interfaceWindows.Stack.Modes)} fate={_fate.IsOpen} line={_orderLine.IsOpen} menu={MainMenuOpen} "
            + $"toggles={_gameBar.IsOn(AreaBarButton.Spells)},{_gameBar.IsOn(AreaBarButton.Skills)} pane={_spellPane?.Shown} combat={HeroInCombatMode} version={session.Version}";
        Key[] refused = [Key.C, Key.I, Key.L, Key.F, Key.S, Key.R, Key.T, Key.W, Key.M, Key.K, Key.Enter, Key.KpEnter];
        void Refused(string where)
        {
            foreach (var key in refused)
            {
                var before = State();
                InventoryKey(key);
                require(State() == before, $"{key} does nothing on another's turn {where}: {before} -> {State()}");
            }
        }
        require(HeroCombat.AnotherHasTheTurn && !WorldModal && _worldFocused, "another's turn, the world owns the keys");
        Refused("over the world");
        OpenSheet();
        require(SheetOpen, "the sheet opened");
        Refused("over the sheet");
        // F7 saves nothing on another's turn and leaves the inventory open under it (R6914-6).
        EndSheet();
        OpenInventory();
        require(InventoryOpen, "the inventory opened");
        foreach (var where in new[] { "over the inventory", "over the world" })
        {
            var before = State();
            var slot = SaveLibrary.AutoSlot;
            var written = slot.Exists ? System.IO.File.GetLastWriteTimeUtc(slot.Path) : (DateTime?)null;
            _quickSaveStatus = null;
            ClearLevelMessages(); _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
            QuickKey(Key.F7);
            require((slot.Exists ? System.IO.File.GetLastWriteTimeUtc(slot.Path) : null) == written, $"F7 wrote no save on another's turn {where}");
            require(_messageLog.Shown is { Kind: AreaMessageKind.Hover } note && note.Title == SaveMessageTexts().Text(AreaSaveMessages.SaveRefusedInRound), $"F7 says why {where}: {_messageLog.Shown?.Title}");
            require(State() == before && _quickSaveStatus?.StartsWith("F7 save refused", StringComparison.Ordinal) == true, $"F7 does nothing on another's turn {where}: status {_quickSaveStatus ?? "none"} same={State() == before} active={QuickKeysActive}");
            if (InventoryOpen) EndInventory();
        }
        OpenSheet();
        // LB and RB of the pad do as little, and so does View over the world.
        void PadRefused(string screen, Action press)
        {
            _pad.Layers.Follow(screen);
            var before = State();
            press();
            require(State() == before && _pad.Layers.Notice!() is not null, $"the pad's page over {screen} stays and says why: {before} -> {State()}");
        }
        foreach (var button in new[] { PadPageFrame.Before, PadPageFrame.After }) PadRefused(PadPageFrame.ScreenOf(PadTab.Character), () => _pad.Layers.Top.Do(button, null));
        EndSheet();
        PadRefused(PadLayer.World, _pad.Layers.OpenPages!);

        require(!session.QueryHotkeys().Recent[0].IsEmpty, "the hotkey steps before left a latest action");
        var activations = _hotkeyActivations;
        InventoryKey(Key.A);
        require(_hotkeyActivations == activations + 1, "A activates the latest action: " + _hotkeyNotice);
        CancelSpellTargeting(null);
        foreach (var key in new[] { Key.Escape, Key.O })
        {
            InventoryKey(key);
            require(MainMenuOpen, $"{key} opens the menu: {_mainMenuStatus}");
            InventoryKey(key); // the key closes the window it opened; Escape does nothing in the options window
            require(!MainMenuOpen && HeroCombat.AnotherHasTheTurn, $"the menu {key} opened closed");
        }
        var pad = (IViewerPadMenuHost)this;
        pad.PressMenu();
        require(MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.InPlayLimited, $"the pad's Menu button opens the short menu: {_mainMenuStatus}");
        pad.PressMenu();
        require(!MainMenuOpen && HeroCombat.AnotherHasTheTurn, "and closes it");
        var (setting, stored) = (_turnBasedSetting, _gameSettings);
        _turnBasedSetting = true;
        // The round of this smoke started without the combat mode a played round has.
        var combatMode = HeroInCombatMode;
        if (!combatMode) session.SetCombatMode(session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        require(HeroInCombatMode && HeroCombat.AnotherHasTheTurn, "the hero is in combat mode, another has the turn");
        InventoryKey(Key.Space);
        require(!_turnBasedSetting && session.QueryCombatRound() is null, "Space ends the round: " + _turnBasedNotice);
        _turnBasedSetting = setting; SaveGameSettings(stored);
        if (!combatMode) session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
        GD.Print($"ARC-UI-6444 native-smoke bar-keys-other-turn PASS refused={refused.Length}");
    }
}
