using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Party;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-2305 (ledger BM5): the typed order line, a part of the "companion-click" stage (it needs the joined companion the stage already has): Enter opens bar mode 7 with the Legacy
    // art and an empty text, typed characters edit it (Backspace), Enter sends "name wait" to the follower he names and closes the line, an empty Enter closes it and sends nothing, and
    // Escape opens the menu, which closes the line. Every fact is added to the stage's list.
    private async Task OrderLineSmokePartAsync(string follower, string name, Action<string, bool, string> fact)
    {
        if (ConversationOpen || WorldModal) { fact("the order line smoke part ran", false, $"a window is up (talk {ConversationOpen}, modal {WorldModal})"); return; }
        // The bars show in a smoke only when asked for (the viewer's automated storage hides them).
        var simulatedBars = _gameBarForSelfTest; _gameBarForSelfTest = true;
        try { await OrderLineSmokeStepsAsync(follower, name, fact); }
        finally { _gameBarForSelfTest = simulatedBars; await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    }

    private async Task OrderLineSmokeStepsAsync(string follower, string name, Action<string, bool, string> fact)
    {
        async Task Frames(int n = 3) { for (var f = 0; f < n; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task Press(Key key, char text = '\0')
        {
            InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true, Unicode = text });
            InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
            await Frames(1);
        }
        async Task Type(string text) { foreach (var c in text) await Press(c == ' ' ? Key.Space : (Key)char.ToUpperInvariant(c), c); }
        // ARC_AREA_FOLLOWER_PANEL_CAPTURE saves in-app readbacks (the strip before and with the line open) to the caller's ignored path, never committed.
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_FOLLOWER_PANEL_CAPTURE");
        async Task Shot(string label)
        {
            if (string.IsNullOrWhiteSpace(capture)) return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (image.SavePng($"{capture}-order-line-{label}.png") != Error.Ok) GD.Print("ARC-UI-2305 capture not saved: " + label);
        }
        await Frames();
        // An unconscious hero's F4 reaches the follower as an order of no type, his menu row nobody (0x4C2F00, the sleeping filter 0x4F6840); on his feet again F4 and F3 are obeyed.
        async Task OrdersOfAnUnconsciousHeroAsync()
        {
            var session = _areaSession!;
            var spread = session.QueryCompanion(follower).SpreadOut;
            session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = session.QueryHeroLife()!.Status.Fatigue + 3 });
            var down = session.QueryHeroLife()!.Status.IsUnconscious;
            var key = spread ? Key.F3 : Key.F4;
            await Press(key);
            var byKey = _companionNotice;
            FollowerMenuChosen(follower, spread ? FollowerMenuItem.StayClose : FollowerMenuItem.SpreadOut);
            var byMenu = _companionNotice;
            FollowerMenuChosen(follower, FollowerMenuItem.Wait);
            var after = session.QueryCompanion(follower);
            fact("an unconscious hero's key gives the follower no order and his menu rows reach nobody",
                down && after.SpreadOut == spread && after.Standing == CompanionStanding.Following && byKey?.Contains("None -> NoOrder", StringComparison.Ordinal) == true
                && byMenu?.Contains("reached no follower", StringComparison.Ordinal) == true, $"down {down} spread {spread}->{after.SpreadOut} {after.Standing} key '{byKey}' menu '{byMenu}'");
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            for (long until = 0; (HeroLyingDown || HeroRunsHost() is { DownRun: not null }) && SmokeWaiting(ref until);) { AreaSmokeFrame(); await Frames(1); }
            await Press(key);
            var obeyed = session.QueryCompanion(follower).SpreadOut;
            await Press(spread ? Key.F4 : Key.F3);
            fact("on his feet again he is obeyed", !HeroLyingDown && obeyed != spread && session.QueryCompanion(follower).SpreadOut == spread, $"spread {spread}->{obeyed}->{session.QueryCompanion(follower).SpreadOut} {_companionNotice}");
        }
        // R6895-1, R6895-2: the text of a key and of a menu row stands over the hero, with the sign it begins with in the Original rules only, also when it reaches nobody (F6 of the Original rules).
        async Task OrdersAreSaidAsync()
        {
            var session = _areaSession!;
            var rules = session.Rules.Mode;
            var spread = session.QueryCompanion(follower).SpreadOut;
            var words = _orderVoice.Keywords(_arguments?.ModulePath).Keywords;
            try
            {
                foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
                {
                    session.SelectRules(mode);
                    string Shown(string text) => mode == RuleMode.Steamwoven ? text.TrimStart('#') : text;
                    async Task Said(string what, string expected, Func<Task> order)
                    {
                        _floaters?.Bubbles.Clear();
                        _orderLineLastSent = null;
                        await order();
                        await Frames(2);
                        var drawn = _floaters?.Bubbles.Bubbles.FirstOrDefault(b => b.Owner == HeroFloater)?.Text;
                        fact($"{mode}: the hero says the order of {what}", expected.Length > 0 && _orderLineLastSent == expected && drawn == expected, $"'{_orderLineLastSent}' drawn '{drawn}' {_companionNotice}");
                        await Shot($"said-{mode}-{what}".Replace(' ', '-'));
                    }
                    foreach (var (key, index) in new[] { (Key.F4, 3), (Key.F3, 2) }) await Said(key.ToString(), Shown(words?.Presets[index] ?? ""), () => Press(key));
                    await Said("F6", mode == RuleMode.Original ? words?.Presets[5] ?? "" : Shown(words?.EverybodyText(CompanionOrderType.Follow) ?? ""), () => Press(Key.F6));
                    if (mode == RuleMode.Original) fact("Original: F6 reaches nobody", _companionNotice?.Contains("reached no follower", StringComparison.Ordinal) == true, $"{_companionNotice}");
                    await Said("a menu row", $"{name} {PortraitOrderLabel(FollowerMenuItem.StayClose)}", () => { FollowerMenuChosen(follower, FollowerMenuItem.StayClose); return Task.CompletedTask; });
                }
            }
            finally
            {
                session.SelectRules(rules);
                if (session.QueryCompanion(follower).SpreadOut != spread) await Press(spread ? Key.F4 : Key.F3);
                _floaters?.Bubbles.Clear();
                _orderLineLastSent = null;
            }
        }
        await Shot("before");
        fact("the order line is closed at first", !_orderLine.IsOpen && OrderLineViewForSelfTest is null, $"open {_orderLine.IsOpen}");

        await OrdersOfAnUnconsciousHeroAsync();
        await OrdersAreSaidAsync();

        await Press(Key.Enter);
        await Frames();
        var art = OrderLineViewForSelfTest?.BackgroundForSelfTest();
        fact("Enter opens bar mode 7: the line over the strip with art 291 and an empty text (one space), caret at 0",
            _orderLine.IsOpen && OrderLineViewForSelfTest is { } && OrderLineViewForSelfTest.TextForSelfTest() == " " && _orderLine.Caret == 0 && (art is not null || _gameBarContent?.Art.ContainsKey(OrderLine.BackgroundArt) != true),
            $"open {_orderLine.IsOpen} view {OrderLineViewForSelfTest is not null} text '{OrderLineViewForSelfTest?.TextForSelfTest()}' art {art is not null} (input open {OrderInputOpen}, bars {_gameBarPanel?.Visible}, fonts {TextFonts() is not null}, focused {_worldFocused}, ui focus {WorldUiFocus}, panel {PanelOutsideStackOpen})");

        await Type(name + " waitx");
        await Press(Key.Backspace);
        // Letters whose release acts as a hotkey (M the spell pane, K the skill pane, E the end of the hero's subturn) are typed text while the line is open: no pane opens, the line stays.
        await Type("mke");
        for (var back = 0; back < 3; back++) await Press(Key.Backspace);
        await Frames();
        var expected = name + " wait";
        fact("typed characters and Backspace edit the text the strip draws", _orderLine.Text == expected && OrderLineViewForSelfTest?.TextForSelfTest() == expected,
            $"text '{_orderLine.Text}' drawn '{OrderLineViewForSelfTest?.TextForSelfTest()}'");

        await Shot("after");
        var before = _areaSession!.QueryCompanion(follower).Standing;
        await Press(Key.Enter);
        await Frames();
        var after = _areaSession.QueryCompanion(follower).Standing;
        fact("Enter sends the text to the follower it names (his wait order) and closes the line",
            !_orderLine.IsOpen && OrderLineViewForSelfTest is null && before == CompanionStanding.Following && after == CompanionStanding.Waiting && _orderLineLastSent == expected,
            $"open {_orderLine.IsOpen} standing {before}->{after} sent '{_orderLineLastSent}' {_companionNotice}");

        _orderLineLastSent = null;
        await Press(Key.Enter);
        await Frames();
        var openedAgain = _orderLine.IsOpen;
        await Press(Key.Enter);
        await Frames();
        fact("an empty Enter closes the line and sends nothing", openedAgain && !_orderLine.IsOpen && _orderLineLastSent is null, $"reopened {openedAgain} open {_orderLine.IsOpen} sent '{_orderLineLastSent}'");

        await Press(Key.Enter);
        await Type("abc");
        await Frames();
        var typed = _orderLine.Text;
        await Press(Key.Escape);
        await Frames(4);
        fact("Escape opens the menu, which closes the line and drops its text", typed == "abc" && !_orderLine.IsOpen && MainMenuOpen && _orderLine.Text.Length == 0,
            $"typed '{typed}' open {_orderLine.IsOpen} menu {MainMenuOpen}");
        // frames: counts key presses
        for (var close = 0; close < 3 && MainMenuOpen; close++) { await Press(Key.Escape); await Frames(3); }
        fact("the menu closes again", !MainMenuOpen, $"menu {MainMenuOpen}");
    }
}
