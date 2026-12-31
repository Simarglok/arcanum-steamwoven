// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

// Which art and frame a body shows, its stun and fidget, and the way it turns.
public sealed partial class AreaAiHost
{
    /// <summary>The gate's animation priority (0x4233D0, AC6): that of the bottom goal (stack slot 0) of the NPC's run, 0 without a
    /// run. ARC-WORLD-105: the top goal was read before; for a run whose goals differ, such as an attack under its approach, the gate
    /// then let the pass run mid-approach (a technical slip of the host, fixed in both modes).</summary>
    // The AI pre-check (0x4A8570, GS20) reads the priority of the main run's bottom goal (0x4233D0: the first run that is not an overlay; 0 with none).
    public int AnimationPriority(string npc) => _session.QueryGoals().MainRunPriority(npc);

    // GT35: the original's gate asks whether the NPC's first run is the stun (goal 57); here its main run in both settings, so an overlay in a lower slot hides no stun (a technical bug of the original, ledger R6693-5). The stun's own animation keeps its stunned bit.
    public bool StunAnimationRunning(string npc) => RunOf(npc) is { Bottom.Goal: GoalType.AnimateStunned };
    /// <summary>Whether the NPC has a main run (<see cref="GoalRunTable.MainRunOf"/>): the end of its subturn (TH3) and the loyalty step (OL18) ask it. A spread out (69) or an effect on the NPC is none; an eye candy with the destroy
    /// (goal 32) under it is one, until its end destroys the NPC.</summary>
    public bool AnimationRunning(string npc) => _session.QueryGoals().MainRunOf(npc) is not null;

    public int GetUp(string id) => 1;

    /// <summary>
    /// ARC-AI-1653 (goal 54, collapsed to its end node 0x42AFB0 as the get-up is): the NPC stands up (its art goes back to animation 0) and, unless its leader is concealed,
    /// the session ends its concealment (<see cref="GameSessionOwner.EndNpcConcealmentForUnconceal"/>), so a follower of a sneaking hero only stands up and
    /// crouches again when its next goal ends, as the original's does. The run's animation time is not modelled (1 ms, as the get-up).
    /// </summary>
    public int Unconceal(string id)
    {
        if (id == Pc) return 1;
        ShowArt(id, 0, 0);
        CentreOnTile(id);
        _session.EndNpcConcealmentForUnconceal(_session.Version, id);
        return 1;
    }

    /// <summary>Whether the body the critter has now, with the weapon and shield it shows, has a crouch ART (animation 5) of exactly these: the bare one the drawing falls back to is none. Yes for one this host does not hold and for a file that does not read.</summary>
    [OriginalFunction(0x45EFA0, OriginalFunctionScope.Partial)]
    private bool HasCrouchArt(string id)
    {
        if (id == Pc) return _scene.HeroHasCrouchArt();
        if (!_npcs.TryGetValue(id, out var npc) && !_followers.TryGetValue(id, out npc)) return true;
        var (weapon, shield) = ShownWeapon(id);
        var wanted = new AreaAiAttackArtRequest(AiExecutorRules.ConcealedAnimation, weapon, shield);
        return _scene.AttackArt(npc, wanted) is not { } art || art.IsCrouchOf(wanted);
    }

    // ARC-AI-1653 (0x45EE90): setting the flag shows the crouch art and clearing it the standing one, at the moment of the change. The session owns the flag, so the host sees the change here
    // (the flag as it last saw it), before it reads the art; a follower that stood up with the flag still set (leader concealed) keeps standing until a goal's end node crouches it again.
    private readonly HashSet<string> _crouchFlag = [];

    private void SyncCrouch(string id)
    {
        if (id == Pc) return;
        var flagged = _session.IsConcealed(SessionCombatant.Critter(id));
        if (flagged == _crouchFlag.Contains(id)) return;
        if (flagged)
        {
            _crouchFlag.Add(id);
            if (Status(id) is { IsDead: false, IsUnconscious: false } && !_arts.ContainsKey(id))
            {
                _arts[id] = (AiExecutorRules.ConcealedAnimation, Math.Max((Clip(id, AiExecutorRules.ConcealedAnimation)?.Frames ?? 1) - 1, 0));
                ArtRevision++;
            }
        }
        else
        {
            _crouchFlag.Remove(id);
            if (_arts.TryGetValue(id, out var art) && art.Animation == AiExecutorRules.ConcealedAnimation) { _arts.Remove(id); ArtRevision++; }
        }
    }

    // ---- the critter states (ARC-DEV-137, MIG13 S6: goals 57, 62, 63 and 31) ----

