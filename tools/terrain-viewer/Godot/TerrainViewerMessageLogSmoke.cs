using Arcanum.Simulation.Equipment;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-023 native observation, a part of the bar smoke (the bars shown, the pointer through the window's GUI): message
    /// entries with the player's encumbrance texts go through the production post, each drawn in the bottom strip's message window with
    /// the background, its icon and sound 3004; a repeat is not stored and plays again; the upper and lower halves step through the log;
    /// a bar button's name waits for the quiet time and leaving it shows the entry again; a pane takes the window, an entry takes it back,
    /// a rest over the strip returns it and a rest above the strip gives it to the log again; a long text is drawn in the wide layout. The smoke's entries are cleared at the end. Counts
    /// and checks only; no game text is printed.</summary>
    private async Task RunAreaMessageLogSmokeAsync(AreaGameBarPanel panel)
    {
        static void Require(bool value, string why) { if (!value) { GD.Print("ARC-UI-023 message log smoke FAIL " + why); throw new InvalidOperationException("ARC-UI-023 message log smoke: " + why); } }
        async Task Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
        }
        // ARC-UI-3902: the engine can take a hover away at any frame (see BarSmokePointer): no frame runs between a motion and what it lights or writes.
        void Move(Vector2 at) => GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        async Task Click(Vector2 at, MouseButton button = MouseButton.Left)
        {
            Move(at);
            foreach (var pressed in new[] { true, false })
            {
                GetViewport().PushInput(new InputEventMouseButton
                {
                    ButtonIndex = button, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = !pressed ? 0 : button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right,
                });
            }
            // ARC-DEV-3691: no frame between press and release, so no press is left held in the window's GUI across a frame.
            await Frames(1);
        }
        void Rest() => Require(panel.RestForSelfTest(), "the pointer came to rest");
        var view = panel.MessageLog;
        var texts = LevelTexts(TimeSpan.FromSeconds(60)) ?? AreaLevelTexts.None;
        string Line(int level) => texts.Text(AreaLevelTexts.CritterPath, AreaLevelMessages.EncumbranceMessage + level)
            ?? throw new InvalidOperationException($"ARC-UI-023 message log smoke: critter.mes line {AreaLevelMessages.EncumbranceMessage + level} missing");
        await FreeVoicesAsync(3);
        ClearLevelMessages();
        var played = _interfaceSoundsPlayed;
        foreach (var level in new[] { 1, 2, 3 }) PostMessage(AreaLevelMessages.Encumbrance(level, texts), "smoke message");
        await Frames(1);
        Require(_messageLog.Count == 3 && view.ShownTextForSelfTest() == Line(3) && view.IconShownForSelfTest() && view.BackgroundShownForSelfTest() && !view._wide,
            $"three entries, the newest drawn with its icon (count {_messageLog.Count}, icon {view.IconShownForSelfTest()}, background {view.BackgroundShownForSelfTest()})");
        Require(_audio is null || _interfaceSoundsPlayed == played + 3, "each entry played 3004: " + _cueNotice + BusyVoices());
        // ARC-UI-1200: the opt-in window-art part (ARC_AREA_WINDOW_ART): the message mode's background draws as the mode under test says.
        if (WindowArtSmokeRequested) await PaneArtSmokeAsync("message-window", () => view.BackgroundForSelfTest(), AreaMessageLayout.BackgroundArt);
        await FreeVoicesAsync();
        PostMessage(AreaLevelMessages.Encumbrance(3, texts), "smoke message");
        Require(_messageLog.Count == 3 && (_audio is null || _interfaceSoundsPlayed == played + 4), "a repeat is not stored and plays again: " + _cueNotice + BusyVoices());

        await Click(view.OlderCentreForSelfTest());
        Require(view.ShownTextForSelfTest() == Line(2), "the upper half showed the older entry");
        await Click(view.OlderCentreForSelfTest()); await Click(view.OlderCentreForSelfTest());
        Require(view.ShownTextForSelfTest() == Line(1), "no further back than the oldest");
        await Click(view.NewerCentreForSelfTest());
        Require(view.ShownTextForSelfTest() == Line(2) && (_audio is null || _interfaceSoundsPlayed == played + 4), "the lower half showed the newer entry, silently");

        // With an item on the game cursor a click on either area puts it back and scrolls nothing (ledger ARC-UI-6502).
        foreach (var (area, centre, button) in new[] { ("upper", view.OlderCentreForSelfTest(), MouseButton.Left), ("lower", view.NewerCentreForSelfTest(), MouseButton.Left), ("upper", view.OlderCentreForSelfTest(), MouseButton.Right) })
        {
            var held = HoldForPutBackSounds(_areaSession!) ?? throw new InvalidOperationException("ARC-UI-6502: the hero holds nothing that can be lifted");
            await Click(centre, button);
            Require(_gameCursorItem is null && view.ShownTextForSelfTest() == Line(2), $"a {button} click on the {area} area puts the held item back and scrolls nothing ({_gameCursorItem?.Item}, '{view.ShownTextForSelfTest()}')");
            RequireHeardItemSounds($"the {area} scroll area with an item on the game cursor", $"drop {held}");
        }
        GD.Print("ARC-UI-6502 put back at the message window's scroll areas PASS");

        // ARC-UI-4192 (CU6): the pointer over the upper area shows the up arrow cursor, over the lower the down arrow, elsewhere none.
        view.PointerForSelfTest = view.OlderCentreForSelfTest();
        Require(GameBarScrollUnderPointer() == AreaMessageScroll.Older && AreaCursorArt.WithScroll(AreaCursorArt.Gauntlet, GameBarScrollUnderPointer(), false) == AreaCursorArt.ScrollUp, "the upper area shows the up arrow cursor");
        view.PointerForSelfTest = view.NewerCentreForSelfTest();
        Require(GameBarScrollUnderPointer() == AreaMessageScroll.Newer && AreaCursorArt.WithScroll(AreaCursorArt.Battle, GameBarScrollUnderPointer(), false) == AreaCursorArt.ScrollDown, "the lower area shows the down arrow cursor");
        view.PointerForSelfTest = new Vector2(-50, -50);
        Require(GameBarScrollUnderPointer() == AreaMessageScroll.None, "elsewhere no arrow");
        view.PointerForSelfTest = null;

        // A bar button's name: not within 3 s of the last entry, then shown with the hover icon; leaving shows the entry again.
        var character = panel.ButtonCentreForSelfTest(AreaBarButton.Character);
        Move(character); Rest();
        Require(_gameBar.HoverMessage is not null && panel.HoverTextForSelfTest() == "" && view.ShownTextForSelfTest() == Line(2), "the name waits for the quiet time");
        _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
        Move(character + Vector2.One); Rest();
        Require(panel.HoverTextForSelfTest() == "Character Editor" && view.IconShownForSelfTest(), $"the name after the quiet time: '{panel.HoverTextForSelfTest()}'");
        var strip = panel.StripRectForSelfTest(AreaBarStrip.Bottom);
        var empty = strip.Position + new Vector2(400, 20) * panel.Factor;
        Move(empty);
        Require(panel.HoverTextForSelfTest() == "" && view.ShownTextForSelfTest() == Line(2), "leaving the button showed the entry again");

        // A pane takes the window; an entry takes it back until the pointer moves over the strip.
        var paned = false;
        if (SpellMapActive)
        {
            await FreeVoicesAsync(6); // both clicks and the entry between them: a wait after that entry could outlast its quiet time
            await Click(panel.ButtonCentreForSelfTest(AreaBarButton.Spells));
            await Frames(1);
            Require(_spellPane?.Shown == true && _messageLog.PaneMode && view.ShownTextForSelfTest() == "" && !view.BackgroundShownForSelfTest(), "Spells took the window");
            PostMessage(AreaLevelMessages.Encumbrance(4, texts), "smoke message");
            Require(!_messageLog.PaneMode && view.ShownTextForSelfTest() == Line(4), "an entry took the window back");
            // The window changes with the pointer's rest, not with a move (R6445-5).
            Move(empty + new Vector2(0, 30) * panel.Factor);
            Require(!panel.RestForSelfTest(0) && !_messageLog.PaneMode, "a move over the strip left the window to the log");
            Rest();
            Require(_messageLog.PaneMode && view.ShownTextForSelfTest() == "", "a rest over the strip gave it to the pane again");
            Move(strip.Position + new Vector2(400, -20) * panel.Factor);
            Require(!panel.RestForSelfTest(0) && _messageLog.PaneMode, "a move above the strip left the window to the pane");
            // A quick move on to the clock: its line is written with the entering, into a window still the pane's, and is lost.
            Move(panel.ClockCentreForSelfTest());
            Rest();
            Require(!_messageLog.PaneMode && panel.HoverTextForSelfTest() == "" && view.ShownTextForSelfTest() == Line(4), "the rest on the clock gave the window to the log without the clock's line");
            Move(empty + new Vector2(0, 30) * panel.Factor); Rest();
            Require(_messageLog.PaneMode, "and back over the strip to the pane");
            await Click(panel.ButtonCentreForSelfTest(AreaBarButton.Spells));
            await Frames(1);
            Require(!_messageLog.PaneMode && view.ShownTextForSelfTest() == Line(4), "Spells up: the entry shows again");
            paned = true;
        }

        // A text too long for the icon layout is drawn wide, without the icon, cut until it fits.
        // Wide capitals: the original's narrower font art fits 197 lower-case characters in the wide layout.
        var words = string.Join(" ", Enumerable.Repeat("WMWMWMWMWM", 18));
        PostMessage(AreaMessageEntry.Text(AreaMessageKind.Plain, words), "smoke message");
        await Frames(1);
        Require(view._wide && !view.IconShownForSelfTest() && view.ShownTextForSelfTest().Length > 0 && view.ShownTextForSelfTest().Length < words.Length,
            $"the long text is drawn wide and cut ({view.ShownTextForSelfTest().Length} of {words.Length})");
        // A level-up entry with the player's texts: every one of its texts with a line on screen.
        var levelEntry = AreaLevelMessages.Compose(new Arcanum.Session.SessionLevelUp(5, 3, null), texts);
        PostMessage(levelEntry, "smoke level");
        await Frames(1);
        var texted = new[] { levelEntry.Title, levelEntry.Line, levelEntry.Detail }.Count(text => text.Length > 0);
        Require(texted >= 2 && view.DrawnTextsForSelfTest() == texted && view.IconShownForSelfTest(), $"the level-up entry drew {view.DrawnTextsForSelfTest()} of {texted} texts");
        // ARC-SCRIPT-1118 (PW2, PY1-PY4): the print line types 1, 2, 3 and 12 through the production script-line path: each stored one with its icon, its
        // drawn texts (the poison notice two, a curse and a blessing the title only) and its sound; the type 12 text not stored and drawn after the quiet time.
        // ARC_UI_MSGLOG_CAPTURE saves each drawing to the caller's ignored path.
        var scriptCapture = System.Environment.GetEnvironmentVariable("ARC_UI_MSGLOG_CAPTURE");
        void ScriptShot(string name)
        {
            if (string.IsNullOrWhiteSpace(scriptCapture)) return;
            using var image = GetViewport().GetTexture().GetImage();
            Require(image.SavePng($"{scriptCapture}-{name}.png") == Error.Ok, "capture saved");
        }
        await FreeVoicesAsync(6);
        var scriptCount = _messageLog.Count; var scriptPlayed = _interfaceSoundsPlayed;
        ScriptShot("before");
        foreach (var (type, name, drawn) in new[] { (1, "type1", 2), (2, "type2", 1), (3, "type3", 1) })
        {
            var scripted = AreaScriptMessages.Entries([new(type, "Scripted " + type)], texts).Single();
            PostMessage(scripted, "smoke script line");
            await Frames(2);
            Require(view.IconShownForSelfTest() && view.DrawnTextsForSelfTest() == drawn && !view._wide && _messageLog.Shown == scripted,
                $"script print line type {type} drew {view.DrawnTextsForSelfTest()} of {drawn} texts with its icon");
            ScriptShot(name);
        }
        Require(_messageLog.Count == Math.Min(AreaMessageLog.Capacity, scriptCount + 3) && (_audio is null || _interfaceSoundsPlayed == scriptPlayed + 3),
            $"the three script entries were stored and played their sounds ({_messageLog.Count}, {_interfaceSoundsPlayed - scriptPlayed}): {_cueNotice}{BusyVoices()}");
        _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
        var scriptHover = AreaScriptMessages.Entries([new(12, "Scripted hover")], texts).Single();
        var storedBefore = _messageLog.Count;
        PostMessage(scriptHover, "smoke script line");
        await Frames(2);
        Require(_messageLog.Count == storedBefore && _messageLog.Shown == scriptHover && view.IconShownForSelfTest() && view.DrawnTextsForSelfTest() == 1,
            "a type 12 text is drawn after the quiet time and not stored");
        ScriptShot("type12");
        var stored = _messageLog.Count;
        ClearLevelMessages();
        Require(view.ShownTextForSelfTest() == "", "the smoke's entries are cleared");
        var received = await ReceivedBlessingSmokeAsync(view, Require, Frames, ScriptShot);
        var refused = await RefusedItemSmokeAsync(view, Require, Frames, ScriptShot);
        await SpellMessageSmokeAsync(view, Require, Frames, ScriptShot);
        GD.Print("ARC-UI-023 native-smoke message-log PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            Stored = stored, Sounds = _interfaceSoundsPlayed - played, Received = received, Refused = refused, Pane = paned, Factor = panel.Factor, Parity = "NOT_VERIFIED" }));
    }

    // ARC-MAGIC-5502 (SPM1..SPM4): of a cast host's log only the spell messages reach the message window: the installed text alone, without a title; an internal event leaves the window as it was.
    private async Task SpellMessageSmokeAsync(AreaMessageLogView view, Action<bool, string> require, Func<int, Task> frames, Action<string> shot)
    {
        if (_spellData?.Data?.Texts is not { } spellTexts) return;
        ClearLevelMessages();
        PostSpellLog(null, [new(SpellCastEventKind.FatiguePaid, 0, 5, SessionSpellCaster.Hero), new(SpellCastEventKind.EffectAdded, 0, 61, SessionSpellCaster.Hero, 1), new(SpellCastEventKind.ItemIdentified, 0, 1, "made:4")]);
        require(_messageLog.Count == 0 && view.ShownTextForSelfTest() == "", "a payment, an effect and an identified mark tell the player nothing");
        await frames(2);
        shot("spell-internal");
        PostSpellLog("the smoke's notice", [new(SpellCastEventKind.FatiguePaid, 0, 5, SessionSpellCaster.Hero), new(SpellCastEventKind.Message, 0, 602)]);
        await frames(2);
        require(_messageLog.Count == 1 && _messageLog.Shown == AreaMessageEntry.Text(AreaMessageKind.Message, spellTexts.Message(602)!) && view.IconShownForSelfTest() && view.DrawnTextsForSelfTest() == 1,
            $"the failed check's message is the installed text alone (count {_messageLog.Count}, drawn {view.DrawnTextsForSelfTest()})");
        shot("spell-message");
        ClearLevelMessages();
    }

    // ARC-UI-3873 (BC7): the hero's own session gains a blessing and a curse of the installed tables; the frame's flush posts each "received" entry with the type's icon, line 1000 and the number's body, and its sound; a held number and the removal
    // that puts the hero back post nothing. Returns the entries posted (0 for a session without a hero's lists).
    private async Task<int> ReceivedBlessingSmokeAsync(AreaMessageLogView view, Action<bool, string> require, Func<int, Task> frames, Action<string> shot)
    {
        if (_areaSession is not { } session || session.QueryHeroBlessings(SessionBlessingKind.Blessing) is null) return 0;
        for (long until = 0; _logbookTexts is null && SmokeWaiting(ref until);) { await frames(1); AdoptLogbookTexts(); }
        await frames(1);
        var texts = _logbookTexts?.Texts ?? throw new InvalidOperationException("ARC-UI-023 message log smoke: no logbook texts");
        var posted = 0;
        foreach (var (kind, number, name) in new[] { (SessionBlessingKind.Blessing, 54, "blessing"), (SessionBlessingKind.Curse, 50, "curse") })
        {
            if (session.QueryHeroBlessings(kind)!.Any(held => held.Number == number)) continue;
            var rule = BlessingEffectOf(kind, number) ?? throw new InvalidOperationException($"ARC-UI-023 message log smoke: no rule of {name} {number}");
            await FreeVoicesAsync(4); // frames run before the count is read, and a sound of the world may take a voice in them
            var count = _messageLog.Count; var messages = _blessingMessagesPosted; var sounds = _interfaceSoundsPlayed;
            shot(name + "-before");
            require(session.AddHeroBlessing(session.Version, kind, number, rule).Disposition == GameSessionDisposition.Changed, "add a " + name);
            await frames(2);
            var expected = AreaBlessingMessages.Entry(new(kind, number), texts);
            require(_blessingMessagesPosted == messages + 1 && _messageLog.Count == count + 1 && _messageLog.Shown == expected && expected.Detail.Length > 0
                && view.IconShownForSelfTest() && view.DrawnTextsForSelfTest() == 2 && !view._wide && (_audio is null || _interfaceSoundsPlayed == sounds + 1),
                $"the received {name} entry (posted {_blessingMessagesPosted - messages}, drawn {view.DrawnTextsForSelfTest()}, sounds {_interfaceSoundsPlayed - sounds}): {_cueNotice}{BusyVoices()}");
            shot(name);
            session.AddHeroBlessing(session.Version, kind, number, rule);
            require(session.RemoveHeroBlessing(session.Version, kind, number).Disposition == GameSessionDisposition.Changed, "remove the " + name);
            await frames(2);
            require(_blessingMessagesPosted == messages + 1 && _messageLog.Count == count + 1, $"a held {name} and its removal post nothing");
            posted++;
        }
        ClearLevelMessages();
        return posted;
    }

    // ARC-SCRIPT-3957 (CIM1, CIM2): a newspaper item (a created generic item) is made for the hero with a refusing insert check, as a script's create item is; the frame's flush posts
    // the installed item.mes line of the code with the message sound, and the item lies on the hero's tile. Returns the entries posted (0 for a session without a hero).
    private async Task<int> RefusedItemSmokeAsync(AreaMessageLogView view, Action<bool, string> require, Func<int, Task> frames, Action<string> shot)
    {
        if (_areaSession is not { } session || session.QueryHero() is null) return 0;
        var host = _readyArea?.Snapshot is { } snapshot ? UseScriptHost(snapshot) : null;
        require(host is not null, "a hero's map has a use-script host");
        var texts = LevelTexts(TimeSpan.FromSeconds(30)) ?? throw new InvalidOperationException("ARC-UI-023 message log smoke: no level texts");
        var posted = 0;
        foreach (var (verdict, message, name) in new[] { (SessionInsertVerdict.NoRoom, GameSessionOwner.NoRoomMessage, "no-room"), (SessionInsertVerdict.TooHeavy, GameSessionOwner.TooHeavyMessage, "too-heavy") })
        {
            ClearLevelMessages();
            _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
            await frames(2);
            await FreeVoicesAsync(4);
            var count = _messageLog.Count; var messages = _itemRefusalMessagesPosted; var sounds = _interfaceSoundsPlayed;
            shot(name + "-before");
            var made = host!.GiveHeroPrototypeItem(AreaConversationHost.NewspaperPrototype, _ => verdict);
            require(made is { Disposition: GameSessionDisposition.Changed, Item: { } item } && session.QueryObject(item)?.Place == SessionObjectPlace.Ground, $"the {name} item lies on the ground");
            await frames(2);
            var expected = AreaLevelMessages.ItemRefused(new(message), texts);
            require(texts.Text(AreaLevelTexts.ItemPath, message) is not null && _itemRefusalMessagesPosted == messages + 1 && _messageLog.Count == count + 1 && _messageLog.Shown == expected
                && view.DrawnTextsForSelfTest() >= 1 && (_audio is null || _interfaceSoundsPlayed == sounds + 1),
                $"the {name} refusal message (posted {_itemRefusalMessagesPosted - messages}, drawn {view.DrawnTextsForSelfTest()}, sounds {_interfaceSoundsPlayed - sounds}): {_cueNotice}{BusyVoices()}");
            shot(name);
            posted++;
        }
        // ARC-RENDER-5417 (IW3): a wear the wear check refuses for want of the body's art posts line 109 the same way.
        _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
        ClearLevelMessages();
        await frames(2);
        var before = _itemRefusalMessagesPosted;
        shot("not-wieldable-before");
        session.NoteWearRefused(EquipmentRefusal.NotWieldable);
        await frames(2);
        require(texts.Text(AreaLevelTexts.ItemPath, 109) is { } line && _itemRefusalMessagesPosted == before + 1 && _messageLog.Shown == AreaMessageEntry.Text(AreaMessageKind.Message, line)
            && view.DrawnTextsForSelfTest() >= 1, $"the not wieldable message (posted {_itemRefusalMessagesPosted - before}, drawn {view.DrawnTextsForSelfTest()})");
        shot("not-wieldable");
        posted++;
        ClearLevelMessages();
        return posted;
    }
}
