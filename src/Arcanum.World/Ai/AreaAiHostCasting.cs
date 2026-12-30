// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Animation;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

// An NPC's casts: the start, the queue under a playing cast, the play's action frame, the release and the end.
public sealed partial class AreaAiHost
{
    /// <summary>Ends the casting runs as dropped ones (their end nodes free the magic run) and forgets the cast bookkeeping: what a window move takes from under them.</summary>
    public void ReleaseCasts()
    {
        foreach (var npc in LiveRuns().Where(r => r.Frames.Any(f => f.Goal is GoalType.CastSpell or GoalType.CastSpellWithAnimation)).Select(r => r.Owner)
                     .Distinct(StringComparer.Ordinal).ToArray())
            DropRun(npc);
        _castFacing.Clear(); _noRelease.Clear(); _queuedCasts.Clear(); _launched.Clear(); _playedCasts.Clear();
    }

    // ARC-DEV-301: the gate's demaintain (0x4A8570 step 15 → 0x457450) ends the NPC's maintained spell runs through the cast host.
    public void EndMaintainedSpells(string npc) => _scene.Spells()?.EndMaintainedSpells(npc);

    // ARC-WORLD-104: a run that ended through the end step leaves the casts queued beneath its goals unplayed: their goals' end node,
    // the animation reset (0x42B090), frees nothing, so in the original the runs keep their slots (MG43, fixed in both modes: the
    // host frees them unpaid, as the hero's dropped queue). Only the goals that never started are theirs: one that started ended its
    // own run.
    private void FreeQueuedCasts(GoalRun run) => FreeUnbegunCasts(run, queuedOnly: true);

    private void FreeUnbegunCasts(GoalRun run, bool queuedOnly)
    {
        var caster = _scene.Spells();
        foreach (var frame in run.Frames)
        {
            if (frame is not { Goal: GoalType.CastSpell or GoalType.CastSpellWithAnimation, SpellRun: { } id }) continue;
            var queued = _queuedCasts.Remove(id);
            if ((queuedOnly && !queued) || caster is null) continue;
            if (OwnRun(run.Owner, id) && caster.DropQueued(id) is { } freed)
                _notices.Add(new(AreaAiNoticeKind.CastEnd, run.Owner, null) { Run = id, SpellRun = freed });
        }
    }

    // ---- the casting goals (ARC-WORLD-102) ----

    /// <summary>The casting goal's start (0x429B50 → 0x429BC0 → 0x42C850) through the cast host (<see cref="SessionSpellCaster.StartGoal"/>):
    /// the 4 action points of a round (their events are the round's), the pre-animation check, the target, then the facing turn, which
    /// <see cref="FaceCast"/> applies.</summary>
    public AiCastGoalStart StartCast(string id, int run)
    {
        _queuedCasts.Remove(run);
        _launched.Remove(run);
        _playedCasts.Remove(run);
        // A queued goal whose run was cancelled before it (QC6) starts without one and ends (QC4).
        if (_scene.Spells() is not { } caster || !OwnRun(id, run)) return AiCastGoalStart.Refused;
        var start = caster.StartGoal(run, _round);
        if (start.ActionPoints is { } points) RoundCall(points);
        Trace(id).Cast = $"start run={run} {start.Outcome}";
        if (start.Outcome is SpellCastGoalOutcome.Started or SpellCastGoalOutcome.CannotTurn) _castFacing[run] = start.Facing;
        return start.Outcome switch
        {
            SpellCastGoalOutcome.Started or SpellCastGoalOutcome.CannotTurn => AiCastGoalStart.Started,
            SpellCastGoalOutcome.TargetGone => AiCastGoalStart.TargetGone,
            _ => AiCastGoalStart.Refused,
        };
    }

    /// <summary>The facing turn (0x42C850, <see cref="SpellFacingRules.Turn"/>) the start computed: a stoned, stunned or paralysed caster
    /// cannot turn; a turn faces the NPC toward its run's target object (its body's facing). In the Original setting a caster with a casting animation
    /// ends the turn in the next step with the art it had before (<see cref="MagicAnomalyProfile.CastAnimationUndoesTurn"/>), so it is not turned at all.</summary>
    public bool FaceCast(string id, int run)
    {
        _castFacing.Remove(run, out var facing);
        if (facing?.Kind == SpellFacingKind.Refused) return false;
        if (facing?.Kind == SpellFacingKind.Turned && _session.QuerySpellRuns()[run] is { Target.Id: { } target } r
            && !(_session.Rules.Magic.CastAnimationUndoesTurn && CastAnimationOf(r.Spell) is not null)) Face(id, target);
        return true;
    }