    // The art each NPC shows now, as the critter-state goals set it (the original's object art: animation and frame). An NPC with no entry shows what its life says (a dead or unconscious one
    // lies in its fall, others stand), as a body first seen after a load or a map change does.
    private readonly Dictionary<string, (int Animation, int Frame)> _arts = [];

    /// <summary>Counts the art writes of the critter-state goals, so the viewer redraws the lying bodies when a frame changes.</summary>
    public long ArtRevision { get; private set; }

    /// <summary>The art the critter-state goals set for the NPC (null: none set, or standing again).</summary>
    public (int Animation, int Frame)? ArtOf(string id)
    {
        if (!_arts.TryGetValue(id, out var art)) return null;
        if (!IsDeathPose(art.Animation) || Status(id) is not { } life) return art;
        if (life.IsDead)
        {
            if (art.Animation == DyingAnimationRules.FallDown) _deadInFall.Add(id);
            return art;
        }
        // The raise (0x4B58C0) writes the standing art at frame 0: the pose the critter died in goes. A living critter's own fall (a knock-down, a faint) stays.
        if (art.Animation == DyingAnimationRules.FallDown && !_deadInFall.Contains(id)) return art;
        _deadInFall.Remove(id);
        _arts.Remove(id);
        return null;
    }

    // The bodies whose art 7 (the plain fall) was shown dead: with one of them alive again the art is the death's, not a knock-down's. Read only while the art is 7; every write of 7 sets it afresh.
    private readonly HashSet<string> _deadInFall = [];

    private static bool IsDeathPose(int animation) => animation is DyingAnimationRules.FallDown or (>= DyingAnimationRules.Decapitation and <= DyingAnimationRules.SeveredLeg);

    /// <summary>Whether a dying run (goal 31) of the NPC is on the table: its pool of blood waits for the run to end (B13, 0x42FED0).</summary>
    public bool DyingRunning(string id) => _session.QueryGoals().RunsOf(id).Any(run => run.Frames.Any(f => f.Goal == GoalType.Dying));

    /// <summary>Whether a dead NPC's dying goal keeps the fall it was killed in instead of playing the kill's animation; with the goal over, whether it lies in the fall. A get-up or a stun the kill has just ended
    /// stands the critter before the dying goal's first step, so the art shown until then does not count.</summary>
    public bool DeathKeepsFall(string id)
    {
        var shown = _session.GoalEndWaits(id, GoalType.GetUp, GoalType.AnimateStunned) ? 0 : ShownAnimation(id);
        return _session.QueryGoals().RunsOf(id).SelectMany(run => run.Frames).FirstOrDefault(f => f.Goal == GoalType.Dying) is { } dying
            ? AiExecutorRules.KeepsFall(dying, shown) : DyingAnimationRules.LiesFallen(shown);
    }

    /// <summary>ARC-UI-1737 (ledger OH2): the "violence filter" setting the dying goal's art node reads when it runs (the viewer sets it at the start and at every change of the option).</summary>
    public bool ViolenceFilter { get; set; }

    public AiAnimationClip? Clip(string id, int animation) => _scene.AnimationClip(id, animation);

    /// <summary>
    /// ARC-COMBAT-1741: the hero's stun run (goal 57, started by the session's life step) stepped by the NPC's stun nodes over this host's ports (the art writes, the clip of the hero's stunned ART, the round test), so the stun
    /// lasts its frames and plays out the countdown as an NPC's does (GT26, GT27). The hero host owns the run's end hooks; nothing here frees it. No readable stun ART (the clip provider answers none) ends it at its first step.
    /// </summary>
    public SessionGoalStepAnswer StepHeroStun(GoalRun run) => StepHeroArtRun(run);

    /// <summary>ARC-COMBAT-3979: the hero's timed random fidget (goal 2) stepped by the same nodes as an NPC's over this host's ports, as its stun is.</summary>
    public SessionGoalStepAnswer StepHeroFidget(GoalRun run) => StepHeroArtRun(run);

    private SessionGoalStepAnswer StepHeroArtRun(GoalRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var step = AiExecutorRules.Step(run, this, _session.AiRolls, _session.Rules.Combat);
        _steps++;
        if (!step.Ended && step.Run is { } next) return SessionGoalStepAnswer.After(Math.Max(step.DelayMs, 1), next);
        ClearHeroArt();
        return SessionGoalStepAnswer.End;
    }

    /// <summary>ARC-COMBAT-1741: the hero shows its standing art again (its stun ended or was cut short).</summary>
    public void ClearHeroArt()
    {
        if (_arts.Remove(Pc)) ArtRevision++;
    }

