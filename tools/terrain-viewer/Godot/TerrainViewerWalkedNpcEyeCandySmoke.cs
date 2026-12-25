using Arcanum.Data.Terrain;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-RENDER-5382 (part of stage "walked-offset", only when named; ledger WO5): the blood of a hit on an NPC the AI walks keeps the body's anchor in every frame of the step, before and after the half-step,
    // and is ordered at the body's cell. ARC_WALKED_OFFSET_CAPTURE (an absolute directory) keeps three PNGs of the step; they stay local (derived from the player's art).
    private async Task RunWalkedNpcEyeCandySmokeAsync(TerrainLoadResult? mapMode)
    {
        const string Name = "ARC-RENDER-5382 native-smoke walked-eye-candy ";
        const int StepMs = 1600, BloodIndex = 9; // the middle blood of a hit (0x433020, HitGoreRules.Index)
        for (long until = 0; _areaSession?.QueryHero() is not null && (ExtraArt() is null || !InventoryActive) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession?.QueryHero() is null || _canvas is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession || !InventoryActive)
        { GD.Print(Name + "NONE (needs --hero, an area session and the inventory)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        AreaSmokePlace(mapMode is { Area: { } loaded, AreaStepSnapshot: { } steps } ? new AreaMapRuntime(loaded.Snapshot, steps, loaded.Plan.Chart) : _areaTransitions!.Current,
            ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
        // A placement restarts the smoke clock in tenths of a second; the frames here are twentieths.
        _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
        _aiForSmoke = true;
        AreaAiHost? built = null;
        for (long until = 0; _areaSession?.QueryHero() is not null && (built = AreaAiHostNow()) is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (built is not { } host || !ReferenceEquals(host.Session, _areaSession)) { _aiForSmoke = false; RestoreClock(); GD.Print(Name + "NONE (no AI host)"); return; }
        void RestoreClock()
        {
            _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-5382 walked-eye-candy smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_WALKED_EYE_CANDY_SMOKE_FAILED");
        }
        var capture = OS.GetEnvironment("ARC_WALKED_OFFSET_CAPTURE");
        var hudWas = _hud is not null && _hud.Visible;
        // The NPC with the largest map offset (its parts must take it too), else any with a body.
        var npc = host.Scene.Npcs.Where(n => NpcT0Body(n.Row.Key) is not null).OrderByDescending(n => Math.Abs(n.MapOffset.X) + Math.Abs(n.MapOffset.Y)).FirstOrDefault();
        AreaAiMover? before = null;
        using var text = WithTextClockHeld();
        var shots = 0;
        // The session's place of the NPC, which the host's own step records with the mover's.
        void Place(CellCoord cell, NeighborDirection facing)
        {
            var placed = _areaSession!.RecordNpcPlace(_areaSession.Version, new Arcanum.Session.SessionMapId(host.Scene.RuntimeMap), npc!.Entity, cell, facing);
            Require(placed.Failure == Arcanum.Session.GameSessionFailure.None, "the NPC's place is recorded: " + placed.Failure);
        }
        try
        {
            Require(npc is not null, "no NPC with a body");
            before = host.Movers.Of(npc!.Entity);
            for (long until = 0; SpellCasterNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(SpellCasterNow() is not null, "the map's cast host is built (spell data " + _spellData?.Status + ")");
            var entry = EyeCandyEntryRef.Make(EyeCandyList.Anim, BloodIndex) ?? throw new InvalidOperationException("AREA_WALKED_EYE_CANDY_ENTRY");
            int first = 0, second = 0, failures = 0, frames = 0;
            var worst = "";
            await WithAreaSmokeCameraHeld(async () =>
            {
                var tile = TerrainGeometry.Project(checked((int)(npc.Origin.X - area.Plan.Chart.OriginX)), checked((int)(npc.Origin.Y - area.Plan.Chart.OriginY)));
                _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 2);
                if (capture.Length > 0 && _hud is not null) _hud.Visible = false;
                // The first frames bring the world clock to the stage's own time.
                for (var i = 0; i < 5; i++) { TechSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                // The AI may have stepped the NPC in those frames: it starts at its map cell.
                host.Movers.Restore(npc.Entity, npc.Row.Key, npc.Origin, npc.Origin, NeighborDirection.XPlus, npc.MapOffset, keepOffset: true);
                var next = new CellCoord(npc.Origin.X + 1, npc.Origin.Y);
                host.Movers.Step(npc.Entity, npc.Row.Key, npc.Origin, next, host.NowMs, StepMs, mapOffset: npc.MapOffset);
                Place(next, NeighborDirection.XPlus);
                var captured = capture.Length == 0;
                for (long until = 0; host.Movers.Of(npc.Entity) is { From: not null } mover && mover.Cell == next && SmokeWaiting(ref until);)
                {
                    if (!(ShownEyeCandyHost?.Shown().Any(o => o.Owner == npc.Entity) ?? false)) Require(EyeCandyHostNow()?.Play(npc.Entity, entry, 0, -1) == true, "the blood plays");
                    TechSmokeFrame(); frames++;
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    var labels = (ShownEyeCandyHost?.Shown() ?? []).Where(o => o.Owner == npc.Entity).Select(o => $"r{o.Handle.Slot}.{o.Handle.RunId}:").ToArray();
                    var parts = _eyeCandyBodies.Where(b => labels.Any(l => b.Key.ObjectIdSha256.StartsWith(l, StringComparison.Ordinal))).Select(b => b.Value).ToArray();
                    var progress = host.Movers.Of(npc.Entity)?.Progress(host.NowMs) ?? 1;
                    if (parts.Length == 0 || progress is <= 0 or >= 1) continue;
                    var body = AiMoverCommands().FirstOrDefault(c => c.Identity == npc.Row.Key);
                    Require(body is not null, "no moving body");
                    var hot = body!.Hot ?? (0, 0); var (bodyX, bodyY) = (body.Destination.X + hot.X, body.Destination.Y + hot.Y);
                    // ARC-UI-5699: and so do its bubble and its damage line.
                    if (TextOffBody(npc.Entity, bodyX, bodyY) is { } off) { failures++; if (worst.Length == 0) worst = $"at {progress:0.00} {off}"; }
                    foreach (var part in parts)
                    {
                        // A scaled part's hot spot is scaled with it (rounded once more than the drawn rectangle).
                        double x = part.Destination.X + (double)(part.Hot?.X ?? 0) * part.Destination.Width / part.Source.Width, y = part.Destination.Y + (double)(part.Hot?.Y ?? 0) * part.Destination.Height / part.Source.Height;
                        if (Math.Abs(x - bodyX) <= 1.5 && Math.Abs(y - bodyY) <= 1.5 && (part.MapX, part.MapY, part.SecondRank) == (body.MapX, body.MapY, body.SecondRank)) continue;
                        failures++;
                        if (worst.Length == 0) worst = $"at {progress:0.00} the part is at ({x:0.0}, {y:0.0}) cell ({part.MapX}, {part.MapY}), the body at ({bodyX}, {bodyY}) cell ({body.MapX}, {body.MapY})";
                    }
                    if (progress < 0.5) first++; else second++;
                    // Early in the step, right before the half where the tile changes, and right after it.
                    if (captured || progress < (shots switch { 0 => 0.12, 1 => 0.4, _ => 0.52 })) continue;
                    captured = ++shots == 3;
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(capture, $"walked-eye-candy-{shots}.png"));
                }
                return true;
            });
            Require(first > 0 && second > 0, $"parts were seen in both halves of the step ({first} and {second} of {frames} frames; mover {host.Movers.Of(npc.Entity)}, clock {host.NowMs}, shown {ShownEyeCandyHost?.Shown().Count()}, bodies {_eyeCandyBodies.Count}, same host {ReferenceEquals(AreaAiHostNow(), host)})");
            Require(failures == 0, $"{failures} parts off the body's anchor or order in {first + second} frames: {worst}");
            GD.Print("ARC-RENDER-5382 native-smoke walked-eye-candy PASS " + $"{_readyMapName} proto={npc.Row.PrototypeNumber} offset={npc.MapOffset} frames={first}+{second}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            _eyeCandyHost?.LoseAll(); ClearEyeCandy("the smoke stage ended");
            if (npc is not null)
            {
                if (before is { } was) host.Movers.Restore(npc.Entity, npc.Row.Key, was.Origin, was.Cell, was.Facing, was.MapOffset, was.Rest == was.MapOffset);
                else host.Movers.Remove(npc.Entity);
                Place(before?.Cell ?? npc.Origin, before?.Facing ?? NeighborDirection.XPlus);
            }
            HeroRunsHost()?.LoseAll("SMOKE_WALKED_EYE_CANDY_END"); RestoreClock();
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
            _canvas.SetAreaMovingBodies(AreaMovingCommands());
        }
    }
}
