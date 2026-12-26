using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (the follower-home stage, once on the companion's home map and once where it was carried to): its attack, fidget and alerted barks ask for their cues on its own tile (0x4F0ED0, 0x41B930),
    // a script reads the facing it stands in (0x447E89), and Polymorph draws it as the monster until the END (0x452B00, 0x452CD0). ARC_COMPANION_READERS_CAPTURE (a path prefix) saves views; they stay local (ARC-RENDER-5886).
    private async Task CheckCompanionReadersSmokeAsync(string entity, string where, Action<bool, string> require)
    {
        if (_combatHost is null || _canvas is null || _readyArea is not { } area || _areaSession is not { } session || ExtraArt() is null) { GD.Print("ARC-RENDER-5886 native-smoke companion-readers NONE (no session or content)"); return; }
        var (aiBefore, focused, hudWas) = (_aiForSmoke, _worldFocused, _hud?.Visible ?? false);
        var capture = System.Environment.GetEnvironmentVariable("ARC_COMPANION_READERS_CAPTURE");
        _worldFocused = false; _aiForSmoke = true;
        int? run = null;
        AreaCompanion Companion() => _areaCompanions!.Companions.Single(c => c.Entity == entity);
        async Task Settle(int frames)
        {
            for (var i = 0; i < frames; i++) { TechSmokeFrame(); FlushSpellLog(null); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        }
        async Task Until(Func<bool> done, string why)
        {
            // frames: each iteration steps the synthetic world clock
            for (var i = 0; i < 120 && !done(); i++) await Settle(1);
            require(done(), $"{where}: {why}");
        }
        // The art class of the companion's body on the canvas (what the player sees); null when a roof hides it.
        uint? DrawnClass()
        {
            if (_canvas!.AreaVisibleCommands.SingleOrDefault(c => c.Identity == Companion().Key) is not { } body) return _canvas.AreaRoofCovers(Companion().Key) ? null : 0;
            return (TryBodyVisual(body.Visual, out var shown) ? shown : Companion().Template.Visuals[body.Visual]).RawArt >> 28;
        }
        async Task Shot(string name, IReadOnlyList<AreaDrawCommand>? bodies)
        {
            if (capture is not { Length: > 0 }) return;
            var at = _areaCompanions!.Commands().Single(c => c.Identity == Companion().Key).Destination;
            _camera!.ResetWorld(new GamepadLab.Core.Vec2(at.X + at.Width / 2d, at.Y + at.Height / 2d), WorldViewport, 2);
            if (_hud is not null) _hud.Visible = false;
            for (var i = 0; i < 3; i++) { _canvas!.SetAreaMovingBodies(bodies); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            _canvas!.SetAreaMovingBodies(AreaMovingCommands());
            require(image is not null && image.SavePng($"{capture}-{where}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        try
        {
            for (long until = 0; (AreaAiHostNow() is null || SpellCasterNow() is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            require(AreaAiHostNow() is { } host && SpellCasterNow() is not null && !host.Scene.Npcs.Any(n => n.Entity == entity), $"{where}: the AI scene's own list leaves the companion out");
            // A step it is on ends first: only a settled companion turns.
            // frames: each iteration steps the synthetic world clock
            for (var i = 0; i < 100 && Companion().Grid.State.Phase != MovementPhase.Settled; i++) await Settle(1);

            var row = KnownObjects()?.Critter(entity);
            require(row is { WorldX: not null } && LiveWorldCell(row) == _areaCompanions!.WorldCell(Companion().Speaker), $"{where}: a bark sounds on the companion's own tile");
            string Asked(string kind, Action play)
            {
                play();
                require(_cueNotice?.StartsWith(kind + " ", StringComparison.Ordinal) == true, $"{where}: the {kind} asked for its cue: {_cueNotice}");
                return _cueNotice!;
            }
            var alerted = AiAlertedSound(entity);
            require(alerted is not null, $"{where}: the companion has an alerted bark");
            string[] cues = [Asked("attacking bark", () => PlayNpcAttackStartSounds(entity, bark: true)), Asked("fidget bark", () => PlayNpcFidgetBark(entity)), Asked("alerted bark", () => PlayNpcSoundId(entity, alerted, "alerted bark"))];

            var map = Companion().Template.MapFacing;
            var away = (NeighborDirection)(((int)map + 4) % 8);
            _areaCompanions!.FaceTo(entity, RoutePlanner.Neighbor(Companion().Grid.State.CommittedCell, away));
            require(ScriptNpcFacing(entity) == away, $"{where}: a script reads the facing the companion stands in: {ScriptNpcFacing(entity)}, wanted {away}");

            var own = DrawnClass();
            require(own != 12, $"{where}: the companion is first drawn as itself");
            var attempt = SpellCasterNow()!.CastByScript(null, 49, entity, free: true, unresistable: true);
            require(attempt.RunId is not null, $"{where}: Polymorph started: {attempt.Outcome}");
            run = attempt.RunId;
            await Until(() => session.QueryTraitArt(entity) is not null, "Polymorph put a monster body on the companion");
            var art = session.QueryTraitArt(entity)!.Value;
            await Settle(3);
            require(DrawnClass() is null or 12, $"{where}: the companion is drawn as the monster: class {DrawnClass()}");
            require(_bodies.BodyVisualOf(area, entity) is { } monster && monster.RawArt >> 28 == 12 && (monster.RawArt >> 23 & 31) == art.Species, $"{where}: its steps and attacks are read from the monster's art");
            // The spell's own eye candy is over in the saved views.
            if (capture is { Length: > 0 }) await Settle(60);
            // What it was before: every other body as it is, the companion as its template draws it.
            var template = _areaCompanions!.Commands().Single(c => c.Identity == Companion().Key);
            await Shot("before", [.. AreaMovingCommands()!.Select(c => c.Identity == Companion().Key ? template : c)]);
            await Shot("after", AreaMovingCommands());

            SpellCasterNow()!.Act(new(SessionSpellRunActionKind.ForceEnd, run!.Value));
            FlushSpellLog(null);
            await Until(() => session.QueryTraitArt(entity) is null, "the END took the monster body off");
            run = null;
            await Settle(3);
            require(DrawnClass() is var back && (back is null || back != 12), $"{where}: the companion is drawn as itself again");
            GD.Print((where == "home" ? "ARC-RENDER-5886 native-smoke companion-readers-home PASS" : "ARC-RENDER-5886 native-smoke companion-readers-away PASS") + $" companion={entity} map={CurrentAreaMap} home={Companion().Template.Home.RuntimeMap} species={art.Species} drawn={(own is null ? "under a roof" : "class 12")} facing={(int)away} mapFacing={(int)map} cues=\"{string.Join("; ", cues)}\"");
        }
        finally
        {
            if (run is { } open && session.QuerySpellRuns()[open] is not null) { SpellCasterNow()?.Act(new(SessionSpellRunActionKind.ForceEnd, open)); FlushSpellLog(null); }
            if (_hud is not null) _hud.Visible = hudWas;
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            _worldFocused = focused; _aiForSmoke = aiBefore; if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
    }
}
