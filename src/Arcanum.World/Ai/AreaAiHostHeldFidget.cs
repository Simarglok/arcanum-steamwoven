using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-COMBAT-4061 (ledger ATB10, ATB16, ATB25–ATB27, ATB32): the combat-mode, idle-restart and auto-animator fidgets are goal-2 runs on the session's table. The fidget start (0x435BD0,
/// <see cref="HoldFidget"/>) is asked by the real-time entry into combat mode (0x4B3F80), by the idle restart (0x4B4320, <see cref="Fidget"/>) after a done run of the stepper and after the PC's right button (ARC-COMBAT-4100, <see cref="RestartHeroIdle"/>), by the insert of an
/// auto-animating PC or NPC into a sector (0x4F2020 → 0x435CE0), by the leaderless routine (0x4AC380) and by a PC's or NPC's concealment ending in combat mode (0x45EE90, which first interrupts
/// the critter's runs at level 5: ARC-COMBAT-4101, ARC-COMBAT-4112). Leaving combat mode ends it. ARC-COMBAT-4099: a fidget run is saved with the other goal runs (ATB34, SV2) and a host built over the restored table shows the art its frame holds (<see cref="RestoreFidgetArts"/>); the
/// insert that follows a load meets the held run, so an auto-animator holds exactly one.
/// </summary>
public sealed partial class AreaAiHost
{
    private const int FidgetLeaveLevel = GoalInterruptRules.OrdinaryActions;
    // 0x45EE90's first step, set or clear alike (ledger ATB36): every run whose current goal has priority 1..4 ends; a priority-5 goal stops the walk.
    private const int ConcealmentLevel = 5;
    // The idle restarts asked while the done run's step was still open: its slot is freed by the step's close (GoalStepClosed), after which the fidget starts.
    private readonly List<string> _fidgetsDue = [];
    // The sector each loaded PC or NPC was last seen in: a new or another one is an insert into a sector's object list (0x4F2020).
    private readonly Dictionary<string, ResidentSector> _inserted = new(StringComparer.Ordinal);
    private bool? _heroCombat;
    // The NPCs the session held concealed when last looked or told: one that left the set untold is dressed by the frame.
    private string[] _concealedNpcs = [];
    private readonly Dictionary<string, int> _autoAnimateData = new(StringComparer.Ordinal);

    /// <summary>
    /// The fidget start (0x435BD0): the start gate with cost 0, no main run (a fidget is one, so no second one starts) and the art in animation 0; then goal 2 through the generic starter,
    /// whose first node runs 5 animation-clock units later (ATB10). True when the run started.
    /// </summary>
    [OriginalFunction(0x435BD0, OriginalFunctionScope.Partial)]
    private bool HoldFidget(string id)
    {
        if (!AiExecutorRules.StartGate(this, id, 0) || _session.QueryGoals().MainRunOf(id) is not null || FidgetArtAnimation(id) != TimedFidgetRules.StandAnimation) return false;
        if (!StartFidgetRun(id)) return false;
        _notices.Add(new(AreaAiNoticeKind.Fidget, id, null));
        return true;
    }

    /// <summary>
    /// ARC-COMBAT-4100 (ledger ATB32, ATB35): the idle restart (0x4B4320) the PC's right button (0x54DE50) calls after its level-3 interrupt. A change of the hero's combat mode the same
    /// release made is taken first, as the original's toggle runs before the interrupt (a concealment change was taken at its write). True when this call left the hero holding a new fidget run.
    /// </summary>
    public bool RestartHeroIdle()
    {
        var before = _session.QueryGoals().MainRunOf(Pc)?.Handle;
        ObserveHeroMode();
        Fidget(Pc);
        return _session.QueryGoals().MainRunOf(Pc) is { Bottom.Goal: GoalType.Fidget } held && held.Handle != before;
    }

    // 0x435CE0: the start for an auto-animating PC or NPC while no round runs.
    [OriginalFunction(0x435CE0, OriginalFunctionScope.Partial)]
    private void HoldAutoAnimatorFidget(string id)
    {
        if (_session.QueryCombatRound() is null && AutoAnimates(id)) HoldFidget(id);
    }

    /// <summary>The close of a goal step (<see cref="IGoalStepHost.GoalStepClosed"/>): the idle restarts the step asked for start now.</summary>
    public void GoalStepClosed()
    {
        if (_fidgetsDue.Count == 0) return;
        var due = _fidgetsDue.ToArray();
        _fidgetsDue.Clear();
        foreach (var id in due) HoldFidget(id);
    }

