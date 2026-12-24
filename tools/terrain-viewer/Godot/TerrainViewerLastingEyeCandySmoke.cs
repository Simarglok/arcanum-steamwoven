using Arcanum.Data.Magic;
using Arcanum.Session;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>A maintained spell with a looping, sounding eye candy the stream and roundtrip stages keep up on the hero (and, for the round trip, on an NPC that stays behind).</summary>
    private sealed record LastingEyeCandy(string Stage, int Spell, int Run, GoalHandle Handle, int Entry, string? Npc, int? NpcRun, GoalHandle? NpcHandle)
    {
        /// <summary>The first frame that broke the rule, reported at the end so the capture shows it.</summary>
        public string? Broken { get; set; }
        public int Frames { get; set; }
        public int SoundsAsked { get; set; }
    }

    // ARC-MAGIC-5467 (part of the stages "stream" and "roundtrip" with a hero; ledger ES10): a maintained spell keeps its looping picture and its one voice over a rebuilt cast host (a door change) and a window move, and has them again
    // after a map change; ARC_LASTING_EYE_CANDY_CAPTURE (an absolute directory) keeps pictures of the hero, which stay local.
    private async Task<LastingEyeCandy?> BeginLastingEyeCandyAsync(string stage, bool npc)
    {
        if (_areaSession is not { } session || session.QueryHero() is null) return null;
        for (long until = 0; (SpellCasterNow() is null || EyeCandyTable is null || ExtraArt() is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        LastingRequire(SpellCasterNow() is not null && EyeCandyTable is not null, "the cast host and the eye candy table are built");
        LastingPlace();
        bool Lasts(int spell, out int entry)
        {
            entry = -1;
            foreach (var place in new[] { SpellEyeCandyTable.Destination, SpellEyeCandyTable.SecondaryDestination })
                if (EyeCandyTable!.Entry(spell, place) is { Art: not null, Sound: >= 0 } e && (e.Flags & SpellEyeCandyFlags.Forever) != 0) { entry = SpellEyeCandyRules.EntryIndex(spell, place); return true; }
            return false;
        }
        // frames: counts the college spells, not frames
        for (var spell = 0; spell < 80; spell++)
        {
            if (!Lasts(spell, out var entry)) continue;
            if (await LastingCastAsync(spell, entry, SessionSpellCaster.Hero) is not { } hero) continue;
            (string Id, int Run, GoalHandle Handle)? other = null;
            if (npc)
            {
                var here = HeroWorldCell()!.Value;
                var npcs = _readyArea!.Snapshot.Objects.Where(o => o.Type == 16 && o.WorldX is not null && o.WorldY is not null).ToArray();
                foreach (var row in npcs.OrderBy(o => Math.Max(Math.Abs(o.WorldX!.Value - here.X), Math.Abs(o.WorldY!.Value - here.Y))).Take(8))
                    if (_spellCastMap!.IdOf(row.Key) is { } id && await LastingCastAsync(spell, entry, id) is { } left) { other = (id, left.Run, left.Handle); break; }
                // ARC-DEV-5617: only a window without a single NPC (the generated wilderness) leaves the NPC's part out, by name; where one stands, none that takes the spell is a failure.
                LastingRequire(other is not null || npcs.Length == 0, "a spell lasts on an NPC near the hero");
                if (npcs.Length == 0) GD.Print($"ARC-MAGIC-5467 lasting-eye-candy SKIPPED part=npc-left-behind stage={stage} map={_readyMapName} (no NPC in the window)");
            }
            _eyeCandySoundsForSelfTest.Clear();
            var lasting = new LastingEyeCandy(stage, spell, hero.Run, hero.Handle, entry, other?.Id, other?.Run, other?.Handle);
            var voices = _eyeCandyVoices.ToArray();
            // A door change: the host's stamp is another one, so it is built anew over the same map and session.
            _spellCasterStamp = null;
            LastingRequire(SpellCasterNow() is not null, "the cast host is built again");
            LastingFrame(lasting);
            LastingRequire(lasting.Broken is null, "after a rebuilt cast host: " + lasting.Broken);
            LastingRequire(_eyeCandyVoices.SequenceEqual(voices), "the voices are the same after a rebuilt cast host");
            await LastingShotAsync(stage + "-before");
            GD.Print($"ARC-MAGIC-5467 lasting-eye-candy begin stage={stage} spell={spell} entry={entry} run={hero.Handle.Slot}.{hero.Handle.RunId} npc={other?.Id ?? "none"} voices={voices.Length} audio={_audio is not null}");
            return lasting;
        }
        LastingRequire(false, "no spell with a lasting, sounding eye candy starts on the hero");
        return null;
    }

    // The hero where it stands, with the smoke's own clock from its start.
    private void LastingPlace()
    {
        var grid = (AreaGridSession)_worldActor.Session!;
        AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, grid.Snapshot, grid.Chart), grid.State.CommittedCell);
    }

    private async Task<(int Run, GoalHandle Handle)?> LastingCastAsync(int spell, int entry, string target)
    {
        var attempt = SpellCasterNow()!.CastByScript(null, spell, target, free: true, unresistable: true);
        if (attempt.Outcome != SpellCastAttemptOutcome.Started || attempt.RunId is not { } run) return null;
        // frames: the spell begins by its own event and its eye candy by its first step, on the smoke's own clock
        for (var i = 0; i < 40; i++)
        {
            TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame();
            if (ShownEyeCandyHost?.Shown().FirstOrDefault(s => s.Owner == target && s.Eye.Entry == entry && s.Eye.Tag == run) is { } shown) { AreaSmokeFrame(); return (run, shown.Handle); }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (_areaSession!.QuerySpellRuns()[run] is not null) SpellCasterNow()!.Act(new(SessionSpellRunActionKind.ForceEnd, run));
        return null;
    }

    // One frame and its check.
    private void LastingFrame(LastingEyeCandy lasting) { AreaSmokeFrame(); LastingCheck(lasting); }

    // The hero's effect is shown once, by the run it started with, drawn, and holds one voice; the first break is kept.
    private void LastingCheck(LastingEyeCandy? lasting)
    {
        if (lasting is null || _readyArea is null) return;
        lasting.Frames++;
        lasting.SoundsAsked = _eyeCandySoundsForSelfTest.Count(s => s.Loop && s.Owner == SessionSpellCaster.Hero && s.Entry == lasting.Entry);
        if (lasting.Broken is not null) return;
        var shown = (ShownEyeCandyHost?.Shown() ?? []).Where(s => s.Owner == SessionSpellCaster.Hero && s.Eye.Entry == lasting.Entry).ToArray();
        var label = $"r{lasting.Handle.Slot}.{lasting.Handle.RunId}:";
        var voices = _eyeCandyVoices.Keys.Count(k => k.Entry == lasting.Entry && k.Run == lasting.Handle);
        if (shown.Length != 1 || shown[0].Handle != lasting.Handle) lasting.Broken = $"frame {lasting.Frames}: {shown.Length} effects on the hero";
        else if (!_eyeCandyBodies.Keys.Any(k => k.ObjectIdSha256.StartsWith(label, StringComparison.Ordinal))) lasting.Broken = $"frame {lasting.Frames}: the effect is not drawn";
        else if (_audio is not null && voices != 1) lasting.Broken = $"frame {lasting.Frames}: {voices} voices held";
    }

    // The window moved under the effect: the same run, voice and picture all the way, no sound asked again; then the spell's end takes them off.
    private async Task EndLastingWindowMoveAsync(LastingEyeCandy? lasting, int moves)
    {
        if (lasting is null) return;
        LastingCheck(lasting);
        await LastingShotAsync(lasting.Stage + "-after");
        LastingRequire(lasting.Broken is null, "over a window move: " + lasting.Broken);
        LastingRequire(lasting.SoundsAsked == 0, $"no window move starts the sound again ({lasting.SoundsAsked})");
        LastingEnd(lasting);
        GD.Print("ARC-MAGIC-5467 native-smoke lasting-eye-candy PASS stage=stream" + $" spell={lasting.Spell} moves={moves} frames={lasting.Frames}");
    }

    // The hero is on the next map: the NPC's effect ended with the map left, the hero's begins again within its first frames, with its sound asked once.
    private async Task ArrivedLastingEyeCandyAsync(LastingEyeCandy? lasting, string arrival)
    {
        if (lasting is null) return;
        _eyeCandySoundsForSelfTest.Clear();
        for (long until = 0; SpellCasterNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        LastingPlace();
        // frames: the first steps on the new map, on the smoke's own clock
        for (var i = 0; i < 3; i++) { TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); }
        LastingCheck(lasting);
        await LastingShotAsync($"{lasting.Stage}-{arrival}");
        LastingRequire(lasting.Broken is null, $"{arrival}: {lasting.Broken}");
        LastingRequire(_areaSession!.QuerySpellRuns()[lasting.Run] is not null, $"{arrival}: the maintained spell goes on");
        LastingRequire(lasting.NpcHandle is not { } left || !_areaSession.QueryGoals().TryGet(left, out _), $"{arrival}: the effect of the NPC left behind ended");
        var asked = _eyeCandyVoices.Count(v => v.Key.Run == lasting.Handle && v.Value is not null);
        GD.Print($"ARC-MAGIC-5467 lasting-eye-candy {arrival} map={_readyMapName} voices={asked} sounds={lasting.SoundsAsked}");
    }

    private void EndLastingRoundTrip(LastingEyeCandy? lasting)
    {
        if (lasting is null) return;
        LastingEnd(lasting);
        GD.Print("ARC-MAGIC-5467 native-smoke lasting-eye-candy PASS stage=roundtrip" + $" spell={lasting.Spell} npc={lasting.Npc ?? "none"} frames={lasting.Frames}");
    }

    // ARC-DEV-5617: the window has no exit to another map, so the spells end here, the NPC's too (they stay on no later stage) and the arrivals are reported as not checked.
    private void SkipLastingRoundTrip(LastingEyeCandy? lasting)
    {
        if (lasting is null) return;
        if (lasting.NpcRun is { } left) SpellCasterNow()!.Act(new(SessionSpellRunActionKind.ForceEnd, left));
        LastingEnd(lasting);
        GD.Print($"ARC-MAGIC-5467 lasting-eye-candy SKIPPED part=map-change stage={lasting.Stage} map={_readyMapName} (no usable exit to another map in the window)");
    }

    private void LastingEnd(LastingEyeCandy lasting)
    {
        SpellCasterNow()!.Act(new(SessionSpellRunActionKind.ForceEnd, lasting.Run));
        // frames: the end's own eye candy goes on, the lasting one is gone
        for (var i = 0; i < 3; i++) { TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); }
        LastingRequire(!(ShownEyeCandyHost?.Shown().Any(s => s.Handle == lasting.Handle) ?? false) && !_eyeCandyVoices.Keys.Any(k => k.Run == lasting.Handle), "the spell's end takes the picture and the voice off");
    }

    private async Task LastingShotAsync(string name)
    {
        var folder = OS.GetEnvironment("ARC_LASTING_EYE_CANDY_CAPTURE");
        if (folder.Length == 0) return;
        var hudWas = _hud is not null && _hud.Visible;
        if (_hud is not null) _hud.Visible = false;
        _camera!.ResetWorld(WorldAnchor, WorldViewport, 2); PublishWorldSelection();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(folder);
        using var image = GetViewport().GetTexture().GetImage();
        image.SavePng(System.IO.Path.Combine(folder, name + ".png"));
        if (_hud is not null) _hud.Visible = hudWas;
        _camera.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
    }

    private static void LastingRequire(bool value, string why)
    {
        if (value) return;
        GD.Print("ARC-MAGIC-5467 lasting-eye-candy smoke FAIL: " + why);
        throw new InvalidOperationException("AREA_LASTING_EYE_CANDY_SMOKE_FAILED");
    }
}
