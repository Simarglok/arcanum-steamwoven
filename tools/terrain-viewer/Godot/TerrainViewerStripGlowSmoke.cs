using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private static readonly AreaLife GlowFull = new(45, 45, 39, 39, 0);

    /// <summary>The states the pictures show: the hero's life and the progress in thousandths.</summary>
    private static readonly (string Name, AreaLife Life, int Progress)[] GlowStates =
        [("full", GlowFull, 223), ("half", new(24, 45, 16, 39, 0), 500), ("low", new(4, 45, 3, 39, 0), 132), ("empty", new(0, 45, 0, 39, 0), 41), ("poisoned", new(40, 45, 39, 39, 25), 950)];

    // The gauges and a strip of the check's own (the host gives its own one the hero's progress every frame).
    private void GlowShow(AreaGameBarPanel panel, AreaExperienceStripView strip, AreaLife life, int progress, bool atOnce)
    {
        var art = AreaExperienceStripLayout.ArtNumbers.Where(number => panel.ArtFrames(number) is not null).ToDictionary(number => number, number => panel.ArtFrames(number)!);
        // Another game's values stand at once.
        if (atOnce) _heroGauges!.Show(life, panel, false, (null, -1 - _glowTurn++));
        else _heroGauges!.Show(life, panel, false, (null, -_glowTurn));
        strip.Set(progress, art, atOnce);
    }

    private int _glowTurn;

    // The checks of the still light have the movement off. (ARC-UI-6780)
    private bool _glowAlive;

    private void GlowSettings(bool hd, bool glow)
    {
        _gameSettings = _gameSettings with { HdInterface = hd, HdEffects = _gameSettings.HdEffects with { Glow = glow, Strength = _glowStrength, Animation = _glowAlive } };
        SyncInterfaceHd();
    }

    private AreaExperienceStripView GlowStrip(AreaGameBarPanel panel)
    {
        var strip = new AreaExperienceStripView { Glow = panel._glow };
        panel._experience.GetParent().AddChild(strip);
        panel._experience.GetParent().MoveChild(strip, panel._experience.GetIndex());
        panel.SetExperienceShownForSelfTest(false);
        return strip;
    }

    /// <summary>
    /// The switch of the bottom strip's glow and the smooth levels, without a kit: with the switch or the HD option off a new level stands at once; with both on the numbers and the final level are there at once and only the
    /// drawn level is on its way; another game and vials that were hidden show their level at once; at rest nothing is drawn again. (ARC-UI-5807)
    /// </summary>
    private async Task CheckStripLevelsAsync(AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        var (saved, shown) = (_gameSettings, panel.ExperienceShownForSelfTest());
        require(AreaGameSettings.Defaults.HdEffects is { Glow: true, Animation: true }, "the glow and the movement are on by default");
        var strip = GlowStrip(panel);
        var gauges = _heroGauges!;
        var half = new AreaLife(20, 45, 10, 39, 0);
        var (healthRows, fatigueRows) = (LifeBarRules.GaugeFill(20, 45, LifeBarRules.GaugeHeight), LifeBarRules.GaugeFill(10, 39, LifeBarRules.GaugeHeight));
        try
        {
            foreach (var (hd, glow) in new[] { (false, false), (false, true), (true, false), (true, true) })
            {
                GlowSettings(hd, glow);
                await frames(2);
                var smooth = hd && glow;
                require(StripGlow.On == smooth, $"the glow runs only with the HD option and its own switch on (hd={hd} glow={glow})");
                GlowShow(panel, strip, GlowFull, 0, atOnce: true);
                require(gauges._health.Level == LifeBarRules.GaugeHeight && gauges._fatigue.Level == LifeBarRules.GaugeHeight, "another game's level stands at once");
                GlowShow(panel, strip, half, 223, atOnce: false);
                var values = gauges.ValuesForSelfTest();
                require((values.Health, values.Fatigue, values.HealthText, values.FatigueText) == (healthRows, fatigueRows, LifeBarRules.GaugeNumber(20), LifeBarRules.GaugeNumber(10)), $"the final level and the numbers are there at once: {values}");
                require(smooth ? gauges._health.Level > healthRows && gauges._fatigue.Level > fatigueRows : gauges._health.Level == healthRows && gauges._fatigue.Level == fatigueRows, $"the drawn level is on its way only with the glow (hd={hd} glow={glow}): {gauges._health.Level}");
                require(gauges._health.IsProcessing() == smooth && strip.IsProcessing() == smooth, "only a level on its way is stepped");
                for (long until = 0; (gauges._health.IsProcessing() || gauges._fatigue.IsProcessing() || strip.IsProcessing()) && SmokeWaiting(ref until);) await frames(1);
                require(gauges._health.Level == healthRows && gauges._fatigue.Level == fatigueRows, "the level ends on its value");
                var tubes = panel._glow.State.Tubes;
                require(tubes.Take(2).All(burns => burns == 1) && tubes.Skip(2).All(burns => burns == 0), "two whole sections burn at progress 223: " + string.Join(",", tubes));
                var writes = panel._glow.Writes;
                await frames(8);
                require(panel._glow.Writes == writes, "at rest the light is not written again");
            }
            gauges.Show(null, null);
            require(panel._glow.State is { Health: 0, Fatigue: 0 }, "hidden vials give no light");
            gauges.Show(GlowFull, panel, false, (null, -_glowTurn));
            require(gauges._health.Level == LifeBarRules.GaugeHeight && !gauges._health.IsProcessing(), "vials that were hidden show their level at once");
            GlowShow(panel, strip, half, 0, atOnce: false);
            GlowSettings(true, false);
            require(gauges._health.Level == healthRows && !gauges._health.IsProcessing(), "switched off on the way, the level stands");
        }
        finally { await GlowRestoreAsync(panel, strip, saved, shown, frames); }
        GD.Print("ARC-UI-5807 native-smoke strip levels PASS");
    }

    private async Task GlowRestoreAsync(AreaGameBarPanel panel, AreaExperienceStripView strip, AreaGameSettings saved, bool shown, Func<int, Task> frames)
    {
        strip.QueueFree();
        (_glowStrength, _glowAlive, StripGlow.Clock) = (StripGlowStrength.Medium, false, null);
        _gameSettings = saved;
        SyncInterfaceHd();
        panel.SetExperienceShownForSelfTest(shown);
        _heroGaugeStamp = null;
        panel.Relayout();
        await frames(3);
    }

    private StripGlowStrength _glowStrength = StripGlowStrength.Medium;

    private void GlowStrength(StripGlowStrength strength) { _glowStrength = strength; GlowSettings(_gameSettings.HdInterface, _gameSettings.HdEffects.Glow); }

    /// <summary>
    /// The variant "glow" of the Steamwoven bar smoke, over the kit the run was given, at each size of ARC_STEAMWOVEN_SIZES: with the switch off and with empty columns and no whole section the strip is the same to the pixel; the
    /// light reaches the strip beside the columns, and the numbers, the round buttons and the message window keep their pixels. With ARC_AREA_BAR_CAPTURE=PREFIX every state of <see cref="GlowStates"/> is saved for each look
    /// (PREFIX-hud-steamwoven-glow-WxH-LOOK-STATE.png), and with ARC_STRIP_GLOW_FRAMES=DIR the frames of level changes at 60 a second at the first size. (ARC-UI-5807)
    /// </summary>
    private async Task CheckStripGlowAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(SteamwovenKitStore.Root is not null, "the variant glow needs ARC_STEAMWOVEN_KIT");
        var (saved, shown, hudWasShown) = (_gameSettings, panel.ExperienceShownForSelfTest(), _hud?.Visible ?? false);
        if (_hud is not null) _hud.Visible = false;
        var strip = GlowStrip(panel);
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE") is { Length: > 0 };
        try
        {
            if (System.Environment.GetEnvironmentVariable("ARC_STRIP_GLOW_TIMES") == "1") { await MeasureGlowAsync(panel, window, strip, frames, require); return; }
            foreach (var size in SteamwovenSizes())
            {
                // From the second size on the window changes with the light on: the light must follow by itself.
                var lit = size != SteamwovenSizes()[0];
                GlowSettings(true, lit);
                if (lit) { GlowStrength(StripGlowStrength.Medium); var (_, life, progress) = GlowStates.First(state => state.Name == "half"); GlowShow(panel, strip, life, progress, atOnce: true); }
                window.ContentScaleSize = size;
                await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                strip.Kit = panel._experience.Kit;
                await frames(4);
                await WaitFramesResampledAsync(frames);
                using var followed = lit ? Strip() : null;
                Image Strip()
                {
                    var rect = panel.StripRectForSelfTest(AreaBarStrip.Bottom);
                    using var whole = GetViewport().GetTexture().GetImage();
                    return whole.GetRegion(new Rect2I((Vector2I)rect.Position.Round(), (Vector2I)rect.Size.Floor()));
                }
                async Task<Image> Shot(string look, string name, AreaLife life, int progress)
                {
                    GlowSettings(look != "original", look is not ("original" or "off"));
                    if (Enum.TryParse<StripGlowStrength>(look, true, out var strength)) GlowStrength(strength);
                    panel.Relayout();
                    strip.Kit = panel._experience.Kit;
                    await frames(1);
                    GlowShow(panel, strip, life, progress, atOnce: true);
                    await frames(4);
                    await WaitFramesResampledAsync(frames);
                    require(_heroGauges!.ValuesForSelfTest().Health == LifeBarRules.GaugeFill(life.Health, life.MaxHealth, LifeBarRules.GaugeHeight), "the gauges hold the values of the picture");
                    if (capture) await CaptureHudAsync($"steamwoven-glow-{size.X}x{size.Y}-{look}-{name}", frames);
                    return Strip();
                }
                var unit = 0f;
                int Differ(Image a, Image b, Rect2? units = null)
                {
                    var area = units is { } part ? new Rect2I((Vector2I)(part.Position * unit).Ceil(), (Vector2I)(part.Size * unit).Floor()) : new Rect2I(Vector2I.Zero, a.GetSize());
                    using var one = a.GetRegion(area); using var two = b.GetRegion(area);
                    var (x, y, count) = (one.GetData(), two.GetData(), 0);
                    for (var i = 0; i < x.Length; i++) if (x[i] != y[i]) count++;
                    return count;
                }
                // Only the living strip, for its clips and pictures.
                if (System.Environment.GetEnvironmentVariable("ARC_STRIP_LIFE_ONLY") == "1") { await CheckStripLifeAsync(panel, strip, Strip, size, frames, require); continue; }
                foreach (var (name, life, progress) in GlowStates)
                {
                    using var off = await Shot("off", name, life, progress);
                    require(panel._glow.State.Shown == false, "switched off the strip has no shader");
                    unit = panel.StripScale;
                    foreach (var strength in Enum.GetValues<StripGlowStrength>())
                    {
                        using var on = await Shot(strength.ToString().ToLowerInvariant(), name, life, progress);
                        var where = $"[{size} {name} {strength}]";
                        if (name == "empty") { require(Differ(off, on) == 0, $"{where} an empty column and an unlit lamp give no light: {Differ(off, on)}"); continue; }
                        require(panel._glow.State.Shown && Differ(off, on, new Rect2(8, 90, 6, 28)) > 0 && Differ(off, on, new Rect2(746, 90, 8, 28)) > 0, $"{where} the light falls beside both columns");
                        if (name == "half" && strength == StripGlowStrength.Medium && followed is not null) require(followed.GetSize() == on.GetSize() && Differ(followed, on) == 0, $"{where} the light followed the window's new size: {Differ(followed, on)} bytes differ");
                        if (name == "half") require(Differ(off, on, new Rect2(16, 58, 24, 6)) > 0, $"{where} the light falls on the empty glass over the liquid");
                        require(Differ(off, on, new Rect2(15, 113, 26, 5)) == 0, $"{where} the liquid keeps its pixels");
                        foreach (var (what, rect) in GlowKept()) require(Differ(off, on, rect) == 0, $"{where} {what} keeps its pixels: {Differ(off, on, rect)} bytes differ");
                    }
                    using var again = await Shot("off", name, life, progress);
                    require(Differ(off, again) == 0, $"[{size} {name}] switched off again the strip is as before: {Differ(off, again)}");
                }
                // The HD option is switched once a size: each switch reads the pack anew. Without captures one picture is enough: the living strip is checked after HD was off and on. (ARC-UI-6803)
                foreach (var (name, life, progress) in capture ? GlowStates : GlowStates.Take(1)) (await Shot("original", name, life, progress)).Dispose();
                await CheckStripLifeAsync(panel, strip, Strip, size, frames, require);
                if (size == SteamwovenSizes()[0]) await RecordGlowAsync(panel, strip, frames, require);
            }
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWasShown;
            await GlowRestoreAsync(panel, strip, saved, shown, frames);
        }
        GD.Print("ARC-UI-5807 native-smoke strip glow PASS");
    }

    /// <summary>What the light must not touch, in the strip's units: the two numbers, the text and the ground of the message window, the faces of the four round buttons.</summary>
    private static IEnumerable<(string What, Rect2 Rect)> GlowKept()
    {
        foreach (var slot in new[] { BarNumberRules.Health, BarNumberRules.Fatigue })
        {
            var (x, y, width, height) = BarNumberRules.Slot(slot);
            yield return ("the number " + slot, new Rect2(x, y - AreaGameBarLayout.BottomTop, width, height));
        }
        yield return ("the message window", new Rect2(212, 62, 378, 80));
        foreach (var (x, y) in new[] { (86, 16), (693, 15), (649, 53), (693, 98) }) yield return ("the round button at " + x + "," + y, new Rect2(x + 6, y + 6, 27, 27));
    }

    // ARC_STRIP_GLOW_TIMES=1: the frame time with no cap at the first size, the switch off, on at rest and on while the levels change all the time, in turns; nothing is judged. For a `--kind solo` run.
    private async Task MeasureGlowAsync(AreaGameBarPanel panel, Window window, AreaExperienceStripView strip, Func<int, Task> frames, Action<bool, string> require)
    {
        var size = SteamwovenSizes()[0];
        window.ContentScaleSize = size;
        await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
        var (cap, vsync) = (Engine.MaxFps, DisplayServer.WindowGetVsyncMode());
        // The frame's own work: from its start to the end of its drawing, without the wait for the screen.
        var (work, began) = (new List<double>(), 0ul);
        void Begin() => began = Time.GetTicksUsec();
        void Drawn() => work.Add((Time.GetTicksUsec() - began) / 1000.0);
        GetTree().ProcessFrame += Begin;
        RenderingServer.Singleton.FramePostDraw += Drawn;
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        try
        {
            for (var round = 1; round <= 4; round++)
                foreach (var phase in new[] { "off", "on-rest", "alive-rest", "alive-low", "on-moving" })
                {
                    _glowAlive = phase.StartsWith("alive", StringComparison.Ordinal);
                    GlowSettings(true, phase != "off");
                    panel.Relayout();
                    strip.Kit = panel._experience.Kit;
                    GlowShow(panel, strip, phase == "alive-low" ? new(5, 45, 4, 39, 0) : GlowFull, 223, atOnce: true);
                    await frames(30);
                    var (times, writes) = (new List<double>(), panel._glow.Writes);
                    work.Clear();
                    var cpu = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime;
                    var (start, last) = (Time.GetTicksUsec(), Time.GetTicksUsec());
                    while (last - start < 2_500_000)
                    {
                        Engine.MaxFps = 0; // the pacing of the game sets its cap every frame
                        if (phase.EndsWith("moving", StringComparison.Ordinal) && !_heroGauges!._health.IsProcessing())
                        {
                            var down = _heroGauges._health.Filled == LifeBarRules.GaugeHeight;
                            GlowShow(panel, strip, down ? new(5, 45, 5, 39, 0) : GlowFull, down ? 950 : 223, atOnce: false);
                        }
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        var now = Time.GetTicksUsec();
                        times.Add((now - last) / 1000.0); last = now;
                    }
                    var cpuFrame = (System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / times.Count;
                    var written = panel._glow.Writes - writes;
                    // Drawn again and again without the screen, whose own rate would hide the cost.
                    const int Draws = 300;
                    var drawn = Time.GetTicksUsec();
                    for (var i = 0; i < Draws; i++)
                    {
                        if (phase == "on-moving") panel._glow.Columns(40 + i % 2, false, 40 + i % 2);
                        RenderingServer.ForceDraw(swapBuffers: false);
                    }
                    var draw = (Time.GetTicksUsec() - drawn) / 1000.0 / Draws;
                    times.Sort(); work.Sort();
                    GD.Print(FormattableString.Invariant($"ARC-UI-5807 frame-time {size} round={round} {phase} frames={times.Count} median={times[times.Count / 2]:F3}ms p95={times[times.Count * 95 / 100]:F3}ms work-median={work[work.Count / 2]:F3}ms work-p95={work[work.Count * 95 / 100]:F3}ms cpu={cpuFrame:F3}ms/frame draw-without-screen={draw:F3}ms light-writes={written}"));
                }
        }
        finally
        {
            GetTree().ProcessFrame -= Begin;
            RenderingServer.Singleton.FramePostDraw -= Drawn;
            Engine.MaxFps = cap; DisplayServer.WindowSetVsyncMode(vsync);
        }
    }

    // Level changes stepped by hand, one picture for each 60th of a second that changes the strip; the list names the time each stands.
    private async Task RecordGlowAsync(AreaGameBarPanel panel, AreaExperienceStripView strip, Func<int, Task> frames, Action<bool, string> require)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_STRIP_GLOW_FRAMES") is not { Length: > 0 } folder) return;
        System.IO.Directory.CreateDirectory(folder);
        foreach (var strength in Enum.GetValues<StripGlowStrength>())
        {
            var list = new List<string>();
            GlowStrength(strength); GlowSettings(true, true);
            strip.Kit = panel._experience.Kit;
            var gauges = _heroGauges!;
            async Task Save(double seconds)
            {
                await frames(2);
                var rect = panel.StripRectForSelfTest(AreaBarStrip.Bottom);
                using var whole = GetViewport().GetTexture().GetImage();
                using var part = whole.GetRegion(new Rect2I((Vector2I)rect.Position.Round(), (Vector2I)rect.Size.Floor()));
                var name = $"{strength.ToString().ToLowerInvariant()}-{list.Count / 2:000}.png";
                require(part.SavePng(System.IO.Path.Combine(folder, name)) == Error.Ok, "a frame is saved");
                list.Add($"file '{name}'"); list.Add(FormattableString.Invariant($"duration {seconds:F4}"));
            }
            GlowShow(panel, strip, GlowFull, 132, atOnce: true);
            await Save(1);
            foreach (var (life, progress) in new (AreaLife, int)[] { (new(31, 45, 30, 39, 0), 132), (new(6, 45, 9, 39, 0), 223), (new(45, 45, 39, 39, 0), 223), (new(0, 45, 0, 39, 0), 223), (GlowFull, 132) })
            {
                GlowShow(panel, strip, life, progress, atOnce: false);
                var nodes = new Node[] { gauges._health, gauges._fatigue, strip };
                while (nodes.Any(node => node.IsProcessing()))
                {
                    var moving = nodes.Where(node => node.IsProcessing()).ToArray();
                    foreach (var node in moving) { node._Process(1 / 60.0); }
                    var going = nodes.Where(node => node.IsProcessing()).ToArray();
                    foreach (var node in going) node.SetProcess(false);
                    await Save(1 / 60.0);
                    foreach (var node in going) node.SetProcess(true);
                }
                await Save(1);
            }
            System.IO.File.WriteAllLines(System.IO.Path.Combine(folder, strength.ToString().ToLowerInvariant() + ".txt"), list);
        }
    }
}
