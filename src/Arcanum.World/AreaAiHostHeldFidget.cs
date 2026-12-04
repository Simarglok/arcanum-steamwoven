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
/// the critter's runs at level 5: built for the changes of the hero's concealment, ARC-COMBAT-4101). Leaving combat mode ends it. ARC-COMBAT-4099: a fidget run is saved with the other goal runs (ATB34, SV2) and a host built over the restored table shows the art its frame holds (<see cref="RestoreFidgetArts"/>); the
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
    private (bool Combat, bool Concealed)? _heroMode;
    // The NPCs the session held concealed when last looked: one that left the set was cleared (0x45EE90).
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
    /// ARC-COMBAT-4100 (ledger ATB32, ATB35): the idle restart (0x4B4320) the PC's right button (0x54DE50) calls after its level-3 interrupt. A change of the hero's combat mode or
    /// concealment the same release made is taken first, as the original's toggle runs before the interrupt. True when this call left the hero holding a new fidget run.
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
    // critter whose first run is the fidget.
    private void CombatModeChanged(string id, bool entered, bool turnBased = false)
    {
        if (entered) { if (!turnBased && _scene.HeroTurnBased?.Invoke() != true) HoldFidget(id); }
        else if (_session.QueryGoals().RunRunningGoal(id, GoalType.Fidget) is not null) InterruptRuns(id, FidgetLeaveLevel);
        if (id == Pc && _heroMode is { } mode) _heroMode = mode with { Combat = entered };
    }

    private SessionCombatModeResult WriteCombatMode(string id, bool active, SessionCombatModeContext context)
    {
        var result = _session.SetCombatMode(_session.Version, id == Pc ? SessionCombatant.Hero : SessionCombatant.Critter(id), active, context);
        if (result.Disposition == GameSessionDisposition.Changed && result.InCombatMode == active) CombatModeChanged(id, active, context.TurnBased);
        return result;
    }

    // The hero's combat mode and the concealment also change through the viewer's keys and the session's own writes, so the host sees them in its frame (and at once after the
    // attack event's clear). The concealment is taken first: a concealed hero's combat entry starts no fidget (its art is the crouch) in either order of the two.
    private void ObserveHeroMode()
    {
        if (_session.QueryHero() is null) { _heroMode = null; _concealedNpcs = []; return; }
        var now = (Combat: _session.QueryCombatMode(SessionCombatant.Hero), Concealed: _session.IsConcealed(SessionCombatant.Hero));
        var concealed = _session.QueryConcealment().Npcs;
        var cleared = _concealedNpcs.Length == 0 ? [] : _concealedNpcs.Except(concealed, StringComparer.Ordinal).ToArray();
        if (!_concealedNpcs.SequenceEqual(concealed, StringComparer.Ordinal)) _concealedNpcs = [.. concealed];
        if (_heroMode is not { } was) { _heroMode = now; return; }
        _heroMode = now;
        var handled = now.Concealed != was.Concealed ? HeroConcealmentChanged(now.Concealed) : [];
        // A round the entry began means the turn-based option was on.
        if (now.Combat != was.Combat) CombatModeChanged(Pc, now.Combat, _session.QueryCombatRound() is not null);
        foreach (var npc in cleared)
            if (Hosts(npc) && !handled.Contains(npc)) ConcealmentCleared(npc);
    }

    // 0x45EE30: every change of the hero's concealment is put on the PC and on each critter of its follower tree, one that already had the state among them, each through 0x45EE90:
    // the level-5 interrupt, then the art (an NPC's is the host's, written for a critter that can act), then, when cleared, the fidget of a critter in combat mode.
    private string[] HeroConcealmentChanged(bool concealed)
    {
        ConcealmentChanged(Pc, concealed);
        var followers = _session.QueryFollowerTree(Pc).Where(Hosts).ToArray();
        foreach (var follower in followers) ConcealmentChanged(follower, _session.IsConcealed(SessionCombatant.Critter(follower)));
        return followers;
    }

    private void ConcealmentChanged(string id, bool concealed)
    {
        InterruptRuns(id, ConcealmentLevel);
        if (!concealed) { ConcealmentCleared(id); return; }
        if (id == Pc) return;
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
        if (Tile(id) is not { } at || !Listed(id)) { _inserted.Remove(id); return; }
        var sector = ResidentSector.Of(at);
        if (_inserted.TryGetValue(id, out var was) && was == sector) return;
        _inserted[id] = sector;
        HoldAutoAnimatorFidget(id);
    }

    // A run of the owner other than overlays and a held fidget: what the callers that asked for a running animation before the fidgets were held still ask.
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

    private void ForgetHeldFidgets() { _fidgetsDue.Clear(); _inserted.Clear(); _autoAnimateData.Clear(); _heroMode = null; _concealedNpcs = []; }
}
