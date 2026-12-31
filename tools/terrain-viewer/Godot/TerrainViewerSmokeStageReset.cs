using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-408: the state a smoke stage leaves behind must not decide the next stage. Stages of one process run in one session, and a
// stage that passes alone failed after others because of what its predecessors left: the hero in combat mode (worldmap: "leave combat
// mode first"), the session's roll sequence further along (floaters: the NPC's critical hit knocked it out), the hero standing where the
// last stage put it (npc-door: the cell its NPC must walk into), an NPC a stage killed (placement-census) ...
// TerrainViewerSmokeStageSet calls SmokeStageBoundary at every change of stage. ARC-DEV-1187: the default reset puts the whole session back:
// the first call saves the baseline into a private save folder (the production save path) and every later call loads it back through the production
// quick-load path (hero, combat mode, NPCs and their life, party, doors, containers, clocks), so no stage inherits a killed or wounded NPC, a companion
// a stage took into the party, a used door or a looted container; then the session's roll position is put back too (a load does not restore it).
// ARC-DEV-5001: after the reset the session's game time must equal the baseline's (the load restores it); a clock still moved after a load that ran fails the run; without the load (narrow reset, a refused load, a stage off the shown map) a warning names the stage.
// ARC-DEV-5513: a stage that needs the first window and may follow one that left it calls ReturnToSmokeBaselineWindowAsync first.
// ARC_SMOKE_STAGE_RESET=narrow is the older narrow reset (the hero's combat mode, the hero's cell when it is on the shown map, the party's members a stage took
// in, the roll position; ARC-DEV-408) and also the fallback when the load is not possible (a stage left the shown map, the quick-load is busy, the baseline
// could not be saved). =0 switches the reset off, to tell a leak from a stage's own failure.
// Limits: what the viewer holds outside the session is not reset (its other windows, caches, the world map's open state); a loaded session is not the fresh one
// in what the viewer computes per frame (the town map's tile under the hero is revealed once per session instance, so the baseline takes it before it is saved).
public partial class ViewerToolsApp
{
    private string? _smokeBaselineName;
    private (int Map, AreaStepCell Hero, SessionRandomState Random, IReadOnlySet<string> Party)? _smokeBaseline;
    // ARC-DEV-5001: the session's game time at the baseline; a stage that advances the ambient clock must leave it where it found it.
    private long _smokeBaselineGameMs;
    private GameSaveLibrary? _smokeBaselineLibrary;

    private void SmokeStageBoundary(string? previous, string next)
    {
        ResetSmokeStage(previous, next);
        // After the reset: its load stamps the new session with the live clock, which the frame count of the stage before knows nothing of.
        var count = SelfTestFrameClock.StageStart(_areaSmokeTime, WorldTime, _worldGridInput.Newest, _worldActor.Session?.State.Time);
        if (count == _areaSmokeTime) return;
        GD.Print($"stage-clock before {next}: {_areaSmokeTime} -> {count} s");
        _areaSmokeTime = count;
    }