    // The combat-mode entry's last step and the leave branch (0x4B3F80): with the turn-based option off the entry starts the fidget, for a PC or NPC alike; leaving interrupts at level 3 a
    // critter whose first run is the fidget (in Steamwoven the main run: CombatAnomalyProfile.OverlayHidesRun).
    private void CombatModeChanged(string id, bool entered, bool turnBased = false)
    {
        if (entered) { if (!turnBased && !_scene.HeroTurnBased()) HoldFidget(id); }
        else if (_session.QueryGoals().RunRunningGoal(id, GoalType.Fidget, _session.Rules.Combat.OverlayHidesRun) is not null) InterruptRuns(id, FidgetLeaveLevel);
        if (id == Pc && _heroCombat is not null) _heroCombat = entered;
    }

    private SessionCombatModeResult WriteCombatMode(string id, bool active, SessionCombatModeContext context)
    {
        var result = _session.SetCombatMode(_session.Version, id == Pc ? SessionCombatant.Hero : SessionCombatant.Critter(id), active, context);
        if (result.Disposition == GameSessionDisposition.Changed && result.InCombatMode == active) CombatModeChanged(id, active, context.TurnBased);
        return result;
    }

    // The hero's combat mode also changes through the viewer's keys and the session's own writes, so the host sees it in its frame. The concealment is told at the write
    // (TakeConcealment); the frame only dresses an NPC that left the concealed set without a call (the followers of a destroyed leader).
    private void ObserveHeroMode()
    {
        if (_session.QueryHero() is null) { _heroCombat = null; _concealedNpcs = []; return; }
        var combat = _session.QueryCombatMode(SessionCombatant.Hero);
        var concealed = _session.QueryConcealment().Npcs;
        var cleared = _concealedNpcs.Length == 0 ? [] : _concealedNpcs.Except(concealed, StringComparer.Ordinal).ToArray();
        if (!_concealedNpcs.SequenceEqual(concealed, StringComparer.Ordinal)) _concealedNpcs = [.. concealed];
        var was = _heroCombat;
        _heroCombat = combat;
        if (was is null) return;
        // A round the entry began means the turn-based option was on.
        if (combat != was) CombatModeChanged(Pc, combat, _session.QueryCombatRound() is not null);
        foreach (var npc in cleared)
            if (Hosts(npc)) ConcealmentCleared(npc);
    }

