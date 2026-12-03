using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    internal const string ScriptKillPcCode = "ARC-SCRIPT-3929";

    // The installed altar tile script of `vendigroth underground` and the global variable and blessing it asks for (docs/research/ledger/scripts.md, ARC-SCRIPT-3929).
    private const int AltarKillScript = 2151, AltarKillVariable = 1065, AltarKillVariableValue = 15, AltarKillBlessing = 66;

    /// <summary>
    /// ARC-SCRIPT-3929 (FR-SCRIPT-002) native observation (stage "script-kill-pc", only when named, with --hero, on a map window with the inventory active): the installed altar tile script 2151 runs for the
    /// hero through the map's own placed-script runner with its variable set. The kill (58) of the PC applies: the hero is dead right after the run; the call the script scheduled raises it again before the
    /// death event comes, adds the blessing, and no death cover starts.
    /// </summary>
    private async Task RunAreaScriptKillPcStageAsync(TerrainLoadResult? mapMode = null)
    {
        for (long until = 0; _areaSession?.QueryHero() is not null && (ExtraArt() is null || !InventoryActive) && SmokeWaiting(ref until);)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession || !InventoryActive || _mapTransfers?.PlacedRunner is null)
        { GD.Print($"{ScriptKillPcCode} native-smoke script-kill-pc SKIP (needs --hero, an area session, the inventory and the map's placed-script runner)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print($"{ScriptKillPcCode} script-kill-pc smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_SCRIPT_KILL_PC_SMOKE_FAILED");
        }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        var scaled = false; var aiBefore = _aiForSmoke;
        var captureDir = System.Environment.GetEnvironmentVariable("ARC_AREA_SCRIPT_KILL_PC_CAPTURE");
        async Task Shot(string name)
        {
            if (string.IsNullOrEmpty(captureDir)) return;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            System.IO.Directory.CreateDirectory(captureDir);
            using var image = GetViewport().GetTexture().GetImage();
            image.SavePng(System.IO.Path.Combine(captureDir, name + ".png"));
        }
        try
        {
            // The scheduled call casts through the AI host's script cast entry.
            _worldFocusSimulationForSelfTest = true; _worldFocused = true; _aiForSmoke = true; SelectSimulatedPadForSelfTest();
            var map = mapMode is { Area: { } loaded, AreaStepSnapshot: { } mapSteps }
                ? new AreaMapRuntime(loaded.Snapshot, mapSteps, loaded.Plan.Chart) : _areaTransitions!.Current;
            AreaSmokePlace(map, ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            PublishWorldSelection();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            for (long until = 0; (SpellCasterNow() is null || SpellRecordsNow() is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(SpellCasterNow() is not null && SpellRecordsNow() is not null, "the map's cast host and the spell records are built (spell data " + _spellData?.Status + ")");
            // A placement restarts the smoke clock in tenths of a second; the frames here are twentieths.
            scaled = true; _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            async Task Frames(int count)
            {
                // A native smoke run does not tick the death watcher (SyncHeroDeath), so each world frame moves it on by its own twentieth of a second.
                for (var i = 0; i < count; i++) { TechSmokeFrame(); FlushSpellLog(null); TickHeroDeath(50); }
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            bool HeroDead() => session.QueryLife(SessionLifeTarget.Hero).View?.Status.IsDead == true;
            bool Blessed() => session.QueryHeroBlessings(SessionBlessingKind.Blessing)?.Any(b => b.Number == AltarKillBlessing) == true;
            await Frames(5);
            Require(AreaAiHostNow() is not null, "the map's AI host runs");
            var heroCell = HeroWorldCell() ?? throw new InvalidOperationException("AREA_SCRIPT_KILL_PC_NO_HERO_CELL");
            Require(!HeroDead() && !Blessed() && _heroDeath.Stage == AreaDeathStage.Watching, "the hero lives, without the blessing, and no death waits");
            Require(session.SetGlobalVariable(session.Version, AltarKillVariable, AltarKillVariableValue).Disposition != GameSessionDisposition.Rejected, "the script's global variable is set");
            await Shot("before");
            var placed = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(0, 0), -1, new(heroCell.X, heroCell.Y), 0, 0, AltarKillScript);
            var ran = _mapTransfers!.PlacedRunner!(placed, _ => null);
            GD.Print($"{ScriptKillPcCode} script-kill-pc run outcome={ran.Outcome} detail={ran.Detail}");
            Require(ran.Outcome == AreaScriptedUseOutcome.NoTeleport, $"the altar script {AltarKillScript} applies: {ran.Outcome} {ran.Detail}");
            Require(HeroDead(), "the script's kill left the hero dead");
            await Frames(1);
            Require(_heroDeathHost is { HeroDying: true } || _heroDeath.Stage == AreaDeathStage.Waiting, $"the death watcher sees the death ({_heroDeath.Stage})");
            var calls = session.QueryScriptCalls().Count;
            Require(calls >= 1, "the script scheduled its call");
            var frames = 0;
            // frames: each iteration steps the synthetic world clock by a twentieth; the dead pose is captured after one second of them
            for (; frames < 400 && HeroDead(); frames++)
            {
                await Frames(1);
                Require(!HeroDeathCovering, $"the raise comes before the death cover (stage {_heroDeath.Stage} after {frames} frames)");
                if (frames == 20) await Shot("dead");
            }
            Require(!HeroDead(), $"the scheduled call raised the hero (calls waiting {session.QueryScriptCalls().Count}, {_areaEventWorld?.LastCallRefusal})");
            // frames: each iteration steps the synthetic world clock
            for (var i = 0; i < 60; i++) await Frames(1);
            await Shot("risen");
            Require(Blessed(), "the called script added its blessing");
            // A death event already waiting asks for the hero again and finds it alive (PD3).
            TickHeroDeath(AreaHeroDeath.DeathDelay + 1000);
            Require(_heroDeath.Stage == AreaDeathStage.Watching && !HeroDeathCovering, $"no death cover came ({_heroDeath.Stage})");
            GD.Print($"ARC-SCRIPT-3929 native-smoke script-kill-pc PASS raised after {frames / 20.0:0.0} s of the world clock, life {session.QueryLife(SessionLifeTarget.Hero).View?.Status}");
        }
        finally
        {
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; _worldTestTime = testTime;
            if (scaled) _areaSmokeTime /= 20;
            _aiForSmoke = aiBefore; RetireAiHost(); _aiHostStamp = null;
        }
    }
}