    private void ResetSmokeStage(string? previous, string next)
    {
        var mode = System.Environment.GetEnvironmentVariable("ARC_SMOKE_STAGE_RESET");
        if (mode == "0") return;
        var full = mode != "narrow";
        // Before a hero and a session exist there is nothing to reset: the baseline is taken at the first boundary where they do.
        if (_areaSession is not { } session || session.QueryHero() is null || _worldActor.Session is not AreaGridSession grid || _readyArea is null) return;
        var hero = grid.Chart.ToWorld(grid.State.CommittedCell);
        // The first stage of the process starts from what is there now; it is the baseline for every later one, also when a stage
        // replaced the session by a load of its own (what that stage left is what the reset removes).
        if (_smokeBaseline is not { } baseline)
        {
            // The town map's tile under the hero is revealed by the viewer once per frame (WM78); a baseline taken before it was would give every loaded session
            // one more revision on its first frame (inv-arrange counts the revisions of a press), so the baseline has it already.
            RevealWalkedTownMapCell();
            var saved = full && SmokeSaveBaseline();
            _smokeBaseline = (CurrentAreaMap, hero, session.QueryRandom(), PartyLedByPc(session));
            _smokeBaselineGameMs = session.QueryClockSnapshot().GameTimestampMs;
            GD.Print($"ARC-DEV-408 stage-baseline before {next}: map={CurrentAreaMap} hero={hero.X},{hero.Y} draws={session.QueryRandom().Draws} saved={saved}");
            return;
        }
        var reset = new List<string>();
        // ARC-DEV-4097: a conversation a stage left open owns the mouse (WorldModal), so the next stage's hover finds no pick; it ends without a resume (a map change's way).
        // A stage closes its own (wreck does); this is the safety net, and one that cannot close it is a failure of the run.
        if (ConversationOpen)
        {
            EndConversation();
            if (ConversationOpen) throw new InvalidOperationException($"SMOKE_STAGE_RESET_CONVERSATION_STILL_OPEN after {previous ?? "-"}");
            reset.Add("conversation(closed)");
        }
        var clockBefore = session.QueryClockSnapshot().GameTimestampMs - _smokeBaselineGameMs;
        if (clockBefore != 0) reset.Add($"clock({clockBefore:+0;-0} ms after {previous ?? "-"})");
        var loadRan = false;
        var onShownMap = SmokeBaselineWindowShown(baseline);
        var planted = full && onShownMap ? PlantSmokeEyeCandyPart(_readyArea) : null;
        var loadedBaseline = full && onShownMap && _smokeBaselineLibrary is not null && _smokeBaselineName is not null && SmokeLoadBaseline();
        if (planted is { } part && loadedBaseline && (AreaMovingCommands() ?? []).Any(command => command.Identity == part))
        {
            // The smoke log withholds a long exception message, so the reason has its own line.
            GD.Print($"ARC-DEV-4355 stage-reset FAIL the replaced session's eye candy is still drawn after {previous ?? "-"}");
            throw new InvalidOperationException("SMOKE_STAGE_RESET_EYE_CANDY_LEFT");
        }
        if (planted is { } undone) _eyeCandyBodies.Remove(undone);
        if (loadedBaseline)
        {
            session = _areaSession!;
            // The loaded session is a new instance: the viewer's once-per-session town map reveal (WM78) runs now, not in the first frame of the next stage (a revision there
            // would count in a stage that counts them); the town files are open by the second boundary.
            RevealWalkedTownMapCell();
            reset.Add("session(loaded from the baseline)");
            loadRan = true;
            grid = (AreaGridSession)_worldActor.Session!;
            hero = grid.Chart.ToWorld(grid.State.CommittedCell);
        }
        else
        {
            if (HeroInCombatMode)
            {
                // The viewer's own context, as a map change leaves combat mode: a turn-based round ends with it.
                var left = session.SetCombatMode(session.Version, SessionCombatant.Hero, false, CombatModeContext());
                CancelAreaAttack("stage boundary");
                reset.Add(HeroInCombatMode ? $"combat-mode(STILL ON: {left.Disposition} {left.Refusal})" : "combat-mode(off)");
            }
            // The hero goes back to where the process started when that cell is on the shown map (a window the stages moved may no longer hold it).
            if (hero != baseline.Hero && onShownMap)
            {
                var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
                _worldFocusSimulationForSelfTest = true; _worldFocused = true;
                try
                {
                    AreaSmokePlace(new AreaMapRuntime(_readyArea.Snapshot, grid.Snapshot, grid.Chart), grid.Chart.ToChart(baseline.Hero));
                    reset.Add($"hero({hero.X},{hero.Y}->{baseline.Hero.X},{baseline.Hero.Y})");
                }
                catch (InvalidOperationException refused) { GD.Print($"ARC-DEV-408 stage-reset hero placement refused: {refused.Message} ({AreaSmokeGateWhy()})"); }
                finally { _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; }
            }
        }
        // ARC-DEV-1187: an NPC a stage took into the party (the barter merchant joins in life and opening) is no longer free for the stages that need
        // a free speaker (companion-click and ai-follower exit with NO-FOLLOWER, pickpocket with no candidate): it leaves the party as the stages
        // that join one end theirs (PartyLeave Force), and the companion bodies and the selection are rebuilt.
        var joined = PartyLedByPc(session).Where(entity => !baseline.Party.Contains(entity)).Order(StringComparer.Ordinal).ToArray();
        if (joined.Length > 0)
        {
            var refused = new List<string>();
            foreach (var entity in joined)
                if (session.LeaveParty(session.Version, entity, new PartyLeave(Force: true)) is { Disposition: GameSessionDisposition.Rejected } left) refused.Add($"{entity[..Math.Min(12, entity.Length)]}:{left.Failure}");
            BindAreaCompanions();
            PublishWorldSelection();
            reset.Add(refused.Count == 0 ? $"party-left({joined.Length})" : $"party-left({joined.Length - refused.Count}, REFUSED {string.Join(" ", refused)})");
        }
        var random = session.QueryRandom();
        if (random != baseline.Random && session.RestoreRandom(baseline.Random)) reset.Add($"random({random.Draws}->{baseline.Random.Draws})");
        // ARC-DEV-5001: there is no clock setter; the baseline load puts the clock back. After a load that ran, a clock still moved means the round trip did not restore it: the run fails.
        // Without the load (narrow reset, a stage that left the shown map, a refused load) nothing restores it: a warning names the stage, the next stage sees another time.
        var gameMs = session.QueryClockSnapshot().GameTimestampMs;
        if (gameMs != _smokeBaselineGameMs)
        {
            var delta = $"{gameMs - _smokeBaselineGameMs:+0;-0} ms after {previous ?? "-"}";
            if (loadRan) throw new InvalidOperationException($"SMOKE_STAGE_RESET_CLOCK_MOVED the baseline load did not restore the clock: {delta}");
            GD.Print($"ARC-DEV-5001 stage-reset WARNING clock moved {delta}; the baseline load did not run, so the next stage starts at another time");
        }
        if (reset.Count > 0) GD.Print($"ARC-DEV-408 stage-reset {previous ?? "-"} -> {next}: {string.Join(", ", reset)}");
    }