    /// <summary>
    /// The play's start (0x429F00, AG4): the target re-check (0x456A90, <see cref="SessionSpellCaster.TargetStillValid"/>), then the
    /// caster's cast eye candy (6 · spell, <see cref="AreaAiScene.CastEyeCandy"/>), whose release frame and last frame time the action
    /// frame and the rest (<see cref="CastEyeCandyAnimation"/>, played through with a passing release). A failed re-check
    /// or no eye candy: no play, so the release runs at once. Goal 83 plays the casting animation instead (<see cref="BeginCastAnimation"/>). A play whose action frame is never
    /// reached (EC7) answers its whole length, and its action frame then releases nothing.
    /// </summary>
    [OriginalFunction(0x429F00, OriginalFunctionScope.Partial)]
    public AiCastSwing BeginCast(string id, int run, bool castAnimation)
    {
        if (_scene.Spells() is not { } caster || _session.QuerySpellRuns()[run] is not { } r) return new(false);
        if (castAnimation) return BeginCastAnimation(id, r);
        var valid = caster.TargetStillValid(r);
        if (!valid || _scene.CastEyeCandy(id, r.Spell) is not { Immediate: false } play)
        {
            _notices.Add(new(AreaAiNoticeKind.Cast, id, r.Target?.Id) { Spell = r.Spell, Run = run, CastSwing = new(false), CastSounds = valid });
            return new(false);
        }
        // ARC-WORLD-105: a release that launches a missile restarts the goal one pace later (0x4246E0, SM1), as the hero's does.
        var (planned, releases) = play.PlayThrough(_scene.MissileArt(r.Spell));
        // The goal holds the eye candy it shows on the caster, whoever that is; it leaves with the goal, whatever ends it (0x431A40, 0x429CD0).
        // The spell run is the frame's own field, so the eye candy carries no tag.
        var swing = planned with { EyeCandy = play.Art is { } art ? new(art, SpellEyeCandyRules.EntryIndex(r.Spell, SpellEyeCandyRules.Cast), -1) : null };
        if (!releases) _noRelease.Add(run);
        _playedCasts.Add(run);
        _notices.Add(new(AreaAiNoticeKind.Cast, id, r.Target?.Id) { Spell = r.Spell, Run = run, CastSwing = swing, CastSounds = true });
        return swing;
    }

    // The casting animation of a spell's record, or null: only two installed records have one (207 and 208, animation 14), Kerghan's.
    private int? CastAnimationOf(int spell) => _scene.Spells()?.SpellRecord(spell)?.Run.CastAnimation is { } animation and not -1 ? animation : null;

    // The clip of a casting animation on the NPC's body: the frame after the release comes at once, unless a missile flies. Null: the body has no such ART.
    private (AreaAiAttackArt? Art, ActionClip Clip)? CastClip(string id, int animation, int spell) =>
        TryNpc(id, out var npc) && ActionArt(npc, animation) is var (art, clip) ? (art, clip with { GoesOnAtOnce = !_scene.MissileArt(spell) }) : null;

