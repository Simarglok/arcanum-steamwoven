using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The companions and their orders by the pad, in both rule modes and with HD on and off: the row of all as the portraits have it, each order with the state it leaves, the choice of a target for everyone and for one, the windows, who is too far to hear, the way
    /// over LT, the menu of a target and an order in the hero's turn of a round. ARC_PAD_ORDERS_CAPTURE=PREFIX (with a window) saves pictures at 1920 x 1080 and 1280 x 800, with HD on and off.
    /// </summary>
    private async Task PadOrdersAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> shift)
    {
        var (session, layers, settings, rules) = (_areaSession!, _pad.Layers, _gameSettings, _areaSession!.Rules.Mode);
        if (_worldActor.Session is not AreaGridSession grid || _readyArea is not { } area) { require(false, "a map to stand on"); return; }
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var home = grid.State.CommittedCell;
        var joined = PadCompanions();
        require(joined.Count > 0, "somebody joins the hero");
        var one = joined[0].Entity;
        AreaCompanion Body() => _areaCompanions!.Companions.Single(companion => companion.Entity == one);
        CompanionStanding Standing() => session.QueryCompanion(one).Standing;
        bool Opened() => layers.Top is PadCompanionsPage && _pad.Canvas is { Visible: true };
        PadElement The(string id) => layers.Top.Elements().Single(element => element.Id == id);
        string All() => $"{StackText()} {layers.Top.GetType().Name} {layers.Focus} | " + string.Join(" | ", layers.Top.Elements().Where(element => element.Text.Length > 0).Select(element => $"{(element.Grey ? "-" : "")}{element.Text}: {element.Detail}")) + " | " + _companionNotice;
        void Place(CellCoord near) { AreaSmokePlace(map, AreaSmokeStandable(map, near, 2)); ResetAreaRoofs(); PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1); }
        // The page with this one chosen and the focus on the order, by the pad alone.
        async Task Go(string? who, string order)
        {
            // On the page of the turn the D-pad down alone aims.
            if (layers.Top is PadTurnPage) await PadTriggerAsync(JoyAxis.TriggerLeft, frames);
            await press(JoyButton.DpadDown);
            require(Opened() && layers.Focus == PadCompanionsPage.First, "the D-pad down opens the companions: " + All());
            var page = (PadCompanionsPage)layers.Top;
            // frames: one press for each companion at most
            for (var i = 0; i < 12 && page.Who != who; i++) await press(JoyButton.DpadRight);
            // frames: one press for each order at most
            for (var i = 0; i < 12 && layers.Focus != order; i++) await press(JoyButton.DpadDown);
            require(page.Who == who && layers.Focus == order, $"the D-pad goes to {order} of {who ?? "everyone"}: {All()}");
        }
        async Task Order(string? who, string order) { await Go(who, order); require(!The(order).Grey, $"{order} of {who ?? "everyone"} can be given: {All()}"); await press(JoyButton.A); }
        try
        {
            foreach (var (mode, hd) in new[] { (RuleMode.Steamwoven, true), (RuleMode.Original, false) })
            {
                var look = $"{mode}, {(hd ? "HD" : "original look")}";
                session.SelectRules(mode); _gameSettings = settings with { HdInterface = hd }; SyncInterfaceHd();
                Place(Body().Grid.State.CommittedCell); await frames(2);

                await press(JoyButton.DpadDown);
                require(Opened() && _pad.PadPauseHeld, $"{look}: the companions stand there and the world stands still: {All()}");
                var names = layers.Top.Elements().Where(element => element.Id.StartsWith("who ", StringComparison.Ordinal) && element.Id.EndsWith(" name", StringComparison.Ordinal)).Select(element => element.Text).ToArray();
                string[] party = ["Everyone", .. session.QueryParty().Followers.Select(follower => CompanionName(_areaCompanions!.Companions.Single(companion => companion.Entity == follower.Entity)))];
                require(names.SequenceEqual(party.Take(PadCompanionsPage.Most)), $"{look}: everyone and then the companions in the order of the game: {string.Join(", ", names)} / {string.Join(", ", party)}");
                require(CompanionLife(Body()) is not { } life || layers.Top.Elements().Any(element => element.Detail == $"{life.Health} of {life.MaxHealth}") && layers.Top.Elements().Any(element => element.Detail == $"{life.Fatigue} of {life.MaxFatigue}"), $"{look}: with health and fatigue: {All()}");
                require(layers.Top.Elements().Any(element => element.Id == "Follow") == (mode == RuleMode.Steamwoven), $"{look}: the order to follow is one of the Steamwoven rules: {All()}");
                foreach (var alone in new[] { FollowerMenuItem.Wait, FollowerMenuItem.Inventory, FollowerMenuItem.CharacterSheet }) require(The(alone.ToString()) is { Grey: true, Detail: "choose one" }, $"{look}: {alone} is for one: {All()}");
                var cut = _pad.Canvas!.Marks.Where(mark => mark.Text.EndsWith('…')).Select(mark => mark.Text).ToArray();
                require(cut.Length == 0, $"{look}: no text is cut: {string.Join(" / ", cut)}");
                await shift();
                require(!Opened() && !AnyWindowOpen, $"{look}: with a key in hand it goes: {All()}");
                await press(JoyButton.LeftStick);

                // What everyone does at once is what the keys order.
                await Order(null, nameof(FollowerMenuItem.SpreadOut));
                require(PadWorldShown() && session.QueryCompanion(one).SpreadOut && layers.Notice!() == "Everyone: " + PortraitOrderText(FollowerMenuItem.SpreadOut), $"{look}: they spread out: '{layers.Notice!()}' {All()}");
                await Order(null, nameof(FollowerMenuItem.StayClose));
                require(!session.QueryCompanion(one).SpreadOut, $"{look}: and stay close again: {All()}");
                await Order(null, nameof(FollowerMenuItem.BackOff));
                require(PadWorldShown() && _companionNotice?.StartsWith("everyone: ", StringComparison.Ordinal) == true && _companionNotice.Contains($"{one} BackOff -> {CompanionOrderEffect.Stopped}", StringComparison.Ordinal), $"{look}: and back off: '{_companionNotice}' {All()}");

                // Walk and attack ask for their target, for everyone and for one; B orders nothing.
                foreach (var who in new[] { null, one })
                {
                    var (called, source) = (who is null ? "Everyone" : ((IFollowerSkillsPort)this).NameOf(one), who is null ? "everyone: " : "portrait: ");
                    await Order(who, nameof(FollowerMenuItem.Attack)); await frames(2);
                    require(layers.Top is PadChoicePage && _pendingOrder == (who, CompanionOrderType.Attack) && _pad._choice.View is { } view && view.Title == called, $"{look}: the attack of {called} asks for its target: {_pad._choice.View?.Title} {All()}");
                    await press(JoyButton.B);
                    require(PadWorldShown() && _pendingOrder is null, $"{look}: B leaves the choice: {All()}");
                    _companionNotice = null;
                    await Order(who, nameof(FollowerMenuItem.Walk)); await frames(2);
                    require(layers.Top is PadChoicePage && _pad._choice.OpenForSelfTest?.For == PadChoiceFor.Walk && !_pad._choice.AimForSelfTest.None, $"{look}: the walk of {called} asks for a place: {All()}");
                    await press(JoyButton.DpadUp); await press(JoyButton.A);
                    require(PadWorldShown() && _pendingOrder is null && _companionNotice?.StartsWith(source, StringComparison.Ordinal) == true && _companionNotice.Contains(nameof(CompanionOrderEffect.WalkRequested), StringComparison.Ordinal), $"{look}: A sends {called} there: {All()}");
                }

                // One who waits leaves the row; the Steamwoven order to follow brings them back, else only a talk does.
                Place(Body().Grid.State.CommittedCell); await frames(2);
                await Order(one, nameof(FollowerMenuItem.Wait));
                require(Standing() == CompanionStanding.Waiting, $"{look}: this one waits: {Standing()} {All()}");
                require(_pad.Companions.Companions.All(other => other.Entity != one) && _pad.Companions.Waiting == (mode == RuleMode.Steamwoven ? 1 : 0), $"{look}: and is not in the row any more: {_pad.Companions.Waiting}");
                if (mode == RuleMode.Steamwoven) await Order(null, "Follow");
                else { session.ForceJoinParty(session.Version, one); BindAreaCompanions(); await frames(2); }
                require(Standing() == CompanionStanding.Following, $"{look}: and follows again: {Standing()} {All()}");

                // The two windows; B leads back into the world.
                await Order(one, nameof(FollowerMenuItem.Inventory)); await frames(3);
                require(BarterOpen && _barter!.Merchant.Entity == one && layers.Top is PadExchangePage, $"{look}: the belongings open: {All()}");
                await press(JoyButton.B);
                require(PadWorldShown(), $"{look}: B leaves them: {All()}");
                await Order(one, nameof(FollowerMenuItem.CharacterSheet)); await frames(3);
                require(WindowOpen(InterfaceMode.Character) && _sheetNpc?.Entity == one && layers.Top is PadCharacterPage && _pad.Canvas is { Visible: true }, $"{look}: his sheet opens on the page of the pad: {All()}");
                await press(JoyButton.B); await frames(2);
                require(PadWorldShown(), $"{look}: B leaves it: {All()}");

                // The way with LT, which the turn of a round needs.
                await PadTriggerAsync(JoyAxis.TriggerLeft, frames);
                require(layers.Top is PadSlotsPage, $"{look}: LT brings the slots: {All()}");
                await press(JoyButton.DpadDown);
                require(Opened(), $"{look}: and down the companions: {All()}");
                await press(JoyButton.B);
                require(PadWorldShown(), $"{look}: B leads into the world: {All()}");
            }

            session.SelectRules(RuleMode.Steamwoven); await frames(2);
            await PadOrdersNearAndFarAsync(require, frames, press, one, Body, Place, Go, The, All);
            await PadOrdersAttackAsync(require, frames, press, one, Body, Order, All);
            await PadOrdersInRoundAsync(require, frames, press, one, Body, Order, All);
            if (System.Environment.GetEnvironmentVariable("ARC_PAD_ORDERS_CAPTURE") is { Length: > 0 } prefix) await PadOrderCapturesAsync(prefix, require, frames, press, one, Body, Place, Go);
            GD.Print($"pad orders: companions={joined.Count}");
        }
        finally
        {
            _gameSettings = settings; session.SelectRules(rules); SyncInterfaceHd();
            layers.Close(PadCompanionsPage.Id); CancelPendingOrder("the stage goes on");
            PadCompanionsLeave(joined);
            Place(home); await frames(2);
        }
    }

    private string PortraitOrderText(FollowerMenuItem item) => ((IViewerPadCompanionsHost)this).FollowerMenuTexts.Text(item)!;

    // The menu of the target leads to the orders of this one; from afar they stand there as out of hearing and nothing can be ordered but the windows.
    private async Task PadOrdersNearAndFarAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, string one, Func<AreaCompanion> body, Action<CellCoord> place, Func<string?, string, Task> go, Func<string, PadElement> the, Func<string> all)
    {
        var (layers, world, at) = (_pad.Layers, _pad._world, body().Grid.State.CommittedCell);
        place(at); await frames(2);
        // frames: one press for each thing near at most
        for (var i = 0; i < 40 && world.Target?.Key != body().Key && world.HasOthers; i++) await press(JoyButton.DpadRight);
        require(world.Target?.Key == body().Key, $"the companion is the target: {world.Target?.Name} {world.WhyForSelfTest(body().Key)}");
        world.OpenMenu(true); await frames(2);
        require(world.Entries.Any(entry => entry.Order == PadTargetOrder.Orders), "his menu has the orders: " + string.Join(", ", world.Entries.Select(entry => entry.Order)));
        world.Focus(PadTargetOrder.Orders); await frames(2); await press(JoyButton.A);
        require(layers.Top is PadCompanionsPage { Who: { } who } && who == one, "they open with him chosen: " + all());
        await press(JoyButton.B);
        require(PadWorldShown(), "B leads into the world: " + all());

        var far = new[] { (14, 0), (-14, 0), (0, 14), (0, -14), (14, 14), (-14, -14), (14, -14), (-14, 14) }.Any(by =>
        {
            try { place(new(at.X + by.Item1, at.Y + by.Item2)); } catch (InvalidOperationException) { return false; }
            return FollowDistanceRules.Distance(body().Grid.State.CommittedCell, ((AreaGridSession)_worldActor.Session!).State.CommittedCell) > CompanionOrderRules.Reach;
        });
        require(far, "a place out of hearing"); await frames(2);
        await go(one, nameof(FollowerMenuItem.StayClose));
        require(the(nameof(FollowerMenuItem.StayClose)) is { Grey: true, Detail: PadCompanionsPage.TooFar } && !the(nameof(FollowerMenuItem.CharacterSheet)).Grey
            && layers.Top.Elements().Any(element => element.Id.EndsWith(" name", StringComparison.Ordinal) && element.Marked && element.Detail.Contains(PadCompanionsPage.TooFar, StringComparison.Ordinal)), "from afar he does not hear: " + all());
        _companionNotice = null; await press(JoyButton.A);
        require(layers.Top is PadCompanionsPage && _companionNotice is null, "A orders nothing then: " + all());
        await press(JoyButton.B);
        place(at); await frames(2);
    }

    // The attack order carries who was chosen. The chosen one is a companion: the game refuses that one and nobody is hurt, while an order that lost its target would answer NoTarget.
    private async Task PadOrdersAttackAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, string one, Func<AreaCompanion> body, Func<string?, string, Task> order, Func<string> all)
    {
        var (ai, choice) = (_aiForSmoke, _pad._choice);
        _aiForSmoke = true;
        try
        {
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await frames(1);
            foreach (var who in new[] { null, one })
            {
                await order(who, nameof(FollowerMenuItem.Attack)); await frames(2);
                // frames: one press for each thing near at most
                for (var i = 0; i < 40 && choice.AimForSelfTest.Thing?.Key != body().Key; i++) await press(JoyButton.DpadRight);
                require(_pad.Layers.Top is PadChoicePage && choice.AimForSelfTest.Thing?.Key == body().Key, $"the companion can be chosen: {string.Join(", ", choice.ThingsForSelfTest.Select(thing => thing.Name))} {all()}");
                _companionNotice = null; await press(JoyButton.A);
                require(PadWorldShown() && _pendingOrder is null && _companionNotice?.StartsWith(who is null ? "everyone: " : "portrait: ", StringComparison.Ordinal) == true && _companionNotice.Contains($"{one} Attack -> {CompanionOrderEffect.PartyTarget}", StringComparison.Ordinal),
                    $"the attack of {who ?? "everyone"} knows its target: '{_companionNotice}' {all()}");
            }
        }
        finally { CancelPendingOrder("the stage goes on"); _aiForSmoke = ai; await frames(2); }
    }

    // An order in the hero's own turn, on the page of the turn, leaves him his points and his turn; there is none in another's. B ends the round, and the companion follows on.
    private async Task PadOrdersInRoundAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, string one, Func<AreaCompanion> body, Func<string?, string, Task> order, Func<string> all)
    {
        var (session, turns, ai, takes) = (_areaSession!, _turnBasedSetting, _aiForSmoke, _smokeTakesScriptedConversations);
        _turnBasedSetting = _aiForSmoke = true;
        // Nobody fights, so the first talk Virgil's heartbeat asks for in his turn may open and end the round (ledger R6734-4); the stage's own talk left such talks allowed, here they are held.
        _smokeTakesScriptedConversations = false;
        try
        {
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await frames(1);
            ToggleCombatMode();
            var host = 29_500_000L;
            bool Heros() => session.QueryCombatRound() is { Actor.IsHero: true } && _worldGate.IsOpen;
            bool Another() => session.QueryCombatRound() is { Actor.IsHero: false };
            void Step()
            {
                if (session.QueryRealStep(SessionRealStep.TurnBasedStep) is not null) TickAreaClock(host += 50);
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .1, true, SimulationTime.At(++_areaSmokeTime));
            }
            // frames: the turns before the hero's own, each step on the stage's own clock
            for (var i = 0; i < 120 && !Heros(); i++) Step();
            require(Heros(), $"the hero's turn: {session.QueryCombatRound()?.Actor}");
            await frames(8);
            var (layers, turn, world) = (_pad.Layers, _pad.Turn, _pad._world);
            var (points, starts) = (session.QueryCombatRound()!.ActionPoints, session.QueryCombatSubturnStarts());
            bool Kept() => Heros() && session.QueryCombatRound()!.ActionPoints == points && session.QueryCombatSubturnStarts() == starts;
            require(layers.Top is PadTurnPage, "the page of the turn: " + all());
            await press(JoyButton.DpadDown);
            require(layers.Top is PadTurnPage, "the D-pad down alone opens nothing there: " + all());
            // The marker goes to him, and his menu leads to his orders.
            var hero = ActorCell()!.Value;
            require(world.Things.Any(thing => thing.Key == body().Key), "he is in view: " + all());
            var goal = world.Things.First(thing => thing.Key == body().Key).Cell;
            // frames: one step for each cell to him at most
            for (var i = 0; i < 12 && world.Target?.Key != body().Key; i++)
            {
                var from = world.Meant?.Thing.Cell ?? turn.Choice.Marker ?? hero;
                turn.MoveMarker(Enum.GetValues<NeighborDirection>().Single(to => PadTarget.Vector(to) == (Math.Sign(goal.X - from.X), Math.Sign(goal.Y - from.Y))));
                await frames(2);
            }
            require(world.Target?.Key == body().Key, $"the marker means him: {world.Target?.Name}, marker {turn.Choice.Marker}, he at {goal} {all()}");
            world.OpenMenu(true); await frames(2);
            require(world.Entries.Any(entry => entry is { Order: PadTargetOrder.Orders, Grey: false }), "his menu has the orders in the turn too: " + string.Join(", ", world.Entries.Select(entry => $"{entry.Order} {entry.Detail}")));
            world.Focus(PadTargetOrder.Orders); await frames(2); await press(JoyButton.A);
            require(layers.Top is PadCompanionsPage { Who: { } who } && who == one, "they open with him chosen: " + all());
            await press(JoyButton.B); await press(JoyButton.B);
            require(layers.Top is PadTurnPage && Kept(), "B leads back into the turn: " + all());
            await order(one, nameof(FollowerMenuItem.SpreadOut));
            require(session.QueryCompanion(one).SpreadOut && Kept(), "an order works in the hero's turn: " + all());
            await order(null, nameof(FollowerMenuItem.StayClose));
            require(!session.QueryCompanion(one).SpreadOut && Kept() && layers.Top is PadTurnPage, "and one to everyone: " + all());
            // The choice of a place lies over the turn and leaves it as it was.
            _companionNotice = null;
            await order(one, nameof(FollowerMenuItem.Walk)); await frames(2);
            require(layers.Top is PadChoicePage, "the walk asks for a place in the turn too: " + all());
            await press(JoyButton.DpadUp); await press(JoyButton.A);
            require(layers.Top is PadTurnPage && Kept() && _companionNotice?.Contains(nameof(CompanionOrderEffect.WalkRequested), StringComparison.Ordinal) == true, $"A sends him there and the turn goes on: '{_companionNotice}' {all()}");
            HeroCombat.EndSubturn();
            for (var i = 0; i < 40 && !Another(); i++) Step();
            require(Another(), "the companion has a turn too: " + all());
            await frames(1); _pad.OpenCompanions(one);
            PadElement[] Listed() => [.. _pad.Layers.Top.Elements().Where(element => element.List == "orders")];
            if (System.Environment.GetEnvironmentVariable("ARC_PAD_ORDERS_CAPTURE") is { Length: > 0 } prefix)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = GetViewport().GetTexture().GetImage();
                var path = System.IO.Path.GetFullPath(prefix + "-anothers-turn.png");
                require(image.SavePng(path) == Error.Ok, "saved " + path);
            }
            require(Another() && _pad.Layers.Top is PadCompanionsPage && Listed().Length == 8 && Listed().All(element => element.Detail != "not your turn") && Listed().Any(element => !element.Grey), "in another's turn one companion takes orders, as in the menu of the portrait: " + all());
            _pad.Layers.Close(PadCompanionsPage.Id); _pad.OpenCompanions(null);
            require(Another() && _pad.Layers.Top is PadCompanionsPage && Listed().Length > 0 && Listed().All(element => element.Grey) && Listed().Any(element => element.Detail == "not your turn"), "and everyone does not, as the keys: " + all());
            _pad.Layers.Close(PadCompanionsPage.Id);
            // frames: the turns before the hero's own, each step on the stage's own clock
            for (var i = 0; i < 120 && !Heros(); i++) Step();
            string Turn() => $"actor {session.QueryCombatRound()?.Actor}, acts {turn.Acts}, view {turn.View is not null}, at hero {turn.View?.AtHero}, may leave {((IViewerPadTurnPort)this).MayLeaveCombat}, target {world.Target?.Name}, prompts {string.Join(", ", layers.Prompts(GlyphFamily.Xbox).Select(prompt => prompt.Line))} ";
            require(Heros(), "the turn comes back to the hero: " + Turn());
            // A press that means nothing here takes the stage's clock past the time in which an early one does not count.
            await press(JoyButton.DpadDown);
            require(layers.Prompts(GlyphFamily.Xbox).Any(prompt => prompt.Line == "B " + PadWorldPage.Away), "nobody fights, so B puts the weapon away: " + Turn() + all());
            await press(JoyButton.B);
            require(!HeroInCombatMode && session.QueryCombatRound() is null && PadWorldShown() && session.QueryCompanion(one).Standing == CompanionStanding.Following, "the round is over and he follows: " + all());
        }
        finally { if (HeroInCombatMode) ToggleCombatMode(); session.EndCombatRound(session.Version); (_turnBasedSetting, _aiForSmoke, _smokeTakesScriptedConversations) = (turns, ai, takes); await frames(2); }
    }

    private async Task PadOrderCapturesAsync(string prefix, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, string one, Func<AreaCompanion> body, Action<CellCoord> place, Func<string?, string, Task> go)
    {
        var (settings, window, suspended, hud) = (_gameSettings, GetWindow(), SteamwovenHud.Suspended, _hud?.Visible ?? false);
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        if (_hud is not null) _hud.Visible = false;
        try
        {
            foreach (var (size, hd) in new[] { new Vector2I(1920, 1080), new Vector2I(1280, 800) }.SelectMany(size => new[] { (size, true), (size, false) }))
            {
                await HdScreenAsync(_gameBarPanel!, frames, require, size, HdScreen.Full);
                // With the pad the game keeps the whole window without HD too.
                if (!hd) { _gameSettings = _gameSettings with { HdInterface = false }; SyncInterfaceHd(); await frames(4); }
                place(body().Grid.State.CommittedCell); await frames(4);
                async Task Save(string part)
                {
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = GetViewport().GetTexture().GetImage();
                    var path = System.IO.Path.GetFullPath($"{prefix}-{size.X}x{size.Y}-{(hd ? "hd" : "original")}-{part}.png");
                    require(image.SavePng(path) == Error.Ok, "saved " + path);
                    GD.Print("pad orders capture " + path);
                }
                await Save("world");
                await go(null, nameof(FollowerMenuItem.StayClose)); await Save("everyone"); await press(JoyButton.B);
                await go(one, nameof(FollowerMenuItem.Attack)); await Save("one"); await press(JoyButton.B);
                await go(null, nameof(FollowerMenuItem.Walk)); await press(JoyButton.A); await frames(3); await press(JoyButton.DpadUp); await Save("walk"); await press(JoyButton.B);
                await PadTriggerAsync(JoyAxis.TriggerLeft, frames); await Save("slots"); await press(JoyButton.B);
            }
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hud;
            await RestoreHdScreenAsync(_gameBarPanel!, frames, settings, suspended, mode, aspect, content, factor);
        }
    }
}