    /// <summary>ARC-DEV-5513: puts the process's first window back for a stage that starts there, when a stage before it left that window (a debug travel, a teleport, an exit):
    /// the baseline save is loaded through the production load, which opens its map around the saved cell, and the stage's boundary runs again over the shown window, so the
    /// stage starts as after any other. Without a baseline (the first stage of a process, a run without a hero) or on that window it does nothing. A load that does not come back fails the run.</summary>
    private async Task ReturnToSmokeBaselineWindowAsync(string stage)
    {
        if (_smokeBaseline is not { } baseline) return;
        _smokeCompanion = null; // who joined for a stage before is a free NPC again after the boundary's reset
        if (SmokeBaselineWindowShown(baseline)) return;
        var from = CurrentAreaMap;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (_smokeBaselineLibrary is null || _smokeBaselineName is null || !SmokeLoadBaseline())
            throw new InvalidOperationException($"SMOKE_STAGE_RETURN_REFUSED before {stage}: {_quickSaveStatus}");
        for (long until = 0; _mapHandoff is not null && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_mapHandoff is not null || !SmokeBaselineWindowShown(baseline)) throw new InvalidOperationException($"SMOKE_STAGE_RETURN_FAILED before {stage}: map={CurrentAreaMap} {_quickSaveStatus}");
        GD.Print($"ARC-DEV-5513 stage-return before {stage}: map {from} -> {baseline.Map} ms={clock.ElapsedMilliseconds}");
        SmokeStageBoundary(null, stage);
    }

    // ARC-DEV-4355: a drawn eye candy part of the session the baseline load is about to replace. Whether a stage ends with one of its own depends on a hit roll (the blood of the map stage's drawn arrow), so the
    // boundary draws one itself: the load must take it off with its session, before any world frame steps (an unfocused window steps none).
    private AreaObjectKey? PlantSmokeEyeCandyPart(AreaLoadResult area)
    {
        if (area.Plan.Commands.FirstOrDefault(command => command.Identity is not null) is not { } body) return null;
        var key = new AreaObjectKey("eye-candy", area.Snapshot.RuntimeMap, AreaSourceKind.Mobile, null, 0, 0, "smoke-stage-reset", 0);
        _eyeCandyBodies[key] = body with { Identity = key };
        return key;
    }

    private bool SmokeBaselineWindowShown((int Map, AreaStepCell Hero, SessionRandomState Random, IReadOnlySet<string> Party) baseline) =>
        CurrentAreaMap == baseline.Map && _readyArea is not null && AreaQuickSave.InShownSectors(_readyArea.Snapshot.Sectors.Where(s => s.Scope == Arcanum.Data.Area.AreaScope.Core && s.Present).Select(s => s.Coordinate),
            new CellCoord(checked((int)baseline.Hero.X), checked((int)baseline.Hero.Y)));

    // The NPCs the hero leads now: followers (also those the party's Forced flag marks) and waiting ones.
    private static HashSet<string> PartyLedByPc(GameSessionOwner session)
    {
        var party = session.QueryParty();
        return party.FollowersWithDead.Concat(party.Others).Where(c => c.LedByPc).Select(c => c.Entity).ToHashSet(StringComparer.Ordinal);
    }

    private bool SmokeSaveBaseline()
    {
        var folder = ViewerAutomatedStorage.TempFolder("arc-dev-408-");
        // Best effort: the baseline folder goes with the process (the smoke runner removes only its settings folder).
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { System.IO.Directory.Delete(folder, recursive: true); } catch (System.Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { } };
        _smokeBaselineLibrary = new(folder);
        var previous = _saveLibraryForSelfTest;
        _saveLibraryForSelfTest = _smokeBaselineLibrary;
        try
        {
            if (SaveGame(null, "smoke baseline", null, "smoke ") is { } name) { _smokeBaselineName = name; return true; }
            _smokeBaselineLibrary = null;
            GD.Print($"ARC-DEV-408 stage-baseline save refused: {_quickSaveStatus}");
            return false;
        }
        finally { _saveLibraryForSelfTest = previous; }
    }

    private bool SmokeLoadBaseline()
    {
        if (QuickBusyReason() != QuickBusy.None) { GD.Print($"ARC-DEV-408 stage-reset load skipped: {Describe(QuickBusyReason())}"); return false; }
        var focused = _worldFocused; var simulatedFocus = _worldFocusSimulationForSelfTest;
        var loaded = LoadGame(_smokeBaselineLibrary!.Slot(_smokeBaselineName!), "smoke ");
        _worldFocused = focused; _worldFocusSimulationForSelfTest = simulatedFocus;
        if (!loaded) GD.Print($"ARC-DEV-408 stage-reset load refused: {_quickSaveStatus}");
        return loaded;
    }
}