    // ARC-COMBAT-4112 (ledger ATB36, ATB37): the session's concealment calls, answered at the change (GameSessionOwner.ConcealmentNotice) in their order, each critter done fully before the next, as
    // 0x45EE30 does: a bare level-5 interrupt (a leave's own), or 0x45EE90. A critter this host does not run has no run on the table.
    private void TakeConcealment(IReadOnlyList<SessionConcealmentCall> calls)
    {
        foreach (var call in calls)
        {
            var id = call.Entity;
            // ARC-COMBAT-4118: no concealment call and no interrupt: the concealed set is left to the calls and the frame.
            if (call.LeaderCleared) { ForgetLeader(id); continue; }
            if (id != Pc)
            {
                // Told, so the frame's look does not take it for one that left the set on its own.
                _concealedNpcs = call.Concealed == true && _session.IsConcealed(SessionCombatant.Critter(id))
                    ? [.. _concealedNpcs.Append(id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]
                    : [.. _concealedNpcs.Where(npc => npc != id)];
                if (!Hosts(id)) continue;
            }
            if (call.Concealed is { } concealed) ConcealmentChanged(id, concealed);
            else TakeLeave(id);
        }
    }

    // 0x45EE90 for one critter: the level-5 interrupt, then the art (an NPC's is the host's, written for a critter that can act), then, when cleared, the fidget of a critter in combat mode.
    private void ConcealmentChanged(string id, bool concealed)
    {
        InterruptRuns(id, ConcealmentLevel);
        if (!concealed) { ConcealmentCleared(id); return; }
        // Without a crouch ART the call returns after its interrupt: no flag was written and the art stays.
        if (id == Pc || !_session.IsConcealed(SessionCombatant.Critter(id))) return;
        // The change is seen whether or not the critter can act: the art is written only for one that can (0x45D790), and no later read writes it.
        _crouchFlag.Add(id);
        if (!Active(id)) return;
        ShowArt(id, AiExecutorRules.ConcealedAnimation, Math.Max((Clip(id, AiExecutorRules.ConcealedAnimation)?.Frames ?? 1) - 1, 0));
    }

    // The clear's last two steps: the standing art, then the fidget start (0x435BD0, whose own tests decide) for a PC or NPC in combat mode. The hero's art is the viewer's.
    private void ConcealmentCleared(string id)
    {
        if (id != Pc)
        {
            SyncCrouch(id);
            if (Active(id)) ShowArt(id, TimedFidgetRules.StandAnimation, 0);
        }
        if (InCombatMode(id)) HoldFidget(id);
    }

    private bool Hosts(string npc) => _npcs.ContainsKey(npc) || _followers.ContainsKey(npc);

    // Ends the owner's fidget run alone: its other runs, overlays among them, stay.
    private void EndHeldFidget(string id, int level)
    {
        if (_session.QueryGoals().MainRunOf(id) is { Bottom.Goal: GoalType.Fidget } held) EndNodes(_session.InterruptGoal(held.Handle, level).Steps);
    }

    // 0x4F2020 → 0x435CE0: an auto-animating PC or NPC seen in a loaded sector for the first time (a map load, an arrival, a stream, a creation) or in another one gets its fidget; a round skips it.
    private void ObserveInserts()
    {
        ObserveInsert(Pc);
        foreach (var npc in _npcs.Keys) ObserveInsert(npc);
        foreach (var follower in _followers.Keys)
            if (!_npcs.ContainsKey(follower)) ObserveInsert(follower);
    }

    [OriginalFunction(0x4F2020, OriginalFunctionScope.Partial)]
    private void ObserveInsert(string id)
    {
        // Asked of every PC and NPC in every frame, so the data's bit is kept per window (the session's writes over it are read each time).
        if (!_autoAnimateData.TryGetValue(id, out var data)) _autoAnimateData[id] = data = unchecked((int)(Fields(id)?.Critter?.Flags2 ?? 0));
        if (!AutoAnimates(id, data)) return;
        // The insert is into the object list of a loaded sector (RL5, RL8), not the index of the whole map that Listed stands for.
        if (Tile(id) is not { } at || id != Pc && (!SectorLoaded(id) || !Listed(id))) { _inserted.Remove(id); return; }
        var sector = ResidentSector.Of(at);
        if (_inserted.TryGetValue(id, out var was) && was == sector) return;
        _inserted[id] = sector;
        HoldAutoAnimatorFidget(id);
    }

    // A run of the owner this host steps, other than a held fidget. No reader of it stands for the main run 0x423300, so the no-interrupt flag is not asked: a spread out (69) walks the NPC, so it holds the companion's own
    // walk (Holds) and keeps the NPC with the host (Rebind, DropLedOut), while the overlay host steps the eye candies and goal 32 without the NPC.
    private bool RunsBeyondFidget(string id) =>
        _session.QueryGoals().RunsOf(id).Any(r => !AiExecutorRules.IsOverlayRunGoal(r.Bottom.Goal) && r.Bottom.Goal != GoalType.Fidget);

    // ATB27 and CombatAnomalyProfile.AutoAnimatorNeverWanders: whether an auto-animator's fidget gives way where its main run would refuse (Steamwoven).
    private bool AutoFidgetGivesWay(string id, GoalRun held) =>
        held.Bottom.Goal == GoalType.Fidget && !_session.Rules.Combat.AutoAnimatorNeverWanders && AutoAnimates(id);

    // ARC-COMBAT-4099: the original saves the object's art with its animation and frame; here the art is the host's, so a host built over restored runs takes it from the fidget's own frame (the
    // animation 23 of a fidget under a Wine run among them). Only a play under way shows its frame: a run that has not begun, or a far holder waiting between plays, shows the standing art.
    private void RestoreFidgetArts()
    {
        foreach (var run in LiveRuns())
            if (run.Bottom is { Goal: GoalType.Fidget } frame && (frame.Flags & GoalFrameFlags.Playing) != 0)
                ShowArt(run.Owner, frame.Animation, frame.FrameIndex);
    }

    private void ForgetHeldFidgets() { _fidgetsDue.Clear(); _inserted.Clear(); _autoAnimateData.Clear(); _heroCombat = null; _concealedNpcs = []; }
}
