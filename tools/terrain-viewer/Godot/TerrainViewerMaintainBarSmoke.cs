using Arcanum.Data.Magic;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.World;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-MAGIC-026 native observation, inside the cast stage before the hotkey bar (an automated run, which draws the bars only because
    // this smoke asks): pointer events go through the window's GUI. The hero casts the first maintained college spell (from the data, no
    // spell named: a maintenance period, magic, an icon, no damage at BEGIN) that starts at itself or else at <paramref name="npc"/>,
    // released at once (no casting goal is played); its first maintenance tick puts it in slot 0, which shows the spell's icon while the
    // slots at or beyond the hero's intelligence / 4 show their plugged art and the open empty ones their slot art. Hovering slot 0
    // describes the spell; a left click on it plays 3000 and 3001 and ends the spell, and the slot shows its slot art again.
    private async Task RunAreaMaintainBarSmokeAsync(GameSessionOwner session, string npc)
    {
        static void Require(bool value, string why) { if (!value) { GD.Print("ARC-MAGIC-026 maintain-bar smoke FAIL " + why); throw new InvalidOperationException("ARC-MAGIC-026 maintain-bar smoke: " + why); } }
        var barForSelfTest = _gameBarForSelfTest;
        _gameBarForSelfTest = true; _gameBarSoundsForSelfTest.Clear();
        try
        {
            async Task Frames(int count)
            {
                for (var i = 0; i < count; i++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
            }
            // ARC-UI-3902: the engine can take a hover, and with it a held press, away at any frame (see BarSmokePointer): no frame runs between a motion and what it
            // writes, nor between a press and its release.
            void Button(Vector2 at, bool pressed)
            {
                GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                GetViewport().PushInput(new InputEventMouseButton
                {
                    ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0,
                });
            }
            Require(SpellCasterNow() is not null && _spellRecords is { } loaded && loaded.Length > 0, "a cast host and the spell data");
            var open = session.QueryMaintainBarOpenSlots();
            Require(open >= 1, $"the hero opens a slot (intelligence / 4 = {open})");
            Require(session.QueryMaintainBar().SameAs(MaintainBar.Empty), "the bar starts empty");

            var started = StartMaintainedSpellForSmoke(session, npc);
            int? run = started?.Run; SessionSpellRecord? spell = started?.Spell; string? at = started?.At;
            Require(run is not null && spell is not null, "a maintained spell took a slot");
            Require(session.QueryMaintainBar().SlotOf(run!.Value) == 0, "the first maintained spell takes slot 0");
            await Frames(3);
            var view = _maintainBarView;
            Require(view is not null && _gameBarPanel is { Visible: true }, "the bars and the maintain bar show");
            var icon = Art(HotkeyBarRules.SpellIcon(spell!.Data.Number)!.Value)?[0];
            Require(icon is not null && view!.SlotArtForSelfTest(0) == icon, "slot 0 shows the spell's icon");
            for (var i = 1; i < MaintainBarRules.Slots; i++)
            {
                Require(view!.PluggedForSelfTest(i) == (i >= open), $"slot {i} plugged exactly when closed (open {open})");
                Require(view!.SlotArtForSelfTest(i) is { } art && art == _gameBarPanel!.ArtFrame(AreaMaintainBarLayout.SlotArt(i)), $"slot {i} shows its slot art");
            }

            // The hover describes the spell (as the hotkey bar does), from off the strip first.
            var away = new Vector2(40, 160);
            GetViewport().PushInput(new InputEventMouseMotion { Position = away, GlobalPosition = away });
            _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
            var described = _hotkeyDescriptionsForSelfTest;
            var centre = view!.SlotCentreForSelfTest(0);
            GetViewport().PushInput(new InputEventMouseMotion { Position = centre, GlobalPosition = centre });
            Require(_hotkeyDescriptionsForSelfTest == described + 1, "hovering slot 0 described the spell");
            var mark = await MaintainMarkSmokeAsync(session, at!, centre, Require);
            await MaintainHoverOnAnothersTurnSmokeAsync(session, centre, away, Button, Require);

            _gameBarSoundsForSelfTest.Clear();
            var stops = _maintainStopsForSelfTest;
            Button(centre, true);
            Button(centre, false);
            await Frames(2);
            Require(_gameBarSoundsForSelfTest.Select(s => s.Id).SequenceEqual([AreaGameBarLayout.PressSound, AreaGameBarLayout.ReleaseSound]),
                "the slot played 3000 then 3001: " + string.Join(",", _gameBarSoundsForSelfTest.Select(s => s.Id)));
            Require(_maintainStopsForSelfTest == stops + 1 && session.QuerySpellRuns()[run.Value] is null, "the click ended the spell");
            Require(session.QueryMaintainBar().SameAs(MaintainBar.Empty), "the bar is empty again");
            // the same for a spell held on the NPC (a run the NPC resists or that ends at once leaves the hero's case alone).
            if (at == SessionSpellCaster.Hero && StartMaintainedSpellForSmoke(session, npc, [npc]) is { } held)
            {
                await Frames(3);
                GetViewport().PushInput(new InputEventMouseMotion { Position = away, GlobalPosition = away });
                GetViewport().PushInput(new InputEventMouseMotion { Position = centre, GlobalPosition = centre });
                mark += "," + await MaintainMarkSmokeAsync(session, npc, centre, Require);
                _spellCaster!.Act(new(SessionSpellRunActionKind.ForceEnd, held.Run));
                await Frames(2);
            }
            Require(view!.SlotArtForSelfTest(0) is { } empty && empty == _gameBarPanel!.ArtFrame(AreaMaintainBarLayout.SlotArt(0)), "slot 0 shows its slot art again");
            GD.Print($"ARC-MAGIC-026 native-smoke maintain-bar PASS spell={spell.Data.Number} target={(at == SessionSpellCaster.Hero ? "hero" : "npc")} "
                + $"open={open} run={run} marks={mark}");
        }
        finally
        {
            // Any run this stage left goes, so the later stages see no maintained spell.
            if (_spellCaster is { } host)
                foreach (var left in session.QueryMaintainBar().Slots.Where(s => s.State != MaintainSlotState.Empty))
                    host.Act(new(SessionSpellRunActionKind.ForceEnd, left.Run));
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
            _gameBarForSelfTest = barForSelfTest; _messageClockShiftForSelfTest = 0;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    /// <summary>MB6, GB12: while another participant has the turn the pointer entering the slot at <paramref name="centre"/> describes and marks nothing; on the hero's turn it does both again. No frame runs in between, so the others do not act
    /// (only the picture <c>ARC_AREA_MAINTAIN_MARK_CAPTURE</c> asks for draws one). Clicks on the slot and on every bar button only sound on the other's turn; on the hero's the Skills button acts.</summary>
    private async Task MaintainHoverOnAnothersTurnSmokeAsync(GameSessionOwner session, Vector2 centre, Vector2 away, Action<Vector2, bool> button, Action<bool, string> require)
    {
        void Enter()
        {
            GetViewport().PushInput(new InputEventMouseMotion { Position = away, GlobalPosition = away });
            _maintainMark.Clear();
            GetViewport().PushInput(new InputEventMouseMotion { Position = centre, GlobalPosition = centre });
        }
        var world = AreaCombatWorldNow();
        require(session.QueryCombatRound() is null && session.StartCombatRound(session.Version, world).Disposition == GameSessionDisposition.Changed, "a round starts for the slot's hover");
        try
        {
            void PassUntil(bool hero)
            {
                for (var i = 0; i < 64 && session.QueryCombatRound() is { } round && round.Actor.IsHero != hero; i++) session.EndCombatTurn(session.Version, round.Actor, world);
                require(session.QueryCombatRound() is { } now && now.Actor.IsHero == hero, hero ? "the hero's subturn came" : "another's subturn came");
            }
            PassUntil(hero: false);
            var described = _hotkeyDescriptionsForSelfTest;
            Enter();
            var seen = (Described: _hotkeyDescriptionsForSelfTest - described, _maintainMark.Key);
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_MAINTAIN_MARK_CAPTURE") is { Length: > 0 } capture)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                require(GetViewport().GetTexture().GetImage().SavePng($"{capture}-another-turn.png") == Error.Ok, "turn capture saved");
            }
            require(seen is (0, null), $"on another's turn the slot describes and marks nothing: {seen}");
            BarClicksOnAnothersTurn(session, centre, button, require);
            string? ClockEntered()
            {
                ClockLineForSelfTest = null;
                foreach (var at in new[] { away, _gameBarPanel!.ClockCentreForSelfTest() }) GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                return ClockLineForSelfTest;
            }
            require(ClockEntered() is null && _gameBar.Hovered == AreaBarButton.Clock, $"on another's turn entering the clock writes nothing: '{ClockLineForSelfTest}' hovered {_gameBar.Hovered}");
            PassUntil(hero: true);
            Enter();
            require(_hotkeyDescriptionsForSelfTest == described + 1 && _maintainMark.Key is not null, "on the hero's turn it does both");
            require(ClockEntered() is not null, "on the hero's turn entering the clock writes its line");
            var (skills, at) = (_gameBar.IsOn(AreaBarButton.Skills), _gameBarPanel!.ButtonCentreForSelfTest(AreaBarButton.Skills));
            button(at, true); button(at, false);
            require(_gameBar.IsOn(AreaBarButton.Skills) != skills, "on the hero's turn the Skills button acts");
            button(at, true); button(at, false);
            PassUntil(hero: false);
            KeysOnAnothersTurnSmoke(session, require);
        }
        finally { if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version); }
    }

    /// <summary>GB12: with another participant's turn running, a click on the maintain slot at <paramref name="slot"/> and on each button of the bars plays its sounds and changes nothing.</summary>
    private void BarClicksOnAnothersTurn(GameSessionOwner session, Vector2 slot, Action<Vector2, bool> button, Action<bool, string> require)
    {
        string State() => $"stops={_maintainStopsForSelfTest} bar={string.Join(",", session.QueryMaintainBar().Slots.Select(s => $"{s.State}:{s.Run}"))} windows={string.Join(",", _interfaceWindows.Stack.Modes)} "
            + $"toggles={_gameBar.IsOn(AreaBarButton.Spells)},{_gameBar.IsOn(AreaBarButton.Skills)} combat={HeroInCombatMode} clock={ClockLineForSelfTest} version={session.Version}";
        void Refused(string what, Vector2 at, int sounds)
        {
            var before = State();
            _gameBarSoundsForSelfTest.Clear();
            button(at, true); button(at, false);
            require(_gameBarSoundsForSelfTest.Count == sounds, $"{what} sounds on another's turn: {string.Join(",", _gameBarSoundsForSelfTest.Select(s => s.Id))}");
            require(State() == before, $"{what} does nothing on another's turn: {before} -> {State()}");
        }
        Refused("the maintain slot", slot, 2);
        foreach (var spec in AreaGameBarLayout.Buttons)
            Refused(spec.Button.ToString(), _gameBarPanel!.ButtonCentreForSelfTest(spec.Button), spec.Kind == AreaBarButtonKind.Push ? 2 : 1);
        Refused("Clock", _gameBarPanel!.ClockCentreForSelfTest(), 0);
        GD.Print($"ARC-UI-6368 native-smoke bar-other-turn PASS buttons={AreaGameBarLayout.Buttons.Count + 1}");
    }

    /// <summary>with the pointer just moved onto the slot at <paramref name="centre"/>, the spell's object <paramref name="held"/> has the hover's two rings and no text
    /// of its own; they stay when the pointer leaves the slot for the bar (0x54DC80) and go when it meets the world (0x553A70). <c>ARC_AREA_MAINTAIN_MARK_CAPTURE</c>: a prefix for pictures with and without the mark.</summary>
    private async Task<string> MaintainMarkSmokeAsync(GameSessionOwner session, string held, Vector2 centre, Action<bool, string> require)
    {
        async Task Frame()
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
        var name = held == SessionSpellCaster.Hero ? "hero" : "npc";
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_MAINTAIN_MARK_CAPTURE");
        async Task Picture(string state)
        {
            await Frame();
            if (!string.IsNullOrWhiteSpace(capture)) require(GetViewport().GetTexture().GetImage().SavePng($"{capture}-{name}-{state}.png") == Error.Ok, "mark capture saved");
        }
        var key = held == SessionSpellCaster.Hero ? TerrainCanvas.ActorSentinel : _spellCastMap?.Row(held)?.Key;
        await Picture("marked");
        require(key is not null && _maintainMark.Key == key, $"the slot's hover marks the spell's object {name}: {_maintainMark.Key} expected {key}");
        require(_canvas!.AreaRing?.Target == key, $"the rings are on the {name}: {_canvas.AreaRing?.Target}");
        var arts = HoverRingContent() is { } content && content.Art(_ringArts.Under) is not null && content.Art(_ringArts.Over) is not null;
        require(!arts || _canvas.AreaRingDrawnForSelfTest() is ({ }, { }), $"both rings are drawn at the {name}");
        require(HoverWindowForSelfTest is null, "no text names the object");
        // FO3 (0x43C570): a follower's attack order takes the marked object as its target.
        require(HoveredKeyNow == key && OrderTarget(HoveredKeyNow) == (held == SessionSpellCaster.Hero ? SessionCombatant.Hero : SessionCombatant.Critter(held)), $"an attack order takes the marked {name}: {OrderTarget(HoveredKeyNow)}");
        // Off the slot, onto a bare part of the top strip.
        var bare = centre + new Vector2(-60, 0);
        GetViewport().PushInput(new InputEventMouseMotion { Position = bare, GlobalPosition = bare });
        await Frame();
        require(_canvas.AreaRing?.Target == key, "leaving the slot keeps the mark");
        // The Esc menu's start takes the mark away with the pointer still on the bar; back on the slot it is made again.
        OpenMainMenu(AreaMainMenuTexts.Project("smoke"), AreaMenuWindow.InPlay);
        await Frame();
        require(MainMenuOpen && _maintainMark.Key is null && _canvas.AreaRing is null, "the menu's start takes the mark away");
        EndMainMenu("maintain mark smoke");
        await Frame();
        GetViewport().PushInput(new InputEventMouseMotion { Position = centre, GlobalPosition = centre });
        await Frame();
        require(_canvas.AreaRing?.Target == key, "the slot marks again");
        // The world view (the self-test's pointer, over a spot that holds no object or another one).
        HoverAtForSelfTest(GetViewport().GetVisibleRect().Size / 2 + new Vector2(180, 90));
        require(_maintainMark.Key is null, "the pointer over the world takes the mark away");
        await Picture("plain");
        require(HoverKeyForSelfTest == key || _canvas.AreaRing?.Target != key, "and the rings with it");
        HoverReleaseForSelfTest();
        // Back onto the slot for the caller's click.
        GetViewport().PushInput(new InputEventMouseMotion { Position = centre, GlobalPosition = centre });
        return name;
    }

    // The first maintained college spell (from the data, no spell named: a maintenance period, magic, an icon, no damage at BEGIN) that the hero can start at itself or else at <paramref name="npc"/>, released
    // at once (no casting goal is played) and holding a slot of the maintain bar (its first maintenance tick took it); its run, record and target, or null. Shared by the maintain-bar and the saved-runs stages.
    private (int Run, SessionSpellRecord Spell, string At)? StartMaintainedSpellForSmoke(GameSessionOwner session, string npc, string[]? targets = null)
    {
        var caster = _spellCaster!;
        bool Maintained(SessionSpellRecord r) => r.Run is { MaintainPeriod: > 0, Technology: false } && r.Data.Number < SpellRecord.CollegeSpells
            && r.Data.Enabled && HotkeyBarRules.SpellIcon(r.Data.Number) is not null
            && !r.Of(SpellRunAction.Begin).Any(c => c.Type == SpellComponentType.Damage);
        foreach (var candidate in _spellRecords!.Where(Maintained))
        {
            foreach (var target in targets ?? [SessionSpellCaster.Hero, npc])
            {
                session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
                var attempt = caster.CastAt(SessionSpellCaster.Hero, candidate.Data.Number, target, SpellLocation.None);
                if (attempt is not { Outcome: SpellCastAttemptOutcome.Started, RunId: { } id }) continue;
                caster.Release(id);
                if (session.QueryMaintainBar().SlotOf(id) is not null) { FlushSpellLog(null); return (id, candidate, target); }
                // Not maintained this time (the target refused it, or it ended): any run left goes, and the next is tried.
                if (session.QuerySpellRuns()[id] is not null) caster.Act(new(SessionSpellRunActionKind.ForceEnd, id));
            }
        }
        FlushSpellLog(null);
        return null;
    }
}