    /// <summary>
    /// The casting animation's start (0x42A010, the steps 0x42CC80): the clip of the caster's own ART, whose action frame releases the spell. No target re-check comes before it (the release makes one). A stoned, stunned or
    /// paralysed caster starts no clip and releases at once. So does one whose body has no such ART: the original shows its stand-in picture and loses the spell, a fault of a missing file no installed caster has. A clip that
    /// never comes to its action frame releases nothing, as such an eye candy. The cast's sound is the overlay's (<see cref="AreaAiNoticeKind.CastOverlay"/>).
    /// </summary>
    [OriginalFunction(0x42A010, OriginalFunctionScope.Partial)]
    private AiCastSwing BeginCastAnimation(string id, SpellRun r)
    {
        var swing = new AiCastSwing(false);
        if (CastAnimationOf(r.Spell) is { } animation && CanAct(id) && CastClip(id, animation, r.Spell) is var (art, clip))
        {
            swing = clip.ReachesActionFrame ? new(true, clip.ActionMs, clip.WholeMs - clip.ActionMs) { Animation = animation } : new(true, clip.WholeMs) { Animation = animation };
            if (!clip.ReachesActionFrame) _noRelease.Add(r.Id);
            _playedCasts.Add(r.Id);
            if (art is not null && RunOf(id) is { } run) _actionPlays[id] = new(run.Handle, _nowMs, art, clip);
        }
        _notices.Add(new(AreaAiNoticeKind.Cast, id, r.Target?.Id) { Spell = r.Spell, Run = r.Id, CastSwing = swing });
        return swing;
    }

    // Set when the host takes over the table's runs: a clip one of them plays is the host's own picture, made again at the next frame, when the scene can read the bodies.
    private bool _castClipsDue;

    private void RestoreCastClips()
    {
        if (!_castClipsDue) return;
        _castClipsDue = false;
        foreach (var run in LiveRuns())
        {
            if (run.Top is not { Goal: GoalType.AttemptSpellWithAnimation, Node: > 1, Animation: > 0, SpellRun: { } cast } top || _actionPlays.ContainsKey(run.Owner)
                || _session.QuerySpellRuns()[cast] is not { } r || CastClip(run.Owner, top.Animation, r.Spell) is not ({ } art, var clip)) continue;
            var left = Math.Max(0, (run.DueMs - _session.QueryFrameClocks().AnimationMs) / GameSessionOwner.GoalStepClockRate);
            var next = top.Node > 2 || !clip.ReachesActionFrame ? clip.WholeMs : clip.ActionMs;
            _actionPlays[run.Owner] = new(run.Handle, _nowMs - (next - left), art, clip);
        }
    }

    /// <summary>The play's action frame (0x429C40): a play that never reaches it releases nothing; a spell whose projectile eye candy has
    /// art launches its missile (<see cref="LaunchCast"/>); any other is released (<see cref="ReleaseCast"/>).</summary>
    public bool CastActionFrame(string id, int run)
    {
        if (_noRelease.Remove(run)) return false;
        // A caster stoned, stunned or paralysed since its clip began steps no further in it (0x42CC80), so the spell is not released.
        if (_session.QuerySpellRuns()[run] is { } animated && CastAnimationOf(animated.Spell) is not null && !CanAct(id)) return false;
        // ARC-DEV-289: a goal a load restored between its play's start and its action frame: the play is asked again.
        if (!_playedCasts.Remove(run) && !CastPlayReleases(id, run)) return false;
        return _session.QuerySpellRuns()[run] is { } r && _scene.MissileArt(r.Spell) ? LaunchCast(id, run, r) : ReleaseCast(id, run);
    }

    // ARC-DEV-289: whether the play BeginCast would start for the run reaches its release frame (EC7): a play that does not start releases at once, as BeginCast's.
    private bool CastPlayReleases(string id, int run)
    {
        if (_session.QuerySpellRuns()[run] is not { } r) return true;
        if (CastAnimationOf(r.Spell) is { } animation) return CastClip(id, animation, r.Spell) is not var (_, clip) || clip.ReachesActionFrame;
        if (_scene.CastEyeCandy(id, r.Spell) is not { Immediate: false } play) return true;
        return play.PlayThrough(_scene.MissileArt(r.Spell)).Releases;
    }

    /// <summary>ARC-WORLD-105: the launch (0x429C40, AC8, <see cref="SessionSpellCaster.LaunchMissile"/>): the release gate marks the
    /// frame handled, so the goal's end frees nothing, and no re-check or BEGIN runs now; the viewer flies the missile from the NPC's
    /// tile (<see cref="AreaAiNoticeKind.Missile"/>, goal 28), whose arrival begins the run and whose loss frees it. False when the run
    /// was released or begun before: the goal then ends.</summary>
    private bool LaunchCast(string id, int run, SpellRun r)
    {
        if (_scene.Spells() is not { } caster) return false;
        var launched = caster.LaunchMissile(run);
        Trace(id).Cast = $"missile run={run} {(launched ? "launched" : "not launched")}";
        if (!launched) return false;
        _launched[run] = caster;
        _notices.Add(new(AreaAiNoticeKind.Missile, id, r.Target?.Id) { Spell = r.Spell, Run = run, Caster = caster });
        return true;
    }

