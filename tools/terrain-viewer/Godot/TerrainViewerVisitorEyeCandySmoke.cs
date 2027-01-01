using Arcanum.Data.Magic;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-RENDER-5735 native observation (the follower-home stage): the carried companion, turned another way than its map data draws it, plays a script's eye candy (0x44C7A0, the rotation of the object's current art) in its own facing.
    // ARC_VISITOR_EYE_CANDY_CAPTURE (a path prefix) saves the eye candy as it shows in the companion's facing and in its map data's; they stay local.
    private async Task CheckVisitorEyeCandySmokeAsync(string entity, Action<bool, string> require)
    {
        if (_combatHost is null || _canvas is null || _readyArea is not { } area || _spellData?.ScriptEyeCandy is not { } table || ExtraArt() is not { } extra) { GD.Print("ARC-RENDER-5735 native-smoke visitor-eye-candy NONE (no spell data)"); return; }
        var aiBefore = _aiForSmoke; var focused = _worldFocused; var hudWas = _hud?.Visible ?? false;
        var capture = System.Environment.GetEnvironmentVariable("ARC_VISITOR_EYE_CANDY_CAPTURE");
        _worldFocused = false; _aiForSmoke = true;
        async Task Settle()
        {
            // The world's own frame: it takes the scripts' requests and steps the eye candies.
            TechSmokeFrame(); FlushSpellLog(null);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        async Task Shot(string name)
        {
            if (capture is not { Length: > 0 }) return;
            if (_hud is not null) _hud.Visible = false;
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        try
        {
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await Settle();
            require(AreaAiHostNow() is not null, "the AI host is built");
            AreaCompanion Companion() => _areaCompanions!.Companions.Single(c => c.Entity == entity);
            var map = Companion().Template.MapFacing;
            // Opposite to its map data; rotation 0 would leave the entry's art as it is.
            var wanted = (NeighborDirection)(((int)map + 4) % 8);
            if (wanted == 0) wanted = (NeighborDirection)1;
            async Task Turn()
            {
                // A step it is on ends first: only a settled companion turns.
                // frames: each iteration steps the synthetic world clock
                for (var i = 0; i < 100 && Companion().Grid.State.Phase != MovementPhase.Settled; i++) await Settle();
                _areaCompanions!.FaceTo(entity, RoutePlanner.Neighbor(Companion().Grid.State.CommittedCell, wanted));
                var turned = Companion().Grid.State.Facing;
                require(turned == wanted && turned != map, $"the companion stands turned: {turned}, its map data {map}");
            }
            await Turn();
            var facing = wanted;
            // The entries a script's play shows another way round: their ART has a group for each rotation.
            var turning = Enumerable.Range(0, table.Entries.Count).Where(n => table.At(n)?.Art is { } art && extra.Load(EyeCandyArt.TurnTo(art, (int)facing)).Frame is { } seen
                && !(extra.Load(EyeCandyArt.TurnTo(art, (int)map)).Frame is { } other && seen.Frame.Rgba.SequenceEqual(other.Frame.Rgba))).ToArray();
            var number = turning.Length > 0 ? turning[0] : 35;
            var cell = _areaCompanions!.WorldCell(Companion().Speaker);
            var tile = Arcanum.Data.Terrain.TerrainGeometry.Project(checked((int)(cell.X - area.Plan.Chart.OriginX)), checked((int)(cell.Y - area.Plan.Chart.OriginY)));
            _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 2);
            var entryRef = EyeCandyEntryRef.Make(EyeCandyList.Script, number)!.Value;
            bool Shown() => ShownEyeCandyHost?.Shown().Any(o => o.Owner == entity && o.Eye.Entry == entryRef) ?? false;
            // The AI host goes before the scripts' requests in a frame, and the companion may be in a fight: when it turned to its foe in the very frame of the play, it is turned back and the eye candy is played again.
            // frames: at most ten plays
            for (var tries = 1; ; tries++)
            {
                _scriptEyeCandyTurnedForSelfTest.Clear();
                QueueScriptEyeCandies([new ScrEyeCandy(number, new ScrObjectRef(Companion().Template.Home.RuntimeMap, entity))]);
                // frames: each iteration steps the synthetic world clock
                for (var i = 0; i < 40 && _scriptEyeCandyTurnedForSelfTest.Count == 0; i++) await Settle();
                if (Companion().Grid.State.Facing == facing || tries == 10) break;
                ShownEyeCandyHost?.StopScript(entity, number);
                await Turn();
            }
            // frames: each iteration steps the synthetic world clock
            for (var i = 0; i < 40 && !Shown(); i++) await Settle();
            require(_scriptEyeCandyTurnedForSelfTest.Count == 1 && _scriptEyeCandyTurnedForSelfTest[0] is var played && played.Owner == entity && played.Rotation == (int)facing,
                $"the eye candy played in the companion's facing {(int)facing}: {string.Join(";", _scriptEyeCandyTurnedForSelfTest)}");
            require(Shown(), "the eye candy shows on the companion");
            for (var i = 0; i < 4; i++) await Settle();
            await Shot("own");
            ShownEyeCandyHost?.StopScript(entity, number);
            if (capture is { Length: > 0 })
            {
                // What it was before: the map data's rotation.
                EyeCandyHostNow()?.PlayScriptSounded(entity, number, (int)map);
                // frames: each iteration steps the synthetic world clock
                for (var i = 0; i < 40 && !Shown(); i++) await Settle();
                for (var i = 0; i < 4; i++) await Settle();
                await Shot("map");
                ShownEyeCandyHost?.StopScript(entity, number);
            }
            GD.Print($"ARC-RENDER-5735 native-smoke visitor-eye-candy PASS visitor={entity} map={CurrentAreaMap} number={number} facing={(int)facing} mapFacing={(int)map} turning=[{string.Join(',', turning)}] of {table.Entries.Count}");
        }
        finally
        {
            _worldFocused = focused; if (_hud is not null) _hud.Visible = hudWas;
            _aiForSmoke = aiBefore; if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
    }
}