    // An NPC with no art written lies in its fall when it is unconscious or dead (a body first seen), except a dead one whose dying goal is on the table: it was killed standing and the goal sets the art.
    public int ShownAnimation(string id) => SyncedArt(id) is { } art ? art.Animation
        : Status(id) switch { { IsDead: true } => DyingRunning(id) ? 0 : DyingAnimationRules.FallDown, { IsUnconscious: true } => DyingAnimationRules.FallDown, _ => id == Pc && _scene.HeroFallCut() ? DyingAnimationRules.FallDown : 0 };

    public int ShownFrame(string id) => SyncedArt(id) is { } art ? art.Frame : ShownAnimation(id) == 0 ? 0 : Math.Max((Clip(id, ShownAnimation(id))?.Frames ?? 1) - 1, 0);

    private (int Animation, int Frame)? SyncedArt(string id)
    {
        SyncCrouch(id);
        return ArtOf(id);
    }

    public void ShowArt(string id, int animation, int frame)
    {
        if (IsDeathPose(animation))
        {
            var dead = Status(id) is { IsDead: true };
            // A critter raised while its dying goal still runs stands: the goal goes on to its end without a pose.
            if (!dead && DyingRunning(id)) return;
            if (dead && animation == DyingAnimationRules.FallDown) _deadInFall.Add(id);
            else _deadInFall.Remove(id);
        }
        // ARC-COMBAT-3979: a later frame of the stand animation is the fidget playing it; frame 0 of it is the object standing, which no entry says.
        // A write that changes nothing counts no revision, so a looping fidget of a one-frame art redraws nothing.
        if (animation == 0 && frame == 0) { if (!_arts.Remove(id)) return; }
        else if (_arts.TryGetValue(id, out var shown) && shown == (animation, frame)) return;
        else _arts[id] = (animation, frame);
        ArtRevision++;
    }

    public void ClearStunned(string id)
    {
        if (id != Pc && RawBuild(id) is { } build && LifeState(id) is { } state && state.Conditions.HasFlag(LifeConditions.Stunned)) _session.ClearStun(_session.Version, build.Target);
    }

    /// <summary>ARC-MAGIC-3592: the dying goal's last node (0x42FF40): a critter that is still dead gets the dying item event of its worn items with no other object
    /// (<see cref="SessionSpellCaster.DyingAnimationEnded"/>). Nothing fires without a cast host; the node's flags are the session's kill's.</summary>
    public void DyingFinished(string id) => _scene.Spells()?.DyingAnimationEnded(id);

    public void Face(string id, string toward)
    {
        if (TryNpc(id, out var npc) && Tile(toward) is { } there) FaceNpc(npc, there);
    }

    /// <summary>
    /// ARC-UI-2029 (ledger TB26): the stop-and-face step of the speech display for a speaking NPC. With a listener, a speaker that is alive and has no main run turns to the listener's cell through the rotate starter
    /// (<see cref="StartTurn"/>), whose gates hold the display's own two tests; the display's level-3 interrupt of the speaker's runs finds only overlays at that point and ends nothing, so a walking, acting or
    /// fidgeting speaker neither stops nor turns. True when the gates let the speaker turn.
    /// </summary>
    [OriginalFunction(0x568540, OriginalFunctionScope.Partial)]
    public bool FaceListener(string speaker, string listener) => StartTurn(speaker, listener);

    public void PlaySound(string id, int sound) => _notices.Add(new(AreaAiNoticeKind.Sound, id, null) { Sound = sound });

    // The art 0x465020 rewrites for the NPC's weapon and shield (WA11); an NPC whose fields are not read is taken as a critter.
    private uint BodyArt(string id) => Fields(id)?.Object.CurrentArt ?? BodyArmorArtRules.CritterArt << 28;

    public bool BoomerangInFlight(string npc) => _session.QueryNpcBoomerangInFlight(npc);

    // The turn of a walked NPC toward a world cell: a map NPC's mover, a companion's own walk.
    private void FaceNpc(AreaAiNpc npc, CellCoord there)
    {
        if (_followers.ContainsKey(npc.Entity)) _scene.Shared.Followers!.Face(npc.Entity, there);
        // ARC-DEV-281: a goal's or an action's turn cuts the step the NPC is in the middle of (the mover snaps to its cell); a turn of the rotate starter (StartTurn) is refused during a step, so an attack event does not snap a running animal.
        else { Movers.Face(npc.Entity, npc.Row.Key, npc.Origin, there, npc.MapOffset); RecordPlace(npc.Entity); }
    }
}
