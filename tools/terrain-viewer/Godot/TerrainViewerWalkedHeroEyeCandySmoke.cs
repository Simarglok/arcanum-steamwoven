using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-RENDER-5421 (part of stage "walked-offset", only when named; ledger WO5): the blood of a hit on the walking hero stands at the placement the canvas draws the body at, in every frame of a step, before and after the
    // half-step, and is ordered right beside the body. ARC_WALKED_OFFSET_CAPTURE (an absolute directory) keeps a PNG of each frame of the step; they stay local (derived from the player's art).
    private async Task RunWalkedHeroEyeCandySmokeAsync(TerrainLoadResult? mapMode)
    {
        const string Name = "ARC-RENDER-5421 native-smoke walked-hero-eye-candy ";
        const int BloodIndex = 9; // the middle blood of a hit (0x433020, HitGoreRules.Index)
        for (long until = 0; _areaSession?.QueryHero() is not null && (ExtraArt() is null || !InventoryActive) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession?.QueryHero() is null || _canvas is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession || !InventoryActive)
        { GD.Print(Name + "NONE (needs --hero, an area session and the inventory)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-5421 walked-hero-eye-candy smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_WALKED_HERO_EYE_CANDY_SMOKE_FAILED");
        }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        var capture = OS.GetEnvironment("ARC_WALKED_OFFSET_CAPTURE");
        var hudWas = _hud is not null && _hud.Visible;
        using var text = WithTextClockHeld();
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        try
        {
            AreaSmokePlace(mapMode is { Area: { } loaded, AreaStepSnapshot: { } steps } ? new AreaMapRuntime(loaded.Snapshot, steps, loaded.Plan.Chart) : _areaTransitions!.Current,
                ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
            // A placement restarts the smoke clock in tenths of a second; the frames here are twentieths.
            _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            for (long until = 0; SpellCasterNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(SpellCasterNow() is not null, "the map's cast host is built (spell data " + _spellData?.Status + ")");
            var entry = EyeCandyEntryRef.Make(EyeCandyList.Anim, BloodIndex) ?? throw new InvalidOperationException("AREA_WALKED_HERO_EYE_CANDY_ENTRY");
            var grid = (AreaGridSession)_worldActor.Session!;
            int first = 0, second = 0, failures = 0;
            var worst = "";
            void Frame(Vec2 stick)
            {
                if (!(ShownEyeCandyHost?.Shown().Any(o => o.Owner == SessionSpellCaster.Hero) ?? false)) Require(EyeCandyHostNow()?.Play(SessionSpellCaster.Hero, entry, 0, -1) == true, "the blood plays");
                _areaSmokeTime++;
                SpellSmokeTick();
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(stick) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            }
            // What the canvas draws the hero at against the blood's parts.
            void Compare(CellCoord start)
            {
                var labels = (ShownEyeCandyHost?.Shown() ?? []).Where(o => o.Owner == SessionSpellCaster.Hero).Select(o => $"r{o.Handle.Slot}.{o.Handle.RunId}:").ToArray();
                var parts = _eyeCandyBodies.Where(b => labels.Any(l => b.Key.ObjectIdSha256.StartsWith(l, StringComparison.Ordinal))).Select(b => b.Value).ToArray();
                if (parts.Length == 0 || _canvas!.AreaActorPlacementNow is not { MapX: { } mapX, MapY: { } mapY, InstanceOffsetX: { } offsetX, InstanceOffsetY: { } offsetY } || (offsetX, offsetY) == (0, 0)) return;
                var tile = TerrainGeometry.Project(checked((int)mapX), checked((int)mapY));
                var (bodyX, bodyY) = (tile.X + 40 + offsetX, tile.Y + 20 + offsetY);
                var (worldX, worldY) = (area.Plan.Chart.OriginX + mapX, area.Plan.Chart.OriginY + mapY);
                var ranks = AreaScenePlan.SameCellRanks(offsetX, offsetY);
                // ARC-UI-5699: and so do his bubble and his damage line.
                if (TextOffBody(HeroFloater, bodyX, bodyY) is { } off) { failures++; if (worst.Length == 0) worst = off; }
                foreach (var part in parts)
                {
                    // A scaled part's hot spot is scaled with it (rounded once more than the drawn rectangle).
                    double x = part.Destination.X + (double)(part.Hot?.X ?? 0) * part.Destination.Width / part.Source.Width, y = part.Destination.Y + (double)(part.Hot?.Y ?? 0) * part.Destination.Height / part.Source.Height;
                    if (Math.Abs(x - bodyX) <= 1.5 && Math.Abs(y - bodyY) <= 1.5 && (part.MapX, part.MapY, part.SecondRank) == (worldX, worldY, ranks.Second) && part.FirstRank - ranks.First is -2 or -1 or 1) continue;
                    failures++;
                    if (worst.Length == 0) worst = $"the part is at ({x:0.0}, {y:0.0}) cell ({part.MapX}, {part.MapY}) ranks ({part.FirstRank}, {part.SecondRank}), the body at ({bodyX}, {bodyY}) cell ({worldX}, {worldY}) ranks ({ranks.First}, {ranks.Second})";
                }
                if (grid.State.CommittedCell == start) first++; else second++;
            }
            if (capture.Length > 0 && _hud is not null) _hud.Visible = false;
            // The first frames bring the world clock to the stage's own time.
            for (var i = 0; i < 5; i++) { Frame(default); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            // One step in the first direction that is free, over both of its halves.
            foreach (var stick in new Vec2[] { new(1, 0), new(0, 1), new(-1, 0), new(0, -1), new(1, 1), new(-1, 1), new(-1, -1), new(1, -1) })
            {
                Frame(default); // a closed gate opens on a neutral frame
                var start = grid.State.CommittedCell;
                _camera!.ResetWorld(WorldAnchor, WorldViewport, 3);
                // frames: the stick is held for at most four frames of the stage's own clock, then the next direction is tried
                for (var i = 0; i < 4 && grid.State.Phase == MovementPhase.Settled; i++) { Frame(stick); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                // frames: the frames of one step on the stage's own clock (three seconds)
                for (var i = 0; i < 60 && grid.State.Phase != MovementPhase.Settled; i++)
                {
                    Compare(start);
                    if (capture.Length > 0)
                    {
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(capture, $"walked-hero-eye-candy-{first + second:00}.png"));
                    }
                    Frame(default);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                if (first > 0 && second > 0) break;
            }
            Require(first > 0 && second > 0, $"parts were seen in both halves of a step ({first} and {second}; at {grid.State.CommittedCell}, {grid.State.Phase}, shown {ShownEyeCandyHost?.Shown().Count()}, bodies {_eyeCandyBodies.Count}, gate open {_worldGate.IsOpen})");
            Require(failures == 0, $"{failures} parts off the hero's anchor or order in {first + second} frames: {worst}");
            GD.Print("ARC-RENDER-5421 native-smoke walked-hero-eye-candy PASS " + $"{_readyMapName} frames={first}+{second}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            _eyeCandyHost?.LoseAll(); ClearEyeCandy("the smoke stage ended");
            HeroRunsHost()?.LoseAll("SMOKE_WALKED_HERO_EYE_CANDY_END");
            _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
            _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
        }
    }
}
