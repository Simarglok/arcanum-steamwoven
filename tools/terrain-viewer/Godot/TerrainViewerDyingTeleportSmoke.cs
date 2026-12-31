using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private const int VoidDyingScript = 1095, VoidCatalogue = 5007, VoidStoryState = 20;
    private static readonly AreaStepCell VoidArrival = new(1055, 1180);

    /// <summary>
    /// Stage "talk-teleport", last (ledger R6932-1): a townsman carries the installed dying script 1095 (Kan Hua's) and has one hit point left; the hero strikes him down with his own attack goal on his subturn of a turn-based fight. The teleport
    /// waits for the kill's end, the next frames change the map to the Void with the attack still on the goal table, and the hero stands there with no fight, no attack and the story state 20. The game's quick save and load work there at once.
    /// The stages after this one load the baseline save again (<see cref="ReturnToSmokeBaselineWindowAsync"/>).
    /// </summary>
    private async Task<object> RunDyingTeleportAsync(Action<bool, string> require)
    {
        var session = _areaSession!; var map = _mapTransfers!.Map; var from = _readyMapName;
        var home = new SessionMapId(map.RuntimeMap);
        require(_combatHost is not null, "a combat host");
        AreaCombatTarget? target = null;
        foreach (var row in map.Snapshot.Objects.Where(row => row.Type == 16 && row.WorldX is not null && row.WorldY is not null))
        {
            var entity = AreaUseScriptHost.EntityId(row);
            if (_combatHost!.Target(session, entity) is not { Dead: false, Follower: false, Build.Combat: not null } npc || session.QueryLife(npc.Build.Combat!.Target).View?.Status.IsActive != true) continue;
            var probe = new AreaGridSession(map.Steps, SimulationTime.At(0), chart: map.Chart, start: map.Chart.Spawn);
            if (!map.Chart.Contains(map.Chart.ToChart(new(row.WorldX!.Value, row.WorldY!.Value))) || ApproachCell(probe, row.WorldX.Value, row.WorldY.Value, 1) is not { } beside) continue;
            AreaSmokePlace(map, beside);
            target = npc;
            break;
        }
        require(target is not null, "a townsman the hero can stand beside");
        var victim = target!.Entity; var life = target.Build.Combat!.Target;
        var script = MapChangeKey.ForEntity(victim, AreaUseScriptHost.SlotProperty(ScrPoint.Dying, "script"));
        require(session.ApplyChanges(session.Version, null, [new MapChangeEdit(home, script, VoidDyingScript)]).Disposition == GameSessionDisposition.Changed, "the townsman carries the script");
        var turns = _turnBasedSetting; var library = _saveLibraryForSelfTest;
        var saves = ViewerAutomatedStorage.TempFolder("arc-script-6932-");
        _turnBasedSetting = true; _saveLibraryForSelfTest = new(saves);
        try
        {
            if (!HeroInCombatMode) ToggleCombatMode();
            require(session.QueryCombatRound() is not null, "a turn-based fight");
            var swings = 0;
            for (var frame = 0; frame < 4000 && _mapTransfers is { Pending: null } && _mapHandoff is null && !session.QueryNpcDead(victim); frame++)
            {
                if (session.QueryCombatRound()?.Actor.IsHero != true) session.SetCombatTurn(session.Version, SessionCombatant.Hero, CombatWorldOrNull()!);
                if (_attack is null)
                {
                    var left = session.QueryLife(life).View!.Status.HitPoints;
                    if (left > 1) session.ApplyDamage(session.Version, life, new LifeDamage { HitPoints = left - 1 });
                    session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
                    _attack = new(_combatHost!.Target(session, victim)!, target.Build.Combat!, null);
                    StartAttackGoal(_attack);
                    swings++;
                }
                AreaSmokeFrame();
            }
            require(session.QueryNpcDead(victim), $"the townsman died: {_attackNotice}");
            for (long until = 0; _mapHandoff is null && SameMapName(_readyMapName, from) && SmokeWaiting(ref until);) { AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            await (_lastLoad ?? Task.CompletedTask);
            for (var i = 0; i < 5; i++) AreaSmokeFrame();
            require(ReferenceEquals(_areaSession, session) && _mapTransfers is { Pending: null } && _mapTransfers.Map.Snapshot.CatalogueMap == VoidCatalogue, $"the Void is shown under the same session: {_readyMapName} {_areaUseStatus}");
            var there = (AreaGridSession)_worldActor.Session!;
            require(there.Chart.ToWorld(there.State.CommittedCell) == VoidArrival, $"the hero stands on {VoidArrival}: {there.Chart.ToWorld(there.State.CommittedCell)}");
            require(session.QueryStoryState() == VoidStoryState, $"the story state {session.QueryStoryState()}");
            require(session.QueryCombatRound() is null && !HeroInCombatMode, "the fight stayed behind");
            // The Void's sector script plays its effect on the arriving hero: that overlay run is no attack.
            require(_attack is null && !session.QueryGoals().RunsOf(AreaHeroRunsHost.Hero).Any(run => run.Bottom.Goal is Arcanum.Simulation.Goals.GoalType.Attack or Arcanum.Simulation.Goals.GoalType.AttemptAttack), "the attack stayed behind");
            QuickKey(Key.F7);
            require(_quickSaveStatus?.StartsWith("F7 quick saved", StringComparison.Ordinal) == true, "F7 saved in the Void: " + _quickSaveStatus);
            QuickKey(Key.F8);
            if (_mapHandoff is not null) await (_lastLoad ?? Task.CompletedTask);
            var loaded = (AreaGridSession)_worldActor.Session!;
            require(!ReferenceEquals(_areaSession, session) && loaded.Chart.ToWorld(loaded.State.CommittedCell) == VoidArrival && _areaSession!.QueryStoryState() == VoidStoryState, "F8 loaded there: " + _quickSaveStatus);
            return new { Script = VoidDyingScript, From = from, To = _readyMapName, Arrival = VoidArrival, Swings = swings };
        }
        finally { _turnBasedSetting = turns; _saveLibraryForSelfTest = library; _quickKeys.Reset(); Directory.Delete(saves, true); }
    }
}