    /// <summary>The release (0x429C80, <see cref="SessionSpellCaster.Release"/>): the target re-check and the run's BEGIN; false when the
    /// re-check refused it (the run freed unpaid in both settings, MG41) or the frame was released before.</summary>
    public bool ReleaseCast(string id, int run)
    {
        _noRelease.Remove(run);
        if (_scene.Spells() is not { } caster) return false;
        var spell = _session.QuerySpellRuns()[run]?.Spell ?? -1;
        var begun = caster.Release(run);
        var released = begun is not null && begun.Disposition != GameSessionDisposition.Rejected;
        Trace(id).Cast = $"release run={run} {(begun is null ? "re-check failed" : $"{begun.Disposition} {begun.Failure}")}";
        _notices.Add(new(AreaAiNoticeKind.Release, id, null) { Spell = spell, Run = run, Released = released, SpellRun = begun });
        return released;
    }

    /// <summary>The casting goal's end (0x429CD0, <see cref="SessionSpellCaster.EndGoal"/>): before the release frame the run is freed
    /// with its BEGIN charged (MG39: refused at the start, Steamwoven frees it unpaid); after it nothing. ARC-WORLD-105: a launched
    /// run's goal ends at the host that launched it, which knows the handled frame (nothing is freed: the run is its missile's).</summary>
    public void EndCast(string id, int run, bool refused)
    {
        _noRelease.Remove(run);
        _playedCasts.Remove(run);
        _castFacing.Remove(run);
        var launcher = _launched.Remove(run, out var launching) ? launching : null;
        if ((launcher ?? _scene.Spells()) is not { } caster) return;
        var freed = OwnRun(id, run) ? caster.EndGoal(run, refused) : null;
        _notices.Add(new(AreaAiNoticeKind.CastEnd, id, null) { Run = run, SpellRun = freed });
    }

    /// <summary>The magic branch (0x4F2810 … 0x4CBF70) through the cast host's item use (<see cref="SessionItemTriggers.UseItem"/>):
    /// for an NPC the slot-0 activation casts nothing (NU2), the item used executor's spells start at the target and play at once,
    /// a food or scroll is spent. Without the map's cast host or its item executor nothing happens (the trace says so).</summary>
    public void UseItemMagic(string user, string item, string? target)
    {
        if (_scene.Spells()?.ItemTriggers is not SessionItemTriggers triggers) { Trace(user).Item += $" magic {item} needs the cast host"; return; }
        var used = triggers.UseItem(item, target);
        NoteUsedItem(user, item);
        Trace(user).Item += $" magic {item} {used.Outcome} {used.Cast} fired={used.ItemUsed?.Spells.Count ?? 0} spent={used.Spent}";
        _notices.Add(new(AreaAiNoticeKind.ItemUse, user, target) { Item = item, ItemUse = used });
    }

    // ARC-DEV-241: set by ScriptCast around its one Cast call so the cast uses the script entry point (free and unresistable flags).
    private (bool Free, bool Unresistable)? _scriptCast;

