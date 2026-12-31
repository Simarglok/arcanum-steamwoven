using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>R6892-1 to R6892-3: while another participant has the turn the six rows of a follower's menu that need no target act at once; Walk and Attack open their cursor, whose press waits for the hero's turn;
    /// the keys F1 to F6 and the typed line stay refused. The stage ends the turns itself, so the others do not act.</summary>
    private async Task PortraitRowsOnAnothersTurnAsync(GameSessionOwner session, AreaMapRuntime map, string follower, Func<Task> openMenu, Func<FollowerMenuItem, Task> press, Func<Task> rightOnPortrait, Action<string, bool, string> fact)
    {
        // The step before left him waiting, and one who waits has no portrait.
        void Follows() { if (session.QueryCompanion(follower).Standing != CompanionStanding.Following) { session.ForceJoinParty(session.Version, follower); BindAreaCompanions(); } }
        Follows();
        var world = AreaCombatWorldNow();
        if (session.QueryCombatRound() is not null || session.StartCombatRound(session.Version, world).Disposition != GameSessionDisposition.Changed)
        {
            fact("a round starts for the rows on another's turn", false, "no round");
            return;
        }
        bool Turn(bool hero)
        {
            for (var i = 0; i < 64 && session.QueryCombatRound() is { } round && round.Actor.IsHero != hero; i++) session.EndCombatTurn(session.Version, round.Actor, world);
            return session.QueryCombatRound() is { } now && now.Actor.IsHero == hero && AnotherHasTheTurnForSmoke == !hero;
        }
        string Seen() => $"actor {session.QueryCombatRound()?.Actor} notice '{_companionNotice}' stack {string.Join(",", _interfaceWindows.Stack.Modes)}";
        async Task Row(FollowerMenuItem item)
        {
            // The strip follows a window that closed or a group bound anew at the next frame.
            RefreshFollowerPortraits();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            _companionNotice = null;
            var hero = session.QueryCombatRound() is { Actor.IsHero: true } && HeroInCombatMode && !TargetCursorOpen;
            await openMenu();
            // R6917-4: the release that opens the menu on the hero's turn reaches the game view, which leaves combat mode, and the round ends with it. The steps go on in a new one.
            if (hero)
            {
                fact($"a right click on the portrait opens the menu of {item} and leaves combat mode, and nobody turns", _followerPortraits!.MenuShown && !HeroInCombatMode && !HeroTurning, Seen());
                if (session.QueryCombatRound() is null) session.StartCombatRound(session.Version, world);
                Turn(hero: true);
                RefreshFollowerPortraits();
                if (!_followerPortraits.MenuShown) await openMenu();
            }
            await press(item);
        }
        void Fact(string name, bool holds) => fact("another's turn: " + name, holds && AnotherHasTheTurnForSmoke, Seen());
        bool Told(CompanionOrderEffect effect) => _companionNotice?.StartsWith("portrait: ", StringComparison.Ordinal) == true && _companionNotice.Contains(effect.ToString(), StringComparison.Ordinal);
        try
        {
            fact("another's turn came", Turn(hero: false), Seen());
            var spread = session.QueryCompanion(follower).SpreadOut;
            await Row(FollowerMenuItem.SpreadOut); Fact("Spread Out acts", session.QueryCompanion(follower).SpreadOut);
            await Row(FollowerMenuItem.StayClose); Fact("Stay Close acts", !session.QueryCompanion(follower).SpreadOut);
            if (spread) session.SetSpreadOut(session.Version, follower, true);
            await Row(FollowerMenuItem.BackOff); Fact("Back Off acts", Told(CompanionOrderEffect.Stopped));
            await Row(FollowerMenuItem.CharacterSheet); Fact("Character Sheet opens", SheetOpen && _sheetNpc?.Entity == follower);
            if (SheetOpen) CloseWindowMode(InterfaceMode.Character);
            if (((IViewerPadCompanionsHost)this).FollowerMenuFacts(follower).CanOpenInventory)
            {
                await Row(FollowerMenuItem.Inventory);
                TakeDialogBarter();
                Fact("Inventory opens", BarterOpen && _barter!.Merchant.Entity == follower);
                if (BarterOpen) EndBarter();
            }
            else fact("another's turn: Inventory", true, "NOT TESTED, greyed for this follower");

            // R6892-4: with the item mode open a row acts and leaves it; Walk closes it and opens its own.
            if (OpenTargetMode(InterfaceMode.ItemTarget, _ => _lockpickArmed = null)) _lockpickArmed = "smoke:lockpicks";
            await Row(FollowerMenuItem.StayClose); Fact("a row acts beside an item cursor", Told(CompanionOrderEffect.SpreadCleared) && TargetModeOpen(InterfaceMode.ItemTarget) && TargetsMatchStack);
            await Row(FollowerMenuItem.Walk); Fact("Walk replaces the item cursor", _lockpickArmed is null && !TargetModeOpen(InterfaceMode.ItemTarget) && _pendingOrder == (follower, CompanionOrderType.WalkHere) && TargetsMatchStack);
            CancelPendingOrder("the smoke goes on");

            foreach (var key in new[] { Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.Enter })
            {
                var (before, was) = (session.Version, session.QueryCompanion(follower));
                _companionNotice = null;
                InventoryKey(key);
                Fact($"{key} does nothing", session.Version == before && session.QueryCompanion(follower) == was && _pendingOrder is null && !_orderLine.IsOpen
                    && (key == Key.Enter || _companionNotice?.StartsWith($"{key} ignored", StringComparison.Ordinal) == true));
            }

            var centre = AreaCellPicking.Center(((AreaGridSession)_worldActor.Session!).State.CommittedCell);
            var place = _canvas!.GetGlobalTransformWithCanvas() * new Vector2((float)centre.X, (float)centre.Y);
            void RightClick() => SmokeRightClick(place);
            // R6906-1: on the hero's turn the right release closes the cursor and does nothing else: no order, no end of combat mode.
            void Closes(string cursor, Func<bool> closed)
            {
                for (var frame = 0; frame < 20 && !WorldClickInputOpen; frame++) AreaSmokeFrame();
                session.SetCombatMode(session.Version, SessionCombatant.Hero, true, new());
                var (before, ready) = (session.Version, HeroInCombatMode);
                RightClick();
                fact($"a right click closes {cursor} and does nothing else", ready && HeroInCombatMode && session.Version == before && closed() && TargetsMatchStack, $"ready {ready}/{HeroInCombatMode} {Seen()}");
            }
            foreach (var (item, type, effect) in new[] { (FollowerMenuItem.Walk, CompanionOrderType.WalkHere, CompanionOrderEffect.WalkRequested), (FollowerMenuItem.Attack, CompanionOrderType.Attack, CompanionOrderEffect.NoTarget) })
            {
                // The windows closed the world's gate; it opens in neutral frames, which run on the hero's turn, where nobody else acts.
                Turn(hero: true);
                for (var frame = 0; frame < 20 && !WorldClickInputOpen; frame++) AreaSmokeFrame();
                fact($"the world takes a press before {item}", WorldClickInputOpen, Seen());
                Turn(hero: false);
                await Row(item);
                Fact($"{item} opens the target cursor", _pendingOrder == (follower, type) && TargetModeOpen(InterfaceMode.FollowerOrder));
                InventoryKey(Key.F4);
                Fact($"a key leaves the cursor of {item} open", _pendingOrder == (follower, type) && TargetModeOpen(InterfaceMode.FollowerOrder) && _companionNotice?.StartsWith("F4 ignored", StringComparison.Ordinal) == true);
                RightClick();
                Fact($"a right click leaves the cursor of {item} open", _pendingOrder == (follower, type) && TargetModeOpen(InterfaceMode.FollowerOrder));
                AreaSmokeClick(place);
                Fact($"the press for {item} waits", _worldRouteClick?.Contains("another participant's turn", StringComparison.Ordinal) == true && _pendingOrder == (follower, type) && TargetModeOpen(InterfaceMode.FollowerOrder));
                await rightOnPortrait();
                var menu = _followerPortraits!.MenuShown;
                var came = Turn(hero: true);
                // The release that closes the open menu does not reach the game view.
                await rightOnPortrait();
                fact($"a right click on the portrait that closes the menu leaves the cursor of {item}", menu && !_followerPortraits.MenuShown && _pendingOrder == (follower, type), $"menu {menu} {Seen()}");
                fact($"the cursor of {item} is still open when the hero's turn comes", came && _pendingOrder == (follower, type) && TargetModeOpen(InterfaceMode.FollowerOrder), Seen());
                InventoryKey(Key.J);
                fact($"a key that opens nothing leaves the cursor of {item} open on the hero's turn", _pendingOrder == (follower, type) && TargetModeOpen(InterfaceMode.FollowerOrder), Seen());
                Closes($"the cursor of {item}", () => _pendingOrder is null && !TargetModeOpen(InterfaceMode.FollowerOrder) && _companionNotice?.Contains("cancelled: right click", StringComparison.Ordinal) == true);
                await Row(item);
                await rightOnPortrait();
                fact($"a right click on the portrait closes the cursor of {item} and opens the menu", _pendingOrder is null && TargetsMatchStack && _followerPortraits!.MenuShown, Seen());
                _followerPortraits!.CloseMenu();
                await Row(item);
                for (var frame = 0; frame < 20 && !WorldClickInputOpen; frame++) AreaSmokeFrame();
                _companionNotice = null;
                AreaSmokeClick(place);
                fact($"and the press gives {item}", _pendingOrder is null && !TargetModeOpen(InterfaceMode.FollowerOrder) && Told(effect), Seen());
            }

            // R6906-2: the armed pick pocket, the same two ways.
            Turn(hero: false);
            Fact("the pick pocket's cursor opens", OpenTargetMode(InterfaceMode.SkillTarget) && PickPocketArmed);
            RightClick(); Fact("a right click leaves the pick pocket's cursor open", PickPocketArmed);
            Turn(hero: true);
            Closes("the pick pocket's cursor", () => !PickPocketArmed && !TargetModeOpen(InterfaceMode.SkillTarget));

            // R6910-1, R6910-2: the cursors of the lockpicks, of disarm traps and of a spell. Each is opened on the hero's turn and stays open while another has it.
            var spell = SpellCasterNow() is null || _spellRecords is not { } records ? -1
                : Array.FindIndex(records, r => r.Data.Enabled && r.Areas.Length > 0 && !SpellUiRules.TargetsInventory(r.Areas[0].Targets) && (r.Areas[0].Targets & SpellUiRules.TileBit) != 0);
            foreach (var (cursor, mode, open, armed) in new (string, InterfaceMode, Action, Func<bool>)[]
            {
                ("the lockpicks' cursor", InterfaceMode.ItemTarget, () => { if (OpenTargetMode(InterfaceMode.ItemTarget, _ => _lockpickArmed = null)) _lockpickArmed = "smoke:lockpicks"; }, () => _lockpickArmed is not null),
                ("the cursor of disarm traps", InterfaceMode.SkillTarget, () => ActivateHotkey(HotkeyEntry.ForSkill(SkillBarButton.DisarmTraps), "smoke"), () => DisarmArmed),
                ("a spell's cursor", InterfaceMode.SpellTarget, () => ActivateSpell(spell, null, alt: false, shift: false), () => _spellTargeting is not null),
            })
            {
                bool Open() => armed() && TargetModeOpen(mode) && TargetsMatchStack;
                Turn(hero: true);
                for (var frame = 0; frame < 20 && !WorldClickInputOpen; frame++) AreaSmokeFrame();
                open();
                fact($"{cursor} opens", Open(), $"{Seen()} spell {spell} '{_spellNotice}' '{_hotkeyNotice}'");
                Turn(hero: false);
                RightClick(); Fact($"a right click leaves {cursor} open", Open());
                Turn(hero: true);
                foreach (var key in new[] { Key.J, Key.F4, Key.Home })
                {
                    var before = session.Version;
                    InventoryKey(key);
                    fact($"{key} leaves {cursor} open", Open() && (mode != InterfaceMode.ItemTarget || session.Version == before), Seen());
                }
                Closes(cursor, () => !armed() && !TargetModeOpen(mode));
                open();
                // The pad's layers follow the screen at the next frames, with the mouse in hand too.
                for (var frame = 0; frame < 5; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var opened = Open() && !_pad.Plays && _pad.Layers.Top is PadChoicePage;
                foreach (var _ in new[] { 0, 1 }) ActivateHotkey(HotkeyEntry.ForSkill(SkillBarButton.Prowling), "smoke");
                fact($"prowling from the number row closes {cursor}", opened && !armed() && !TargetModeOpen(mode) && TargetsMatchStack, $"opened {opened} page {_pad.Layers.Top?.GetType().Name} pad {_pad.Plays} {Seen()} '{_hotkeyNotice}'");
            }

            await RightClickOnBarAsync(session, map, Turn, fact);

            Turn(hero: false);
            await Row(FollowerMenuItem.Wait); Fact("Wait acts", session.QueryCompanion(follower).Standing == CompanionStanding.Waiting);
        }
        finally
        {
            CancelPendingOrder("the smoke ended");
            if (PickPocketArmed) CancelPickPocket("the smoke ended");
            CancelTargetModes("the smoke ended");
            if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version);
            session.SetCombatMode(session.Version, SessionCombatant.Hero, false, new());
            Follows();
            for (var frame = 0; frame < 40; frame++) AreaSmokeFrame();
        }
    }

    /// <summary>A right click over the world, press and release.</summary>
    private void SmokeRightClick(Vector2 at)
    {
        foreach (var down in new[] { true, false }) _UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = down, Position = at, GlobalPosition = at });
    }

    private bool AnotherHasTheTurnForSmoke => HeroCombat.AnotherHasTheTurn;
}
