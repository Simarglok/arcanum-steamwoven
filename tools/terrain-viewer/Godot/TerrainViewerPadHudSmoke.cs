using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private string PadHudTexts => string.Join(" | ", _pad.Hud.Elements.Where(element => element.Text.Length > 0).Select(element => (element.Text + " " + element.Detail).Trim()));

    /// <summary>The part of the stage "pad" for the HUD: in both looks and both rule modes it stands with the pad and the strips with the mouse or a key; its values are those of the game; F10 of the player
    /// is left alone; a window brings the strips; the texts of the world lie over it.</summary>
    private async Task PadHudAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<Task> shift)
    {
        var session = _areaSession!;
        bool Strips() => _gameBarPanel is { Visible: true };
        bool Compact() => _hiddenHotkeys is { Visible: true } || _messagePopupView is { Visible: true } || _heroGauges is { Visible: true } && !Strips();
        bool Hud() => _pad.Hud.Stands && _pad.Hud.Canvas is { Visible: true } && Godot.Input.MouseMode == Godot.Input.MouseModeEnum.Hidden;
        void Shows(string text, string why) => require(PadHudTexts.Contains(text, StringComparison.Ordinal), $"{why}: \"{text}\" in \"{PadHudTexts}\"");
        foreach (var (hd, rules) in new[] { (true, RuleMode.Steamwoven), (false, RuleMode.Original), (true, RuleMode.Original), (false, RuleMode.Steamwoven) })
        {
            _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd();
            require(session.SelectRules(rules) != GameSessionDisposition.Rejected, $"the rules {rules} are chosen");
            var look = $"HUD, {(hd ? "HD" : "Original look")}, rules {rules}";
            foreach (var (device, change) in new[] { ("the mouse", mouse), ("a key", shift) })
            {
                await press(JoyButton.Misc1); await frames(2);
                require(Hud() && !Strips() && !Compact(), $"{look}: with the pad the HUD stands and the strips do not: {_pad.Hud.Stands} {Strips()}");
                await change(); await frames(2);
                require(!_pad.Hud.Stands && _pad.Hud.Canvas is { Visible: false } && Strips(), $"{look}: with {device} the strips are back");
            }
            // A bar that the player hid stays hidden, and neither device changes that.
            _interfaceWindows.Bar.Toggle(); await frames(2);
            require(_interfaceWindows.Bar.Hidden && !Strips() && _hiddenHotkeys is { Visible: true }, $"{look}: F10 hid the bar");
            await press(JoyButton.Misc1); await frames(2);
            require(Hud() && !Compact() && _interfaceWindows.Bar.Hidden, $"{look}: the HUD stands alone over a hidden bar");
            await mouse(); await frames(2);
            require(_interfaceWindows.Bar.Hidden && !Strips() && _hiddenHotkeys is { Visible: true }, $"{look}: the bar is still hidden, with its small windows");
            _interfaceWindows.Bar.Toggle(); await press(JoyButton.Misc1); await frames(2);
            require(Hud(), $"{look}: the HUD is back");
        }

        var life = AreaLife.From(session.QueryHeroLife()!);
        Shows($"Health{(LifeBarRules.PortraitTinted(life.Health, life.MaxHealth) ? ", low" : "")} {life.Health} of {life.MaxHealth}", "the health of the game");
        Shows($"Fatigue {life.Fatigue} of {life.MaxFatigue}", "the fatigue of the game");
        Shows(PadHud.TimeOf(session.QueryClockSnapshot().GameTimestampMs), "the time of the game");
        Shows($"Fate {session.QueryHeroFate()?.Points ?? 0}", "the fate points of the game");
        Shows($" {((IViewerPadHudPort)this).HeroCounter(session).Value}", "the counter of the strip");
        await PadExperienceAsync(require, frames);
        require(_floaters is null || _pad.Hud.Canvas!.Layer < _floaters.Layer, $"the texts of the world lie over the HUD: {_pad.Hud.Canvas!.Layer} under {_floaters?.Layer}");

        require(session.SetPoisonLevel(session.Version, SessionLifeTarget.Hero, 35).Disposition == GameSessionDisposition.Changed, "the hero is poisoned");
        await frames(2); Shows("Poison 35", "the poison");
        session.SetPoisonLevel(session.Version, SessionLifeTarget.Hero, 0);
        if (HeroConcealed) session.ToggleHeroConcealment(session.Version);
        if (session.ToggleHeroConcealment(session.Version).Disposition != GameSessionDisposition.Rejected)
        {
            await frames(2); Shows("Prowling", "the sign of prowling");
            session.ToggleHeroConcealment(session.Version);
        }
        var fought = HeroInCombatMode;
        if (!fought) session.SetCombatMode(session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        await frames(2); Shows("Combat", "the sign of a fight");
        if (!fought) session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
        var log = _messageLog.Keep();
        PostMessage(AreaMessageEntry.Text(AreaMessageKind.Plain, "The pad reads this."), "pad smoke");
        await frames(2); Shows("The pad reads this.", "a message");
        log();

        // A companion: nothing while they are well, then name and health; the frames of the original with the mouse alone.
        var companion = PadCompanionJoins(require);
        try
        {
            await frames(20);
            require(!_pad.Hud.Elements.Any(element => element.Id.StartsWith("companion", StringComparison.Ordinal)) && _followerPortraits is not { Visible: true }, $"a companion who is well does not stand there: {PadHudTexts}");
            var hurt = PadCompanionHurt(require, new LifeDamage { HitPoints = 1 });
            await frames(20); Shows($"{hurt.Health}/{hurt.MaxHealth}", "the hurt companion");
            await mouse(); await frames(2);
            require(_followerPortraits is { Visible: true }, "with the mouse the frames of the followers are back");
            await press(JoyButton.Misc1); await frames(2);
            require(Hud() && _followerPortraits is not { Visible: true }, "with the pad they are not");
            session.Heal(session.Version, _combatHost!.Build(session, companion).Combat!.Target, new LifeHeal { HitPoints = 1000 });
        }
        finally { session.LeaveParty(session.Version, companion, new PartyLeave(Force: true)); BindAreaCompanions(); }

        OpenInventory(); await frames(2);
        require(InventoryOpen && !_pad.Hud.Stands && Strips(), "a window of the original brings its strips");
        await press(JoyButton.B); await frames(2);
        require(!InventoryOpen && Hud(), "B leads back to the HUD");
        require(OpenTargetMode(InterfaceMode.SkillTarget), "a choice of a target opened"); await frames(2);
        require(Hud() && !Strips() && PadPrompts.Contains("B Back"), $"the HUD stays in the choice of a target: \"{string.Join(" | ", PadPrompts)}\"");
        await press(JoyButton.B); await frames(2);
        require(!TargetModeOpen(InterfaceMode.SkillTarget) && Hud(), "B drops the choice");
        await PadHudAsideAsync(require, frames, press, mouse, shift);
        GD.Print("ARC-GPAD-6599 native-smoke pad hud PASS " + PadHudTexts);
    }

    /// <summary>The strip of the way to the next level: it lies on the lower edge, tells what the strip of the mouse's bar counts and follows a gain.</summary>
    private async Task PadExperienceAsync(Action<bool, string> require, Func<int, Task> frames)
    {
        var session = _areaSession!;
        void Told(string when)
        {
            var (whole, rest) = AreaExperienceStripLayout.Split(session.QueryHeroExperience()!.Progress);
            var (lamps, line) = (_pad.Hud.Elements.Where(element => element.Id.StartsWith("experience lamp", StringComparison.Ordinal)).ToArray(), _pad.Hud.Elements.FirstOrDefault(element => element.Id == "experience line"));
            require(lamps.Length == 10 && lamps.Count(lamp => lamp.Part == 1) == whole && Math.Abs(line!.Part - rest / 100d) < 1e-9, $"{when}: {whole} lamps and {rest} percent, shown {lamps.Count(lamp => lamp.Part == 1)} of {lamps.Length} and {line?.Part}");
            require(_pad.Canvas!.Marks.All(mark => mark.Kind != PadMarkKind.Text || mark.Box.Bottom <= PadHud.Strip(_pad.Look).Y), $"{when}: no prompt lies on the strip");
        }
        if (session.QueryHeroExperience() is not { Progress: not null, ToNextLevel: > 2 and var next }) { require(false, "the game has the data of the levels"); return; }
        Told("before");
        require(session.AwardHeroExperience(session.Version, next / 2).Disposition == GameSessionDisposition.Changed, "the hero gains experience");
        await frames(2); Told("after a gain");
    }

    /// <summary>The pictures of the two versions of the strip: by day and by night, in peace and in a round, at the begin of the way, in its middle and near its end.</summary>
    private async Task PadExperienceCapturesAsync(string prefix, string size, Func<int, Task> frames, Func<JoyButton, Task> press, Action<bool, string> require)
    {
        var session = _areaSession!;
        void Gain(int amount) => require(amount <= 0 || session.AwardHeroExperience(session.Version, amount).Disposition == GameSessionDisposition.Changed, "experience " + amount);
        async Task Hour(int hour)
        {
            for (var h = 0; h < 24 && _areaAmbient!.Clock.Hour != hour; h++) { _areaAmbient.AdvanceHours(1, AmbientSector()); LogAreaEvents(_areaAmbient); }
            PushAreaAmbient(); await frames(4);
        }
        foreach (var (scene, hour, round) in new[] { ("day-calm", 13, false), ("night-calm", 23, false), ("day-round", 13, true), ("night-round", 23, true) })
        {
            await Hour(hour);
            if (round) require(session.QueryCombatRound() is not null || session.StartCombatRound(session.Version, AreaCombatWorldNow()).Disposition == GameSessionDisposition.Changed, "a round runs");
            if (session.QueryHeroExperience()!.Progress > 0) Gain(session.QueryHeroExperience()!.ToNextLevel!.Value);
            var step = session.QueryHeroExperience()!.ToNextLevel!.Value;
            foreach (var (state, gain) in new[] { ("0", 0), ("small", step * 4 / 100), ("middle", step * 49 / 100), ("full", step * 44 / 100) })
            {
                Gain(gain);
                foreach (var version in Enum.GetValues<PadExperienceStrip>())
                {
                    _pad.Hud.Strip = version;
                    await press(JoyButton.Misc1); await frames(20);
                    require(_pad.Hud.Stands, "the HUD stands");
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = GetViewport().GetTexture().GetImage();
                    require(image.SavePng(System.IO.Path.GetFullPath($"{prefix}-{size}-{scene}-{state}-{version}.png")) == Error.Ok, "saved");
                }
            }
            if (round) session.EndCombatRound(session.Version);
        }
        _pad.Hud.Strip = PadExperienceStrip.LampsAndLine;
    }

    /// <summary>What comes over the HUD for a moment, the keys that need the strips, the pointer, and the messages the log does not keep.</summary>
    private async Task PadHudAsideAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<Task> shift)
    {
        bool Strips() => _gameBarPanel is { Visible: true };
        void Key(Key key, bool down) => GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });
        // A question, a movie and the cover of a death: no strips behind them.
        HandleCloseRequest(); await frames(3);
        require(QuitAsking && _pad.Hud.Stands && !Strips(), $"no strips behind the quit question: {_pad.Hud.Stands} {Strips()}");
        _quitPanel!.PressForSelfTest(false); await frames(2);
        require(!QuitAsking && _pad.Hud.Stands, "the HUD stands after the answer no");
        _movieActive = true; // in this frame alone: with no movie in its queue the next one ends it
        try { SyncControllerPrompts(); require(WorldModal && _pad.Hud.Stands && !Strips(), $"no strips behind a cover of the world: {_pad.Hud.Stands} {Strips()}"); }
        finally { _movieActive = false; }
        await press(JoyButton.Misc1); await frames(2);

        // The first press of a key that works on the strips counts, though the pad was in hand a moment ago.
        var skills = _gameBar.IsOn(AreaBarButton.Skills);
        Key(Godot.Key.K, true); Key(Godot.Key.K, false); await frames(2);
        require(_gameBar.IsOn(AreaBarButton.Skills) != skills && Strips() && !_pad.Hud.Stands, $"K right after the pad works the strip: {_gameBarNotice}");
        Key(Godot.Key.K, true); Key(Godot.Key.K, false); await frames(2);
        require(_gameBar.IsOn(AreaBarButton.Skills) == skills, "K again takes it back");
        await shift(); await press(JoyButton.Misc1); await frames(2);
        require(_pad.Hud.Stands, "the HUD is back after the key");
        Key(Godot.Key.Enter, true); Key(Godot.Key.Enter, false); await frames(2);
        require(_orderLine.IsOpen && Strips(), "Enter right after the pad opens the typed order in the strip");
        Key(Godot.Key.Enter, true); Key(Godot.Key.Enter, false); await frames(2);
        require(!_orderLine.IsOpen && !WorldModal, "Enter closes the empty line");

        // The pointer that the pad hides explains nothing; one that a trackpad moves is seen, and no floating text stands beside the HUD.
        await mouse(); await frames(2);
        for (long until = 0; _hoverNames is null && SmokeWaiting(ref until);) await frames(1);
        var (view, at) = (GetViewport().GetVisibleRect().Size, (Vector2?)null);
        for (var y = view.Y * .1f; y < view.Y * .8f && at is null; y += 6)
            for (var x = view.X * .05f; x < view.X * .95f && at is null; x += 6)
            {
                if (AreaObjectAtScreen(new(x, y), mask: AreaPointerPick.HoverMask) is null) continue;
                HoverAtForSelfTest(new(x, y));
                if (_hoverText is not null) at = new(x, y);
            }
        require(at is not null, $"something with a name lies in view {view}: names {_hoverNames?.Status}; over the world {_hoverOverWorld}, pointer {!_pad.HidesPointer}, modal {WorldModal} {MainMenuOpen}, focused {_worldFocused}");
        await press(JoyButton.Misc1); await frames(2);
        HoverAtForSelfTest(at);
        require(_pad.HidesPointer && _hoverText is null && _hoverPanel is not { Visible: true }, $"the hidden pointer explains nothing: {_hoverText}");
        GetViewport().PushInput(new InputEventJoypadButton { ButtonIndex = JoyButton.Misc1, Pressed = true, Device = SimulatedPadId });
        GetViewport().PushInput(new InputEventMouseMotion { Position = at!.Value, GlobalPosition = at.Value, Relative = new(60, 0) });
        await frames(3);
        HoverAtForSelfTest(at);
        require(_pad.Hud.Stands && !_pad.HidesPointer && Godot.Input.MouseMode == Godot.Input.MouseModeEnum.Visible, "a trackpad shows the pointer beside the HUD");
        require(_hoverText is not null && _hoverPanel is not { Visible: true }, "and no floating text stands at it");
        // The pointer of a trackpad stands for three seconds of the pad's clock, which each press moves on.
        var rested = _pad.ControllerNow + 4;
        for (long until = 0; !_pad.HidesPointer && _pad.ControllerNow < rested && SmokeWaiting(ref until);) await press(JoyButton.Misc1);
        await frames(2);
        require(_pad.HidesPointer && Godot.Input.MouseMode == Godot.Input.MouseModeEnum.Hidden, "at rest it goes again");
        HoverReleaseForSelfTest();

        // A line that the log shows and does not keep is a message; the explanation of a thing under the pointer is none.
        var kept = _messageLog.Keep();
        PostMessage(AreaMessageEntry.Text(AreaMessageKind.Hover, "A line of a script."), "pad smoke");
        PostMessage(AreaMessageEntry.Text(AreaMessageKind.Hover, "An explanation."), "pad smoke", ofPointer: true);
        await frames(2);
        require(PadHudTexts.Contains("A line of a script.", StringComparison.Ordinal) && !PadHudTexts.Contains("An explanation.", StringComparison.Ordinal), "the line stands, the explanation does not: " + PadHudTexts);
        kept();
    }

    private string PadCompanionJoins(Action<bool, string> require)
    {
        var session = _areaSession!;
        var template = _companionTemplates.FirstOrDefault(t => t.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(t.Speaker) && session.QueryCompanion(t.Entity).Standing == CompanionStanding.Free);
        require(template is not null && session.ForceJoinParty(session.Version, template.Entity).Disposition != GameSessionDisposition.Rejected, "a companion joined");
        BindAreaCompanions();
        return template!.Entity;
    }

    private AreaLife PadCompanionHurt(Action<bool, string> require, LifeDamage damage)
    {
        var session = _areaSession!;
        var companion = _areaCompanions!.Companions.FirstOrDefault(c => c.Standing == CompanionStanding.Following);
        require(companion is not null && _combatHost!.Build(session, companion.Entity).Combat is not null, "the companion follows and has a life: " + _areaCompanions.Status());
        require(session.ApplyDamage(session.Version, _combatHost!.Build(session, companion!.Entity).Combat!.Target, damage).Disposition == GameSessionDisposition.Changed, "the companion is hurt");
        return CompanionLife(companion)!.Value;
    }

    /// <summary>The pictures of the HUD: by day and by night, in peace and in a round, with a hurt companion, a kept-up spell, poison and a message. The game is changed for them and not put back.</summary>
    private async Task PadHudCapturesAsync(string prefix, string size, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Action<bool, string> require)
    {
        var session = _areaSession!;
        async Task Shot(string name)
        {
            await mouse(); await frames(20);
            require(!_pad.Hud.Stands && _gameBarPanel is { Visible: true }, "the strips stand for the picture " + name);
            await Save("strips-" + name);
            await press(JoyButton.Misc1); await frames(20);
            require(_pad.Hud.Stands, "the HUD stands for the picture " + name);
            await Save("hud-" + name);
        }
        async Task Save(string name)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var path = System.IO.Path.GetFullPath($"{prefix}-{size}-{name}.png");
            require(image.SavePng(path) == Error.Ok, "saved " + path);
            GD.Print($"ARC-GPAD-6599 capture {size}-{name}: {PadHudTexts}");
        }
        async Task Hour(int hour)
        {
            for (var h = 0; h < 24 && _areaAmbient!.Clock.Hour != hour; h++) { _areaAmbient.AdvanceHours(1, AmbientSector()); LogAreaEvents(_areaAmbient); }
            PushAreaAmbient(); await frames(4);
        }
        await Hour(13); await Shot("day-calm");
        await Hour(23); await Shot("night-calm");
        if (_areaCompanions!.Companions.All(c => c.Standing != CompanionStanding.Following)) PadCompanionJoins(require);
        PadCompanionHurt(require, new LifeDamage { HitPoints = 9, Fatigue = 6, Poison = 4 });
        StartMaintainedSpellForSmoke(session, SessionSpellCaster.Hero);
        if (AreaLife.From(session.QueryHeroLife()!) is { Health: > 6 } life) session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = life.Health - Math.Max(1, life.MaxHealth / 8), Fatigue = 5, Poison = 12 });
        PostMessage(AreaMessageEntry.Text(AreaMessageKind.Plain, "Your blade is in poor condition and will soon break. Somebody with the skill could mend it."), "pad smoke");
        PostMessage(AreaMessageEntry.Text(AreaMessageKind.Plain, "The chest is locked."), "pad smoke");
        require(session.QueryCombatRound() is not null || session.StartCombatRound(session.Version, AreaCombatWorldNow()).Disposition == GameSessionDisposition.Changed, "a round runs");
        await Shot("night-round");
        await Hour(13);
        PostMessage(AreaMessageEntry.Text(AreaMessageKind.Plain, "The chest is locked."), "pad smoke");
        await Shot("day-round");
        session.EndCombatRound(session.Version);
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { HitPoints = 1000, Fatigue = 1000 }); session.SetPoisonLevel(session.Version, SessionLifeTarget.Hero, 0);
        await frames(4);
    }
}