    /// <summary>
    /// Perform's cast (0x4AC250 → 0x455AC0 → 0x455C30): the cast host's <see cref="SessionSpellCaster.CastByAi"/> with the choice's
    /// spell and target; a started run's casting goal is 82 when the record's casting animation is not −1, else 26. ARC-WORLD-104
    /// (SU13, AC5): when the NPC's run has goal 26 or 27 at its bottom (0x44E830; 82 and 83 are not found) the new goal is queued
    /// beneath it (<see cref="SessionSpellCaster.Queue"/>, the run's current index as its depth): inserted at the bottom of the run,
    /// so the queued goals play in the order they were cast, each when the goals above it have popped. A depth of 4 or more or a
    /// turn-based round refuses, freeing the run. Either way no run starts and perform keeps the current one.
    /// ARC-WORLD-108: a choice with an item casts the item's spell with the item as source (a scroll or food item spent, MG47 for the
    /// others' run sources). A cast while goal 83 is at the run's bottom starts nothing, as in the original, and
    /// no AI pass comes to it: the gate stops above priority 2 (ledger R6284-6). NOT READY: a script's cast over goal 82, which has priority 3, replaces it in the original; here it starts nothing (#6310).
    /// </summary>
    public AiCastStart Cast(string npc, AiPassChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        if (_scene.Spells() is not { } caster) return new(null);
        if (RunOf(npc)?.Bottom.Goal is GoalType.CastSpellWithAnimation or GoalType.AttemptSpellWithAnimation)
        {
            Trace(npc).Cast = $"cast {choice.Spell} not started (goal 82 or 83 plays)";
            return new(null);
        }
        // ARC-DEV-241: a script's cast (ScriptCast) runs the same body with the script entry point (no cost, no line of fire, the free and unresistable flags).
        var attempt = _scriptCast is { } script && choice.Item is null && choice.Target is { } scriptTarget
            ? caster.CastByScript(npc, choice.Spell, scriptTarget, script.Free, script.Unresistable)
            : caster.CastByAi(npc, choice.Spell, choice.Target, choice.Item);
        if (choice.Item is { } fromItem) NoteUsedItem(npc, fromItem);
        Trace(npc).Cast = $"cast {choice.Spell}{(choice.Item is null ? "" : " from " + choice.Item)} at {choice.Target ?? "-"} {attempt.Outcome} {attempt.Run?.Failure} {attempt.Run?.Creation?.Check?.Refusal} {(attempt.Refusal == Arcanum.Simulation.Magic.SpellInvocationRefusal.None ? "" : "check " + attempt.Refusal)} {attempt.RefusalNote}";
        if (attempt.RunId is not { } run) return new(null);
        var castAnimation = (caster.SpellRecord(choice.Spell)?.Run.CastAnimation ?? -1) != -1;
        // The original's queue test (0x44E830) reads the first run only, which an overlay in a lower slot hides; here the main run is asked (ledger R6693-5).
        if (RunOf(npc) is not { } held || held.Bottom.Goal is not (GoalType.CastSpell or GoalType.AttemptSpell))
        {
            // Beside goal 82 the start plays the cast entry once as an overlay run of its own; goal 83 shows none, and a cast queued below starts none.
            if (castAnimation && _session.QuerySpellRuns()[run] is { } started && caster.TargetStillValid(started))
                _notices.Add(new(AreaAiNoticeKind.CastOverlay, npc, started.Target?.Id) { Spell = choice.Spell, Run = run });
            return new(run, CastAnimation: castAnimation);
        }
        var depth = held.Frames.Length - 1;
        var queued = caster.Queue(run, depth);
        Trace(npc).Cast += $" queue depth={depth} {queued}";
        if (queued == SpellCastQueueOutcome.Queued)
        {
            // The perform's target, as a started goal's; a queued goal whose run was freed meanwhile (QC6) lost its slot to this one.
            var target = choice.Target ?? (_session.QueryDanger(npc).Source is { } source ? Id(source) : null);
            var goal = new GoalFrame(castAnimation ? GoalType.CastSpellWithAnimation : GoalType.CastSpell, target) { SpellRun = run };
            var frames = held.Frames.RemoveAll(f => !ReferenceEquals(f, held.Top) && f.SpellRun == run
                && f.Goal is GoalType.CastSpell or GoalType.CastSpellWithAnimation).Insert(0, goal);
            // ARC-DEV-134: the queued goal goes beneath the stack in the session's table (GS14). A stack the table refuses (eight goals, the run being stepped) has no
            // goal to play the queued run, which is freed unpaid as a dropped queue's.
            var refused = _session.ReplaceGoalFrames(held.Handle, frames);
            if (refused == SessionGoalFailure.None) _queuedCasts.Add(run);
            else
            {
                if (OwnRun(npc, run) && caster.DropQueued(run) is { } freed) _notices.Add(new(AreaAiNoticeKind.CastEnd, npc, null) { Run = run, SpellRun = freed });
                Trace(npc).Cast += $" not queued in the table: {refused}";
                return new(null, castAnimation);
            }
        }
        return new(null, castAnimation, Queued: queued == SpellCastQueueOutcome.Queued);
    }
}
